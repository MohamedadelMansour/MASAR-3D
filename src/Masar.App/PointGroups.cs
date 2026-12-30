using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>Point groups, as in Civil 3D: rules, order of display, and use by the surface.</summary>
public sealed partial class MainWindow
{
    const string ByLayer = "By layer";
    List<SurveyPoint> MembersOf(string name) => doc.P.Group(name)?.Members(doc.P.Points) ?? (name == PointGroup.All ? doc.P.Points.ToList() : throw new InvalidDataException($"There is no point group \"{name}\"."));
    void EditGroup(string name, string what, Func<PointGroup, PointGroup> f) => doc.Edit(what, p => { int i = p.Groups.FindIndex(g => g.Name == name); if (i >= 0) p.Groups[i] = f(p.Groups[i]); });

    /// <summary>Properties of a new or existing group; the window steps aside while points are selected in the drawing.</summary>
    async Task GroupForm(PointGroup? old, IReadOnlyCollection<SurveyPoint> picked)
    {
        int k = 1; while (doc.P.Group($"Group {k}") != null) k++; var g = old ?? new PointGroup($"Group {k}", picked.Select(p => p.Id).Distinct().OrderBy(x => x, SiteTools.ById).ToArray()); int tab = 0;
        while (true)
        {
            var w = new GroupWindow(doc, old, g, tab); await w.ShowDialog(this); if (w.Act == GroupWindow.Do.Cancel) return; g = w.Result!; tab = w.Tab;
            if (w.Act != GroupWindow.Do.Save)
            {
                bool add = w.Act == GroupWindow.Do.Add; try { var p = (await cmd.Choose($"Select points to {(add ? "add to" : "take out of")} \"{g.Name}\" (Enter = back to the properties)", null, true, true)).P; if (p.Count > 0) { g = add ? g.With(p.Select(q => q.Id)) : g.Without(p); Say($"{p.Count} point(s) selected."); if (add) Left(g, p); } } catch (OperationCanceledException) { } continue;
            }
            doc.Edit(old == null ? "New point group" : "Point group", p => { int at = old == null ? -1 : p.Groups.FindIndex(x => x.Name == old.Name); if (at < 0) p.Groups.Insert(0, g); else { p.Groups[at] = g; if (p.SurfaceGroup == old!.Name) p.SurfaceGroup = g.Name; } });
            int n = g.Members(doc.P.Points).Count; Say($"Point group \"{g.Name}\": {n} point(s)." + (n == 0 ? " No point meets the conditions yet." : "")); return;
        }
    }
    /// <summary>Tells when an exclusion by description keeps selected points out.</summary>
    void Left(PointGroup g, IReadOnlyCollection<SurveyPoint> p) { int no = p.Count - g.Members(p).Count; if (no > 0) Say($"{no} of them stay out: \"Exclude description\" of \"{g.Name}\" covers them."); }
    string? groupFor;
    void GroupRun(string command, string name) { groupFor = name; cmd.Run(command); }
    /// <summary>Selected points go into a group or leave it; the selection made before the command counts.</summary>
    async Task Member(bool add)
    {
        var name = groupFor; groupFor = null; const string fresh = "New group..."; var o = doc.P.Groups.Select(g => g.Name).ToList(); if (!add) Need(o.Count > 0, "There are no point groups yet."); name ??= doc.SelPts.Count == 0 && Has(KPt, out var on) && o.Contains(on) ? on : null;
        var p = (await cmd.Choose($"Select points to {(add ? "add to" : "take out of")} {(name == null ? "a group" : $"\"{name}\"")}", null, true)).P; if (p.Count == 0) { Say("No points were selected."); return; }
        if (name == null) { if (add) o.Add(fresh); if (await Dlg.Form(this, add ? "Add to point group" : "Remove from point group", $"{p.Count} point(s) selected.", new Dlg.F("Point group", o[0], o.ToArray())) is not { } r) return; name = r[0]; if (name == fresh) { await GroupForm(null, p); return; } }
        var was = doc.P.Group(name)!; int n0 = was.Members(doc.P.Points).Count; var now = add ? was.With(p.Select(q => q.Id)) : was.Without(p); EditGroup(name, add ? "Add to group" : "Remove from group", _ => now); int n1 = now.Members(doc.P.Points).Count; Say($"\"{name}\": {(add ? $"{n1 - n0} added, {p.Count - (n1 - n0)} were in it already or stay out" : $"{n0 - n1} taken out")}; {n1} point(s) now."); if (add) Left(now, p);
    }
    async Task<string?> WhichGroup(string title, bool all)
    {
        var o = doc.P.Groups.Select(g => g.Name).ToList(); if (all) o.Add(PointGroup.All); Need(o.Count > 0, "There are no point groups yet. POINTGROUP makes one."); if (groupFor is { } f) { groupFor = null; if (o.Contains(f)) return f; } if (Has(KPt, out var on) && o.Contains(on)) return on; return (await Dlg.Form(this, title, null, new Dlg.F("Point group", o[0], o.ToArray())))?[0];
    }
    void SelectGroup(string name) { var m = MembersOf(name); doc.Select(Array.Empty<Entity>(), false); doc.SelectPoints(m); Say($"{m.Count} point(s) of \"{name}\" selected."); }
    void ZoomGroup(string name) { var b = Box.Of(MembersOf(name).Select(q => q.P())); if (b.IsEmpty()) { Say("The group has no points."); return; } plan.ZoomTo(b.Grow(Math.Max(2, .05 * Math.Max(b.X1 - b.X0, b.Y1 - b.Y0)))); views.SelectedIndex = 0; }
    void SurfaceFrom(string? name)
    {
        doc.Edit("Build surface", p => { p.SurfaceOn = true; if (p.Imported != null) p.Edits.Clear(); p.Imported = null; p.SurfaceGroup = name; }); side.SelectedIndex = 1; int left = name == null ? 0 : MembersOf(name).Count(q => !q.Ground());
        Say(doc.Surf is { } s ? $"Surface built from {name ?? "all ground points"}: {s.T.Length / 3} triangles." + (left > 0 ? $" {left} point(s) of the group have no elevation or were made by tools, and are left out." : "") : "Error: " + doc.SurfError);
    }
    void DeleteGroup(string name) { if (doc.P.SurfaceGroup == name && doc.P.SurfaceOn) { Say($"\"{name}\" is used by the ground surface. Build the surface from other points first."); return; } doc.Edit("Delete group", p => { p.Groups.RemoveAll(g => g.Name == name); if (p.SurfaceGroup == name) p.SurfaceGroup = null; }); Say($"Point group \"{name}\" deleted; its points stay (UNDO restores it)."); }

