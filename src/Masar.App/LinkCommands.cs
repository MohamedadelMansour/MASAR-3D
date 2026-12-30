using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Masar.Core;
namespace Masar.App;

/// <summary>Results that follow the design: making them, listing, updating and letting them go.</summary>
public sealed partial class MainWindow
{
    static Link L_(string kind, string source, params string[] args) => new(0, kind, source, args);
    static string S(double v) => v.ToString("R", Geo.Inv);
    static Dlg.F FollowF() => Ch("Follow the design", Prefs.Get("LK_NEW", "Yes"), Names13);
    static bool Follows(string answer) { Prefs.Set("LK_NEW", answer); return answer == "Yes"; }
    /// <summary>Makes a result and adds it, with the recipe that keeps it up to date, or as plain objects.</summary>
    Made Linked(string edit, Link l, bool follow = true, string? surface = null, string? onSheet = null, Made? made = null)
    {
        // a height given for the model is a size on paper at the present scale, and follows it
        int hi = Annotation.HeightArg(l.Kind); if (onSheet == null && l.Paper == null && hi >= 0 && hi < l.Args.Length && !(l.Args.Length > 2 && l.Args[2] == "sheet") && Ui.Num(l.Args[hi], out var ht) && ht > 0) l = l with { Paper = Math.Round(ht * 1000 / doc.P.Scale, 6) };
        var m = made ?? doc.Make(l); doc.Edit(edit, p => { var n = Linker.Add(p, l, m, surface, onSheet); if (!follow) Linker.Detach(p, new[] { n.Id }); }); return m;
    }
    ToggleButton? followBtn;
    void ShowFollow() { if (followBtn != null) followBtn.Content = doc.Waiting is > 0 and var n ? $"FOLLOW ({n} old)" : "FOLLOW"; }
    ToggleButton FollowToggle()
    {
        var b = followBtn = new ToggleButton { Content = "FOLLOW", IsChecked = Prefs.Get("LK_AUTO", "On") == "On", FontSize = 11, Padding = new(8, 1), MinHeight = 20 }; doc.Auto = b.IsChecked == true; ToolTip.SetTip(b, "Automatic updating: surfaces, lines, tables and drawings made from the design follow it. Off = only marked until UPDATEALL. LINKS lists them.");
        b.IsCheckedChanged += (_, _) => { doc.Auto = b.IsChecked == true; Prefs.Set("LK_AUTO", doc.Auto ? "On" : "Off"); if (doc.Auto && doc.Waiting > 0) Say($"{doc.Waiting} result(s) are not up to date. UPDATEALL updates them."); }; return b;
    }
    string Where(Link l) => doc.P.Surfaces.FirstOrDefault(s => s.Link == l.Id) is { } s ? $"surface \"{s.Name}\"" : doc.P.Layouts.FirstOrDefault(x => x.Notes.Any(e => e.Link == l.Id)) is { } y ? $"layout {y.Name}" : doc.P.Points.Count(q => q.Link == l.Id) is > 0 and var n ? $"{n} survey points" : $"{doc.P.Entities.Count(e => e.Link == l.Id)} objects in the drawing";
    static string State(Link l) => l.Stale != null ? "Old: " + l.Stale : l.Manual ? "Up to date, by hand" : "Up to date";

    void RegisterLinks()
    {
        doc.Notice += Say; doc.Changed += ShowFollow;
        cmd.Add("UPDATEALL", "REBUILDALLCORRIDORS REGENNETWORK REFRESHPROFILEBANDLABELS", () =>
        {
            Need(doc.P.Links.Count > 0, "Nothing here was made to follow the design."); int n = doc.P.Links.Count, ok = doc.UpdateLinks(doc.P.Links.Select(l => l.Id).ToList()); Say(ok == n ? "Everything made from the design is up to date." : $"{ok} of {n} are up to date. LINKS tells what is wrong with the others."); return Task.CompletedTask;
        });
        cmd.Add("LINKS", "DYNAMICLINKS", async () =>
        {
            Need(doc.P.Links.Count > 0, "Nothing here was made to follow the design yet. Surfaces, lines and points from a corridor, tables, sections, profile drawings and labels do."); var list = new ListBox { Height = 320, SelectionMode = SelectionMode.Multiple, Background = Ui.Bg }; var note = Ui.Txt("", Ui.Dim); var ids = new List<int>(); int? show = null;
            var w = new Window { Title = "Made from the design", Width = 820, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Panel }; var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            void Fill_() { var keep = list.SelectedItems!.OfType<ListBoxItem>().Select(i => (int)i.Tag!).ToHashSet(); list.Items.Clear(); foreach (var l in doc.P.Links) { var it = new ListBoxItem { Tag = l.Id, Padding = new(8, 3), Content = Ui.Txt($"{Doc.KindName(l)}  -  {Where(l)}  -  {State(l)}", l.Stale != null ? Ui.Warn : null, 12) }; list.Items.Add(it); if (keep.Contains(l.Id)) list.SelectedItems!.Add(it); } note.Text = doc.P.Links.Count == 0 ? "None left." : $"{doc.P.Links.Count} in all, {doc.Waiting} not up to date. Choose some of them, or none for all."; }
            List<int> Sel_() { var s = list.SelectedItems!.OfType<ListBoxItem>().Select(i => (int)i.Tag!).ToList(); return s.Count > 0 ? s : doc.P.Links.Select(l => l.Id).ToList(); } void B(string t, string tip, Action f) { var b = Ui.Btn(t, () => { try { f(); Fill_(); } catch (InvalidDataException e) { note.Text = e.Message; } }); ToolTip.SetTip(b, tip); row.Children.Add(b); }
            B("Update", "Make them again from the design as it is now", () => doc.UpdateLinks(Sel_())); void Set(bool hand) { var s = Sel_().ToHashSet(); doc.Edit(hand ? "Update by hand" : "Update automatically", p => { for (int i = 0; i < p.Links.Count; i++) if (s.Contains(p.Links[i].Id)) p.Links[i] = p.Links[i] with { Manual = hand }; }); } B("Automatic", "Follow every change", () => Set(false)); B("By hand", "Only mark them when the design changes", () => Set(true));
            B("Let go", "Keep them as plain objects that no longer follow", () => { Need(list.SelectedItems!.Count > 0, "Choose the ones to let go."); var s = Sel_(); doc.Edit("Stop following", p => Linker.Detach(p, s)); }); B("Show", "Select it in the drawing", () => { Need(list.SelectedItems!.Count == 1, "Choose one of them."); show = Sel_()[0]; w.Close(); }); var x = Ui.Btn("Close", w.Close); x.IsCancel = true; row.Children.Add(x);
            Fill_(); w.Content = new Border { Padding = new(14), Child = Ui.Col(note, list, row) }; await w.ShowDialog(this); if (show is not { } id) return;
            if (doc.P.Layouts.FirstOrDefault(l => l.Notes.Any(e => e.Link == id)) is { } y) { ShowLayout(y.Name); return; } var e = doc.P.Entities.Where(q => q.Link == id).ToList(); var pt = doc.P.Points.Where(q => q.Link == id).ToList(); if (e.Count + pt.Count == 0) { Say("A surface: choose it in Toolspace > Surfaces."); return; } if (sheet.Sheet != null) ShowLayout(null); doc.Select(e, false); doc.SelectPoints(pt); var b = Core.Box.Empty; foreach (var q in e) b = b.Add(q.Bounds()); foreach (var q in pt) b = b.Add(q.P()); plan.ZoomTo(b); Say($"{e.Count + pt.Count} selected. Move them together and they keep following.");
        });
    }
}
