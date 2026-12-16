using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Globalization;
using System.Text.Json;
using ServiceLib;
using ServiceLib.Common;
using ServiceLib.Enums;
using ServiceLib.Handler;
using ServiceLib.Helper;
using ServiceLib.Manager;
using ServiceLib.Models.Configs;
using ServiceLib.Models.Dto;
using ServiceLib.Models.Entities;
using ServiceLib.Services;
using ServiceLib.Resx;

static partial class Checks
{
    static int passed;
    public static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException("Failed: " + label);
        Console.WriteLine("PASS " + label);
        passed++;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            CultureInfo.CurrentUICulture = new("zh-Hans");
            if (args.Length == 0) Offline().GetAwaiter().GetResult();
            else if (args[0] == "timing") Timing().GetAwaiter().GetResult();
            else if (args[0] == "cancel") Cancel().GetAwaiter().GetResult();
            else if (args[0] == "timeout") Cancel(args.Length == 1 ? 90 : int.Parse(args[1])).GetAwaiter().GetResult();
            else if (args[0] == "live") Live(int.Parse(args[1])).GetAwaiter().GetResult();
            else if (args[0] == "core") Core(int.Parse(args[1]), args.Length > 2 ? args[2] : "Xray").GetAwaiter().GetResult();
            else if (args[0] == "sample")
            {
                var text = File.ReadAllText(args[1]);
                if (args[1].EndsWith(".json")) text = JsonDocument.Parse(text).RootElement.GetProperty("text").GetString()!;
                var actual = Ping0Parser.ParsePage(text, Ping0Result.Loading);
                Check(actual.Stage == Ping0Stage.Ready && actual.Location != "" && actual.IpType != "" &&
                    actual.Risk.HasValue && actual.Shared != "", "parsed all four fields from rendered sample");
            }
            else if (args[0] == "ui") return Ui(args);
            else return 2;
            Console.WriteLine($"Passed {passed} checks.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static async Task Offline()
    {
        var old = JsonUtils.Deserialize<SpeedTestItem>("""{"SpeedTestTimeout":15}""")!;
        Check(old.Ping0TimeoutSeconds == 90 && old.SpeedTestTimeout == 15, "legacy config defaults to 90s independently of download timeout");
        old.Ping0TimeoutSeconds = 137;
        var saved = JsonUtils.Deserialize<SpeedTestItem>(JsonUtils.Serialize(old))!;
        Check(saved.Ping0TimeoutSeconds == 137 && saved.SpeedTestTimeout == 15, "custom Ping0 timeout survives configuration round trip");
        foreach (var invalidSeconds in new[] {-1, 0, 3601, int.MaxValue})
        {
            old.Ping0TimeoutSeconds = invalidSeconds;
            Check(old.Ping0TimeoutSeconds == 90, $"invalid timeout {invalidSeconds} falls back to 90s");
        }
        Check(new Ping0Result(Ping0Stage.Timeout).LocationText == "查询超时" &&
              new Ping0Result(Ping0Stage.Timeout, "192.0.2.2", "测试位置") is { LocationText: "测试位置", TypeText: "查询超时", RiskText: "—" },
              "timeouts preserve partial data and never fabricate a score");
        var geo = Ping0Parser.ParseGeo("\uFEFF203.0.113.17\r\n日本 东京都 东京 — 示例网络\r\nAS64500\r\nExample\r\n");
        Check(geo is { Location: "日本 东京都 东京", Address: "203.0.113.17" }, "IPv4 /geo, CRLF, provider suffix");
        var geo6 = Ping0Parser.ParseGeo("2001:db8:0:0:0:0:0:8\n美国 加州\nAS65500\nExample");
        Check(geo6?.Address == "2001:db8::8", "canonical IPv6");
        Check(Ping0Parser.ParseGeo("<html>Verification</html>") == null, "reject verification HTML as /geo");
        Check(Ping0Parser.ParseGeo("bad-address\nexample") == null, "reject invalid address");
        Check(Ping0Parser.ParseGeo("10.0.0.2\n" + new string('a',9000)) == null, "limit response size");
        var body = """
            查询结果
            IP 地址
            203.0.113.17
            ping
            trace
            IP 位置
            (说明?)
            日本 东京都 东京 — 示例网络 错误提交
            ASN
            AS64500
            ASN 所有者
            IDC Example Inc.
            IP 类型
            (说明?)
            家庭宽带 IP 为什么双ISP还会显示"IDC机房IP"?
            风控值 (说明?)
            8%
            纯净
            原生 IP
            IP 地址(数字)
            ********
            共享人数 (说明?)
            100 - 1000 (一般)
            适用场景
            """;
        var r = Ping0Parser.ParsePage(body, geo!);
        Check(r.Stage == Ping0Stage.Ready && r.Address == geo?.Address, "labels bind to the requested exit");
        Check(r.LocationText == "日本 东京都 东京" && r.ToolTip!.Contains("203.0.113.17"), "location and exit tooltip");
        Check(r.IpType == "家庭宽带 IP", "use network type, ignore ASN owner and help link");
        Check(r.Risk == 8 && r.RiskText == "8%", "numeric percent");
        Check(r.Shared == "100–1000" && r.SharedOrder == 100, "range and lower bound");
        var zero = Ping0Parser.ParsePage(body.Replace("8%", "0%").Replace("100 - 1000", "10,000+"), geo!);
        Check(zero.Risk == 0 && zero.SharedText == "10000+", "zero risk and open-ended range");
        var partial = Ping0Parser.ParsePage(body.Split("共享人数")[0], geo!);
        Check(partial.SharedText == "—" && partial.SharedOrder == null && partial.Risk == 8, "missing field stays unknown");
        var invalid = Ping0Parser.ParsePage(body.Replace("8%", "150%").Replace("100 - 1000", "100 - 1"), geo!);
        Check(invalid.Risk == null && invalid.SharedOrder == null, "reject out-of-range numbers");
        var mismatch = Ping0Parser.ParsePage(body, geo6!);
        Check(mismatch.Stage == Ping0Stage.Mismatch && mismatch.Risk == null && mismatch.IpType == "" && mismatch.Address == geo6!.Address, "reject another exit's results");
        var six = Ping0Parser.ParsePage(body.Replace("203.0.113.17", "2001:db8::8").Replace("家庭宽带 IP", "IDC机房 IP").Replace("8%", "100%"), geo6!);
        Check(six.IpType == "IDC机房 IP" && six.Risk == 100, "IPv6 details and upper risk bound");
        var en = Ping0Parser.ParsePage("IP Address: 203.0.113.17\nIP Location: Test City\nIP Type: Residential IP\nRisk Score: 3%\nShared Users: 1 - 10", geo!);
        Check(en is { Risk: 3, IpType: "Residential IP", Shared: "1–10" }, "English visible labels");
        Check(Ping0Parser.ParsePage("请完成验证", geo!).Risk == null, "verification cannot produce a score");
        Check(Ping0Result.Empty.LocationText == "" && Ping0Result.Empty.RiskText == "", "untested row is blank");
        Check(new Ping0Result(Ping0Stage.Offline).LocationText == "未连接" && ResUI.Ping0Type == "IP 类型", "localized labels");
        var samples = new List<ProfileItemModel> {
            new() { IndexId="none", Ping0=Ping0Result.Empty },
            new() { IndexId="high", Ping0=six },
            new() { IndexId="low", Ping0=r },
            new() { IndexId="zero", Ping0=zero }
        };
        Check(Ping0Result.Sort(samples, EServerColName.Ping0Risk, true).Select(r=>r.IndexId).SequenceEqual(["zero","low","high","none"]), "ascending numeric risk with missing last");
        Check(Ping0Result.Sort(samples, EServerColName.Ping0Risk, false).Select(r=>r.IndexId).SequenceEqual(["high","low","zero","none"]), "descending numeric risk with missing last");
        Check(Ping0Result.Sort(samples, EServerColName.Ping0Shared, false).First().IndexId == "zero", "intervals are sorted numerically");
        var observed = false;
        samples[0].PropertyChanged += (_,e) => observed |= e.PropertyName=="Ping0";
        samples[0].Ping0 = r;
        Check(observed && !JsonUtils.Serialize(samples[0]).Contains("203.0.113.17"), "reactive update without adding exit IP to profile JSON");
        using var done = new CancellationTokenSource();
        done.Cancel();
        var batch = new Ping0Batch(false, done.Token);
        var refused = await batch.QueryAsync(new WebProxy("http://127.0.0.1:12345"), _=>Task.CompletedTask, done.Token);
        Check(refused.Stage == Ping0Stage.Unavailable, "reject non-SOCKS route");
        var cancel = await batch.QueryAsync(new WebProxy("socks5://127.0.0.1:12345"), _=>Task.CompletedTask, done.Token);
        Check(cancel.Stage == Ping0Stage.Cancelled, "honor pre-cancellation without network");
    }

    static async Task Live(int port)
    {
        var timer = Stopwatch.StartNew();
        var proxy = new WebProxy($"socks5://127.0.0.1:{port}");
        var batch = new Ping0Batch(false,CancellationToken.None);
        Ping0Result? first = null;
        var actual = await batch.QueryAsync(proxy, geo =>
        {
            first = geo;
            Console.WriteLine("Received geo update after "+timer.ElapsedMilliseconds+" ms.");
            return Task.CompletedTask;
        },CancellationToken.None);
        Console.WriteLine($"Result after {timer.ElapsedMilliseconds} ms: {actual.Stage}, address={actual.Address.Length>0}, location={actual.Location.Length>0}, type={actual.IpType.Length>0}, risk={actual.Risk.HasValue}, shared={actual.Shared.Length>0}");
        Check(actual.Stage == Ping0Stage.Ready,"rendered detail query");
        Check(actual.Address != "" && (first is null || first.Address == actual.Address),"same exit");
        Check(actual.Location != "" && actual.IpType != "" && actual.Risk.HasValue && actual.Shared != "", "four live fields");
    }

    static void IsolatedInit()
    {
        Environment.SetEnvironmentVariable(Global.LocalAppData,null);
        var dir = AppContext.BaseDirectory;
        if (!dir.Contains("/Ping0/Checks/bin/") || !Utils.HasWritePermission() || Path.GetFullPath(Utils.StartupPath()) != Path.GetFullPath(dir))
            throw new InvalidOperationException("Test directory is not isolated");
        Check(AppManager.Instance.InitApp() && Utils.StartupPath() == dir,"isolated application and database");
        var config = AppManager.Instance.Config;
        config.UiItem.CurrentLanguage="zh-Hans";
        config.UiItem.HideColumnIpInfo=true;
        config.SpeedTestItem.IPAPIUrl="";
        config.SpeedTestItem.SpeedPingTestUrl=Global.SpeedPingTestUrls.First();
        config.Inbound.First().LocalPort=34455;
        config.TunModeItem.EnableTun=false;
        CultureInfo.CurrentUICulture=new("zh-Hans");
    }

    static async Task<(ProfileItem good,ProfileItem bad)> Profiles(int port, string core)
    {
        var config=AppManager.Instance.Config;
        await ProfileExManager.Instance.Init();
        await ConfigHandler.InitBuiltinDNS(config);
        await ConfigHandler.InitBuiltinFullConfigTemplate(config);
        await CoreManager.Instance.Init(config, (_, info) =>
        {
            if(info.Contains("failed",StringComparison.OrdinalIgnoreCase) || info.Contains("error",StringComparison.OrdinalIgnoreCase) ||
                info.Contains("失败") || info.Contains("错误")) Console.WriteLine("Test core: "+info);
            return Task.CompletedTask;
        });
        await CertPemManager.Instance.Init(config);
        var c=Enum.Parse<ECoreType>(core);
        var good = new ProfileItem { IndexId="p0-ok", Address="127.0.0.1", Port=port, CoreType=c, Remarks="在线测试" };
        var bad = new ProfileItem { IndexId="p0-down", Address="127.0.0.1", Port=1, CoreType=c, Remarks="断开测试" };
        await ConfigHandler.AddSocksServer(config,good);
        await ConfigHandler.AddSocksServer(config,bad);
        config.IndexId=good.IndexId;
        return (good,bad);
    }

    static async Task Core(int port, string core)
    {
        IsolatedInit();
        var (good,bad) = await Profiles(port,core);
        var manager=ProfileExManager.Instance;
        manager.SetPing0(bad.IndexId,new(Ping0Stage.Ready,"192.0.2.1","stale","stale",42,"1–10"));
        var disabled = new ProfileItem { IndexId="p0-skip", ConfigType=EConfigType.Custom, Remarks="跳过测试" };
        var timer=Stopwatch.StartNew();
        var events = new System.Collections.Concurrent.ConcurrentQueue<SpeedTestResult>();
        var test = new SpeedtestService(AppManager.Instance.Config, update =>
        {
            events.Enqueue(update);
            if (!string.IsNullOrWhiteSpace(update.IndexId))
                Console.WriteLine($"{timer.ElapsedMilliseconds} ms  {update.IndexId}  {update.Delay}  {update.Ping0?.Stage}  geo={update.Ping0?.Location.Length>0}");
            return Task.CompletedTask;
        });
        await test.RunLoop(ESpeedActionType.Realping,[good,bad,disabled]);
        var ready=manager.GetPing0(good.IndexId);
        var down=manager.GetPing0(bad.IndexId);
        Check(manager.GetPing0(disabled.IndexId).Stage==Ping0Stage.Skipped, "no lookup for unsupported type");
        Check(down.Stage==Ping0Stage.Offline && down.Risk==null && down.Address.Length==0,"offline node clears its old score");
        Check(events.Any(e=>e.IndexId==good.IndexId && int.TryParse(e.Delay,out var n) && n>0),"measured delay on reachable node");
        Check(ready.Stage==Ping0Stage.Ready && ready.Address.Length>0 && ready.Location.Length>0 && ready.IpType.Length>0 && ready.Risk.HasValue, "test port delivers the correct IP details");
        Check(ready.Shared.Length>0, "shared range available");
        var config=AppManager.Instance.Config;
        await ConfigHandler.SortServers(config,"",nameof(EServerColName.Ping0Risk),true);
        Check(manager.GetSort(good.IndexId)<manager.GetSort(bad.IndexId), "profile sorting keeps result attached");
        Check(config.IndexId==good.IndexId, "testing leaves active node unchanged");
        var old=manager.GetPing0(good.IndexId);
        await test.RunLoop(ESpeedActionType.Tcping,[good]);
        Check(manager.GetPing0(good.IndexId)==old,"TCP-only test does not issue a Ping0 query");
    }
}
