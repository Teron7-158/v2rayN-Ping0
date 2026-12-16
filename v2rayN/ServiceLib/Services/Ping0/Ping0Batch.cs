namespace ServiceLib.Services;

/// <summary>
/// Each /geo request goes through its own test port. Identical exits may share a
/// rendered detail page only for the lifetime of the current real-delay run.
/// </summary>
public sealed class Ping0Batch(bool allowPrompt, CancellationToken runToken,
    int timeoutSeconds = SpeedTestItem.DefaultPing0TimeoutSeconds)
{
    // Reserve a complete query slot before starting a node's clock. This also
    // bounds WebKit instances without spending a second timeout in a browser queue.
    private static readonly SemaphoreSlim QuerySlots = new(3, 3);
    private readonly TimeSpan _timeout = TimeSpan.FromSeconds(SpeedTestItem.IsValidPing0Timeout(timeoutSeconds)
        ? timeoutSeconds : SpeedTestItem.DefaultPing0TimeoutSeconds);
    private readonly ConcurrentDictionary<string, Lazy<Task<Ping0Result>>> _lookups = new();
    private int _limited;

    public async Task<Ping0Result> QueryAsync(WebProxy proxy, Func<Ping0Result, Task> progress, CancellationToken ct)
    {
        if (proxy.Address is not { Scheme: "socks5", Host: "127.0.0.1", Port: > 0 } endpoint || proxy.BypassProxyOnLocal
            || proxy.IsBypassed(new Uri("https://ping0.cc/geo")))
            return new(Ping0Stage.Unavailable);

        var geo = Ping0Result.Loading;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct, runToken);
        var token = lifetime.Token;
        var acquired = false;
        try
        {
            await QuerySlots.WaitAsync(token).ConfigureAwait(false);
            acquired = true;
            if (Volatile.Read(ref _limited) != 0) return new(Ping0Stage.Throttled);

            var started = Stopwatch.GetTimestamp();
            lifetime.CancelAfter(_timeout);
            geo = await GetGeoAsync(proxy, token).ConfigureAwait(false) ?? Ping0Result.Loading;
            token.ThrowIfCancellationRequested();
            if (geo.Stage == Ping0Stage.Throttled) return geo;

            if (geo.Address.Length == 0)
            {
                // A missing /geo response can still use the current-IP page, on
                // the same port and with only the original budget's remaining time.
                return await ReadDetailAsync(endpoint.Port, geo, started, token).ConfigureAwait(false);
            }

            await progress(geo).WaitAsync(token).ConfigureAwait(false);
            var mine = new Lazy<Task<Ping0Result>>(() => ReadDetailAsync(endpoint.Port, geo, started, token));
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var lookup = _lookups.GetOrAdd(geo.Address, mine);
                if (lookup == mine)
                {
                    var keep = false;
                    try
                    {
                        // The owner awaits process teardown even on timeout.
                        var details = await lookup.Value.ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        keep = details.Stage == Ping0Stage.Ready;
                        return details;
                    }
                    finally
                    {
                        if (!keep) _lookups.TryRemove(new(geo.Address, lookup));
                    }
                }

                try
                {
                    // A follower may stop waiting without stopping another node's reader.
                    var details = await lookup.Value.WaitAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (details.Stage == Ping0Stage.Ready) return details;
                    if (details.Stage != Ping0Stage.Timeout) return geo with { Stage = details.Stage };
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    // The other node ran out of time first. Use our remaining budget.
                }
                _lookups.TryRemove(new(geo.Address, lookup));
            }
        }
        catch (Exception) when (ct.IsCancellationRequested || runToken.IsCancellationRequested)
        {
            return geo with { Stage = Ping0Stage.Cancelled };
        }
        catch (Exception e) when (token.IsCancellationRequested || e is OperationCanceledException or TimeoutException)
        {
            return geo with { Stage = Ping0Stage.Timeout };
        }
        catch
        {
            // Never include the node address, request body, or rendered page in logs.
            return geo with { Stage = Ping0Stage.Unavailable };
        }
        finally
        {
            if (acquired) QuerySlots.Release();
        }
    }

    private async Task<Ping0Result?> GetGeoAsync(WebProxy proxy, CancellationToken ct)
    {
        using var handler = new SocketsHttpHandler
        {
            Proxy = proxy,
            UseProxy = true,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All
        };
        using var http = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan, // The per-node cancellation token covers both phases.
            MaxResponseContentBufferSize = 8192
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("v2rayN-Ping0/7.25.6");
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var response = await http.GetAsync("https://ping0.cc/geo", ct).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    Interlocked.Exchange(ref _limited, 1);
                    return new(Ping0Stage.Throttled);
                }
                if (!response.IsSuccessStatusCode) return null;
                return Ping0Parser.ParseGeo(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            }
            catch (HttpRequestException) when (attempt == 0 && !ct.IsCancellationRequested)
            {
                // One retry after a transport interruption, never after a website response.
                await Task.Delay(450, ct).ConfigureAwait(false);
                if (Volatile.Read(ref _limited) != 0) return new(Ping0Stage.Throttled);
            }
            catch (HttpRequestException) { return null; }
        }
        return null;
    }

    private async Task<Ping0Result> ReadDetailAsync(int port, Ping0Result geo, long started, CancellationToken token)
    {
        if (Volatile.Read(ref _limited) != 0) return geo with { Stage = Ping0Stage.Throttled };
        var result = await RunReaderAsync(port, geo, started, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.Stage == Ping0Stage.Throttled) Interlocked.Exchange(ref _limited, 1);
        return result;
    }

    private async Task<Ping0Result> RunReaderAsync(int port, Ping0Result geo, long started, CancellationToken token)
    {
        var helper = Path.Combine(AppContext.BaseDirectory, "Ping0Reader");
        if (!OperatingSystem.IsMacOSVersionAtLeast(14) || !File.Exists(helper))
            return geo with { Stage = Ping0Stage.Unavailable };

        token.ThrowIfCancellationRequested();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(helper)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = AppContext.BaseDirectory,
            }
        };
        if (!process.Start()) return geo with { Stage = Ping0Stage.Unavailable };
        // The helper receives no subscription or credentials. A closing app cancels the helper, too.
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(token);
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            var remainingMilliseconds = (int)Math.Ceiling((_timeout - Stopwatch.GetElapsedTime(started)).TotalMilliseconds);
            if (remainingMilliseconds < 1) throw new TimeoutException();
            var input = JsonSerializer.Serialize(new { port, address = geo.Address, allowPrompt, remainingMilliseconds });
            await process.StandardInput.WriteLineAsync(input.AsMemory(), token).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            var json = await output.ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            if (process.ExitCode != 0 || json.Length is 0 or > 65536)
                return geo with { Stage = Ping0Stage.Unavailable };
            using var reply = JsonDocument.Parse(json);
            var root = reply.RootElement;
            return root.GetProperty("status").GetString() switch
            {
                "ok" => Ping0Parser.ParsePage(root.GetProperty("text").GetString(), geo),
                "verify" => geo with { Stage = Ping0Stage.Verify },
                "timeout" => geo with { Stage = Ping0Stage.Timeout },
                "limited" => geo with { Stage = Ping0Stage.Throttled },
                _ => geo with { Stage = Ping0Stage.Unavailable }
            };
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill();
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (InvalidOperationException) { }
            }
        }
    }
}
