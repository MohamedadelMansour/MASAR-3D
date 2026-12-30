using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>Font, size and weight of every kind of text in one list. Only what is changed here is written; the rest stays as it is.</summary>
public sealed class LabelWindow : Window
{
    const string Own = "(program font)", Many = "*varies*";
    sealed class Row { public TextLooks.Kind K = null!; public string Font = "", Weight = "", Size = "", Seen = ""; public bool? Italic; public ComboBox F = null!, W = null!; public TextBox S = null!; public CheckBox I = null!; public Border Box = null!; public string? Hint; }
    readonly Doc doc; readonly List<Row> rows = new(); readonly TextBlock err = Ui.Txt("", Ui.Warn), about = Ui.Txt("", Ui.Dim, 11); readonly Sample show = new() { Height = 92, ClipToBounds = true }; readonly Button ok, use; readonly List<string> fonts; Row? at; bool filling;
    public string Told { get; private set; } = "";

    /// <summary>Every font that can be used: installed families, then .shx files and font files that are not installed.</summary>
    public static List<string> Names(Project p)
    {
        var fam = FontManager.Current.SystemFonts.Select(f => f.Name).Where(n => !n.Contains('|')).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase); var used = p.Entities.Concat(p.LabelStyles.SelectMany(s => s.Lines.Select(l => l.Font).Append(s.Font)).Select(f => (Entity)new TextEnt(default, 1, 0, "") { Font = f })).Select(e => Show(FontSpec.Of(TextLooks.FontOf(e)).Name)).Where(n => n != Own);
        return new[] { Own }.Concat(used.Concat(fam).Concat(Fonts.Index().Where(f => f.Key.EndsWith(".shx") || f.Value.StartsWith(Fonts.Own, StringComparison.Ordinal)).Select(f => f.Key).OrderBy(n => n)).Distinct(StringComparer.OrdinalIgnoreCase)).ToList();
    }
    /// <summary>A font as the person sees it, and back.</summary>
    public static string Show(string name) => name == "" ? Own : name.TrimStart('*');
    public static string Spec(string shown) => shown == Own ? "" : Fonts.Usable(shown.Split(',')[0]) ? shown : "*" + shown;

    public LabelWindow(Doc d, string? kind = null)
    {
        doc = d; fonts = Names(d.P); Title = "Label properties"; Width = 860; SizeToContent = SizeToContent.Height; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Panel;
        const string cols = "230,*,74,110,64"; Control Line(params Control[] c) { var g = new Grid { ColumnDefinitions = new(cols) }; for (int i = 0; i < c.Length; i++) { Grid.SetColumn(c[i], i); if (i > 0) c[i].Margin = new(8, 0, 0, 0); g.Children.Add(c[i]); } return g; }
        var list = new StackPanel { Spacing = 1 }; rows.Add(new() { K = new("", "All of them", 0) }); foreach (var k in TextLooks.Kinds) rows.Add(Now(k));
        foreach (var r in rows)
        {
            var all = r.K.Id == ""; r.F = new() { FontSize = 12, MinHeight = 25, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = all ? "Choose a font for all" : null, MaxDropDownHeight = 320 }; r.W = new() { FontSize = 12, MinHeight = 25, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = all ? "for all" : null }; r.S = new() { FontSize = 12, MinHeight = 25, Padding = new(6, 3), Watermark = all ? "for all" : r.Hint }; r.I = new() { IsThreeState = all || r.Italic == null, MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Center };
            r.Box = new Border { Padding = new(6, 1), Child = Line(Ui.Txt(r.K.Name, all ? Ui.Accent : null, 12, all), r.F, r.S, r.W, r.I), Background = Brushes.Transparent }; r.Box.PointerPressed += (_, _) => Go(r); foreach (var c in new Control[] { r.F, r.S, r.W, r.I }) c.GotFocus += (_, _) => Go(r); list.Children.Add(r.Box); Fill(r);
            r.F.SelectionChanged += (_, _) => { if (!filling && r.F.SelectedItem is string s) { if (all) foreach (var q in rows.Skip(1)) { filling = true; Pick(q.F, fonts, s); filling = false; } Go(r); } };
            r.W.SelectionChanged += (_, _) => { if (!filling && r.W.SelectedItem is string s) { if (all) foreach (var q in rows.Skip(1)) { filling = true; Pick(q.W, FontSpec.Weights, s); filling = false; } Go(r); } };
            r.S.TextChanged += (_, _) => { if ((r.S.Text ?? "") == r.Seen) return; r.Seen = r.S.Text ?? ""; if (all) foreach (var q in rows.Skip(1).Where(q => q.K.Id != TextLooks.Panels)) Size(q, r.Seen); Go(r); }; // this event comes after the change, so a flag cannot tell who made it
            r.I.IsCheckedChanged += (_, _) => { if (filling || r.I.IsChecked is not { } on) return; if (all) { filling = true; foreach (var q in rows.Skip(1)) q.I.IsChecked = on; filling = false; } Go(r); };
        }
        ok = Ui.Btn("OK", () => { if (Save()) Close(); }); ok.IsDefault = true; use = Ui.Btn("Apply", () => { if (Save()) Again(); }, "Change the drawing and keep this window open"); var no = Ui.Btn("Close", Close); no.IsCancel = true;
        var foot = new Grid { ColumnDefinitions = new("Auto,*,Auto") }; var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, use, no } }; Grid.SetColumn(right, 2); foot.Children.Add(Ui.Btn("Usual look for this kind", () => { if (at != null) Usual(at); }, "Program font, normal weight and the usual size; on the first line: for all")); foot.Children.Add(right);
        Content = new Border { Padding = new(14), Child = Ui.Col(new Border { Padding = new(6, 0, 20, 0), Child = Line(Ui.Txt("Texts", Ui.Dim, 11), Ui.Txt("Font", Ui.Dim, 11), Ui.Txt("Size (mm)", Ui.Dim, 11), Ui.Txt("Thickness", Ui.Dim, 11), Ui.Txt("Italic", Ui.Dim, 11)) }, new ScrollViewer { Content = new Border { Child = list, Padding = new(0, 0, 14, 0) }, MaxHeight = 440 }, new Border { Child = show, BorderBrush = Ui.Line, BorderThickness = new(1) }, about, err, foot) };
        Go(rows.FirstOrDefault(r => r.K.Id == kind) ?? rows[0]); Opened += (_, _) => at?.Box.BringIntoView();
    }

    static string Mm(double v) => Ui.N(v, 4);
    /// <summary>What a kind looks like now; objects that differ among themselves show as such.</summary>
    Row Now(TextLooks.Kind k)
    {
        var look = TextLooks.Of(doc.P, k.Id); var f = new List<string?>(); var s = new List<string>(); string Hint = k.Usual > 0 ? "" : "usual";
        if (k.Id == TextLooks.Points) { f.AddRange(doc.P.LabelStyles.Select(x => x.Font)); f.AddRange(doc.P.LabelStyles.SelectMany(x => x.Lines).Select(l => l.Font).Where(x => x != null)); s.AddRange(doc.P.LabelStyles.SelectMany(x => x.Lines).Select(l => Mm(l.Height))); }
        else
        {
            f.Add(look.Font); foreach (var e in doc.P.Entities.Concat(doc.P.Layouts.SelectMany(l => l.Notes)).Where(e => e.Link == null && e is not GroupEnt && TextLooks.OfEntity(e) == k.Id)) f.Add(TextLooks.FontOf(e));
            if (k.Usual > 0) s.Add(Mm(TextLooks.Mm(doc.P, k.Id))); else if (look.Mm is { } m) s.Add(Mm(m));
        }
        var q = f.Distinct().Select(FontSpec.Of).ToList(); string One(IEnumerable<string> v) { var d = v.Distinct().ToList(); return d.Count == 1 ? d[0] : Many; } var i = q.Select(x => x.Italic).Distinct().ToList();
        if (s.Distinct().Count() > 1) Hint = "varies"; return new() { K = k, Font = One(q.Select(x => Show(x.Name))), Weight = One(q.Select(x => FontSpec.Weights[x.Weight])), Italic = i.Count == 1 ? i[0] : null, Size = s.Distinct().Count() == 1 ? s[0] : "", Hint = Hint };
    }
    static void Pick(ComboBox c, IEnumerable<string> all, string v) { var l = c.ItemsSource as List<string>; if (l == null || !l.Contains(v)) { l = all.ToList(); if (v != "" && !l.Contains(v)) l.Insert(0, v); c.ItemsSource = l; } c.SelectedItem = v == "" ? null : v; }
    static void Size(Row r, string v) { r.Seen = v; r.S.Text = v; }
    void Fill(Row r) { filling = true; Pick(r.F, fonts, r.Font); Pick(r.W, FontSpec.Weights, r.Weight); Size(r, r.Size); r.I.IsChecked = r.Italic; filling = false; }
    void Again() { var id = at?.K.Id; for (int i = 0; i < rows.Count; i++) { var r = rows[i]; if (r.K.Id != "") { var n = Now(r.K); (r.Font, r.Weight, r.Size, r.Italic) = (n.Font, n.Weight, n.Size, n.Italic); r.S.Watermark = n.Hint; } Fill(r); } Go(rows.First(r => r.K.Id == id)); }
    void Usual(Row r)
    {
        foreach (var q in r.K.Id == "" ? rows.Skip(1) : new[] { r }) { filling = true; Pick(q.F, fonts, Own); Pick(q.W, FontSpec.Weights, FontSpec.Weights[0]); q.I.IsChecked = false; Size(q, q.K.Usual > 0 ? Mm(q.K.Usual) : ""); filling = false; } Go(r);
    }
    void Go(Row r)
    {
        at = r; foreach (var q in rows) q.Box.Background = q == r ? Brush.Parse("#2B3440") : Brushes.Transparent; string? why = null; try { Changes(); } catch (InvalidDataException e) { why = e.Message; } err.Text = why ?? ""; if (ok != null) ok.IsEnabled = use.IsEnabled = why == null;
        var w = Array.IndexOf(FontSpec.Weights, r.W.SelectedItem as string); var name = r.F.SelectedItem as string; show.Font = new FontSpec(name is null or Many ? "" : Spec(name), Math.Max(0, w), r.I.IsChecked == true).Text(); show.Mm = Ui.Num(r.S.Text, out var h) && h > 0 && h < 100 ? h : 0; show.Pixels = r.K.Id == TextLooks.Panels; show.InvalidateVisual();
        about.Text = r.K.Id switch
        {
            "" => "What is chosen on this line goes to every line below. Each line can also be changed by itself.", TextLooks.Text => "Changes every text of the drawing and the sheets, also imported ones, and is used for new texts. An empty size leaves each text its own height.", TextLooks.Dims or TextLooks.Parcels => "Changes the existing ones and is used for new ones. An empty size leaves each its own height.",
            TextLooks.Points => "Goes to all point label styles. POINTLABELSTYLE changes one style by itself.", TextLooks.Contours => "Size 0 hides the contour labels.", TextLooks.Networks => "With a size, the labels follow the drawing scale; empty: 1.5 m, as before.", TextLooks.Title => "Size of the values in the title block; its other texts change with it. From 1 to 3 mm, so that they fit.", TextLooks.Panels => "Only on the screen, in pixels.", TextLooks.RoadName => "On the screen and in printing. Empty: a fixed size on the screen, 3.5 mm on paper.", _ => "Results made from the design are written again in this look. An empty size leaves each its own height."
        } + " To change only some texts, select them and use Properties.";
    }
    List<LookChange> Changes()
    {
        var r = new List<LookChange>(); foreach (var q in rows.Skip(1))
        {
            var f = q.F.SelectedItem as string ?? q.Font; var w = q.W.SelectedItem as string ?? q.Weight; var s = (q.S.Text ?? "").Trim(); double? mm = null;
            if (s != q.Size) { if (s == "") mm = -1; else if (!Ui.Num(s, out var v)) throw new InvalidDataException($"{q.K.Name}, size: " + Ui.NotNum(s)); else if (!(v >= q.K.Lo && v <= q.K.Hi)) throw new InvalidDataException($"{q.K.Name}: a size from {Ui.N(q.K.Lo)} to {Ui.N(q.K.Hi)}."); else mm = v; if (mm == q.K.Usual && q.K.Usual > 0) mm = -1; }
            var c = new LookChange(q.K.Id, f == q.Font || f == Many ? null : Spec(f), w == q.Weight || w == Many ? null : Array.IndexOf(FontSpec.Weights, w), q.I.IsChecked == q.Italic ? null : q.I.IsChecked, mm); if (!c.Empty) r.Add(c);
        }
        return r;
    }
    /// <summary>Heights that commands propose for new texts of a kind.</summary>
    static readonly Dictionary<string, string[]> First = new() { [TextLooks.Labels] = new[] { "SURF_MM" }, [TextLooks.Parcels] = new[] { "PC_MM", "PCL_MM" }, [TextLooks.Dims] = new[] { "DIM_MM" }, [TextLooks.Tables] = new[] { "TB_MM" }, [TextLooks.Profiles] = new[] { "PV_MM", "XV_MM" }, [TextLooks.Text] = new[] { "TEXT_MM" } };
    bool Save()
    {
        try { var c = Changes(); if (c.Count == 0) return true; var old = doc.SetLooks(c); foreach (var x in c) if (x.Mm is > 0 and var v) foreach (var key in First.GetValueOrDefault(x.Kind, Array.Empty<string>())) Prefs.Set(key, v.ToString("R", Geo.Inv)); Told = $"{c.Count} kind(s) of text changed." + (old > 0 ? $" {old} old result(s) get the new look when they are updated (UPDATEALL)." : ""); return true; } catch (InvalidDataException e) { err.Text = e.Message; return false; }
    }

    /// <summary>A line of text as it will look, Latin and Arabic.</summary>
    sealed class Sample : Control
    {
        public string? Font; public double Mm; public bool Pixels;
        public override void Render(DrawingContext c)
        {
            c.FillRectangle(Ui.Bg, new(Bounds.Size)); const string s = "STA 1+250.00   Elev 125.40   منسوب الطريق"; double h = Pixels ? (Mm > 0 ? Mm : 11) / 1.38 : (Mm > 0 ? Mm : 2.5) * 6; h = Math.Clamp(h, 5, 60); double w = Fonts.Width(s, Font) * h; if (w > Bounds.Width - 24) h *= (Bounds.Width - 24) / w;
            Fonts.Draw(c, new TextEnt(default, h, 0, s) { Font = Font }, new(12, Bounds.Height / 2 + h / 2), 1, Brushes.White);
        }
    }
}
