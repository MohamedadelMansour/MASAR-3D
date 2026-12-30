using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>One box of the dynamic input: Typed = held by the user, Active = being typed.</summary>
public sealed record DynBox(string Label, string Text, bool Typed, bool Active);
public sealed record DynTip(string Prompt, List<DynBox> Boxes, bool Options);

public sealed partial class CommandLine
{
    /// <summary>Dynamic input (F12), and whether x,y then counts from the last point (AutoCAD's DYNPICOORDS 0).</summary>
    public bool Dyn = Prefs.Get("DYN", "On") == "On", DynRel = Prefs.Get("DYNPICOORDS", "Relative") == "Relative";
    public Dictionary<string, string> Tips { get; } = new() { ["UNDO"] = "Undo the last change or view turn", ["REDO"] = "Redo", ["PPROJ"] = "Project points onto one line", ["QUIT"] = "Close the program", ["SELECT"] = "Select objects", ["SELECTSIMILAR"] = "Select everything like the selected objects", ["PGEDIT"] = "Edit a point group", ["PGSELECT"] = "Select the points of a group", ["PICKDRAG"] = "Lasso or rectangle when dragging", ["OSNAP"] = "Choose object snaps", ["DYNPICOORDS"] = "Typed x,y: relative or absolute", ["NEW"] = "New project", ["SAVE"] = "Save the project", ["SAVEAS"] = "Save under another name", ["OPEN"] = "Open a project or drawing", ["DEMO"] = "Sample site and road" };
    public IEnumerable<Suggest.Item> Commands => names.Select(n => new Suggest.Item(n.Key, n.Value));
    readonly Dictionary<string, string[]> names = new();
    /// <summary>Options of the current prompt.</summary>
    public IReadOnlyList<string> Keys => req?.Keys ?? Array.Empty<string>();
    public bool Has(string name) => table.ContainsKey(Ar.Cmd(name.Trim()).ToUpperInvariant());
    public bool PointAsked => req is { Select: false, Text: false };

    static double Deg(double rad) => Geo.Norm(rad) * 180 / Math.PI;
    Typed? Now(string s) => req is { Select: false, Text: false } r && !r.Num ? Typed.Read(s, r.Base is { } b ? view.ToUcs(b).P() : null, Dyn, DynRel) : null;
    /// <summary>The cursor, held to the distance, angle or coordinates typed so far. Null when nothing holds it.</summary>
    public Vtx? Hold(Vtx c, string s)
    {
        if (!Dyn || req is not { } r) return null; if (Now(s) is { Open: false } t) return view.FromUcs(t.Place(view.ToUcs(c)));
        if (!r.Num || r.Base is not { } b || !Ui.Num(s, out var n)) return null; var d = c.P() - b.P(); if (d.Len() == 0) d = new(1, 0);
        return Vtx.Of(r.Angle ? b.P() + Pt.Polar(n * Math.PI / 180, d.Len()) : b.P() + d * (n / d.Len()));
    }
    /// <summary>What Tab does to the typed text: on to the second value. Null = nothing to add.</summary>
    public string? NextField(string s)
    {
        if (!PointAsked || req!.Num || s.Contains('<') || s.Contains(',')) return null; if (s.Trim(' ', '@', '#').Length > 0 && Now(s) == null) return null; return s + (req.Base != null && !s.StartsWith('#') ? "<" : ",");
    }
    /// <summary>What to show beside the cursor.</summary>
    public DynTip? Tip(string prompt, string s, int caret)
    {
        if (!Dyn || !running || req is not { } r) return null; var b = new List<DynBox>(); int cut = prompt.LastIndexOf(" ["); var p = (cut > 0 ? prompt[..cut] : prompt).TrimEnd(':', ' '); var c = view.Cursor; string F(double v) => v.ToString("0.000", Geo.Inv);
        if (r.Select || r.Text || r.Num && r.Base == null) { if (s.Length > 0) b.Add(new("", s, true, true)); }
        else if (r.Num)
        {
            var d = c.P() - r.Base!.Value.P(); b.Add(new("", s.Length > 0 ? s : r.Angle ? Deg(d.Angle()).ToString("0.00", Geo.Inv) + "°" : F(d.Len()), s.Length > 0, true));
        }
        else if (s.Length > 0 && Now(s) == null) b.Add(new("", s, true, true)); // an option, or not valid
        else
        {
            var t = Now(s); bool polar = t?.Polar ?? r.Base != null; c = view.ToUcs(c); var o = t == null ? polar ? view.ToUcs(r.Base!.Value).P() : new Pt(0, 0) : t.Value.From ?? new Pt(0, 0); var d = c.P() - o; var raw = s.Trim().TrimStart('@', '#').Split('<', ','); int at = s[..Math.Clamp(caret, 0, s.Length)].Count(x => x is '<' or ',');
            string Raw(int i, double v, string unit = "") => i < raw.Length && raw[i].Length > 0 ? raw[i] : (unit == "" ? F(v) : v.ToString("0.00", Geo.Inv) + unit); bool Set(int i) => i < raw.Length && raw[i].Length > 0;
            if (polar) { b.Add(new("D", Raw(0, d.Len()), Set(0), at == 0)); b.Add(new("<", Raw(1, Deg(d.Angle()), "°"), Set(1), at == 1)); }
            else { bool rel = t?.From != null; b.Add(new(rel ? "dE" : "E", Raw(0, d.X), Set(0), at == 0)); b.Add(new(rel ? "dN" : "N", Raw(1, d.Y), Set(1), at == 1)); if (raw.Length > 2) b.Add(new("Z", raw[2], true, at == 2)); }
        }
        return new(p, b, r.Keys.Length > 0);
    }
    void Dynamics()
    {
        Add("DYNPICOORDS", "", async () =>
        {
            var r = await Get($"With dynamic input, x,y for the next point counts from the last point (Relative) or from 0,0 (Absolute) <{(DynRel ? "Relative" : "Absolute")}>", keys: new[] { "Relative", "Absolute" }); if (r.Key == null) return; DynRel = r.Key == "Relative"; Prefs.Set("DYNPICOORDS", r.Key);
            Say(DynRel ? "x,y counts from the last point. Type #x,y for absolute coordinates." : "x,y is absolute. Type @x,y to count from the last point.");
        });
    }
}

