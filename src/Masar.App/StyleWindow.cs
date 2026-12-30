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
    readonly ListBox list = new() { Background = Ui.Bg, FontSize = 12, Height = 356 }; readonly StackPanel form = Ui.Col(); readonly TextBlock err = Ui.Txt("", Ui.Warn), used = Ui.Txt("", Ui.Dim, 11); readonly Button ok, use; readonly Doc show = new(); readonly PlanView look; bool filling, whole; int at, part; readonly List<string> fonts;

    public StyleWindow(Doc d, bool labels, string? name = null, bool kinds = false)
    {
        doc = d; this.labels = labels; this.kinds = kinds; pts = d.P.PointStyles.Select(s => new Row<PointStyle> { S = s, Was = s.Name }).ToList(); lbs = d.P.LabelStyles.Select(s => new Row<PointLabelStyle> { S = s, Was = s.Name }).ToList(); usual = labels ? PointLook.Label(d.P, null).Name : PointLook.Point(d.P, null).Name; if (kinds) lbs = LabelKinds.All.Select(k => new Row<PointLabelStyle> { S = LabelKinds.Start(d.P, k.Id), Was = k.Id }).ToList();
        Title = kinds ? "Label styles" : labels ? "Point label styles" : "Point styles"; Width = labels ? 1000 : 900; SizeToContent = SizeToContent.Height; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Panel;
        show.Edit("sample", p => { p.PaperScale = d.P.Scale; p.Blocks.AddRange(d.P.Blocks); p.Pictures.AddRange(d.P.Pictures); p.Layers.Clear(); p.Layers.AddRange(d.P.Layers); var q = d.SelPts.Concat(d.P.Points.Where(x => x.Desc != "" && !x.NoZ).Take(1)).Concat(d.P.Points.Take(1)).Append(new SurveyPoint("101", 3300456.789, 500123.456, 12.345, "TREE")).First(); if (!kinds) p.Points.Add(q with { Label = null, Link = null }); p.Link(); });
        look = new(show) { ShowGrid = false, IsHitTestVisible = false, Height = 170, ClipToBounds = true };
        if (labels) { list.Height = 478; form.Margin = new(0, 0, 14, 0); } list.SelectionChanged += (_, _) => { if (!filling && list.SelectedIndex >= 0) { at = list.SelectedIndex; part = 0; Editor(); } };
        fonts = labels ? LabelWindow.Names(d.P) : new(); var bar = kinds ? Ui.Row(Ui.Btn("Usual look", () => { L = LabelKinds.Kind(lbs[at].Was!).Usual; if (TextLooks.Of(doc.P, LabelKinds.Kind(lbs[at].Was!).Look).Mm is { } mm) L = LabelKinds.Tall(L, mm); part = 0; Fill(); Editor(); }, "This kind goes back to how the program draws it")) : Ui.Row(Ui.Btn("New", () => Add(false)), Ui.Btn("Copy", () => Add(true)), Ui.Btn("Delete", Drop), Ui.Btn("Use for all", () => { usual = NameAt(at); Fill(); Check(); }, "The style of every point whose group names no other"));
        ok = Ui.Btn("OK", () => { if (Save()) Close(); }); use = Ui.Btn("Apply", () => Save(), "Change the drawing and keep this window open"); ok.IsDefault = true; var no = Ui.Btn("Cancel", Close); no.IsCancel = true; var g = new Grid { ColumnDefinitions = new("270,16,*") }; var right = Ui.Col(new ScrollViewer { Content = form, Height = labels ? 372 : 250 }, new Border { Child = look, BorderBrush = Ui.Line, BorderThickness = new(1) }); Grid.SetColumn(right, 2); g.Children.Add(Ui.Col(list, bar, used)); g.Children.Add(right);
        Content = new Border { Padding = new(14), Child = Ui.Col(g, err, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, use, no } }) };
        kept = State(); if (kinds) first = lbs.Select(r => Js(r.S)).ToArray(); at = Math.Max(0, Enumerable.Range(0, Count).FirstOrDefault(i => (kinds ? lbs[i].Was : NameAt(i)) == (name ?? usual))); Fill(); Editor(); Opened += (_, _) => { list.Focus(); Draw(); };
    }
    int Count => labels ? lbs.Count : pts.Count; readonly bool kinds; static string Js(object o) => System.Text.Json.JsonSerializer.Serialize(o);
    string NameAt(int i) => kinds ? LabelKinds.Kind(lbs[i].Was!).Name : labels ? lbs[i].S.Name : pts[i].S.Name;
    PointStyle P { get => pts[at].S; set { pts[at].S = value; Check(); } }
    PointLabelStyle L { get => lbs[at].S; set { lbs[at].S = value; Check(); } }
    void Fill() { filling = true; list.ItemsSource = Enumerable.Range(0, Count).Select(i => NameAt(i) + (kinds ? Sized(i) ? "   (own style)" : "" : NameAt(i) == usual ? "   (used for all)" : "")).ToList(); list.SelectedIndex = at; filling = false; }
    void Add(bool copy)
    {
        var from = NameAt(at); var n = copy ? from + " copy" : "New style"; for (int k = 2; Enumerable.Range(0, Count).Any(i => NameAt(i).Equals(n, StringComparison.OrdinalIgnoreCase)); k++) n = (copy ? from + " copy" : "New style") + " " + k;
        if (labels) lbs.Add(new() { S = copy ? L with { Name = n } : new(n, new LabelLine[] { new("<Number>"), new("<Elevation:2>") }) }); else pts.Add(new() { S = copy ? P with { Name = n } : new(n) }); at = Count - 1; part = 0; Fill(); Editor();
    }
    void Drop()
    {
        if (Count == 1) { err.Text = "At least one style must stay."; return; } var n = NameAt(at); if (labels) lbs.RemoveAt(at); else pts.RemoveAt(at); at = Math.Min(at, Count - 1); part = 0; if (n == usual) usual = NameAt(at); Fill(); Editor();
    }
    static string? ColourOf(string v) => v == ByLayer ? null : MainWindow.Colours.GetValueOrDefault(v, v);
    static ComboBox Combo(IEnumerable<string> o, string v, Action<string> set) { var l = o.ToList(); if (!l.Contains(v)) l.Insert(0, v); var c = new ComboBox { ItemsSource = l, SelectedItem = v, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) set(s); }; return c; }
    static ComboBox Colour(string? c, Action<string?> set) => Combo(MainWindow.Colours.Keys.Prepend(ByLayer), c == null ? ByLayer : MainWindow.Colours.FirstOrDefault(x => x.Value.Equals(c, StringComparison.OrdinalIgnoreCase)).Key ?? c, v => set(ColourOf(v)));
    static TextBox Text(string s, Action<string> set) { var b = new TextBox { Text = s, FontSize = 12 }; var seen = s; b.TextChanged += (_, _) => { if ((b.Text ?? "") == seen) return; seen = b.Text ?? ""; set(seen); }; return b; } // the event also comes after the first filling
    readonly HashSet<string> bad = new();
    TextBox Num(string what, double v, double lo, double hi, Action<double> set) => Text(Ui.N(v, 4), s => { if (Ui.Num(s, out var x) && x >= lo && x <= hi) { bad.Remove(what); set(x); } else { bad.Add(what); Check(); } });
    static Control Two(Control a, Control b) { var g = new Grid { ColumnDefinitions = new("*,16,*") }; Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b); return g; }
    void Editor()
    {
        bad.Clear(); form.Children.Clear(); void F(params Control[] c) => form.Children.AddRange(c); int mine = at; void Name(string s) { var old = NameAt(mine); var n = s.Trim(); if (usual == old) usual = n; if (labels) L = L with { Name = n }; else P = P with { Name = n }; Fill(); }
        if (labels) F(Two(kinds ? Ui.Txt(NameAt(at), Ui.Accent, 13, true) : Ui.Field("Name of the style", Text(NameAt(at), Name)), Ui.Row(Tab("Layout", !whole, () => whole = false), Tab("Whole label", whole, () => whole = true)))); else F(Ui.Field("Name", Text(NameAt(at), Name)));
        if (!labels)
        {
            F(Two(Ui.Field("Sign", Combo(PointLook.Markers.Concat(doc.P.Blocks.Where(b => b.Source == null).Select(b => BlockIs + b.Name)), P.Block != null ? BlockIs + P.Block : P.Marker, v => P = v.StartsWith(BlockIs) ? P with { Block = v[BlockIs.Length..] } : P with { Block = null, Marker = v })), Ui.Field("Around it", Combo(PointLook.Rings, P.Around, v => P = P with { Around = v }))),
                Two(Ui.Field("Size", Num("Size", P.Size, .01, 10000, v => P = P with { Size = v })), Ui.Field("Measured in", Combo(Units, Units[(int)P.By], v => P = P with { By = (SizeBy)Array.IndexOf(Units, v) }))),
                Two(Ui.Field("Turned by (degrees)", Num("Turned by", P.Angle * 180 / Math.PI, -360, 360, v => P = P with { Angle = v * Math.PI / 180 })), Ui.Field("Colour", Colour(P.Color, v => P = P with { Color = v }))),
                Ui.Txt("mm on paper: grows and shrinks with the drawing scale. Metres: its real size on the ground. A block of the drawing can be the sign; it is scaled so that its larger side has this size.", Ui.Dim, 11));
        }
        else
        {
            if (whole) Whole(F); else Parts(F);
        }
        Check();
    }
    Button Tab(string s, bool on, Action go) { var b = Ui.Btn(s, () => { go(); Editor(); }); if (on) { b.Background = Ui.Accent; b.Foreground = Brushes.Black; } return b; }
    static CheckBox C(string s, bool on, Action<bool> f) { var c = new CheckBox { Content = s, IsChecked = on, FontSize = 12, Margin = new(0, 0, 14, 0) }; c.IsCheckedChanged += (_, _) => f(c.IsChecked == true); return c; }
    const string AsStyle = "(font of the style)", Stacked = "<Stacked in the label>", ThePoint = "<Point>";
    static readonly string[] Aligns = { "As attached", "Left", "Center", "Right" };
    void Whole(Action<Control[]> F)
    {
        var f = FontSpec.Of(L.Font); F(new Control[]
        {
            Two(Ui.Field("Place of the stack", Combo(PointLook.Places, L.Place, v => L = L with { Place = v })), Ui.Field("Distance (mm on paper)", Num("Distance", L.Gap, 0, 1000, v => L = L with { Gap = v }))),
            Two(Ui.Field("Turned by (degrees)", Num("Turned by", L.Angle * 180 / Math.PI, -360, 360, v => L = L with { Angle = v * Math.PI / 180 })), Ui.Field("Colour", Colour(L.Color, v => L = L with { Color = v }))),
            Two(Ui.Field("Font", Combo(fonts, LabelWindow.Show(f.Name), v => L = L with { Font = (FontSpec.Of(L.Font) with { Name = LabelWindow.Spec(v) }).Text() })), Ui.Field("Thickness", Combo(FontSpec.Weights, FontSpec.Weights[f.Weight], v => L = L with { Font = (FontSpec.Of(L.Font) with { Weight = Array.IndexOf(FontSpec.Weights, v) }).Text() }))),
            Ui.Row(C("Italic", f.Italic, v => L = L with { Font = (FontSpec.Of(L.Font) with { Italic = v }).Text() }), C("Frame", L.Frame, v => L = L with { Frame = v }), kinds && !LabelKinds.Kind(lbs[at].Was!).Live ? new Control() : C("Hide what lies under it", L.Mask, v => L = L with { Mask = v }), kinds ? C("Keep horizontal", L.Level, v => L = L with { Level = v }) : C("Line to the point when moved", L.Leader, v => L = L with { Leader = v })),
            Ui.Row(Ui.Btn("Same height for all components", () => { if (L.Lines.Length > 0) { L = L with { Lines = L.Lines.Select(l => l with { Height = L.Lines[0].Height }).ToArray() }; Editor(); } }, "All components get the height of the first one"), Ui.Btn("This font for all components", () => { L = L with { Lines = L.Lines.Select(l => l with { Font = null }).ToArray() }; Editor(); })),
            Ui.Txt("Place and distance are for the components stacked in the label. Components anchored to the point or to another component have their own place on the Layout page. Angle, font and colour are for all that name none.", Ui.Dim, 11)
        });
    }
    /// <summary>Gives every component a name of its own, so that adding, moving and anchoring cannot mix them up.</summary>
    LabelLine[] Named() { var used = L.Lines.Select(l => l.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase); return L.Lines.Select((l, i) => { if (l.Name != null) return l; var n = $"Line {i + 1}"; for (int k = i + 2; !used.Add(n); k++) n = $"Line {k}"; return l with { Name = n }; }).ToArray(); }
    void Parts(Action<Control[]> F)
    {
        int n = L.Lines.Length; part = Math.Clamp(part, 0, Math.Max(0, n - 1)); int i = part; void To(LabelLine[] l, int go) { L = L with { Lines = l }; part = go; Editor(); }
        string New(LabelLine[] l, string s) { var t = s; for (int k = 2; l.Any(x => x.Name!.Equals(t, StringComparison.OrdinalIgnoreCase)); k++) t = $"{s} {k}"; return t; }
        void Put(LabelLine x) { var l = Named().ToList(); l.Insert(n == 0 ? 0 : i + 1, x with { Name = New(l.ToArray(), x.Name!) }); To(l.ToArray(), n == 0 ? 0 : i + 1); }
        void Move(int by) { int j = i + by; if (j < 0 || j >= n) return; var l = Named(); (l[i], l[j]) = (l[j], l[i]); To(l, j); }
        var pick = new ComboBox { FontSize = 12, Width = 300 }; void Names() { filling = true; pick.ItemsSource = Enumerable.Range(0, L.Lines.Length).Select(k => PointLook.NameOf(L, k) + ":  " + L.Lines[k].Text.Replace("\n", " / ") + (L.Lines[k].Hidden ? "   (hidden)" : "")).ToList(); pick.SelectedIndex = i; filling = false; } Names(); pick.SelectionChanged += (_, _) => { if (!filling && pick.SelectedIndex >= 0) { part = pick.SelectedIndex; Editor(); } };
        F(new Control[] { Ui.Row(Ui.Txt("Component", Ui.Dim), pick, Ui.Btn("Add", () => Put(new(kinds ? LabelKinds.Kind(lbs[at].Was!).Fields[0].Token : "<Description>", n == 0 ? 2 : L.Lines[i].Height) { Name = "Text" }), "A new text, stacked under the others"), Ui.Btn("Copy", () => { if (n > 0) { var l = Named()[i]; Put(l with { Name = l.Name + " copy" }); } }), Ui.Btn("✕", () => { if (n > 0) { var l = Named(); var gone = l[i]; To(l.Where((_, j) => j != i).Select(x => x.Anchor == gone.Name ? x with { Anchor = "" } : x).ToArray(), Math.Max(0, i - 1)); } }, "Delete the component; what was anchored to it goes to the point"), Ui.Btn("▲", () => Move(-1), "Earlier in the stack"), Ui.Btn("▼", () => Move(1), "Later in the stack")) });
        if (n == 0) { F(new Control[] { Ui.Txt("This label says nothing. Add a component.", Ui.Dim, 11) }); return; }
        LabelLine Q() => L.Lines[i]; void Set(LabelLine x) { var a = (LabelLine[])L.Lines.Clone(); a[i] = x; L = L with { Lines = a }; } var q = Q(); var f = FontSpec.Of(q.Font ?? L.Font); void Fnt(Func<FontSpec, FontSpec> c) { Set(Q() with { Font = c(FontSpec.Of(Q().Font ?? L.Font)).Text() ?? "*" }); Editor(); }
        var kids = Enumerable.Range(0, n).Where(j => PointLook.AnchorOf(L, j) == i).ToHashSet();
        var name = Text(PointLook.NameOf(L, i), v => { v = v.Trim(); L = L with { Lines = Named().Select((l, j) => j == i ? l with { Name = v } : kids.Contains(j) ? l with { Anchor = v } : l).ToArray() }; Names(); });
        var t = Text(q.Text, v => { Set(Q() with { Text = v.Replace("\r", "") }); Names(); }); t.AcceptsReturn = true; ToolTip.SetTip(t, "Words and fields can be mixed; the number after : is the number of decimals. Enter starts a new row. A row whose fields are all empty is left out."); t.MinHeight = 44; t.MaxHeight = 80; t.TextAlignment = q.Align switch { "Center" => TextAlignment.Center, "Right" => TextAlignment.Right, _ => TextAlignment.Left };
        void Insert(string s) { var o = t.Text ?? ""; int a = Math.Clamp(Math.Min(t.SelectionStart, t.SelectionEnd), 0, o.Length), b = Math.Clamp(Math.Max(t.SelectionStart, t.SelectionEnd), a, o.Length); t.Text = o[..a] + s + o[b..]; t.SelectionStart = t.SelectionEnd = t.CaretIndex = a + s.Length; t.Focus(); }
        Button Menu(string s, IEnumerable<(string Say, string Put)> l) { var m = new MenuFlyout(); foreach (var (say, put) in l) { var mi = new MenuItem { Header = say, FontSize = 12 }; mi.Click += (_, _) => Insert(put); m.Items.Add(mi); } return new Button { Content = s, Flyout = m, FontSize = 12, Padding = new(8, 4) }; }
        Avalonia.Controls.Primitives.ToggleButton Tg(string s, bool on, string tip, Action<bool> go) { var b = new Avalonia.Controls.Primitives.ToggleButton { Content = s, IsChecked = on, FontSize = 12, Padding = new(9, 4), FontWeight = s == "B" ? FontWeight.Bold : FontWeight.Normal, FontStyle = s == "I" ? FontStyle.Italic : FontStyle.Normal }; b.IsCheckedChanged += (_, _) => go(b.IsChecked == true); ToolTip.SetTip(b, tip); return b; }
        F(new Control[]
        {
            Two(Ui.Field("Name", name), Ui.Field("", C("Visible", !q.Hidden, v => { Set(Q() with { Hidden = !v }); Names(); }))),
            Ui.Row(Tg("B", f.Bold, "Bold", v => Fnt(x => x with { Weight = v ? 2 : 0 })), Tg("I", f.Italic, "Italic", v => Fnt(x => x with { Italic = v })), Tg("U", q.Underline, "Underline", v => Set(Q() with { Underline = v })), Menu("Field ▾", kinds ? LabelKinds.Kind(lbs[at].Was!).Fields.Select(x => (x.Token, x.Token)) : PointLook.Fields.Select(x => (x, x))), Menu("Symbol ▾", new[] { ("°   degree", "°"), ("±   plus or minus", "±"), ("Ø   diameter", "Ø"), ("²   squared", "²"), ("³   cubed", "³") })), t,
            Two(Ui.Field("Font", Combo(fonts.Prepend(AsStyle), q.Font == null ? AsStyle : LabelWindow.Show(f.Name), v => { if (v == AsStyle) { Set(Q() with { Font = null }); Editor(); } else Fnt(x => x with { Name = LabelWindow.Spec(v) }); })), Ui.Field("Thickness", Combo(FontSpec.Weights, FontSpec.Weights[f.Weight], v => Fnt(x => x with { Weight = Array.IndexOf(FontSpec.Weights, v) })))),
            Two(Ui.Field("Text height (mm)", Num("Text height", q.Height, .1, 1000, v => Set(Q() with { Height = v }))), Ui.Field("Colour", Colour(q.Color, v => Set(Q() with { Color = v })))),
            Two(Ui.Field("Anchor component", Combo(new[] { Stacked, ThePoint }.Concat(Enumerable.Range(0, n).Where(j => !PointLook.Hangs(L, j, i)).Select(j => PointLook.NameOf(L, j))), q.Anchor == null ? Stacked : q.Anchor == "" ? ThePoint : q.Anchor, v => { L = L with { Lines = Named() }; Set(Q() with { Anchor = v == Stacked ? null : v == ThePoint ? "" : v, AnchorAt = Q().AnchorAt ?? "Middle right", Attach = Q().Attach ?? "Middle left", Angle = v == Stacked ? 0 : Q().Angle }); Editor(); })), Ui.Field("Rotation (degrees)", Off(Num("Rotation", q.Angle * 180 / Math.PI, -360, 360, v => Set(Q() with { Angle = v * Math.PI / 180 }))))),
            Two(Ui.Field("Anchor point", Off(Combo(PointLook.Spots, q.AnchorAt ?? "Middle right", v => Set(Q() with { AnchorAt = v })))), Ui.Field("Attachment", Off(Combo(PointLook.Spots, q.Attach ?? "Middle left", v => Set(Q() with { Attach = v }))))),
            Two(Ui.Field("X offset (mm)", Off(Num("X offset", q.Dx, -10000, 10000, v => Set(Q() with { Dx = v })))), Ui.Field("Y offset (mm)", Off(Num("Y offset", q.Dy, -10000, 10000, v => Set(Q() with { Dy = v }))))),
            Two(Ui.Field("Justification", Combo(Aligns, q.Align ?? Aligns[0], v => { Set(Q() with { Align = v == Aligns[0] ? null : v }); t.TextAlignment = v == "Center" ? TextAlignment.Center : v == "Right" ? TextAlignment.Right : TextAlignment.Left; })), Ui.Txt(q.Anchor == null ? "Stacked: placed with the others by \"Whole label\". Anchor it to the point or a component to place it freely." : "", Ui.Dim, 11))
        });
        Control Off(Control c) { c.IsEnabled = q.Anchor != null; return c; }
    }
    void Check()
    {
        var names = Enumerable.Range(0, Count).Select(NameAt).ToList(); string? why = bad.Count > 0 ? $"{bad.First()}: enter a number that makes sense." : names.Any(n => n == "") ? "Give the style a name." : names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } two ? $"The name \"{two.Key}\" is used twice." : labels ? lbs.Select((r, i) => PointLook.Error(r.S, kinds ? t => LabelKinds.Error(LabelKinds.Kind(r.Was!), t) : null) is { } e ? $"{NameAt(i)}: {e}" : null).FirstOrDefault(e => e != null) : null;
        err.Text = why ?? ""; if (ok != null) ok.IsEnabled = use.IsEnabled = why == null; var was = labels ? lbs[at].Was : pts[at].Was; int n = was == null ? 0 : doc.P.Groups.Count(g => (labels ? g.LabelStyle : g.Style) == was); used.Text = $"Drawing scale 1:{Ui.N(doc.P.Scale)}. " + (kinds ? LabelKinds.Kind(lbs[at].Was!).About : n > 0 ? $"Used by {n} point group(s)." : NameAt(at) == usual ? "Used by all points whose group names no style." : "Not named by any point group."); Draw();
    }
    void Draw()
    {
        if (look.Bounds.Width < 1) return; if (kinds) { DrawKind(); return; } show.Edit("sample", p => { p.PointStyles.Clear(); p.LabelStyles.Clear(); p.PointStyles.Add(labels ? PointLook.Point(doc.P, null) : P); p.LabelStyles.Add(labels ? L : new("none", Array.Empty<LabelLine>())); p.PointStyle = p.PointStyles[0].Name; p.LabelStyle = p.LabelStyles[0].Name; });
        var q = show.P.Points[0]; double k = show.P.Scale / 1000, zoom = 7 / k; var b = Box.Of(new[] { q.P() }); if (labels) { if (PointLook.Label(L, q, k, PointLook.Size(show.P.PointStyles[0], k)) is { } l) foreach (var c in PointLook.Box(q, l).Corners()) b = b.Add(c); } else { double r = (P.By == SizeBy.Model ? P.Size : P.By == SizeBy.Paper ? P.Size * k : 0) / 2; b = b.Grow(r); }
        zoom = Math.Min(zoom, Math.Min(look.Bounds.Width * .85 / Math.Max(1e-6, b.X1 - b.X0), look.Bounds.Height * .8 / Math.Max(1e-6, b.Y1 - b.Y0))); look.Scale = zoom; look.Center = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); look.Redraw();
    }
    /// <summary>The label of the kind over a sketch of its object, with example values.</summary>
    void DrawKind()
    {
        var kind = LabelKinds.Kind(lbs[at].Was!); double k = show.P.Scale / 1000, dir = kind.Scene switch { LabelScene.Tick => .45, LabelScene.Along => .25, _ => 0 }; var u = Pt.Polar(dir); var n = new Pt(-u.Y, u.X); const string dim = "#5F6B7A"; Entity Ln(Pt a, Pt b) => new LineEnt(Vtx.Of(a * k), Vtx.Of(b * k)) { Color = dim }; var o = new List<Entity>();
        switch (kind.Scene) { case LabelScene.Tick: { var c = u * -4; o.Add(Ln(c - n * 14, c + n * 14)); o.Add(Ln(c - u * 2.5, c + u * 2.5)); break; } case LabelScene.Along: o.Add(Ln(u * -26, u * 26)); break; case LabelScene.Area: { var q = new Pt[] { new(-24, -9), new(22, -11), new(26, 9), new(-20, 11) }; for (int i = 0; i < 4; i++) o.Add(Ln(q[i], q[(i + 1) % 4])); break; } default: o.Add(Ln(new(-1, 0), new(1, 0))); o.Add(Ln(new(0, -1), new(0, 1))); break; }
        var s = L.Font == null ? L with { Font = TextLooks.Of(doc.P, kind.Look).Font } : L; if (LabelKinds.Put(s, new(0, 0), dir, k, f => LabelKinds.Example(kind, f)) is { } l) o.AddRange(l.Items().Select(e => e with { Color = e.Color ?? "#FFFFFF" }));
        show.Edit("sample", p => { p.Entities.Clear(); p.Entities.AddRange(o); }); var b = o.Aggregate(Box.Empty, (a, e) => a.Add(e.Bounds())); look.Scale = Math.Min(7 / k, Math.Min(look.Bounds.Width * .9 / Math.Max(1e-6, b.X1 - b.X0), look.Bounds.Height * .85 / Math.Max(1e-6, b.Y1 - b.Y0))); look.Center = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); look.Redraw();
    }
    /// <summary>What would be saved, to leave out a second step for UNDO when nothing changed.</summary>
    string State() => System.Text.Json.JsonSerializer.Serialize(new { usual, P = pts.Select(x => x.S), L = lbs.Select(x => x.S) }); string kept = ""; string[] first = Array.Empty<string>();
    /// <summary>True when only the height is new: that is a style too, unless it is the height that the label properties give.</summary>
    bool Sized(int i) { var k = LabelKinds.Kind(lbs[i].Was!); var h = k.Look == TextLooks.Contours ? doc.P.ContourMm : TextLooks.Of(doc.P, k.Look).Mm; return Js(lbs[i].S) != Js(h is { } mm && mm > 0 ? LabelKinds.Tall(k.Usual, mm) : k.Usual); }
    public int Waiting { get; private set; }
    bool Save()
    {
        if (!ok.IsEnabled) return false; var now = State(); if (now == kept) return true;
        if (kinds) { var was = first; first = lbs.Select(r => Js(r.S)).ToArray(); Waiting = doc.SetStyles(Enumerable.Range(0, Count).Where(i => first[i] != was[i]).ToDictionary(i => lbs[i].Was!, i => Sized(i) ? lbs[i].S : null)); kept = now; Saved = true; Fill(); Check(); return true; }
        doc.Edit(labels ? "Point label styles" : "Point styles", p =>
        {
            string? New(string? n) => n == null ? null : labels ? lbs.FirstOrDefault(r => r.Was == n)?.S.Name : pts.FirstOrDefault(r => r.Was == n)?.S.Name;
            if (labels) { p.LabelStyles = lbs.Select(r => r.S).ToList(); p.LabelStyle = usual; for (int i = 0; i < p.Groups.Count; i++) p.Groups[i] = p.Groups[i] with { LabelStyle = New(p.Groups[i].LabelStyle) }; } else { p.PointStyles = pts.Select(r => r.S).ToList(); p.PointStyle = usual; for (int i = 0; i < p.Groups.Count; i++) p.Groups[i] = p.Groups[i] with { Style = New(p.Groups[i].Style) }; }
        }); foreach (var x in pts) x.Was = x.S.Name; foreach (var x in lbs) x.Was = x.S.Name; kept = now; Saved = true; Check(); return true;
    }
    public bool Saved { get; private set; }
}