    /// <summary>Points of the ticked groups to text: together in one file, or a file for each group.</summary>
    async Task ExportPoints()
    {
        var pre = groupFor; groupFor = null; Need(doc.P.Points.Count > 0, "There are no survey points."); const string one = "One file", per = "A file for each group"; if (pre == null && doc.SelPts.Count == 0 && Has(KPt, out var on)) pre = on;
        var src = new List<(string Name, List<SurveyPoint>? P)>(); if (doc.SelPts.Count > 0) src.Add(("Selected points", doc.P.Points.Where(doc.SelPts.Contains).ToList())); src.Add((PointGroup.All, doc.P.Points.ToList())); foreach (var g in doc.P.Groups) { List<SurveyPoint>? m = null; try { m = g.Members(doc.P.Points); } catch (InvalidDataException) { } src.Add((g.Name, m)); }
        int first = pre == null ? 0 : Math.Max(0, src.FindLastIndex(x => x.Name == pre)); var box = src.Select((x, i) => new CheckBox { Content = new TextBlock { Text = $"{x.Name}  ({(x.P == null ? "conditions have an error" : x.P.Count)})" }, IsEnabled = x.P is { Count: > 0 }, IsChecked = i == first && x.P is { Count: > 0 }, FontSize = 12, MinHeight = 24 }).ToList();
        ComboBox C(string key, string[] o) => new() { ItemsSource = o, SelectedItem = Prefs.Get(key, o[0]) is var v && o.Contains(v) ? v : o[0], FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; var fmt = C("XP_FMT", PointFile.Formats); var sep = C("XP_SEP", new[] { "Comma", "Space", "Tab" }); var type = C("XP_TYPE", new[] { "CSV", "TXT" }); sep.SelectionChanged += (_, _) => type.SelectedItem = (string)sep.SelectedItem! == "Comma" ? "CSV" : "TXT"; var files = C("XP_FILES", new[] { one, per }); var sum = Ui.Txt("", Ui.Dim); bool go = false; string S(ComboBox c) => (string)c.SelectedItem!;
        List<(string, List<SurveyPoint>)> Out() => PointFile.Files(doc.P.Points, src.Where((_, i) => box[i].IsChecked == true).Select(x => (x.Name, x.P!)).ToList(), S(files) == per); var ok = Ui.Btn("Export...", () => { }); ok.IsDefault = true;
        void Sum() { var o = Out(); int n = o.Sum(x => x.Item2.Count), rep = box.Select((b, i) => b.IsChecked == true ? src[i].P!.Count : 0).Sum() - n; ok.IsEnabled = n > 0; sum.Text = n == 0 ? "Tick at least one group." : S(files) == per ? $"{o.Count} file(s), {n} point(s) in all." : $"{n} point(s)." + (rep > 0 ? $" {rep} repeated in more than one group, written once." : ""); }
        foreach (var b in box) b.IsCheckedChanged += (_, _) => Sum(); files.SelectionChanged += (_, _) => Sum(); Sum(); var list = new StackPanel(); list.Children.AddRange(box); void All(bool v) { for (int i = 0; i < box.Count; i++) box[i].IsChecked = v && box[i].IsEnabled && doc.P.Group(src[i].Name) != null; }
        var w = new Window { Title = "Export points", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Panel }; ok.Click += (_, _) => { go = true; w.Close(); }; var no = Ui.Btn("Cancel", w.Close); no.IsCancel = true; ok.Margin = new(0, 0, 8, 0); var z = Ui.Btn("None", () => All(false)); z.Margin = new(6, 0);
        var row = new DockPanel { Margin = new(0, 8, 0, 0), LastChildFill = false }; DockPanel.SetDock(no, Dock.Right); DockPanel.SetDock(ok, Dock.Right); row.Children.AddRange(new Control[] { Ui.Btn("All groups", () => All(true)), z, no, ok });
        w.Content = new Border { Padding = new(16), Child = Ui.Col(Ui.Txt("Points to export:", Ui.Dim), new ScrollViewer { Content = list, MaxHeight = 260 }, Ui.Field("Column order", fmt), Ui.Field("Delimiter", sep), Ui.Field("File type", type), Ui.Field("Write", files), Ui.Txt("P number, N northing, E easting, Z elevation, D description.", Ui.Dim), sum, row) }; w.Opened += (_, _) => ok.Focus(); await w.ShowDialog(this); if (!go) return;
        Prefs.Set("XP_FMT", S(fmt)); Prefs.Set("XP_SEP", S(sep)); Prefs.Set("XP_TYPE", S(type)); Prefs.Set("XP_FILES", S(files)); var o = Out(); var ext = S(type).ToLowerInvariant(); var chosen = src.Where((_, i) => box[i].IsChecked == true).ToList(); var enc = new System.Text.UTF8Encoding(false); string Text(List<SurveyPoint> p) => SiteTools.PointText(p, S(fmt), S(sep) == "Comma" ? "," : S(sep) == "Tab" ? "\t" : " ", 4);
        if (S(files) == one)
        {
            var nm = chosen.Count == 1 && doc.P.Group(chosen[0].Name) != null ? PointFile.Files(doc.P.Points, new[] { (chosen[0].Name, chosen[0].P!) }, true)[0].Name : "points"; if (await SaveTo("Export points", Base + "-" + nm, ext, "Point file", OtherText(ext)) is not { } f) return;
            await File.WriteAllTextAsync(f, Text(o[0].Item2), enc); Say($"{o[0].Item2.Count} point(s) exported to {f} ({S(fmt)}).");
        }
        else
        {
            if (await Folder("Folder for the point files") is not { } dir) return; string P(string n) => Path.Combine(dir, $"{Base}-{n}.{ext}");
            var had = o.Where(x => File.Exists(P(x.Item1))).ToList(); if (had.Count > 0 && await Dlg.Ask(this, "Export points", $"{had.Count} of these files are in the folder already:\n" + string.Join("\n", had.Take(8).Select(x => Path.GetFileName(P(x.Item1)))), "Replace", "Cancel") != 0) return;
            foreach (var (n, p) in o) { await File.WriteAllTextAsync(P(n), Text(p), enc); Say($"{p.Count} point(s) exported to {P(n)} ({S(fmt)})."); }
        }
        if (S(sep) == "Space" && S(fmt).Contains('Z') && o.Any(x => x.Item2.Any(q => q.NoZ))) Say("Warning: points without an elevation were written with 0.0000. Use Comma or Tab to leave them empty.");
    }

    void RegisterGroups()
    {
        cmd.Add("POINTGROUP", "PG CREATEPOINTGROUP", () => GroupForm(null, doc.SelPts.ToList()));
        cmd.Add("PGEDIT", "EDITPOINTGROUP", async () => { if (await WhichGroup("Point group properties", false) is { } n) await GroupForm(doc.P.Group(n), Array.Empty<SurveyPoint>()); });
        cmd.Add("PGADD", "ADDTOPOINTGROUP", () => Member(true)); cmd.Add("PGREMOVE", "REMOVEFROMPOINTGROUP", () => Member(false)); foreach (var (c, t) in new[] { ("PGADD", "Add points to a group by selecting them in the drawing"), ("PGREMOVE", "Take selected points out of a group") }) cmd.Tips[c] = t;
        cmd.Add("PGSELECT", "PGS", async () => { if (await WhichGroup("Select the points of a group", true) is { } n) SelectGroup(n); });
        cmd.Add("SURFACE", "SU", async () =>
        {
            if (doc.P.Groups.Count == 0) { SurfaceFrom(null); return; } var o = doc.P.Groups.Select(g => g.Name).Prepend(PointGroup.All).ToArray();
            if (await Dlg.Form(this, "Build surface", null, new Dlg.F("From point group", doc.P.SurfaceGroup is { } s && doc.P.Group(s) != null ? s : o[0], o)) is { } r) SurfaceFrom(r[0] == PointGroup.All ? null : r[0]);
        });
        cmd.Add("EXPORTPOINTS", "PGEXPORT", ExportPoints);
        cmd.Add("PICKDRAG", "", async () => { if (await Dlg.Form(this, "Selection", "Two separate clicks always draw a rectangle: to the right takes objects fully inside, to the left takes everything it touches.", new Dlg.F("Press and drag draws a", plan.LassoDrag ? "Lasso" : "Rectangle", new[] { "Lasso", "Rectangle" })) is not { } r) return; Prefs.Set("PICKDRAG", r[0]); plan.LassoDrag = r[0] == "Lasso"; });
        cmd.Add("QSELECT", "QS", async () =>
        {
            const string any = "Any"; Need(doc.P.Entities.Count > 0, "The drawing is empty."); var u = doc.P.Entities.Where(doc.Usable).ToList(); string C(Entity e) => e.Color ?? ByLayer; string[] L(IEnumerable<string> s) => s.Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Prepend(any).ToArray();
            var r = await Dlg.Form(this, "Quick select", "Texts accept * and ?.", new("Object type", any, L(u.Select(Kind))), new("Layer", any, L(u.Select(e => e.Layer))), new("Colour", any, L(u.Select(C))), new("Text contains", "", null, false), new("Apply to", "Whole drawing", new[] { "Whole drawing", "Current selection" }), new("Result", "New selection", new[] { "New selection", "Add to selection", "Remove from selection" })); if (r == null) return;
            var t = r[3].Trim() == "" ? null : new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(r[3].Trim()).Replace("\\*", ".*").Replace("\\?", "."), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var hit = u.Where(e => (r[0] == any || Kind(e) == r[0]) && (r[1] == any || e.Layer == r[1]) && (r[2] == any || C(e) == r[2]) && (t == null || e is TextEnt x && t.IsMatch(x.Text)) && (r[4] != "Current selection" || doc.Sel.Contains(e))).ToList();
            doc.Select(hit, r[5] == "Add to selection", r[5] == "Remove from selection"); Say($"{hit.Count} object(s) match; {doc.Sel.Count} selected.");
        });
    }

    /// <summary>List of groups in display order, with "_All Points" always last.</summary>
    void FillGroups()
    {
        groups.Children.Clear(); void Row(string name, int count, bool on, Action<bool> show, IBrush? dot, params (string, Action)[] menu)
        {
            var g = new Grid { ColumnDefinitions = new("Auto,14,*,28") }; var c = new CheckBox { IsChecked = on, MinWidth = 0, Margin = new(0) }; ToolTip.SetTip(c, "Show these points"); c.IsCheckedChanged += (_, _) => show(c.IsChecked == true);
            var t = new Button { Content = new TextBlock { FontSize = 12, Text = $"{name}  ({count})" + (doc.P.SurfaceOn && doc.P.Imported == null && (doc.P.SurfaceGroup ?? PointGroup.All) == name ? "  · surface" : "") }, Background = Brushes.Transparent, FontSize = 12, Padding = new(4, 2), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left }; ToolTip.SetTip(t, "Select these points"); t.Click += (_, _) => SelectGroup(name);
            var f = new MenuFlyout(); foreach (var (h, a) in menu) { var i = new MenuItem { Header = h, FontSize = 12 }; i.Click += (_, _) => { try { a(); } catch (InvalidDataException e) { Say("Error: " + e.Message); } }; f.Items.Add(i); } var m = new Button { Content = "⋯", Background = Brushes.Transparent, Padding = new(6, 0), Flyout = f }; ToolTip.SetTip(m, "More");
            int j = 0; foreach (var x in new Control[] { c, new Border { Width = 9, Height = 9, CornerRadius = new(5), Background = dot, VerticalAlignment = VerticalAlignment.Center }, t, m }) { Grid.SetColumn(x, j++); g.Children.Add(x); } groups.Children.Add(g);
        }
        for (int i = 0; i < doc.P.Groups.Count; i++)
        {
            int k = i; var g = doc.P.Groups[i]; int n; try { n = g.Members(doc.P.Points).Count; } catch (InvalidDataException) { n = 0; }
            Row(g.Name, n, !g.Hidden, v => EditGroup(g.Name, v ? "Show group" : "Hide group", x => x with { Hidden = !v }), g.Color is { } c ? PlanView.Br(c) : null, ("Properties...", () => GroupRun("PGEDIT", g.Name)), ("Zoom to", () => ZoomGroup(g.Name)), ("Add points by selection", () => GroupRun("PGADD", g.Name)), ("Remove points by selection", () => GroupRun("PGREMOVE", g.Name)), ("Export its points...", () => GroupRun("EXPORTPOINTS", g.Name)), ("Build surface from it", () => SurfaceFrom(g.Name)),
                ("Move up", () => { if (k > 0) doc.Edit("Group order", p => (p.Groups[k - 1], p.Groups[k]) = (p.Groups[k], p.Groups[k - 1])); }), ("Move down", () => { if (k < doc.P.Groups.Count - 1) doc.Edit("Group order", p => (p.Groups[k + 1], p.Groups[k]) = (p.Groups[k], p.Groups[k + 1])); }), ("Delete group", () => DeleteGroup(g.Name)));
        }
        Row(PointGroup.All, doc.P.Points.Count, !doc.P.OthersHidden, v => doc.Edit(v ? "Show points" : "Hide points", p => p.OthersHidden = !v), null, ("Zoom to", () => ZoomGroup(PointGroup.All)), ("Export points...", () => GroupRun("EXPORTPOINTS", PointGroup.All)), ("Build surface from it", () => SurfaceFrom(null)));
    }
}