/// <summary>List of commands or options under the text being typed. It never takes the keyboard focus.</summary>
public sealed class SuggestList : Border
{
    const int Rows = 10; readonly TextBlock head = Ui.Txt("", Brushes.White, 13), more = Ui.Txt("", Ui.Dim, 10.5); readonly Border headBox; readonly StackPanel rows = new();
    List<(string Value, string Text, string Tip)> items = new(); int first, sure;
    public event Action<string>? Chosen;
    public int Index { get; private set; } = -1;
    /// <summary>The user moved in the list, so Enter means the marked row whatever was typed.</summary>
    public bool Moved { get; private set; }
    public bool Any => IsVisible && items.Count > 0;
    public SuggestList()
    {
        IsVisible = false; Background = Ui.Panel; BorderBrush = Ui.Line; BorderThickness = new(1); CornerRadius = new(3); MinWidth = 250; HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top; BoxShadow = BoxShadows.Parse("0 3 10 0 #80000000");
        headBox = new() { Child = head, Padding = new(8, 4), Background = Ui.Bg, BorderBrush = Ui.Accent, BorderThickness = new(1) }; more.Margin = new(8, 1, 8, 3); Child = new StackPanel { Children = { headBox, rows, more } };
        PointerPressed += (_, e) => e.Handled = true; PointerWheelChanged += (_, e) => { first = Math.Clamp(first - Math.Sign(e.Delta.Y), 0, Math.Max(0, items.Count - Rows)); Fill(); e.Handled = true; };
    }
    /// <summary>title: the typed text when the list stands beside the cursor. mark: rows Enter may take without moving in the list.</summary>
    public void Show(List<(string, string, string)> list, string? title, int mark, bool moved = false)
    {
        items = list; first = 0; sure = mark; Index = mark > 0 ? 0 : -1; Moved = moved; head.Text = title; headBox.IsVisible = title != null; IsVisible = items.Count > 0 || title != null; Fill();
    }
    public void Hide() { IsVisible = false; items = new(); Moved = false; Index = -1; }
    public void Step(int d) { if (items.Count == 0) return; Index = Index < 0 ? d > 0 ? 0 : items.Count - 1 : (Index + d + items.Count) % items.Count; Moved = true; first = Math.Clamp(first, Math.Max(0, Index - Rows + 1), Index); Fill(); }
    public string? Current => Index >= 0 && Index < items.Count && (Moved || Index < sure) ? items[Index].Value : null;
    void Fill()
    {
        rows.Children.Clear(); more.IsVisible = items.Count > Rows; more.Text = $"{first + 1}-{Math.Min(items.Count, first + Rows)} of {items.Count}";
        for (int i = first; i < Math.Min(items.Count, first + Rows); i++)
        {
            var (value, text, tip) = items[i]; var g = new DockPanel(); var a = Ui.Txt(text, null, 12.5); a.TextWrapping = TextWrapping.NoWrap; var b = Ui.Txt(tip, i == Index ? Brushes.White : Ui.Dim, 11); b.TextWrapping = TextWrapping.NoWrap; b.Margin = new(16, 0, 0, 0); g.Children.Add(a); g.Children.Add(b);
            var r = new Border { Child = g, Padding = new(8, 3), Background = i == Index ? Ui.Accent : Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) }; if (i != Index) { r.PointerEntered += (_, _) => r.Background = Ui.Line; r.PointerExited += (_, _) => r.Background = Brushes.Transparent; }
            r.PointerPressed += (_, e) => { e.Handled = true; Chosen?.Invoke(value); }; rows.Children.Add(r);
        }
    }
}

