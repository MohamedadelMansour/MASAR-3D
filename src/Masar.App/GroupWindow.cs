using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>Properties of a point group: how its points look, which points belong to it, and the list of them.</summary>
public sealed class GroupWindow : Window
{
    public enum Do { Cancel, Save, Add, Remove }
    public Do Act { get; private set; }
    /// <summary>The group as it stands in the window; valid unless cancelled.</summary>
    public PointGroup? Result { get; private set; }
    public int Tab => tabs.SelectedIndex;
    const string ByLayer = "By layer", All = "All conditions", Any = "Any condition";
    const string Usual = "(as all points)";
    readonly Doc doc; readonly PointGroup? old; PointGroup g; readonly TextBox name, note, nums, desc, layer, z0, z1, notNums, notDesc; readonly ComboBox col, mark, lab, meet; readonly CheckBox show; readonly TabControl tabs; readonly ListBox list = new() { Height = 250, FontSize = 11.5, FontFamily = new(Ar.On ? Ar.Mono : "Consolas, Cascadia Mono, DejaVu Sans Mono, monospace"), SelectionMode = SelectionMode.Multiple, Background = Ui.Bg }; readonly TextBlock sum = Ui.Txt("", Ui.Dim), err = Ui.Txt("", Ui.Warn); readonly Button ok; List<SurveyPoint> members = new(); bool ready;

