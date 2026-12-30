using Masar.Core;
namespace Masar.App;

/// <summary>Earlier designs of the roads, and what changed since then in quantities and money, with the cause.</summary>
public sealed partial class MainWindow
{
    const string NowDes = "The design now", FileDes = "Another project file...", RevDes = "Revision ", AllRoads = "All roads";
    DesignState StateOf(string pick)
    {
        if (pick == NowDes) return DesignState.Of(doc.P, doc.Surf, "Now"); var r = doc.P.Revisions.First(x => RevDes + x.Name == pick); var p = doc.P.Opened(r); return DesignState.Of(p, p.SurfaceOn ? p.BuildSurface() : null, r.Name);
    }
    void RegisterRevisions()
    {
        cmd.Add("REVISION", "SAVEREVISION", async () =>
        {
            Need(doc.P.Roads.Count > 0, "There are no roads."); var all = doc.P.Revisions; string name = Enumerable.Range(0, 26).Select(i => $"{(char)('A' + i)}").FirstOrDefault(n => all.All(r => r.Name != n)) ?? $"{all.Count + 1}"; var v = new[] { name, Day, "" }; await Until("Revision", async () =>
            {
                if (await Dlg.Form(this, "Keep the design as a revision", "Keeps all roads, intersections and the ground as they are now, for COMPAREDESIGN. Pipes, parcels and drawings are not kept.", Tx("Name", v[0]), Tx("Date (year-month-day)", v[1]), Tx("Note", v[2])) is not { } r) return true; v = r; var n = r[0].Trim(); Need(n != "" && all.All(x => x.Name != n), "Give the revision a name that no other has."); Need(Acceptance.IsDate(r[1].Trim()), "Write the date as year-month-day, for example 2026-03-31.");
                if (doc.Surf == null) Say("Warning: there is no ground surface, so the quantities of this revision cannot be compared."); doc.Edit("Revision", p => p.Keep(n, r[1].Trim(), r[2].Trim(), doc.Surf)); Say($"Revision {n} kept with {doc.P.Roads.Count} road(s)."); return true;
            });
        });
        cmd.Add("REVISIONS", "REVISIONLIST", async () =>
        {
            var all = doc.P.Revisions.AsEnumerable().Reverse().ToList(); Need(all.Count > 0, "There are no revisions yet (REVISION)."); const string cmp = "Compare with the design now", save = "Save as a project file", del = "Delete"; string W(Revision x) => $"{x.Name}  {x.Date}  {x.Roads.Length} road(s){(x.Note == "" ? "" : "  " + x.Note)}"; if (await Dlg.Form(this, "Revisions", "Saved as a file, a revision opens like any project.", Ch("Revision", W(all[0]), all.Select(W).ToArray()), Ch("Do", cmp, cmp, save, del)) is not { } r) return; var i = all.First(x => W(x) == r[0]);
            if (r[1] == cmp) { await CompareForm(RevDes + i.Name); return; } if (r[1] == save) { if (await SaveTo("Save the revision", $"{doc.P.Roads[0].Name} {i.Name}", "masar", "Masar project") is not { } f) return; Need(doc.Path == null || !string.Equals(Path.GetFullPath(f), Path.GetFullPath(doc.Path), StringComparison.OrdinalIgnoreCase), "Choose another file: this one is the open project."); doc.P.Opened(i).Save(f); Say($"Revision {i.Name} saved to {f}"); return; }
            if (await Dlg.Ask(this, "Delete a revision", $"Delete revision {i.Name} of {i.Date}?", "Delete", "Cancel") != 0) return; doc.Edit("Delete revision", p => p.Forget(i.Name)); Say($"Revision {i.Name} deleted.");
        });
        cmd.Add("COMPAREDESIGN", "REVCOMPARE DESIGNDIFF", () => CompareForm(null));
        foreach (var (c, t) in new[] { ("REVISION", "Keep the design of the roads as it is now"), ("REVISIONS", "Compare, save or delete earlier designs"), ("COMPAREDESIGN", "Difference in quantities and money between two designs, and what causes it") }) cmd.Tips[c] = t;
    }
    async Task CompareForm(string? older)
    {
        Need(doc.P.Roads.Count > 0, "There are no roads."); var revs = doc.P.Revisions.AsEnumerable().Reverse().Select(x => RevDes + x.Name).ToList(); var from = revs.Append(FileDes).ToArray(); var to = revs.Prepend(NowDes).ToArray(); if (await Dlg.Form(this, "Compare designs", "Works out the quantities of both, and exchanges ground, alignment, profile, section and the rest one after the other to find what each change does.", Ch("Older design", older ?? from[0], from), Ch("Newer design", NowDes, to), Ch("Road", doc.Road?.Name ?? AllRoads, doc.P.Roads.Select(x => x.Name).Append(AllRoads).ToArray()), new("Stretches of (m)", Prefs.Get("RV_LEN", "100")), new("Tell stretches that differ by more than (m3)", Prefs.Get("RV_MIN", "10")), Ch("Mark them in the plan", Prefs.Get("RV_DRAW", "No"), "No", "Yes")) is not { } r) return;
        Need(r[0] != r[1], "Choose two different designs."); double len = Pos(r[3], "Stretches of"), least = Num(r[4], "Differ by more than", 0); Need(len >= 10, "Stretches must be 10 m or longer."); foreach (var (k, i) in new[] { ("RV_LEN", 3), ("RV_MIN", 4), ("RV_DRAW", 5) }) Prefs.Set(k, r[i]); DesignState a, b = StateOf(r[1]);
        if (r[0] == FileDes) { if (await Open("Older design", T("Masar project", "*.masar")) is not { } f) return; Project p; try { p = Project.Load(f); } catch (System.Text.Json.JsonException) { throw new InvalidDataException("This is not a Masar project."); } a = DesignState.Of(p, p.SurfaceOn ? p.BuildSurface() : null, Path.GetFileNameWithoutExtension(f)); } else a = StateOf(r[0]);
        Road? In(DesignState d, string n) => d.Roads.FirstOrDefault(x => x.Name == n); var pairs = new List<(Road? A, Road? B)>(); if (r[2] == AllRoads) pairs.AddRange(b.Roads.Select(x => (In(a, x.Name), (Road?)x)).Concat(a.Roads.Where(x => In(b, x.Name) == null).Select(x => ((Road?)x, (Road?)null))));
        else
        {
            var (x, y) = (In(a, r[2]), In(b, r[2])); Need(x != null || y != null, $"{r[2]} is in neither of them."); if (x == null && a.Roads.Count > 0) { const string none = "(it is a new road)"; if (await Dlg.Form(this, "Compare designs", $"{a.Title} has no road \"{r[2]}\". It may have had another name.", Ch("Its name there", a.Roads[0].Name, a.Roads.Select(q => q.Name).Append(none).ToArray())) is not { } w) return; if (w[0] != none) x = In(a, w[0]); } pairs.Add((x, y));
        }
        if (r[1] == NowDes) foreach (var (_, y) in pairs) if (y is { Pvis.Length: > 1 } && doc.Of(y) is { Cor: null } k) throw new InvalidDataException($"{y.Name}: {k.CorridorError}");
        Say("Working..."); var rates = doc.P.Rates.ToList(); var (done, notes) = await Task.Run(() => { var l = new List<Compare.Result>(); var n = new List<string>(); foreach (var (x, y) in pairs) try { if ((x ?? y)!.Pvis.Length < 2 && (y ?? x)!.Pvis.Length < 2) { n.Add($"{(y ?? x)!.Name}: it has no design profile, so it has no quantities."); continue; } l.Add(Compare.Run(a, x, b, y, rates, len)); } catch (InvalidDataException e) { n.Add($"NOT compared: {e.Message}"); } return (l, n); });
        foreach (var n in notes) Say("Warning: " + n); Need(done.Count > 0, "Nothing could be compared."); string title = $"{(done.Count == 1 ? done[0].Road : AllRoads)}: {a.Title} to {b.Title}"; double Sum(int i) => done.Sum(q => q.Items[i].Diff); string A(double v) => (Math.Abs(v) < .5 ? 0 : v).ToString("+#,0;-#,0;0", Geo.Inv); Say(done.All(q => q.Causes.Count == 0) ? "Nothing that changes quantities is different." : $"{title}: cut {A(Sum(0))} m³, fill {A(Sum(1))} m³" + (rates.Any(q => q.Rate > 0) ? $", money {A(done.Sum(q => q.Money))}." : "."));
        if (r[5] == "Yes") { var h = await H(); var made = TextLooks.Wear(TextLooks.Of(doc.P, TextLooks.Checks).Font, () => done.SelectMany(q => Compare.Draw(q, least, h)).ToList()).ToList(); if (made.Count == 0) Say("No stretch differs by that much, so nothing is marked."); else doc.Edit("Design changes", p => { foreach (var (n, c) in Compare.Layers) SiteTools.Layer(p, n, c); p.Entities.AddRange(made); }); }
        await ShowTable(title, Compare.Tables(done, a.Title, b.Title, least, notes).ToArray());
    }
}