public sealed partial class MainWindow
{
    readonly SuggestList suggest = new(); Avalonia.Controls.Primitives.ToggleButton dynBtn = null!; Point? anchor;
    string TypedText => input.Text ?? "";
    /// <summary>Called on every change of the typed text.</summary>
    void TextTyped()
    {
        plan.Retrack(); var s = TypedText; if (string.IsNullOrWhiteSpace(s)) { suggest.Hide(); anchor = null; return; }
        if (cmd.Busy)
        {
            var k = cmd.Keys.Where(x => x.StartsWith(s.Trim(), StringComparison.OrdinalIgnoreCase)).Concat(Ar.Keys(cmd.Keys, s)).ToList(); if (k.Count == 0) suggest.Hide(); else { suggest.Show(k.Select(x => (x, x, "")).ToList(), null, 1); Put(); } return;
        }
        var (hits, sure) = Ar.On ? Ar.Find(cmd.Commands, s) : Suggest.Find(cmd.Commands, s); if (anchor == null && !suggest.IsVisible) anchor = AtCursor(); suggest.Show(hits.Select(i => (i.Name, i.Name + (i.Alias.Length > 0 ? $" ({string.Join(", ", i.Alias)})" : ""), cmd.Tips.GetValueOrDefault(Ar.Cmd(i.Name), ""))).ToList(), anchor != null ? s : null, sure); Put();
    }
    Point? AtCursor() => cmd.Dyn && plan.Hovering is { } m && plan.IsEffectivelyVisible ? plan.TranslatePoint(m, layer) : null;
    /// <summary>Beside the cursor with dynamic input, otherwise above the command line.</summary>
    void Put()
    {
        suggest.Measure(Size.Infinity); var z = suggest.DesiredSize; double w = layer.Bounds.Width, h = layer.Bounds.Height; if (cmd.Busy) anchor = AtCursor();
        if (anchor is { } a) { double y = a.Y + (cmd.Busy ? 78 : 16); if (y + z.Height > h) y = a.Y - z.Height - 12; suggest.Margin = new(Math.Clamp(a.X + 16, 0, Math.Max(0, w - z.Width)), Math.Max(0, y), 0, 0); }
        else if (input.TranslatePoint(new(0, 0), layer) is { } p) suggest.Margin = new(Ar.On ? p.X + input.Bounds.Width - z.Width : p.X, Math.Max(0, p.Y - z.Height - 2), 0, 0);
    }
    void Chose(string v) { input.Text = ""; suggest.Hide(); input.Focus(); cmd.Submit(v); }
    /// <summary>Keys that belong to the list or to the dynamic input; true when used.</summary>
    bool DynKey(KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.Up && suggest.Any) { suggest.Step(e.Key == Key.Down ? 1 : -1); return true; }
        if (e.Key == Key.Down && TypedText == "" && cmd.Busy && cmd.Keys.Count > 0) { suggest.Show(cmd.Keys.Select(x => (x, x, "")).ToList(), null, 1, true); Put(); return true; }
        if (e.Key != Key.Tab) return false; int back = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1; if (suggest.Any) { suggest.Step(back); return true; } if (!cmd.Dyn || !cmd.PointAsked) return false;
        var s = TypedText; if (cmd.NextField(s) is { } n) { input.Text = n; input.CaretIndex = n.Length; return true; }
        int i = s.IndexOfAny(new[] { '<', ',' }); if (i < 0) return true; bool first = input.CaretIndex > i; int from = first ? s.StartsWith('@') || s.StartsWith('#') ? 1 : 0 : i + 1, to = first ? i : s.Length; input.CaretIndex = to; input.SelectionStart = from; input.SelectionEnd = to; plan.Refresh(); return true;
    }
    /// <summary>What Enter runs: the marked row, an exact name, or the first name that starts with the text.</summary>
    string Entered(string s) => suggest.Any && suggest.Current is { } c && (suggest.Moved || !cmd.Busy && !cmd.Has(s)) ? c : s;
}
