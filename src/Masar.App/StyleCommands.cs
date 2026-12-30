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
    /// <summary>Status bar: the drawing scale in the model, the scale of the window on a sheet, and a list of the usual ones. The list is made before it opens: a menu filled while it opens stays empty.</summary>
    Button ScaleMenu()
    {
        scaleBtn = new Button { FontSize = 11, Padding = new(8, 1), MinHeight = 20 }; doc.Changed += ShowScaleBtn; ShowScaleBtn();
        scaleBtn.Click += (_, _) =>
        {
            var l = sheet?.Sheet; int w = ScaleWindow(); if (l != null && w < 0) { Say(l.Views.Length == 0 ? "The sheet has no window (MVIEW)." : "Click the window first."); return; }
            var now = l == null ? doc.P.Scale : l.Views[w].Scale; var items = new List<object>(); foreach (var n in Scales.Append(now).Distinct().OrderBy(x => x)) { var i = new MenuItem { Header = (n == now ? "✓ " : "    ") + ScaleText(n), FontSize = 12, MinHeight = 24 }; i.Click += (_, _) => { if (l == null) SetScale(n); else WindowScale(l.Name, w, n); }; items.Add(i); }
            items.Add(new Separator()); var o = new MenuItem { Header = "    Custom...", FontSize = 12 }; o.Click += (_, _) => { if (l != null) sheet!.Pick = w; cmd.Run(l == null ? "CANNOSCALE" : "VPPROP"); }; items.Add(o);
            var f = new MenuFlyout { Placement = PlacementMode.Top, ItemsSource = items }; f.Closed += (_, _) => { if (sheet?.Sheet != null) sheet.Focus(); else input.Focus(); }; f.ShowAt(scaleBtn);
        };
        return scaleBtn;
    }
    /// <summary>The window of the open sheet that the scale button works on: the chosen one, or the only one. -1: none.</summary>
    int ScaleWindow() => sheet?.Sheet is not { } l ? -1 : sheet.Picks.Count <= 1 && sheet.Pick >= 0 && sheet.Pick < l.Views.Length ? sheet.Pick : l.Views.Length == 1 ? 0 : -1;
    void ShowScaleBtn()
    {
        if (scaleBtn is not { } b) return; var l = sheet?.Sheet; int w = ScaleWindow(); b.Content = (l == null ? ScaleText(doc.P.Scale) : w >= 0 ? ScaleText(l.Views[w].Scale) : "Scale") + " ▾";
        ToolTip.SetTip(b, l == null ? "Drawing scale: how large labels and dimensions are in the model (CANNOSCALE)" : "Scale of the window on this sheet (VPPROP)");
    }
    void WindowScale(string name, int i, double n)
    {
        if (cmd.Busy) { Say("Finish the command first, then change the scale."); return; } if (sheet.Sheet is not { } l || l.Name != name || i >= l.Views.Length || l.Views[i].Scale == n) return; if (l.Views[i].Locked) { Say("This window is locked (VPLOCK unlocks it)."); return; }
        sheet.Commit(); SetView("Scale of the window", i, v => v with { Scale = n }); Say($"Window {i + 1} of \"{name}\" is at {ScaleText(n)}.");
    }
    async Task Style_(bool labels, string? name = null) { var w = new StyleWindow(doc, labels, name); await w.ShowDialog(this); if (w.Saved) Say(labels ? "Point label styles saved." : "Point styles saved."); }
    /// <summary>Opens on the kind of the selected label or of what lies under the right click.</summary>
    async Task KindStyles() { var id = doc.Sel.Select(e => e is ParcelEnt ? LabelKinds.Parcel : e.Link is { } n && doc.P.Links.FirstOrDefault(l => l.Id == n) is { } l && LabelKinds.OfLink(l.Kind) is { Length: > 0 } k ? k[0] : null).FirstOrDefault(k => k != null); var w = new StyleWindow(doc, true, id ?? LabelKinds.Station, true); await w.ShowDialog(this); if (w.Saved) Say("Label styles saved." + (w.Waiting > 0 ? $" {w.Waiting} result(s) wait for an update (UPDATEALL) and keep their old labels until then." : "")); }
    /// <summary>The kind of text that is selected, for the line where the list opens.</summary>
    string? TextKind() => doc.SelPts.Count > 0 ? TextLooks.Points : doc.Sel.Select(e => e.Link is { } id && doc.P.Links.FirstOrDefault(l => l.Id == id) is { } l ? TextLooks.OfLink(l.Kind) : TextLooks.OfEntity(e)).FirstOrDefault(k => k != null);
    async Task LabelProps() { var w = new LabelWindow(doc, TextKind()); await w.ShowDialog(this); dimMm = Prefs.Num("DIM_MM", 2.5); if (w.Told != "") Say(w.Told); }
    void RegisterStyles()
    {
        cmd.Add("LABELPROPS", "LABELPROPERTIES EDITLABELS LABELFONT", LabelProps); cmd.Tips["LABELPROPS"] = "Font, size and thickness of every kind of label and text";
        cmd.Add("CANNOSCALE", "ANNOSCALE DRAWINGSCALE", AskScale); cmd.Add("POINTSTYLE", "EDITPOINTSTYLE PTYPE DDPTYPE", () => Style_(false)); cmd.Add("POINTLABELSTYLE", "EDITPOINTLABELSTYLE LABELSTYLE", () => Style_(true)); cmd.Add("LABELSTYLES", "EDITLABELSTYLES STATIONLABELSTYLE CONTOURLABELSTYLE", KindStyles); cmd.Tips["LABELSTYLES"] = "Contents, font, size and place of the labels of roads, contours, surfaces, parcels and pipes";
        foreach (var (k, t) in new[] { ("CANNOSCALE", "Drawing scale: size of labels and dimensions in the model"), ("POINTSTYLE", "Signs of survey points: shape or block, size, colour"), ("POINTLABELSTYLE", "What the labels of survey points say, their size, place and colour") }) cmd.Tips[k] = t;
    }
}
