using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Masar.App;
using Masar.Core;
namespace Masar.Mobile;

public class PhoneApp : Application
{
    static PhoneView? view; static (string Name, Func<Task<Stream>> Get)? waiting;
    /// <summary>A file from another program; it waits when the screen is not there yet.</summary>
    public static void Receive(string name, Func<Task<Stream>> get) => Dispatcher.UIThread.Post(() => { if (view == null) waiting = (name, get); else view.Bring(name, get); });
    public override void Initialize() { Styles.Add(new FluentTheme()); RequestedThemeVariant = ThemeVariant.Dark; }
    public override void OnFrameworkInitializationCompleted()
    {
        TextEnt.Measure = Fonts.Width; Dispatcher.UIThread.UnhandledException += (_, e) => { Prefs.Log(e.Exception); if (view == null) return; e.Handled = true; view.Failed(e.Exception); };
        if (ApplicationLifetime is ISingleViewApplicationLifetime s) { s.MainView = view = new PhoneView(); if (waiting is { } w) { waiting = null; view.Bring(w.Name, w.Get); } }
        base.OnFrameworkInitializationCompleted();
    }
}
