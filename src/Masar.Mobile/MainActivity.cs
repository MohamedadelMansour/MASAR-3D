using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Avalonia;
using Avalonia.Android;
namespace Masar.Mobile;

/// <summary>The only screen. Files come from the picker inside, or from another program: "Open with" and "Share".</summary>
[Activity(Label = "Masar", Theme = "@style/Masar", Icon = "@mipmap/masar", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault }, DataSchemes = new[] { "content" }, DataMimeTypes = new[] { "application/octet-stream", "application/acad", "application/x-acad", "application/dwg", "application/x-dwg", "image/vnd.dwg", "image/x-dwg", "application/dxf", "application/x-dxf", "image/vnd.dxf", "image/x-dxf", "application/xml", "text/xml" })]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "*/*")]
public class MainActivity : AvaloniaMainActivity<PhoneApp>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder b) { System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); return base.CustomizeAppBuilder(b).WithInterFont(); }
    protected override void OnCreate(Bundle? state) { base.OnCreate(state); if (state == null) Take(Intent); }
    protected override void OnNewIntent(Intent? i) { base.OnNewIntent(i); Take(i); }
    void Take(Intent? i)
    {
#pragma warning disable CA1422
        var u = i?.Action == Intent.ActionSend ? i.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri : i?.Action == Intent.ActionView ? i.Data : null; if (u?.Scheme != ContentResolver.SchemeContent || ContentResolver is not { } r) return;
#pragma warning restore CA1422
        string name = "file"; try { using var c = r.Query(u, new[] { IOpenableColumns.DisplayName }, null, null, null); if (c?.MoveToFirst() == true) name = c.GetString(0) ?? name; } catch (Java.Lang.Exception) { }
        PhoneApp.Receive(name, () => Task.FromResult(r.OpenInputStream(u) ?? throw new IOException("the other program did not give the file")));
    }
}
