using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}

public class App : Application
{
    public override void Initialize() { Styles.Add(new FluentTheme { DensityStyle = DensityStyle.Compact }); RequestedThemeVariant = ThemeVariant.Dark; Ar.Start(this); }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            TextEnt.Measure = Fonts.Width; MainWindow? w = null;
            // subscribed before the window is built, so even a failure while it opens is reported and logged instead of vanishing
            Dispatcher.UIThread.UnhandledException += (_, e) => { if (w == null) Prefs.Log(e.Exception); else { e.Handled = true; w.OnCrash(e.Exception); } };
            try { w = new MainWindow(); } catch (Exception e) { Prefs.Log(e); throw; } d.MainWindow = w;
            if (d.Args is { Length: > 0 } a) w.Opened += (_, _) => w.OpenPath(a[0]);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
