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

    /// <summary>Properties of a new or existing group; asks again, with the answers kept, until they make sense.</summary>
    async Task GroupForm(PointGroup? old, IReadOnlyCollection<SurveyPoint> picked)
    {
        var u = old?.Rule ?? new(); string Z(double? z) => z is { } v ? Ui.N(v) : ""; int k = 1; while (doc.P.Group($"Group {k}") != null) k++;
        var a = new[] { old?.Name ?? $"Group {k}", u.Numbers, u.Desc, u.Layer, Z(u.ZMin), Z(u.ZMax), u.Any ? "Any condition" : "All conditions", u.NotNumbers, u.NotDesc, Colours.FirstOrDefault(c => c.Value == old?.Color).Key ?? ByLayer }; string? wrong = null;
        int own = old?.Ids.Length ?? picked.Count; var note = "Empty conditions are ignored. Descriptions and layers accept * and ?, separated by commas (TREE*, BM?). Points that meet the conditions later join by themselves." + (own > 0 ? $"\n{own} picked point(s) belong to the group whatever the conditions say, unless excluded." : "");
        while (true)
        {
            var r = await Dlg.Form(this, old == null ? "New point group" : "Point group properties", note + (wrong == null ? "" : "\n\n" + wrong), new("Name", a[0], null, false), new("Numbers (1-20, 35)", a[1], null, false), new("Description", a[2], null, false), new("Layer", a[3], null, false), new("Elevation from", a[4], null, false), new("Elevation to", a[5], null, false), new("Points must meet", a[6], new[] { "All conditions", "Any condition" }), new("Exclude numbers", a[7], null, false), new("Exclude description", a[8], null, false), new("Colour", a[9], Colours.Keys.Prepend(ByLayer).ToArray()));
            if (r == null) return; a = r; var name = a[0].Trim();
            try
            {
                double? E(string s) => s.Trim() == "" ? null : Ui.Num(s, out var v) ? v : throw new InvalidDataException($"\"{s}\" is not an elevation."); Need(name.Length > 0, "Give the group a name."); Need(!name.Equals(PointGroup.All, StringComparison.OrdinalIgnoreCase) && (doc.P.Group(name) is not { } same || same.Name == old?.Name), $"The name \"{name}\" is already used.");
                var rule = new GroupRule(a[1].Trim(), a[2].Trim(), a[3].Trim(), E(a[4]), E(a[5]), a[6] == "Any condition", a[7].Trim(), a[8].Trim()); rule.Test(); Need(rule.HasInclude || own > 0, "Fill in at least one condition, or select points first.");
                var g = (old ?? new(name, picked.Select(p => p.Id).Distinct().OrderBy(x => x, SiteTools.ById).ToArray())) with { Name = name, Rule = rule == new GroupRule() ? null : rule, Color = a[9] == ByLayer ? null : Colours[a[9]] };
                doc.Edit(old == null ? "New point group" : "Point group", p => { if (old == null) p.Groups.Insert(0, g); else { p.Groups[p.Groups.FindIndex(x => x.Name == old.Name)] = g; if (p.SurfaceGroup == old.Name) p.SurfaceGroup = name; } });
                int n = g.Members(doc.P.Points).Count; Say($"Point group \"{name}\": {n} point(s)." + (n == 0 ? " No point meets the conditions yet." : "")); return;
            }
            catch (InvalidDataException e) { wrong = "Not saved: " + e.Message; }
        }
    }
    async Task<string?> WhichGroup(string title, bool all)
    {
        var o = doc.P.Groups.Select(g => g.Name).ToList(); if (all) o.Add(PointGroup.All); Need(o.Count > 0, "There are no point groups yet. POINTGROUP makes one."); if (Has(KPt, out var on) && o.Contains(on)) return on; return (await Dlg.Form(this, title, null, new Dlg.F("Point group", o[0], o.ToArray())))?[0];
    }
    void SelectGroup(string name) { var m = MembersOf(name); doc.Select(Array.Empty<Entity>(), false); doc.SelectPoints(m); Say($"{m.Count} point(s) of \"{name}\" selected."); }
    void ZoomGroup(string name) { var b = Box.Of(MembersOf(name).Select(q => q.P())); if (b.IsEmpty()) { Say("The group has no points."); return; } plan.ZoomTo(b.Grow(Math.Max(2, .05 * Math.Max(b.X1 - b.X0, b.Y1 - b.Y0)))); views.SelectedIndex = 0; }
    void AddPicked(string name) { if (doc.SelPts.Count == 0) { Say("Select survey points first."); return; } var ids = doc.SelPts.Select(q => q.Id).ToList(); EditGroup(name, "Add to group", g => g with { Ids = g.Ids.Concat(ids).Distinct().OrderBy(x => x, SiteTools.ById).ToArray(), Rule = g.Rule == null ? null : g.Rule with { NotNumbers = string.Join(", ", g.Rule.NotNumbers.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Except(ids)) } }); Say($"\"{name}\" now has {MembersOf(name).Count} point(s)."); }
    /// <summary>Takes points out: picked ones leave the list, those the rule brings in are excluded by number.</summary>
    void DropPicked(string name)
    {
        if (doc.SelPts.Count == 0) { Say("Select survey points first."); return; } var sel = doc.SelPts.ToList(); var ids = sel.Select(q => q.Id).ToHashSet();
        EditGroup(name, "Remove from group", g => { var n = g with { Ids = g.Ids.Where(i => !ids.Contains(i)).ToArray() }; if (n.Rule == null) return n; var still = n.Members(sel).Select(q => q.Id).OrderBy(x => x, SiteTools.ById).ToList(); return still.Count == 0 ? n : n with { Rule = n.Rule with { NotNumbers = string.Join(", ", new[] { n.Rule.NotNumbers }.Where(x => x != "").Concat(still)) } }; }); Say($"\"{name}\" now has {MembersOf(name).Count} point(s).");
    }
    void SurfaceFrom(string? name)
    {
        doc.Edit("Build surface", p => { p.SurfaceOn = true; if (p.Imported != null) p.Edits.Clear(); p.Imported = null; p.SurfaceGroup = name; }); side.SelectedIndex = 1; int left = name == null ? 0 : MembersOf(name).Count(q => !q.Ground());
        Say(doc.Surf is { } s ? $"Surface built from {name ?? "all ground points"}: {s.T.Length / 3} triangles." + (left > 0 ? $" {left} point(s) of the group have no elevation or were made by tools, and are left out." : "") : "Error: " + doc.SurfError);
    }
    void DeleteGroup(string name) { if (doc.P.SurfaceGroup == name && doc.P.SurfaceOn) { Say($"\"{name}\" is used by the ground surface. Build the surface from other points first."); return; } doc.Edit("Delete group", p => { p.Groups.RemoveAll(g => g.Name == name); if (p.SurfaceGroup == name) p.SurfaceGroup = null; }); Say($"Point group \"{name}\" deleted; its points stay (UNDO restores it)."); }

    void RegisterGroups()
    {
        cmd.Add("POINTGROUP", "PG CREATEPOINTGROUP", () => GroupForm(null, doc.SelPts.ToList()));
        cmd.Add("PGEDIT", "EDITPOINTGROUP", async () => { if (await WhichGroup("Point group properties", false) is { } n) await GroupForm(doc.P.Group(n), Array.Empty<SurveyPoint>()); });
        cmd.Add("PGSELECT", "PGS", async () => { if (await WhichGroup("Select the points of a group", true) is { } n) SelectGroup(n); });
        cmd.Add("SURFACE", "SU", async () =>
        {
            if (doc.P.Groups.Count == 0) { SurfaceFrom(null); return; } var o = doc.P.Groups.Select(g => g.Name).Prepend(PointGroup.All).ToArray();
            if (await Dlg.Form(this, "Build surface", null, new Dlg.F("From point group", doc.P.SurfaceGroup is { } s && doc.P.Group(s) != null ? s : o[0], o)) is { } r) SurfaceFrom(r[0] == PointGroup.All ? null : r[0]);
        });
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
            Row(g.Name, n, !g.Hidden, v => EditGroup(g.Name, v ? "Show group" : "Hide group", x => x with { Hidden = !v }), g.Color is { } c ? PlanView.Br(c) : null, ("Properties...", async () => await GroupForm(doc.P.Group(g.Name), Array.Empty<SurveyPoint>())), ("Zoom to", () => ZoomGroup(g.Name)), ("Add selected points", () => AddPicked(g.Name)), ("Remove selected points", () => DropPicked(g.Name)), ("Build surface from it", () => SurfaceFrom(g.Name)),
                ("Move up", () => { if (k > 0) doc.Edit("Group order", p => (p.Groups[k - 1], p.Groups[k]) = (p.Groups[k], p.Groups[k - 1])); }), ("Move down", () => { if (k < doc.P.Groups.Count - 1) doc.Edit("Group order", p => (p.Groups[k + 1], p.Groups[k]) = (p.Groups[k], p.Groups[k + 1])); }), ("Delete group", () => DeleteGroup(g.Name)));
        }
        Row(PointGroup.All, doc.P.Points.Count, !doc.P.OthersHidden, v => doc.Edit(v ? "Show points" : "Hide points", p => p.OthersHidden = !v), null, ("Zoom to", () => ZoomGroup(PointGroup.All)), ("Build surface from it", () => SurfaceFrom(null)));
    }
}
