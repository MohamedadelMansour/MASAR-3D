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
            TextEnt.Measure = Fonts.Width; var w = new MainWindow(); d.MainWindow = w;
            Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; w.OnCrash(e.Exception); };
            if (d.Args is { Length: > 0 } a) w.Opened += (_, _) => w.OpenPath(a[0]);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
