using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Diagnostics;
using ServiceLib.Enums;
using ServiceLib.Manager;
using ServiceLib.Models.Dto;
using ServiceLib.Services;

static partial class Checks
{
    // This local test double never opens an outbound socket. The two latency requests
    // receive 204, then the Ping0 request is held so that Stop can be tested deterministically.
    static async Task Cancel(int? timeoutSeconds = null)
    {
        IsolatedInit();
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds((timeoutSeconds ?? 0) + 18));
        var ct = lifetime.Token;
        using var loopback = new TcpListener(IPAddress.Loopback, 0);
        loopback.Start();
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (good,bad) = await Profiles(((IPEndPoint)loopback.LocalEndpoint).Port,"Xray");
        var config = AppManager.Instance.Config;
        if (timeoutSeconds is 90)
            Check(config.SpeedTestItem.Ping0TimeoutSeconds == 90, "new settings use 90s before any edit");
        else if (timeoutSeconds.HasValue)
            config.SpeedTestItem.Ping0TimeoutSeconds = timeoutSeconds.Value;
        config.SpeedTestItem.SpeedPingTestUrl = "http://latency.test/probe";
        var elapsedQuery = new Stopwatch();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ping = 0;
        async Task Accept(TcpClient connection)
        {
            using var client = connection;
            using var stream = client.GetStream();
            async Task<byte[]> Read(int count)
            {
                byte[] data = new byte[count];
                await stream.ReadExactlyAsync(data,ct);
                return data;
            }
            try
            {
                var request = await Read(2);
                await Read(request[1]);
                await stream.WriteAsync(new byte[] {5,0},ct);
                var command = await Read(4);
                if (command[0] != 5 || command[1] != 1 || command[3] != 3) return;
                var size = (await Read(1))[0];
                var host = Encoding.ASCII.GetString(await Read(size));
                await Read(2);
                await stream.WriteAsync(new byte[] {5,0,0,1,127,0,0,1,0,80},ct);
                if (host=="ping0.cc")
                {
                    if (!elapsedQuery.IsRunning) elapsedQuery.Start();
                    requested.TrySetResult();
                    await Task.Delay(Timeout.Infinite,ct);
                    return;
                }
                if(host!="latency.test") return;
                using var reader = new StreamReader(stream);
                while (await reader.ReadLineAsync(ct) is { Length: > 0 }) {}
                Interlocked.Increment(ref ping);
                await Task.Delay(20,ct);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"),ct);
            }
            catch(OperationCanceledException) { }
            catch(IOException) { }
        }
        var server=Task.Run(async () =>
        {
            try
            {
                while(!ct.IsCancellationRequested) _ = Accept(await loopback.AcceptTcpClientAsync(ct));
            }
            catch(OperationCanceledException) { }
        });
        var messages = new System.Collections.Concurrent.ConcurrentQueue<SpeedTestResult>();
        var service = new SpeedtestService(config, update =>
        {
            messages.Enqueue(update);
            if (update.IndexId == good.IndexId && update.Ping0?.Stage is Ping0Stage.Timeout or Ping0Stage.Cancelled)
            {
                elapsedQuery.Stop();
                done.TrySetResult();
            }
            return Task.CompletedTask;
        });
        var test = service.RunLoop(ESpeedActionType.Realping,[good,bad],ct);
        try
        {
            await requested.Task.WaitAsync(ct);
            Check(ping==2, "two real delay requests preceded Ping0");
            if (!timeoutSeconds.HasValue) service.ExitLoop();
            await done.Task.WaitAsync(ct);
            if (timeoutSeconds is int seconds)
            {
                var actual = elapsedQuery.Elapsed.TotalSeconds;
                Console.WriteLine($"Ping0 config {seconds}s, elapsed after SOCKS connect {actual:F3}s.");
                Check(actual > seconds - 0.45 && actual < seconds + 1, "deadline fires at the configured duration");
            }
            await test.WaitAsync(TimeSpan.FromSeconds(4));
            var last = messages.Last(e=>e.IndexId==good.IndexId && !string.IsNullOrEmpty(e.Delay)).Delay;
            Check(int.TryParse(last,out int elapsed) && elapsed>0, "end of lookup retains measured delay");
            var expected = timeoutSeconds.HasValue ? Ping0Stage.Timeout : Ping0Stage.Cancelled;
            Check(ProfileExManager.Instance.GetPing0(good.IndexId).Stage == expected,
                $"in-flight lookup becomes {expected}");
            Check(ProfileExManager.Instance.GetPing0(bad.IndexId).Stage==Ping0Stage.Offline,
                "end of lookup retains finalized rows");
        }
        finally
        {
            lifetime.Cancel();
            await test;
            await server;
        }
    }
}
