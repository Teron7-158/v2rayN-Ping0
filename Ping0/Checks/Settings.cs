using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ServiceLib.Handler;
using ServiceLib.Manager;
using ServiceLib.Resx;
using ServiceLib.ViewModels;
using v2rayN.Desktop.Views;

static partial class Checks
{
    // Saving the normal settings dialog also checks the app's login item.
    // The test must run with a separate HOME as well as an isolated database.
    static async Task Settings(string name, bool dark)
    {
        var expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-home"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Check(Path.GetFullPath(home) == expected && Directory.Exists(expected), "settings test uses an isolated user profile");
        var config = AppManager.Instance.Config;
        config.GuiItem.AutoRun = false;
        config.SpeedTestItem.Ping0TimeoutSeconds = 90;
        config.SpeedTestItem.SpeedTestTimeout = 20;
        var vm = new OptionSettingViewModel();
        var win = new OptionSettingWindow { DataContext=vm, ViewModel=vm, ShowActivated=false,
            Opacity=0, ShowInTaskbar=false, Width=1000, Height=600 };
        win.Show();
        await Task.Delay(350);
        var tabs = win.GetVisualDescendants().OfType<TabControl>().First();
        tabs.SelectedIndex = 1;
        await Task.Delay(300);
        win.UpdateLayout();
        var input = win.FindControl<TextBox>("txtPing0Timeout")!;
        var reset = win.FindControl<Button>("btnResetPing0Timeout")!;
        var error = win.FindControl<TextBlock>("tbPing0TimeoutError")!;
        var submit = win.FindControl<Button>("btnSave")!;
        Check((tabs.SelectedItem as TabItem)?.Header?.ToString() == "v2rayN 设置" &&
            input.IsEffectivelyVisible && input.Text == "90" && vm.Ping0TimeoutText == "90" &&
            !error.IsVisible, "settings tab shows the 90-second default");
        var scroll = input.GetVisualAncestors().OfType<ScrollViewer>().First();
        var first = win.FindControl<ComboBox>("cmbcurrentFontFamily")!;
        var y = first.TranslatePoint(default, scroll)!.Value.Y + scroll.Offset.Y;
        scroll.Offset = new Vector(0, Math.Max(0, y - 4));
        await Task.Delay(200);
        win.UpdateLayout();
        var labels = win.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Check(labels.Contains(ResUI.Ping0TimeoutLabel) && labels.Contains(ResUI.Ping0TimeoutHint) &&
            labels.Contains(ResUI.TbSettingsSpeedTestTimeout), "localized label, hint and separate download timeout");
        var position = input.TranslatePoint(default, scroll)!.Value;
        Check(position.Y >= 0 && position.Y + input.Bounds.Height <= scroll.Viewport.Height,
            "timeout is visible in the settings viewport");
        var content = (DockPanel)win.Content!;
        // Render the same backing surface as the window when saving offscreen.
        content.Background = dark ? new SolidColorBrush(Color.Parse("#1F2022")) : Brushes.White;
        using (var image = new RenderTargetBitmap(new PixelSize((int)(content.Bounds.Width*1.5), (int)(content.Bounds.Height*1.5)),new Vector(144,144)))
        {
            image.Render(content);
            image.Save(name, PngBitmapEncoderOptions.Default);
        }
        var closed=false;
        vm.RequestClose += (_,_) => closed=true;
        foreach (var value in new[] { "", "0", "-1", "0.5", "abc", "3601" })
        {
            input.Text = value;
            await Task.Delay(45);
            Check(error.IsVisible && vm.Ping0TimeoutInvalid, $"shows input error for '{value}'");
        }
        submit.Command!.Execute(submit.CommandParameter);
        await Task.Delay(160);
        Check(!closed && config.SpeedTestItem.Ping0TimeoutSeconds == 90, "cannot save invalid seconds");
        foreach (var value in new[] { "1", "3600" })
        {
            input.Text = value;
            await Task.Delay(55);
            Check(!error.IsVisible && !vm.Ping0TimeoutInvalid, $"allows boundary {value}");
        }
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(100);
        Check(input.Text == "90" && vm.Ping0TimeoutText == "90", "reset button restores default");
        input.Text = "137";
        await Task.Delay(100);
        Check(vm.Ping0TimeoutText == "137" && config.SpeedTestItem.Ping0TimeoutSeconds == 90,
            "edits do not affect the active config before save");
        submit.Command!.Execute(submit.CommandParameter);
        for (var i=0; i<50 && !closed; i++) await Task.Delay(60);
        Check(closed && config.SpeedTestItem.Ping0TimeoutSeconds == 137, "OK applies new timeout");
        var stored = ConfigHandler.LoadConfig()!;
        Check(stored.SpeedTestItem.Ping0TimeoutSeconds == 137 && stored.SpeedTestItem.SpeedTestTimeout == 20,
            "disk reload restores 137s while download timeout stays 20s");
        var again = new OptionSettingViewModel();
        Check(again.Ping0TimeoutText == "137", "reopening settings retains value");
        again.ResetPing0Timeout();
        Check(config.SpeedTestItem.Ping0TimeoutSeconds == 137, "unconfirmed reset leaves saved value unchanged");
        win.Close();
        config.SpeedTestItem.Ping0TimeoutSeconds = 90;
        await ConfigHandler.SaveConfig(config);
    }
}