    public GroupWindow(Doc d, PointGroup? was, PointGroup now, int tab)
    {
        doc = d; old = was; g = now; var u = g.Rule ?? new(); Title = was == null ? "New point group" : "Point group properties"; Width = 640; SizeToContent = SizeToContent.Height; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Ui.Panel;
        TextBox T(string s) { var b = new TextBox { Text = s, FontSize = 12 }; b.TextChanged += (_, _) => Check(); return b; } ComboBox C(string[] o, string v) { var c = new ComboBox { ItemsSource = o, SelectedItem = v, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; c.SelectionChanged += (_, _) => Check(); return c; } string Z(double? z) => z is { } v ? Ui.N(v) : "";
        var pal = MainWindow.Colours; name = T(g.Name); note = T(g.Note ?? ""); col = C(pal.Keys.Prepend(ByLayer).ToArray(), pal.FirstOrDefault(c => c.Value == g.Color).Key ?? ByLayer); mark = C(PtNames(), g.Style ?? Usual); lab = C(LbNames(), g.LabelStyle ?? Usual); show = new() { Content = "Show these points in the drawing", IsChecked = !g.Hidden, FontSize = 12 };
        nums = T(u.Numbers); desc = T(u.Desc); layer = T(u.Layer); z0 = T(Z(u.ZMin)); z1 = T(Z(u.ZMax)); meet = C(new[] { All, Any }, u.Any ? Any : All); notNums = T(u.NotNumbers); notDesc = T(u.NotDesc);
        // a list beside the box, filled from the points of the project
        Control Pick(TextBox b, IEnumerable<string> from) { var f = new MenuFlyout(); foreach (var (s, n) in from.Where(x => x != "").GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).Take(40).Select(x => (x.Key, x.Count()))) { var i = new MenuItem { Header = $"{s.Replace("_", "__")}  ({n})", FontSize = 12 }; i.Click += (_, _) => { var had = (b.Text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries); if (!had.Contains(s, StringComparer.OrdinalIgnoreCase)) b.Text = string.Join(", ", had.Append(s)); }; f.Items.Add(i); } var x = new Button { Content = "▾", Flyout = f, IsEnabled = f.Items.Count > 0, Padding = new(8, 4), Margin = new(4, 0, 0, 0) }; ToolTip.SetTip(x, "Choose from the points of the project"); var g = new Grid { ColumnDefinitions = new("*,Auto") }; Grid.SetColumn(x, 1); g.Children.Add(b); g.Children.Add(x); return g; }
        Control Pair(Control a, Control b) { var g = new Grid { ColumnDefinitions = new("*,16,*") }; Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b); return g; } TabItem I(string h, params Control[] c) => new() { Header = new TextBlock { Text = h, FontSize = 13 }, Content = new Border { Padding = new(2, 10), MinHeight = 340, Child = Ui.Col(c) } };
        var add = Ui.Btn("Add by selection in the drawing", () => End(Do.Add), "The window steps aside while you select; window, lasso and polygon selection all work"); var rem = Ui.Btn("Remove by selection", () => End(Do.Remove)); var drop = Ui.Btn("Remove highlighted", () => { var s = list.Selection.SelectedIndexes.Where(i => i < members.Count).Select(i => members[i]).ToList(); if (s.Count == 0) { err.Text = "Click points in the list first; Ctrl and Shift take several."; return; } if (Read() is { } r) Put(r.Without(s)); }); var clear = Ui.Btn("Remove all picked", () => { if (Read(false) is { } r) Put(r with { Ids = Array.Empty<string>() }); }, "Points that the conditions bring in stay");
        tabs = new() { Padding = new(0), ItemsSource = new[] {
            I("General", Ui.Field("Name", name), Ui.Field("Note", note), Ui.Head("How the points look"), Ui.Field("Point style", With(mark, false)), Ui.Field("Label style", With(lab, true)), Ui.Field("Colour", col), show, Ui.Txt("A point that is in several groups looks as the first of them in the list says. The colour is used where the style has none of its own.", Ui.Dim, 11)),
            I("Conditions", Ui.Txt("Points that meet the conditions belong to the group, also points made or changed later. Empty ones are ignored. Descriptions and layers accept * and ?, separated by commas (TREE*, BM?).", Ui.Dim, 11), Ui.Field("Numbers (1-20, 35)", nums), Ui.Field("Description", Pick(desc, doc.P.Points.Select(p => p.Desc.Trim()))), Ui.Field("Layer", Pick(layer, doc.P.Points.Select(p => p.Layer()))), Pair(Ui.Field("Elevation from", z0), Ui.Field("Elevation to", z1)), Ui.Field("Points must meet", meet), Ui.Head("Left out in any case"), Ui.Field("Exclude numbers", notNums), Ui.Field("Exclude description", Pick(notDesc, doc.P.Points.Select(p => p.Desc.Trim())))),
            I("Points", Ui.Row(add, rem), list, Ui.Row(drop, clear)) }, SelectedIndex = tab };
        Control With(ComboBox c, bool labels) { var b = Ui.Btn("Styles...", async () => { var pick = (string?)c.SelectedItem; var w = new StyleWindow(doc, labels, pick == Usual ? null : pick); await w.ShowDialog(this); if (!w.Saved) return; ready = false; var l = labels ? LbNames() : PtNames(); c.ItemsSource = l; c.SelectedItem = pick != null && l.Contains(pick) ? pick : Usual; ready = true; Check(); }, "Make and change styles"); b.Margin = new(4, 0, 0, 0); var r = new Grid { ColumnDefinitions = new("*,Auto") }; Grid.SetColumn(b, 1); r.Children.Add(c); r.Children.Add(b); return r; }
        ok = Ui.Btn("OK", () => End(Do.Save)); ok.IsDefault = true; var no = Ui.Btn("Cancel", Close); no.IsCancel = true; Content = new Border { Padding = new(14), Child = Ui.Col(tabs, sum, err, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } }) };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter && new[] { col, mark, lab, meet }.Any(c => c is { IsDropDownOpen: false, IsKeyboardFocusWithin: true })) { e.Handled = true; if (ok.IsEnabled) End(Do.Save); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ready = true; Check(); Opened += (_, _) => { if (tab == 0) { name.Focus(); name.SelectAll(); } else if (tab == 2) add.Focus(); };
    }
    string[] PtNames() => doc.P.PointStyles.Select(x => x.Name).Prepend(Usual).ToArray(); string[] LbNames() => doc.P.LabelStyles.Select(x => x.Name).Prepend(Usual).ToArray(); static string? One(ComboBox c) => c.SelectedItem is string s && s != Usual ? s : null;
    void End(Do what) { if (Read(what == Do.Save) is not { } r) return; Result = r; Act = what; Close(); }
    void Put(PointGroup n) { g = n; ready = false; nums.Text = n.Rule?.Numbers ?? ""; notNums.Text = n.Rule?.NotNumbers ?? ""; ready = true; Check(); }
    /// <summary>The group from the boxes; null, with the reason shown, when something is wrong.</summary>
    PointGroup? Read(bool whole = true)
    {
        err.Text = ""; static string S(TextBox b) => (b.Text ?? "").Trim(); try
        {
            void Need(bool ok, string why) { if (!ok) throw new InvalidDataException(why); } double? E(TextBox b) => S(b) == "" ? null : Ui.Num(S(b), out var v) ? v : throw new InvalidDataException($"\"{S(b)}\" is not an elevation."); var n = S(name);
            Need(n != "", "Give the group a name."); Need(!n.Equals(PointGroup.All, StringComparison.OrdinalIgnoreCase) && (doc.P.Group(n) is not { } same || same.Name == old?.Name), $"The name \"{n}\" is already used.");
            var rule = new GroupRule(S(nums), S(desc), S(layer), E(z0), E(z1), (string?)meet.SelectedItem == Any, S(notNums), S(notDesc)); rule.Test(); if (rule with { Any = false } == new GroupRule()) rule = new(); Need(!whole || rule.HasInclude || g.Ids.Length > 0, "Give at least one condition, or add points on the page Points.");
            return g with { Name = n, Note = S(note) == "" ? null : S(note), Hidden = show.IsChecked != true, Color = (string)col.SelectedItem! is var c && c == ByLayer ? null : MainWindow.Colours[c], Style = One(mark), LabelStyle = One(lab), Rule = rule == new GroupRule() ? null : rule };
        }
        catch (InvalidDataException x) { err.Text = x.Message; return null; }
    }
    void Check()
    {
        if (!ready) return; var r = Read(); ok.IsEnabled = r != null; var why = err.Text; if (r == null) r = Read(false); err.Text = why; if (r == null) return; var ids = r.Ids.ToHashSet(); members = r.Members(doc.P.Points);
        const int cap = 5000; Ar.Ltr(list); list.ItemsSource = members.Take(cap).Select(p => Ar.Row($"{p.Id,-8}{(p.Level() is { } z ? z.ToString("0.000", Geo.Inv) : "-"),11}  {p.Desc,-18}{p.E.ToString("0.000", Geo.Inv),14}{p.N.ToString("0.000", Geo.Inv),14}  {Ar.Pad(ids.Contains(p.Id) ? "picked" : "by condition", -12).TrimEnd()}")).Concat(members.Count > cap ? new[] { $"... {members.Count - cap} more" } : Array.Empty<string>()).ToList();
        var lv = members.Select(p => p.Level()).OfType<double>().ToList(); int own = members.Count(p => ids.Contains(p.Id)), gone = r.Ids.Length - own; sum.Text = FormattableString.Invariant($"{members.Count} point(s): {own} picked, {members.Count - own} by condition.") + (lv.Count > 0 ? FormattableString.Invariant($"  Elevation {lv.Min():0.00} to {lv.Max():0.00}, mean {lv.Average():0.00}.") : "") + (gone > 0 ? $"  {gone} picked number(s) are excluded or no longer in the project." : "");
    }
}
