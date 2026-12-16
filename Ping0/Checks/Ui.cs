using System.Diagnostics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveUI.Avalonia;
using ServiceLib;
using ServiceLib.Enums;
using ServiceLib.Manager;
using ServiceLib.Models.Dto;
using ServiceLib.ViewModels;
using v2rayN.Desktop;
using v2rayN.Desktop.Common;
using v2rayN.Desktop.Views;

static partial class Checks
{
    static int Ui(string[] args)
    {
        IsolatedInit();
        AppBuilder.Configure<App>().UsePlatformDetect().WithFontByDefault()
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .UseReactiveUI(_ => { }).SetupWithoutStarting();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(160));
        var status = 1;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                var live = args.Length > 2 && args[2] == "live";
                var dark = args.Contains("dark");
                var name = Path.GetFullPath(args[1]);
                Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
                if (args.Contains("settings"))
                {
                    await Settings(name, dark);
                    status=0;
                    return;
                }
                if (live) await Profiles(int.Parse(args[3]),args.Length>4?args[4]:"Xray");
                var config = AppManager.Instance.Config;
                if (live && args.Length > 5)
                    config.SpeedTestItem.SpeedPingTestUrl = Global.SpeedPingTestUrls[int.Parse(args[5])];
                config.UiItem.MainColumnItem = [
                    new() {Name="SpeedVal", Index=8, Width=100},
                    new() {Name="IpInfo", Index=9, Width=-1},
                    new() {Name="TodayUp", Index=10, Width=100},
                    new() {Name="TodayDown", Index=11, Width=110}
                ];
                var vm = new ProfilesViewModel();
                var view = new ProfilesView { DataContext = vm, ViewModel = vm };
                var container = new Border { Background = dark ? new SolidColorBrush(Color.Parse("#1F2022")) : Brushes.White, Child=view };
                var window = new Window {
                    Title="v2rayN  ·  Ping0 列表测试", Width=1200,Height=live ? 176 : 270, ShowActivated=false,
                    Content=container,ShowInTaskbar=false,Opacity=0
                };
                window.Show();
                await Task.Delay(350);
                var grid = view.FindControl<DataGrid>("lstProfiles")!;
                var tags = grid.Columns.Where(c=>c.IsVisible).OrderBy(c=>c.DisplayIndex).Select(c=>c.Tag?.ToString()).ToArray();
                Check(tags.SequenceEqual(["ConfigType","Remarks","Address","Port","Network","StreamSecurity","SubRemarks","DelayVal","Ping0Location","Ping0Type","Ping0Risk","Ping0Shared"]), "visible columns and exact order");
                Check(view.FindControl<Button>("btnFastRealPing")?.Command != null, "fast real-ping button has a command");
                if (live)
                {
                    await vm.RefreshServersBiz();
                    await Task.Delay(250);
                    Check(vm.ProfileItems.Count==2, "isolated good and offline nodes loaded");
                    var btn = view.FindControl<Button>("btnFastRealPing")!;
                    var active = config.IndexId;
                    var timer=Stopwatch.StartNew();
                    btn.Command!.Execute(btn.CommandParameter);
                    await Task.Delay(300);
                    Check(vm.IsPing0Running && view.FindControl<Button>("btnStopPing0")!.IsVisible, "one click starts the batch and exposes cancel");
                    string previous = "";
                    while (vm.IsPing0Running && timer.ElapsedMilliseconds<130000)
                    {
                        await Task.Delay(300);
                        var now=string.Join(" ",vm.ProfileItems.Select(t=>$"{t.IndexId}/{t.Delay}/{t.Ping0.Stage}/location={t.Ping0.Location.Length>0}"));
                        if(now!=previous) {Console.WriteLine(now);previous=now;}
                    }
                    await Task.Delay(300);
                    Check(!vm.IsPing0Running && config.IndexId==active, "run finishes without switching user selection");
                }
                else
                {
                    var data=new Ping0Result[] {
                        new(Ping0Stage.Ready,"192.0.2.1","日本 东京都 东京","家庭宽带 IP",8,"1–10"),
                        new(Ping0Stage.Ready,"192.0.2.2","美国 加利福尼亚州 洛杉矶","IDC机房 IP",37,"100–1000"),
                        new(Ping0Stage.Ready,"192.0.2.3","新加坡","IDC机房 IP",82,"10000+"),
                        new(Ping0Stage.Ready,"192.0.2.4","中国 广东省 广州市","家庭宽带 IP",5,""),
                        new(Ping0Stage.Offline)
                    };
                    for(var i=0;i<data.Length;i++)
                    {
                        vm.ProfileItems.Add(new ProfileItemModel { IndexId=$"row{i}", IsActive=i==0,
                            Remarks=$"测试节点 0{i+1}", ConfigType=EConfigType.VLESS,Address=$"server{i+1}.test",
                            Port=443,Network="tcp",StreamSecurity="tls",SubRemarks="本地示例",
                            Delay=i==4?-1:45+i*19,DelayVal=(i==4?-1:45+i*19).ToString()});
                    }
                    await Task.Delay(180);
                    for(var i=0;i<data.Length;i++)
                        await vm.SetSpeedTestResult(new(){IndexId=$"row{i}",Ping0=data[i]});
                }
                await Task.Delay(450);
                window.UpdateLayout();
                var scale=1.5;
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)(container.Bounds.Width*scale),
                    (int)(container.Bounds.Height*scale)),new Vector(96*scale,96*scale));
                bitmap.Render(container);
                bitmap.Save(name, PngBitmapEncoderOptions.Default);
                Console.WriteLine($"Grid {grid.Bounds.Width} total {grid.Columns.Sum(c=>c.ActualWidth)}");
                Console.WriteLine(string.Join(" ",grid.Columns.Select(c=>$"{c.Tag}={c.ActualWidth:0}")));
                var labels = grid.GetVisualDescendants().OfType<TextBlock>().Select(c=>c.Text).ToList();
                var first = vm.ProfileItems.First(p=>p.IndexId==(live?"p0-ok":"row0"));
                var ok=first.Ping0;
                if (live)
                {
                    Check(first.Delay>0 && ok.Stage==Ping0Stage.Ready && ok.Risk.HasValue && ok.Shared.Length>0,"live button yields four fields");
                    Check(vm.ProfileItems.First(p=>p.IndexId=="p0-down").Ping0.Stage==Ping0Stage.Offline, "inactive row stays separate");
                }
                Check(labels.Contains(ok.LocationText) && labels.Contains(ok.RiskText) && labels.Contains(ok.SharedText) && labels.Contains(ok.IpType),
                    "rendered cells show live reactive updates");
                if (live)
                {
                    await vm.SortServer("Ping0Risk");
                    await vm.RefreshServersBiz();
                    await Task.Delay(250);
                    Check(vm.ProfileItems.First().Ping0 == ok, "refresh and sorting preserve the right row");
                }
                var pickerVm = new ProfilesSelectViewModel();
                var picker = new ProfilesSelectWindow { ViewModel=pickerVm, DataContext=pickerVm, ShowActivated=false,
                    Opacity=0, ShowInTaskbar=false };
                picker.Show();
                await Task.Delay(280);
                var pickGrid = picker.FindControl<DataGrid>("lstProfiles")!;
                Check(pickGrid.Columns.SkipWhile(c=>c.Tag?.ToString()!="Delay").Skip(1)
                    .Select(c=>c.Tag?.ToString()).SequenceEqual(["Ping0Location","Ping0Type","Ping0Risk","Ping0Shared"]),
                    "node selection window has the same four columns");
                if (!live) pickerVm.ProfileItems.ReplaceRange(vm.ProfileItems.ToList());
                pickerVm.SortServer("Ping0Risk");
                Check(pickerVm.ProfileItems.First().IndexId == (live ? "p0-ok" : "row3") &&
                    pickerVm.ProfileItems.First().Ping0 == (live ? ok : vm.ProfileItems[3].Ping0),
                    "selection window reuses data without another query");
                picker.Close();
                window.Close();
                status=0;
            }
            catch(Exception e)
            {
                Console.Error.WriteLine(e);
            }
            finally { stop.Cancel(); }
        });
        Dispatcher.UIThread.MainLoop(stop.Token);
        return status;
    }
}
