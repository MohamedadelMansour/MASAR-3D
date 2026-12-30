using Avalonia.Controls;
using Masar.Core;
namespace Masar.App;

/// <summary>The scale of the drawing and the styles of survey points, as in Civil 3D.</summary>
public sealed partial class MainWindow
{
    static readonly double[] Scales = { 10, 20, 25, 50, 100, 200, 250, 500, 750, 1000, 1250, 2000, 2500, 5000, 10000, 25000 };
    Button? scaleBtn;
    static string ScaleText(double n) => "1:" + Ui.N(n);
    void SetScale(double n)
    {
        if (cmd.Busy) { Say("Finish the command first, then change the scale."); return; } if (n == doc.P.Scale) return; int old = doc.P.Links.Count(l => l.Paper != null && l.Stale != null); try { doc.SetScale(n); } catch (InvalidDataException e) { Say("Error: " + e.Message); return; }
        Say($"Drawing scale {ScaleText(n)}: a text of 2.5 mm on paper is {Ui.N(doc.P.Mm(2.5))} m." + (old > 0 ? $" {old} old result(s) get their new size when they are updated (UPDATEALL)." : ""));
    }
    static double Scale_(string s) { s = s.Trim(); int i = s.IndexOf(':'); if (i >= 0) s = s[(i + 1)..]; return Ui.Num(s, out var v) && v >= 1 && v <= 1e6 ? v : throw new InvalidDataException("Type a scale such as 1:500 or 500."); }
    async Task AskScale() { if (await Dlg.Form(this, "Drawing scale", "Sizes given in mm on paper (point labels, dimensions, labels and tables made from the design) follow this scale. Texts with a height in metres stay as they are.", new Dlg.F("Scale 1:", Ui.N(doc.P.Scale), null, false)) is { } r) SetScaleNow(Scale_(r[0])); }
    /// <summary>From inside a command, when the program is busy with that command only.</summary>
    void SetScaleNow(double n) { if (n != doc.P.Scale) { doc.SetScale(n); Say($"Drawing scale {ScaleText(n)}: a text of 2.5 mm on paper is {Ui.N(doc.P.Mm(2.5))} m."); } }
    /// <summary>Status bar: the scale and a list of the usual ones.</summary>
    Button ScaleMenu()
    {
        var f = new MenuFlyout { Placement = PlacementMode.Top }; var b = scaleBtn = new Button { FontSize = 11, Padding = new(8, 1), MinHeight = 20, Flyout = f }; ToolTip.SetTip(b, "Drawing scale: how large labels and dimensions are in the model (CANNOSCALE)"); void Show() => b.Content = ScaleText(doc.P.Scale) + " ▾"; Show(); doc.Changed += Show;
        f.Opening += (_, _) => { f.Items.Clear(); foreach (var n in Scales.Append(doc.P.Scale).Distinct().OrderBy(x => x)) { var i = new MenuItem { Header = (n == doc.P.Scale ? "✓ " : "    ") + ScaleText(n), FontSize = 12, MinHeight = 24 }; i.Click += (_, _) => SetScale(n); f.Items.Add(i); } f.Items.Add(new Separator()); var o = new MenuItem { Header = "    Custom...", FontSize = 12 }; o.Click += (_, _) => cmd.Run("CANNOSCALE"); f.Items.Add(o); }; f.Closed += (_, _) => input.Focus(); return b;
    }
    async Task Style_(bool labels, string? name = null) { var w = new StyleWindow(doc, labels, name); await w.ShowDialog(this); if (w.Saved) Say(labels ? "Point label styles saved." : "Point styles saved."); }
    void RegisterStyles()
    {
        cmd.Add("CANNOSCALE", "ANNOSCALE DRAWINGSCALE", AskScale); cmd.Add("POINTSTYLE", "EDITPOINTSTYLE PTYPE DDPTYPE", () => Style_(false)); cmd.Add("POINTLABELSTYLE", "EDITPOINTLABELSTYLE LABELSTYLE", () => Style_(true));
        foreach (var (k, t) in new[] { ("CANNOSCALE", "Drawing scale: size of labels and dimensions in the model"), ("POINTSTYLE", "Signs of survey points: shape or block, size, colour"), ("POINTLABELSTYLE", "What the labels of survey points say, their size, place and colour") }) cmd.Tips[k] = t;
    }
}
