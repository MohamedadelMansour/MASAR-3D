using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
using APoint = Avalonia.Point;
namespace Masar.App;

/// <summary>Typical section editor: strips of each side with their pavement layers, side slopes and a picture that follows every change.</summary>
public sealed class AssemblyWindow : Window
{
    sealed class Picture : Control
    {
        public Assembly? M; static readonly string[] Hues = { "#565D66", "#8A7A62", "#B79C6C", "#7D8F6A", "#9A7F8F", "#6F8C9C" };
        public override void Render(DrawingContext c)
        {
            c.FillRectangle(Ui.Bg, new(Bounds.Size)); if (M == null) return; var pts = new List<(double X, double Z)>[2]; var lay = new List<(string M, APoint[] P)>(); var lbl = new List<(double X, double Z, string T)>(); double lo = 0, hi = 0, w = 1;
            for (int s = 0; s < 2; s++)
            {
                double d = s == 0 ? 1 : -1, x = 0, z = 0; var t = pts[s] = new() { (0, 0) }; foreach (var p in M.Parts(s == 0))
                {
                    if (p.Step != 0) { z += p.Step; t.Add((d * x, z)); } double x1 = x + p.W, z1 = z + p.W * p.Slope / 100, k = 0; foreach (var l in p.Layers) { lay.Add((l.Material, new APoint[] { new(d * x, z - k), new(d * x1, z1 - k), new(d * x1, z1 - k - l.T), new(d * x, z - k - l.T) })); k += l.T; }
                    t.Add((d * x1, z1)); lbl.Add((d * (x + x1) / 2, Math.Max(z, z1), p.Name)); (x, z) = (x1, z1); lo = Math.Min(lo, z - k); hi = Math.Max(hi, z);
                }
                double run = Math.Max(1, x * .25); t.Add((d * (x + run), z - run / M.FillSlope)); lo = Math.Min(lo, z - run / M.FillSlope); w = Math.Max(w, x + run);
            }
            double kx = (Bounds.Width - 30) / (2 * w), kz = Math.Min(kx * 6, (Bounds.Height - 60) / Math.Max(.2, hi - lo)); kz = Math.Max(kz, kx * .5); APoint S(double x, double z) => new(Bounds.Width / 2 + x * kx, 34 + (hi - z) * kz); var names = lay.Select(l => l.M).Distinct().ToList();
            foreach (var (m, p) in lay) { var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(S(p[0].X, p[0].Y), true); for (int i = 1; i < 4; i++) o.LineTo(S(p[i].X, p[i].Y)); o.EndFigure(true); } c.DrawGeometry(PlanView.Br(Hues[names.IndexOf(m) % Hues.Length]), new Pen(Ui.Line), g); }
            foreach (var t in pts) for (int i = 0; i + 1 < t.Count; i++) c.DrawLine(new Pen(PlanView.Br(i == t.Count - 2 ? "#5BD18B" : "#FF6B6B"), 2), S(t[i].X, t[i].Z), S(t[i + 1].X, t[i + 1].Z));
            c.DrawLine(new Pen(PlanView.Br("#56616F"), 1, DashStyle.Dash), new(Bounds.Width / 2, 4), new(Bounds.Width / 2, Bounds.Height)); double used = double.MinValue; foreach (var (x, z, t) in lbl.OrderBy(l => l.X)) { var f = Ui.Ft(t, 11, Brushes.White); var q = S(x, z); double l = q.X - f.Width / 2; bool low = l < used + 4; c.DrawText(f, new(l, q.Y - (low ? 30 : 17))); if (!low) used = l + f.Width; }
            double lx = 8; for (int i = 0; i < names.Count; i++) { c.FillRectangle(PlanView.Br(Hues[i % Hues.Length]), new(lx, Bounds.Height - 16, 10, 10)); var f = Ui.Ft(names[i], 11, Ui.Dim); c.DrawText(f, new(lx + 14, Bounds.Height - 18)); lx += f.Width + 28; } var e = Ui.Ft($"vertical ×{Ui.N(kz / kx, 1)}", 10.5, Ui.Dim); c.DrawText(e, new(Bounds.Width - e.Width - 8, Bounds.Height - 18));
        }
    }
    sealed class Row { public TextBox Name = null!, W = null!, Slope = null!, Step = null!, Layers = null!; public ComboBox Level = null!; public CheckBox Super = null!; public ComboBox Target = null!; }
    readonly List<Row>[] rows = { new(), new() }; readonly StackPanel[] body = { new() { Spacing = 2 }, new() { Spacing = 2 } }; readonly Picture pic = new() { Height = 190 }; readonly TextBlock err = Ui.Txt("", Ui.Warn); readonly CheckBox same = new() { Content = "Left side the same as the right", FontSize = 12 };
    readonly TextBox[] num; readonly Button ok; readonly OffsetLine[] lines; Assembly start; Assembly? result; bool ready; const string None = "-", OnGround = "Ground"; readonly string[] levels;
    const string Cols = "110,60,60,60,50,120,150,*,26";
    static readonly (string Label, Func<Assembly, double> Get, Func<Assembly, double, Assembly> Set)[] Nums = {
        ("Cut slope (H:1V)", a => a.CutSlope, (a, v) => a with { CutSlope = v }), ("Ditch depth", a => a.DitchDepth, (a, v) => a with { DitchDepth = v }), ("Cut berm every", a => a.CutBenchH, (a, v) => a with { CutBenchH = v }), ("Cut berm width", a => a.CutBenchW, (a, v) => a with { CutBenchW = v }), ("Maximum reach", a => a.MaxReach, (a, v) => a with { MaxReach = v }),
        ("Fill slope (H:1V)", a => a.FillSlope, (a, v) => a with { FillSlope = v }), ("Ditch width", a => a.DitchWidth, (a, v) => a with { DitchWidth = v }), ("Fill berm every", a => a.FillBenchH, (a, v) => a with { FillBenchH = v }), ("Fill berm width", a => a.FillBenchW, (a, v) => a with { FillBenchW = v }) };

    public static async Task<Assembly?> Edit(Window owner, string name, Assembly m, OffsetLine[] lines, IEnumerable<string> levels) { var w = new AssemblyWindow(name, m, lines, levels); await w.ShowDialog(owner); return w.result; }
    /// <summary>Levels are stored as "surface:NAME", "surface:" for the ground, and "profile:NAME".</summary>
    static string Shown(string? l) => l == null ? None : l == "surface:" ? OnGround : l.StartsWith("surface:") ? "Surface: " + l[8..] : "Profile: " + l[8..];
    static string? Stored(string? t) => t == null || t == None ? null : t == OnGround ? "surface:" : t.StartsWith("Surface: ") ? "surface:" + t[9..] : "profile:" + t[9..];
    AssemblyWindow(string name, Assembly m, OffsetLine[] off, IEnumerable<string> lev)
    {
        start = m; lines = off; levels = lev.Select(Shown).ToArray(); Title = "Typical section: " + name; Width = 1040; SizeToContent = SizeToContent.Height; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Panel; num = Nums.Select(n => Box(Ui.N(n.Get(m), 4))).ToArray();
        var r = m.Parts(true); var l = m.Parts(false); same.IsChecked = Text(r) == Text(l.Select(p => p with { Target = Other(p.Target) })); foreach (var p in r) Add(0, p); foreach (var p in l) Add(1, p);
        var g = new Grid { ColumnDefinitions = new("*,*,*,*,*"), RowDefinitions = new("Auto,Auto") }; for (int i = 0; i < num.Length; i++) { var f = new StackPanel { Margin = new(0, 0, 10, 4), Children = { Ui.Txt(Nums[i].Label, Ui.Dim, 11), num[i] } }; Grid.SetRow(f, i / 5); Grid.SetColumn(f, i % 5); g.Children.Add(f); }
        ok = Ui.Btn("OK", () => { result = Read(); if (result != null) Close(); }); ok.IsDefault = true; var no = Ui.Btn("Cancel", Close); no.IsCancel = true; var left = Side(1); same.IsCheckedChanged += (_, _) => { if (same.IsChecked != true && ready) { rows[1].Clear(); body[1].Children.Clear(); foreach (var p in Try(0) ?? Array.Empty<Part>()) Add(1, p with { Target = Other(p.Target) }); } left.IsVisible = same.IsChecked != true; Check(); }; left.IsVisible = same.IsChecked != true;
        MaxHeight = 840; Content = new ScrollViewer { Content = new Border { Padding = new(14), Child = Ui.Col(pic, Side(0), same, left, Ui.Head("Side slopes, ditch and berms (m)"), g, Ui.Txt("Strips run from the centre outwards. Slope: + rises outwards. Step: rise at the inner edge, for kerbs. Follows: the outer edge keeps to an offset line, so widenings count in the volumes. Level: the outer edge meets a surface or a design profile, and the slope follows from that. Layers from the top down, for example: Asphalt 0.05; Base 0.2", Ui.Dim, 11), err, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } }) } };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter && rows.SelectMany(r => r).SelectMany(r => new[] { r.Target, r.Level }).Any(c => c is { IsDropDownOpen: false, IsKeyboardFocusWithin: true })) { e.Handled = true; if (ok.IsEnabled) { result = Read(); Close(); } } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ready = true; Check(); Opened += (_, _) => rows[0].FirstOrDefault()?.Name.Focus();
    }
    string? Other(string? t) => t == null || lines.FirstOrDefault(o => o.Name == t) is not { } a ? null : lines.FirstOrDefault(o => Math.Abs(o.Off + a.Off) < 1e-6)?.Name;
    static string Text(IEnumerable<Part> p) => string.Join("|", p.Select(x => $"{x.Name},{x.W},{x.Slope},{x.Step},{x.Super},{x.Target},{x.Level},{Lay(x.Layers)}"));
    static string Lay(PaveLayer[] l) => string.Join("; ", l.Select(x => $"{x.Material} {Ui.N(x.T)}"));
    TextBox Box(string s) { var b = new TextBox { Text = s, FontSize = 12, MinHeight = 24, MinWidth = 0, Padding = new(5, 2), Margin = new(0, 0, 3, 0) }; b.TextChanged += (_, _) => Check(); return b; }
    StackPanel Side(int s)
    {
        var h = new Grid { ColumnDefinitions = new(Cols) }; string[] t = { "Strip", "Width", "Slope %", "Step", "Super", "Follows", "Level", "Layers" }; for (int i = 0; i < t.Length; i++) { var x = Ui.Txt(t[i], Ui.Dim, 11); Grid.SetColumn(x, i); h.Children.Add(x); }
        return Ui.Col(Ui.Head(s == 0 ? "Right side" : "Left side"), h, body[s], Ui.Row(Ui.Btn("Add strip", () => { Add(s, new("Strip", 1, -2)); Check(); }), Ui.Btn("Add kerb", () => { Add(s, new("Kerb", .15, 0) { Step = .15 }); Check(); }), Ui.Btn("Add sidewalk", () => { Add(s, new("Sidewalk", 2, 2)); Check(); })));
    }
    void Add(int s, Part p)
    {
        var o = lines.Where(x => x.Off > 0 == (s == 0)).Select(x => x.Name).Distinct().Prepend(None).ToList(); if (p.Target != null && !o.Contains(p.Target)) o.Add(p.Target); var r = new Row { Name = Box(p.Name), W = Box(Ui.N(p.W, 4)), Slope = Box(Ui.N(p.Slope)), Step = Box(Ui.N(p.Step)), Layers = Box(Lay(p.Layers)), Super = new() { IsChecked = p.Super, HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0 }, Target = new() { ItemsSource = o, SelectedItem = p.Target ?? None, FontSize = 12, MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(0, 0, 3, 0) } };
        var lv = levels.Prepend(OnGround).Prepend(None).ToList(); if (!lv.Contains(Shown(p.Level))) lv.Add(Shown(p.Level)); r.Level = new() { ItemsSource = lv, SelectedItem = Shown(p.Level), FontSize = 12, MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(0, 0, 3, 0) }; r.Level.SelectionChanged += (_, _) => Check();
        r.Super.IsCheckedChanged += (_, _) => Check(); r.Target.SelectionChanged += (_, _) => Check(); var g = new Grid { ColumnDefinitions = new(Cols) }; var x = new Button { Content = "×", Background = Brushes.Transparent, Padding = new(6, 0) }; int i = 0; foreach (var c in new Control[] { r.Name, r.W, r.Slope, r.Step, r.Super, r.Target, r.Level, r.Layers, x }) { Grid.SetColumn(c, i++); g.Children.Add(c); }
        x.Click += (_, _) => { rows[s].Remove(r); body[s].Children.Remove(g); Check(); }; rows[s].Add(r); body[s].Children.Add(g);
    }
    Part[]? Try(int s)
    {
        var o = new List<Part>(); foreach (var r in rows[s])
        {
            var n = (r.Name.Text ?? "").Trim(); if (n == "") { err.Text = "Every strip needs a name."; return null; } if (!Ui.Num(r.W.Text, out var w) || w < 0 || !Ui.Num(r.Slope.Text, out var sl) || !Ui.Num(r.Step.Text, out var st)) { err.Text = $"{n}: width, slope and step must be numbers."; return null; }
            var l = new List<PaveLayer>(); foreach (var q in (r.Layers.Text ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) { int k = q.LastIndexOf(' '); if (k < 1 || !Ui.Num(q[(k + 1)..], out var d) || d <= 0) { err.Text = $"{n}: \"{q}\" is not a layer. Write a name, a space and the thickness in metres."; return null; } l.Add(new(q[..k].Trim(), d)); }
            o.Add(new(n, w, sl) { Step = st, Super = r.Super.IsChecked == true, Target = r.Target.SelectedItem as string is { } t && t != None ? t : null, Level = Stored(r.Level.SelectedItem as string), Layers = l.ToArray() });
        }
        return o.ToArray();
    }
    Assembly? Read()
    {
        err.Text = ""; if (Try(0) is not { } r) return null; var l = same.IsChecked == true ? r.Select(p => p with { Target = Other(p.Target) }).ToArray() : Try(1); if (l == null) return null; var m = start with { Right = r, Left = l }; for (int i = 0; i < num.Length; i++) { if (!Ui.Num(num[i].Text, out var v)) { err.Text = $"{Nums[i].Label}: enter a number."; return null; } m = Nums[i].Set(m, v); } if (m.Error() is { } e) { err.Text = e; return null; } return m;
    }
    void Check() { if (!ready) return; var m = Read(); ok.IsEnabled = m != null; if (m == null) return; pic.M = m; pic.InvalidateVisual(); }
}
