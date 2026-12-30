using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

/// <summary>Properties palette: shows what is selected and changes it in place, as in AutoCAD.</summary>
public sealed partial class MainWindow
{
    const string Varies = "*varies*", PtKind = "Survey point"; static readonly string[] Cats = { "General", "Geometry", "Text", "Settings" };
    readonly ComboBox kindBox = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, FontSize = 12 }; readonly StackPanel props = new() { Spacing = 3 }; bool propsDue, propsFilling; string? kindPick; int vtxAt;
    Control ObjectPane()
    {
        kindBox.SelectionChanged += (_, _) => { if (propsFilling || kindBox.SelectedItem is not string s) return; kindPick = s[..s.LastIndexOf(" (", StringComparison.Ordinal)]; vtxAt = 0; FillObject(); };
        return Ui.Col(kindBox, props, Ui.Row(Ui.Btn("Quick select", () => cmd.Run("QSELECT")), Ui.Btn("Similar", () => cmd.Run("SELECTSIMILAR"), "Select everything of the same type, layer and colour"), Ui.Btn("Match", () => cmd.Run("MATCHPROP"), "Copy these properties to other objects")));
    }
    /// <summary>Refills after the current event, once, so that Tab from one box to the next is not disturbed.</summary>
    void FillObject() { if (propsDue) return; propsDue = true; Dispatcher.UIThread.Post(() => { propsDue = false; if (side.SelectedIndex == 3) ShowProps(); }, DispatcherPriority.Normal); }

    void ShowProps()
    {
        var focus = (FocusManager?.GetFocusedElement() as Control)?.Tag as string; propsFilling = true;
        try
        {
            var kinds = doc.Sel.GroupBy(Kind).Select(g => (g.Key, N: g.Count())).ToList(); if (doc.SelPts.Count > 0) kinds.Add((PtKind, doc.SelPts.Count)); int all = kinds.Sum(k => k.N);
            if (all == 0) { kindPick = null; vtxAt = 0; } else if (kindPick != null && kinds.All(k => k.Key != kindPick)) kindPick = null; if (kinds.Count > 1) kinds.Insert(0, ("All", all));
            var names = all == 0 ? new[] { "No selection" } : kinds.Select(k => $"{k.Key} ({k.N})").ToArray(); kindBox.ItemsSource = names; kindBox.SelectedItem = names.FirstOrDefault(n => kindPick != null && n.StartsWith(kindPick + " (", StringComparison.Ordinal)) ?? names[0]; kindBox.IsEnabled = names.Length > 1;
            bool any = kindPick is null or "All"; var e = doc.Sel.Where(x => any || Kind(x) == kindPick).ToList(); var p = doc.SelPts.Where(_ => any || kindPick == PtKind).ToList();
            var rows = all == 0 ? NoneRows() : Rows(e, p); props.Children.Clear(); foreach (var g in rows.GroupBy(r => r.Cat).OrderBy(g => Array.IndexOf(Cats, g.Key))) { props.Children.Add(Ui.Head(g.Key)); foreach (var r in g) props.Children.Add(Ui.Field(r.Label, Editor(r))); }
        }
        finally { propsFilling = false; }
        if (focus != null && props.Children.OfType<Grid>().SelectMany(g => g.Children).OfType<Control>().FirstOrDefault(c => c.Tag as string == focus) is { } f) { f.Focus(); (f as TextBox)?.SelectAll(); }
    }
    sealed record PRow(string Cat, string Label, string Value, Action<string>? Set, string[]? Options = null);
    Control Editor(PRow r)
    {
        if (r.Set == null) return new TextBox { Text = r.Value, IsReadOnly = true, FontSize = 12, MinHeight = 24, Padding = new(6, 3), Foreground = Ui.Dim, BorderThickness = new(0), Background = Brushes.Transparent };
        void Go(string v) { if (propsFilling || v == r.Value || v == Varies) return; if (cmd.Busy) { Say("Finish the command first, then change properties."); FillObject(); return; } try { r.Set(v); } catch (InvalidDataException x) { Say("Error: " + x.Message); } FillObject(); }
        if (r.Options is { } o) { var l = r.Value == Varies || !o.Contains(r.Value) ? o.Prepend(r.Value).ToArray() : o; var c = new ComboBox { ItemsSource = l, SelectedItem = r.Value, FontSize = 12, MinHeight = 24, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Tag = r.Label }; c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) Go(s); }; return c; }
        var t = new TextBox { Text = r.Value, FontSize = 12, MinHeight = 24, Padding = new(6, 3), Tag = r.Label }; t.LostFocus += (_, _) => Go(t.Text ?? ""); t.GotFocus += (_, _) => Dispatcher.UIThread.Post(t.SelectAll);
        t.KeyDown += (_, k) => { if (k.Key == Key.Enter) { k.Handled = true; Go(t.Text ?? ""); } else if (k.Key == Key.Escape) { k.Handled = true; t.Text = r.Value; input.Focus(); } }; return t;
    }
    List<PRow> NoneRows()
    {
        var u = new List<PRow> { new("General", "Current layer", doc.Current, v => { doc.Current = v; Fill(); }, doc.P.Layers.Select(l => l.Name).ToArray()), new("General", "Objects", doc.P.Entities.Count.ToString(Geo.Inv), null), new("General", "Survey points", doc.P.Points.Count.ToString(Geo.Inv), null), new("General", "Current surface", doc.Surf == null ? "None" : doc.P.SurfaceName ?? "Ground", null) };
        u.Add(new("Settings", "View angle (deg)", R6(Geo.Norm(plan.Twist) * 180 / Math.PI), v => { var a = Val("View angle", v) * Math.PI / 180; doc.KeepView("Turn view"); plan.Twist = Geo.Norm(a); })); u.Add(new("Settings", "Drawing scale 1:", R6(doc.P.Scale), v => SetScale(Scale_(v)))); u.Add(new("Settings", "Contour labels (mm, 0 = none)", R6(doc.P.ContourMm), v => { var h = Val("Contour labels", v); Need(h >= 0 && h <= 1000, "From 0 to 1000 mm."); doc.Edit("Contour label height", p => p.ContourMm = h); }));
        u.Add(new("Settings", "Point style", PointLook.Point(doc.P, null).Name, v => doc.Edit("Point style", p => p.PointStyle = v), doc.P.PointStyles.Select(x => x.Name).ToArray())); u.Add(new("Settings", "Point label style", PointLook.Label(doc.P, null).Name, v => doc.Edit("Point label style", p => p.LabelStyle = v), doc.P.LabelStyles.Select(x => x.Name).ToArray())); return u;
    }
    static string R6(double v) => (Math.Abs(v) < 5e-10 ? 0 : v).ToString("0.######", Geo.Inv);
    static string One(IEnumerable<string?> v) { var d = v.Distinct().Take(2).ToList(); return d.Count != 1 || d[0] == null ? Varies : d[0]!; }

    List<PRow> Rows(List<Entity> e, List<SurveyPoint> p)
    {
        var r = new List<PRow>(); r.Add(new("General", "Layer", One(e.Select(x => x.Layer).Concat(p.Select(q => q.Layer()))), v => Change("Layer", e, x => x with { Layer = v }, p, q => q with { On = v == "0" ? null : v }), doc.P.Layers.Select(l => l.Name).ToArray()));
        if (p.Count > 0) { if (e.Count == 0) PointRows(r, p); return r; }
        string Col(Entity x) => x.Color == null ? "ByLayer" : Colours.FirstOrDefault(c => c.Value.Equals(x.Color, StringComparison.OrdinalIgnoreCase)).Key ?? x.Color; r.Add(new("General", "Colour", One(e.Select(Col)), v => Change("Colour", e, x => x with { Color = v == "ByLayer" ? null : Colours.GetValueOrDefault(v, v) }), Colours.Keys.Prepend("ByLayer").ToArray()));
        foreach (var q in Shape(e).Concat(PropsOf(e))) r.Add(new(q.Cat, q.Label, One(e.Select(q.Get)), q.Set is { } f ? v => Change(q.Label, e, x => f(x, v)) : null, q.Options));
        if (e.All(x => x.Link == null && x is TextEnt or MTextEnt or DimEnt or ParcelEnt))
        {
            FontSpec F(Entity x) => FontSpec.Of(TextLooks.FontOf(x)); void Fnt(string l, Func<FontSpec, string> g, Func<FontSpec, string, FontSpec> f, string[] o) => r.Add(new("Text", l, One(e.Select(x => g(F(x)))), v => Change(l, e, x => TextLooks.Font(x, q => f(FontSpec.Of(q), v).Text())), o));
            Fnt("Font", f => LabelWindow.Show(f.Name), (f, v) => f with { Name = LabelWindow.Spec(v) }, LabelWindow.Names(doc.P).ToArray()); Fnt("Thickness", f => FontSpec.Weights[f.Weight], (f, v) => f with { Weight = Array.IndexOf(FontSpec.Weights, v) }, FontSpec.Weights); Fnt("Italic", f => f.Italic ? "Yes" : "No", (f, v) => f with { Italic = v == "Yes" }, YesNo);
        }
        if (e.All(x => x.Link == null && Annotation.Height(x) != null)) r.Add(new("Settings", "Height on paper (mm)", One(e.Select(x => x.Paper is { } m ? R6(m) : "")), v => Change("Height on paper", e, x => { if (v.Trim() == "") return x with { Paper = null }; var m = Val("Height on paper", v, true); return Annotation.Fit(x with { Paper = m }, doc.P.Scale); }))); // empty = fixed in metres
        if (e.Count == 1 && e[0] is PolyEnt { V.Length: > 0 } pl)
        {
            vtxAt = Math.Clamp(vtxAt, 0, pl.V.Length - 1); int i = vtxAt; var at = pl.V[i]; PolyEnt With(Entity x, Vtx n) { var o = (PolyEnt)x; var w = (Vtx[])o.V.Clone(); w[i] = n; return o with { V = w }; }
            r.Add(new("Geometry", $"Vertex (1 to {pl.V.Length})", (i + 1).ToString(Geo.Inv), v => { var n = Val("Vertex", v); Need(n >= 1 && n <= pl.V.Length && n == Math.Floor(n), $"Vertex: a whole number from 1 to {pl.V.Length}."); vtxAt = (int)n - 1; }));
            r.Add(new("Geometry", "Vertex easting", R6(at.X), v => { var k = Val("Easting", v); Change("Vertex", e, x => With(x, at with { X = k })); })); r.Add(new("Geometry", "Vertex northing", R6(at.Y), v => { var k = Val("Northing", v); Change("Vertex", e, x => With(x, at with { Y = k })); })); r.Add(new("Geometry", "Vertex elevation", at.Z is { } z ? R6(z) : "", v => { double? k = v.Trim() == "" ? null : Val("Elevation", v); Change("Vertex", e, x => With(x, at with { Z = k })); }));
        }
        if (e.Count > 1 && e.All(Curve)) r.Add(new("Geometry", "Total length", R6(e.Sum(x => Curves.Of(x).Sum(q => q.Len()))), null)); return r;
    }
    void PointRows(List<PRow> r, List<SurveyPoint> p)
    {
        void Add(string cat, string l, Func<SurveyPoint, string> g, Func<SurveyPoint, string, SurveyPoint> f, string[]? o = null) => r.Add(new(cat, l, One(p.Select(g)), v => Change(l, new(), x => x, p, q => f(q, v)), o)); if (p.Count == 1) Add("General", "Number", q => q.Id, (q, v) => q with { Id = v.Trim() });
        Add("General", "Description", q => q.Desc, (q, v) => q with { Desc = v.Trim() }); Add("Geometry", "Easting", q => R6(q.E), (q, v) => q with { E = Val("Easting", v) }); Add("Geometry", "Northing", q => R6(q.N), (q, v) => q with { N = Val("Northing", v) });
        Add("Geometry", "Elevation (blank = none)", q => q.NoZ ? "" : R6(q.Z), (q, v) => v.Trim() == "" ? q with { Z = 0, NoZ = true } : q with { Z = Val("Elevation", v), NoZ = false }); Add("Settings", "Ground point", q => q.NotGround ? "No" : "Yes", (q, v) => q with { NotGround = v == "No" }, YesNo);
    }
    /// <summary>One undo step for objects and points; what was selected stays selected.</summary>
    void Change(string name, List<Entity> e, Func<Entity, Entity> f, List<SurveyPoint>? p = null, Func<SurveyPoint, SurveyPoint>? g = null)
    {
        var map = new Dictionary<Entity, Entity>(ReferenceEqualityComparer.Instance); foreach (var x in e) map[x] = f(x); var pts = new Dictionary<SurveyPoint, SurveyPoint>(); if (p != null) foreach (var q in p) pts[q] = g!(q);
        var se = doc.Sel.Select(x => map.GetValueOrDefault(x, x)).ToList(); var sp = doc.SelPts.Select(q => pts.TryGetValue(q, out var n) ? n : q).ToList();
        doc.Edit(name, d => { for (int i = 0; i < d.Entities.Count; i++) if (map.TryGetValue(d.Entities[i], out var n)) d.Entities[i] = n; if (pts.Count > 0) Survey.Change(d, d.Points.Select((q, i) => (i, q)).Where(x => pts.ContainsKey(x.q)).Select(x => (x.i, pts[x.q])).ToList()); }); doc.Select(se, false); doc.SelectPoints(sp);
    }
    static List<Prop> Shape(List<Entity> s)
    {
        var r = new List<Prop>(); const string G = "Geometry"; bool All<T>() => s.All(x => x is T); void Info<T>(string l, Func<T, string> g) where T : Entity { if (All<T>()) r.Add(new(l, x => g((T)x), null, null, G)); }
        void At<T>(string n, Func<T, Vtx> g, Func<T, Vtx, Entity> f, bool z = false) where T : Entity { if (!All<T>()) return; r.Add(new($"{n} easting", x => R6(g((T)x).X), (x, v) => f((T)x, g((T)x) with { X = Val("Easting", v) }), null, G)); r.Add(new($"{n} northing", x => R6(g((T)x).Y), (x, v) => f((T)x, g((T)x) with { Y = Val("Northing", v) }), null, G)); if (z) r.Add(new($"{n} elevation", x => g((T)x).Z is { } k ? R6(k) : "", (x, v) => f((T)x, g((T)x) with { Z = v.Trim() == "" ? null : Val("Elevation", v) }), null, G)); }
        static string Deg(double a) => R6(Geo.Norm(a) * 180 / Math.PI);
        At<LineEnt>("Start", l => l.A, (l, v) => l with { A = v }, true); At<LineEnt>("End", l => l.B, (l, v) => l with { B = v }, true); Info<LineEnt>("Length", l => R6(l.A.P().Dist(l.B.P()))); Info<LineEnt>("Azimuth", l => Geo.Azimuth((l.B.P() - l.A.P()).Angle()));
        At<CircleEnt>("Center", c => c.C, (c, v) => c with { C = v }); if (All<CircleEnt>()) r.Add(new("Diameter", x => R6(((CircleEnt)x).R * 2), (x, v) => ((CircleEnt)x) with { R = Val("Diameter", v, true) / 2 }, null, G)); Info<CircleEnt>("Circumference", c => R6(2 * Math.PI * c.R)); Info<CircleEnt>("Area", c => R6(Math.PI * c.R * c.R));
        At<ArcEnt>("Center", a => a.C, (a, v) => a with { C = v }); Info<ArcEnt>("Start angle", a => Deg(a.Start)); Info<ArcEnt>("End angle", a => Deg(a.Start + a.Sweep)); Info<ArcEnt>("Arc length", a => R6(a.R * a.Sweep));
        Info<PolyEnt>("Vertices", p => p.V.Length.ToString(Geo.Inv)); Info<PolyEnt>("Length", p => R6(p.Length())); Info<PolyEnt>("Area", p => p.V.Length > 2 ? R6(Geo.Area(p.V.Select(v => v.P()).ToList())) : "0"); if (s.All(x => x is PolyEnt { Name: not null })) Info<PolyEnt>("Feature line", p => p.Name!); Info<ParcelEnt>("Area", p => R6(p.Area())); Info<ParcelEnt>("Perimeter", p => R6(p.Perimeter())); Info<PolyEnt>("Surface role", p => p.Role.ToString());
        At<TextEnt>("Position", t => t.P, (t, v) => t with { P = v }); At<MTextEnt>("Position", t => t.P, (t, v) => t with { P = v }); At<PointEnt>("Position", t => t.P, (t, v) => t with { P = v }); At<InsertEnt>("Position", t => t.P, (t, v) => t with { P = v }); Info<InsertEnt>("Block", i => i.Block);
        Info<HatchEnt>("Area", h => R6(AreaOf(h))); Info<DimEnt>("Measurement", d => d.Label()); Info<ImageEnt>("Picture", i => i.Picture); Info<ImageEnt>("Height", i => R6(i.Height())); At<ImageEnt>("Position", i => i.P, (i, v) => i with { P = v }); Info<SplineEnt>("Points", x => x.V.Length.ToString(Geo.Inv)); return r;
    }
}
