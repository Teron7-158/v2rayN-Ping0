using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ServiceLib.Models.Dto;
using ServiceLib.Services;

static partial class Checks
{
    // Nothing is forwarded. Every simulated SOCKS connection waits for a reply.
    static async Task Timing()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var route = new WebProxy($"socks5://127.0.0.1:{port}");
            var batch = new Ping0Batch(false, ct, 1);
            var watch = Stopwatch.StartNew();
            async Task<double> Measure()
            {
                var row = await batch.QueryAsync(route, _=>Task.CompletedTask, ct);
                if (row.Stage != Ping0Stage.Timeout) throw new Exception($"Unexpected {row.Stage}");
                return watch.Elapsed.TotalSeconds;
            }
            var queries = Enumerable.Range(0,4).Select(_=>Measure()).ToArray();
            using var quit = new CancellationTokenSource(100);
            var cancelled = await batch.QueryAsync(route, _=>Task.CompletedTask, quit.Token);
            Check(cancelled.Stage == Ping0Stage.Cancelled && watch.Elapsed.TotalSeconds < 0.8,
                "queued row can be cancelled before its clock starts");
            var times = (await Task.WhenAll(queries)).Order().ToList();
            Console.WriteLine("Four timeouts in seconds: " + string.Join(", ",times.Select(v=>v.ToString("F3"))));
            Check(times[0] > 0.85 && times[2] < 1.8 && times[3] > 1.85 && times[3] < 3,
                "queued rows have the entire configured timeout after admission");
        }
        // Force two /geo transport failures and leave the native page request hanging.
        // The reader has only the balance of the original 3 seconds available.
        using var loopback = new TcpListener(IPAddress.Loopback,0);
        loopback.Start();
        var localPort = ((IPEndPoint)loopback.LocalEndpoint).Port;
        var local = new WebProxy($"socks5://127.0.0.1:{localPort}");
        var clock = Stopwatch.StartNew();
        var site = new Ping0Batch(true, ct, 3);
        var outcome = site.QueryAsync(local, _=>Task.CompletedTask, ct);
        for (int i=0;i<2;i++)
        {
            using var first = await loopback.AcceptTcpClientAsync(ct);
            using var stream = first.GetStream();
            var header = new byte[2];
            await stream.ReadExactlyAsync(header,ct);
            Check(header[0] == 5, "loopback accepted a SOCKS request");
            await stream.ReadExactlyAsync(new byte[header[1]],ct);
            await Task.Delay(250,ct);
            await stream.WriteAsync(new byte[] {5,255},ct);
        }
        using (var web = await loopback.AcceptTcpClientAsync(ct))
        {
            var result = await outcome.WaitAsync(ct);
            Console.WriteLine($"Combined request took {clock.Elapsed.TotalSeconds:F3}s");
            Check(result.Stage == Ping0Stage.Timeout && clock.Elapsed.TotalSeconds is > 2.80 and < 3.85,
                "geo retries and web rendering use one clock");
        }
        // Check the helper's independent deadline, without a parent killing it.
        using var native = new Process { StartInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Ping0Reader"))
        {
            UseShellExecute=false, RedirectStandardInput=true, RedirectStandardOutput=true
        }};
        var started = Stopwatch.StartNew();
        native.Start();
        try
        {
            await native.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new {
                port=localPort, address="192.0.2.4", allowPrompt=false, remainingMilliseconds=1700 }));
            native.StandardInput.Close();
            await native.WaitForExitAsync(ct);
            using var data = JsonDocument.Parse(await native.StandardOutput.ReadToEndAsync(ct));
            Check(data.RootElement.GetProperty("status").GetString() == "timeout" &&
                started.Elapsed.TotalSeconds is > 1.55 and < 3.5, "native WebKit helper honors the remaining time");
        }
        finally { if (!native.HasExited) native.Kill(); }
    }
}
