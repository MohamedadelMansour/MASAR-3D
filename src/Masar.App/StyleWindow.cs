using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>Point styles and point label styles: the list of them, an editor and a preview drawn as the plan draws it. Nothing changes in the project before OK.</summary>
public sealed class StyleWindow : Window
{
    const string ByLayer = "By group/layer", BlockIs = "Block: "; static readonly string[] Units = { "mm on paper", "metres", "pixels on the screen" };
    sealed class Row<T> { public T S = default!; public string? Was; }
    readonly Doc doc; readonly bool labels; readonly List<Row<PointStyle>> pts; readonly List<Row<PointLabelStyle>> lbs; string usual;
    readonly ListBox list = new() { Background = Ui.Bg, FontSize = 12, Height = 356 }; readonly StackPanel form = Ui.Col(); readonly TextBlock err = Ui.Txt("", Ui.Warn), used = Ui.Txt("", Ui.Dim, 11); readonly Button ok; readonly Doc show = new(); readonly PlanView look; bool filling; int at;

    public StyleWindow(Doc d, bool labels, string? name = null)
    {
        doc = d; this.labels = labels; pts = d.P.PointStyles.Select(s => new Row<PointStyle> { S = s, Was = s.Name }).ToList(); lbs = d.P.LabelStyles.Select(s => new Row<PointLabelStyle> { S = s, Was = s.Name }).ToList(); usual = labels ? PointLook.Label(d.P, null).Name : PointLook.Point(d.P, null).Name;
        Title = labels ? "Point label styles" : "Point styles"; Width = 900; SizeToContent = SizeToContent.Height; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Panel;
        show.Edit("sample", p => { p.PaperScale = d.P.Scale; p.Blocks.AddRange(d.P.Blocks); p.Pictures.AddRange(d.P.Pictures); p.Layers.Clear(); p.Layers.AddRange(d.P.Layers); var q = d.SelPts.Concat(d.P.Points.Where(x => x.Desc != "" && !x.NoZ).Take(1)).Concat(d.P.Points.Take(1)).Append(new SurveyPoint("101", 3300456.789, 500123.456, 12.345, "TREE")).First(); p.Points.Add(q with { Label = null, Link = null }); p.Link(); });
        look = new(show) { ShowGrid = false, IsHitTestVisible = false, Height = 170, ClipToBounds = true };
        list.SelectionChanged += (_, _) => { if (!filling && list.SelectedIndex >= 0) { at = list.SelectedIndex; Editor(); } };
        var bar = Ui.Row(Ui.Btn("New", () => Add(false)), Ui.Btn("Copy", () => Add(true)), Ui.Btn("Delete", Drop), Ui.Btn("Use for all", () => { usual = NameAt(at); Fill(); Check(); }, "The style of every point whose group names no other"));
        ok = Ui.Btn("OK", Save); ok.IsDefault = true; var no = Ui.Btn("Cancel", Close); no.IsCancel = true; var g = new Grid { ColumnDefinitions = new("270,16,*") }; var right = Ui.Col(new ScrollViewer { Content = form, Height = 250 }, new Border { Child = look, BorderBrush = Ui.Line, BorderThickness = new(1) }); Grid.SetColumn(right, 2); g.Children.Add(Ui.Col(list, bar, used)); g.Children.Add(right);
        Content = new Border { Padding = new(14), Child = Ui.Col(g, err, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } }) };
        at = Math.Max(0, Enumerable.Range(0, Count).FirstOrDefault(i => NameAt(i) == (name ?? usual))); Fill(); Editor(); Opened += (_, _) => { list.Focus(); Draw(); };
    }
    int Count => labels ? lbs.Count : pts.Count; string NameAt(int i) => labels ? lbs[i].S.Name : pts[i].S.Name;
    PointStyle P { get => pts[at].S; set { pts[at].S = value; Check(); } }
    PointLabelStyle L { get => lbs[at].S; set { lbs[at].S = value; Check(); } }
    void Fill() { filling = true; list.ItemsSource = Enumerable.Range(0, Count).Select(i => NameAt(i) + (NameAt(i) == usual ? "   (used for all)" : "")).ToList(); list.SelectedIndex = at; filling = false; }
    void Add(bool copy)
    {
        var from = NameAt(at); var n = copy ? from + " copy" : "New style"; for (int k = 2; Enumerable.Range(0, Count).Any(i => NameAt(i).Equals(n, StringComparison.OrdinalIgnoreCase)); k++) n = (copy ? from + " copy" : "New style") + " " + k;
        if (labels) lbs.Add(new() { S = copy ? L with { Name = n } : new(n, new LabelLine[] { new("<Number>"), new("<Elevation:2>") }) }); else pts.Add(new() { S = copy ? P with { Name = n } : new(n) }); at = Count - 1; Fill(); Editor();
    }
    void Drop()
    {
        if (Count == 1) { err.Text = "At least one style must stay."; return; } var n = NameAt(at); if (labels) lbs.RemoveAt(at); else pts.RemoveAt(at); at = Math.Min(at, Count - 1); if (n == usual) usual = NameAt(at); Fill(); Editor();
    }
    static string? ColourOf(string v) => v == ByLayer ? null : MainWindow.Colours.GetValueOrDefault(v, v);
    static ComboBox Combo(IEnumerable<string> o, string v, Action<string> set) { var l = o.ToList(); if (!l.Contains(v)) l.Insert(0, v); var c = new ComboBox { ItemsSource = l, SelectedItem = v, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) set(s); }; return c; }
    static ComboBox Colour(string? c, Action<string?> set) => Combo(MainWindow.Colours.Keys.Prepend(ByLayer), c == null ? ByLayer : MainWindow.Colours.FirstOrDefault(x => x.Value.Equals(c, StringComparison.OrdinalIgnoreCase)).Key ?? c, v => set(ColourOf(v)));
    static TextBox Text(string s, Action<string> set) { var b = new TextBox { Text = s, FontSize = 12 }; b.TextChanged += (_, _) => set(b.Text ?? ""); return b; }
    readonly HashSet<string> bad = new();
    TextBox Num(string what, double v, double lo, double hi, Action<double> set) => Text(Ui.N(v, 4), s => { if (Ui.Num(s, out var x) && x >= lo && x <= hi) { bad.Remove(what); set(x); } else { bad.Add(what); Check(); } });
    static Control Two(Control a, Control b) { var g = new Grid { ColumnDefinitions = new("*,16,*") }; Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b); return g; }
    void Editor()
    {
        bad.Clear(); form.Children.Clear(); void F(params Control[] c) => form.Children.AddRange(c); int mine = at; void Name(string s) { var old = NameAt(mine); var n = s.Trim(); if (usual == old) usual = n; if (labels) L = L with { Name = n }; else P = P with { Name = n }; Fill(); }
        F(Ui.Field("Name", Text(NameAt(at), Name)));
        if (!labels)
        {
            F(Two(Ui.Field("Sign", Combo(PointLook.Markers.Concat(doc.P.Blocks.Where(b => b.Source == null).Select(b => BlockIs + b.Name)), P.Block != null ? BlockIs + P.Block : P.Marker, v => P = v.StartsWith(BlockIs) ? P with { Block = v[BlockIs.Length..] } : P with { Block = null, Marker = v })), Ui.Field("Around it", Combo(PointLook.Rings, P.Around, v => P = P with { Around = v }))),
                Two(Ui.Field("Size", Num("Size", P.Size, .01, 10000, v => P = P with { Size = v })), Ui.Field("Measured in", Combo(Units, Units[(int)P.By], v => P = P with { By = (SizeBy)Array.IndexOf(Units, v) }))),
                Two(Ui.Field("Turned by (degrees)", Num("Turned by", P.Angle * 180 / Math.PI, -360, 360, v => P = P with { Angle = v * Math.PI / 180 })), Ui.Field("Colour", Colour(P.Color, v => P = P with { Color = v }))),
                Ui.Txt("mm on paper: grows and shrinks with the drawing scale. Metres: its real size on the ground. A block of the drawing can be the sign; it is scaled so that its larger side has this size.", Ui.Dim, 11));
        }
        else
        {
            var rows = Ui.Col(); F(Ui.Txt("Lines of the label, from the top. Words and fields can be mixed; a line whose fields are all empty is left out. The number after : is the number of decimals.", Ui.Dim, 11), rows); void Line(int i, LabelLine n) { var a = (LabelLine[])L.Lines.Clone(); a[i] = n; L = L with { Lines = a }; }
            for (int k = 0; k < L.Lines.Length; k++)
            {
                int i = k; var l = L.Lines[i]; var g = new Grid { ColumnDefinitions = new("*,Auto,64,130,Auto") }; var t = Text(l.Text, v => Line(i, L.Lines[i] with { Text = v })); void Put(Control c, int col) { Grid.SetColumn(c, col); if (col > 0) c.Margin = new(4, 0, 0, 0); g.Children.Add(c); } Put(t, 0); var m = new MenuFlyout(); foreach (var f in PointLook.Fields) { var mi = new MenuItem { Header = f, FontSize = 12 }; mi.Click += (_, _) => { var s = t.Text ?? ""; int c = Math.Clamp(t.CaretIndex, 0, s.Length); t.Text = s.Insert(c, f); t.CaretIndex = c + f.Length; t.Focus(); }; m.Items.Add(mi); } var b = new Button { Content = "Field ▾", Flyout = m, FontSize = 12, Padding = new(6, 4) }; Put(b, 1);
                var h = Num($"Height of line {i + 1}", l.Height, .1, 1000, v => Line(i, L.Lines[i] with { Height = v })); ToolTip.SetTip(h, "Height, mm on paper"); Put(h, 2); Put(Colour(l.Color, v => Line(i, L.Lines[i] with { Color = v })), 3); Put(Ui.Btn("✕", () => { L = L with { Lines = L.Lines.Where((_, j) => j != i).ToArray() }; Editor(); }, "Remove the line"), 4); rows.Children.Add(g);
            }
            F(Ui.Row(Ui.Btn("Add line", () => { L = L with { Lines = L.Lines.Append(new("<Description>", L.Lines.LastOrDefault()?.Height ?? 2)).ToArray() }; Editor(); }), Ui.Btn("Same height for all", () => { if (L.Lines.Length > 0) { L = L with { Lines = L.Lines.Select(l => l with { Height = L.Lines[0].Height }).ToArray() }; Editor(); } }, "All lines get the height of the first one")),
                Two(Ui.Field("Place", Combo(PointLook.Places, L.Place, v => L = L with { Place = v })), Ui.Field("Distance (mm on paper)", Num("Distance", L.Gap, 0, 1000, v => L = L with { Gap = v }))),
                Two(Ui.Field("Turned by (degrees)", Num("Turned by", L.Angle * 180 / Math.PI, -360, 360, v => L = L with { Angle = v * Math.PI / 180 })), Ui.Field("Colour", Colour(L.Color, v => L = L with { Color = v }))),
                Ui.Field("Font (empty = own)", Text(L.Font ?? "", v => L = L with { Font = v.Trim() == "" ? null : v.Trim() })));
            CheckBox C(string s, bool on, Action<bool> f) { var c = new CheckBox { Content = s, IsChecked = on, FontSize = 12, Margin = new(0, 0, 14, 0) }; c.IsCheckedChanged += (_, _) => f(c.IsChecked == true); return c; }
            F(Ui.Row(C("Frame", L.Frame, v => L = L with { Frame = v }), C("Hide what lies under it", L.Mask, v => L = L with { Mask = v }), C("Line to the point when moved", L.Leader, v => L = L with { Leader = v })));
        }
        Check();
    }
    void Check()
    {
        var names = Enumerable.Range(0, Count).Select(NameAt).ToList(); string? why = bad.Count > 0 ? $"{bad.First()}: enter a number that makes sense." : names.Any(n => n == "") ? "Give the style a name." : names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } two ? $"The name \"{two.Key}\" is used twice." : labels ? lbs.SelectMany(r => r.S.Lines.Select(l => PointLook.Error(l.Text) is { } e ? $"{r.S.Name}: {e}" : null)).FirstOrDefault(e => e != null) : null;
        err.Text = why ?? ""; if (ok != null) ok.IsEnabled = why == null; var was = labels ? lbs[at].Was : pts[at].Was; int n = was == null ? 0 : doc.P.Groups.Count(g => (labels ? g.LabelStyle : g.Style) == was); used.Text = $"Drawing scale 1:{Ui.N(doc.P.Scale)}. " + (n > 0 ? $"Used by {n} point group(s)." : NameAt(at) == usual ? "Used by all points whose group names no style." : "Not named by any point group."); Draw();
    }
    void Draw()
    {
        if (look.Bounds.Width < 1) return; show.Edit("sample", p => { p.PointStyles.Clear(); p.LabelStyles.Clear(); p.PointStyles.Add(labels ? PointLook.Point(doc.P, null) : P); p.LabelStyles.Add(labels ? L : new("none", Array.Empty<LabelLine>())); p.PointStyle = p.PointStyles[0].Name; p.LabelStyle = p.LabelStyles[0].Name; });
        var q = show.P.Points[0]; double k = show.P.Scale / 1000, zoom = 7 / k; var b = Box.Of(new[] { q.P() }); if (labels) { if (PointLook.Label(L, q, k) is { } l) foreach (var c in PointLook.Box(q, l).Corners()) b = b.Add(c); } else { double r = (P.By == SizeBy.Model ? P.Size : P.By == SizeBy.Paper ? P.Size * k : 0) / 2; b = b.Grow(r); }
        zoom = Math.Min(zoom, Math.Min(look.Bounds.Width * .85 / Math.Max(1e-6, b.X1 - b.X0), look.Bounds.Height * .8 / Math.Max(1e-6, b.Y1 - b.Y0))); look.Scale = zoom; look.Center = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); look.Redraw();
    }
    void Save()
    {
        if (!ok.IsEnabled) return; doc.Edit(labels ? "Point label styles" : "Point styles", p =>
        {
            string? New(string? n) => n == null ? null : labels ? lbs.FirstOrDefault(r => r.Was == n)?.S.Name : pts.FirstOrDefault(r => r.Was == n)?.S.Name;
            if (labels) { p.LabelStyles = lbs.Select(r => r.S).ToList(); p.LabelStyle = usual; for (int i = 0; i < p.Groups.Count; i++) p.Groups[i] = p.Groups[i] with { LabelStyle = New(p.Groups[i].LabelStyle) }; } else { p.PointStyles = pts.Select(r => r.S).ToList(); p.PointStyle = usual; for (int i = 0; i < p.Groups.Count; i++) p.Groups[i] = p.Groups[i] with { Style = New(p.Groups[i].Style) }; }
        }); Saved = true; Close();
    }
    public bool Saved { get; private set; }
}
