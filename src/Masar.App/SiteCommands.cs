using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Skia.Helpers;
using Masar.Core;
using SkiaSharp;
namespace Masar.App;

/// <summary>Native versions of the SIAC AutoLISP tools. Lengths are metres.</summary>
public sealed partial class MainWindow
{
    List<Pair>? lastPairs; double lastTol = .2; string today => DateTime.Now.ToString("dd-MM-yyyy", Geo.Inv);
    static bool Curve(Entity e) => e is LineEnt or PolyEnt or ArcEnt or CircleEnt; static bool Shape(Entity e) => e is PointEnt || SiteTools.IsOutline(e);

    /// <summary>Form whose answers are remembered under the given keys.</summary>
    async Task<string[]> Ask(string title, string? note, params (string Key, string Label, string Def, string[]? Options, bool Number)[] f)
    {
        var r = await Dlg.Form(this, title, note, f.Select(x => { var v = Prefs.Get(x.Key, x.Def); return new Dlg.F(x.Label, x.Options != null && !x.Options.Contains(v) ? x.Def : v, x.Options, x.Number); }).ToArray()) ?? throw new OperationCanceledException(); for (int i = 0; i < f.Length; i++) Prefs.Set(f[i].Key, f[i].Number && Ui.Num(r[i], out var nv) ? Ui.N(nv, 6) : r[i]); return r;
    }
    static (string, string, string, string[]?, bool) N(string key, string label, string def) => (key, label, def, null, true); static (string, string, string, string[]?, bool) O(string key, string label, params string[] o) => (key, label, o[0], o, false);
    static double D(string s) { Ui.Num(s, out var v); return v; }
    double Pos(string s, string what) { var v = D(s); Need(v > 0, $"{what} must be a positive number."); return v; }
    async Task<bool> SaveBook(string title, string name, params XSheet[] s) { Ar.Book(s); if (await SaveTo(title, name, "xlsx", "Excel workbook", TxtFile) is not { } f) { Say("The file was not saved."); return false; } if (IsTxt(f)) await File.WriteAllTextAsync(f, Xlsx.Text(s), new System.Text.UTF8Encoding(true)); else await File.WriteAllBytesAsync(f, Xlsx.Write(s)); Say("Saved " + f); Show(f); return true; }
    /// <summary>Opens a finished file in its own program (Excel, PDF viewer).</summary>
    void Show(string f) { if (!OperatingSystem.IsWindows()) return; try { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Say("Open the file yourself: no program is set for it. " + e.Message); } }
    async Task<List<SurveyPoint>> Pts(string what, string? layer = null, bool fresh = false)
    {
        var p = (await cmd.Choose($"Select {what} (Enter = {(layer == null ? "all points" : $"all on layer {layer}")})", null, true, fresh)).P; if (p.Count == 0) p = doc.P.Points.Where(q => layer == null || q.Layer() == layer).ToList(); Need(p.Count > 0, layer == null ? "There are no survey points." : $"There are no points on layer {layer}."); return p;
    }
    /// <summary>All surfaces that can give a level: the ground, saved surfaces and road designs.</summary>
    List<(string Name, Func<Surface?> Get)> Surfs()
    {
        var r = new List<(string, Func<Surface?>)>(); if (doc.Surf != null) r.Add((CurSurf, () => doc.Surf)); foreach (var s in doc.P.Surfaces) r.Add((s.Name, () => new Surface(s.Mesh.V, s.Mesh.T)));
        foreach (var d in doc.P.Roads) if (doc.Of(d).Cor is { } c) r.Add(($"{d.Name} design", () => { var (v, t) = c.Terrain(false); return new Surface(v, t); })); return r;
    }
    const string OneLevel = "One level (value)";
    /// <summary>Level source from a form answer: a named surface, or one level for all points.</summary>
    Func<Pt, double?> Level(string choice, string value, List<(string Name, Func<Surface?> Get)> s) { if (choice == OneLevel) { var v = D(value); return _ => v; } var f = s.First(x => x.Name == choice).Get()!; return f.ElevationAt; }
    static string LevelName(string choice, string value) => choice == OneLevel ? SiteTools.F3(D(value)) : choice;
    static string DefH => "0.1";

    string Free(string n) => doc.P.FreeName(n);

    void RegisterSite()
    {
        async Task Pint(bool cogo)
        {
            var s = (await cmd.Choose("Select lines / polylines / arcs / circles to intersect", Curve, false)).E; Need(s.Count > 1, "Select at least two objects."); var x = Curves.Intersections(s); if (x.Count == 0) { Say("No intersections found."); return; } List<SurveyPoint> made = new();
            doc.Edit(cogo ? "PINTC" : "PINT", p => { if (cogo) { made = SiteTools.AddPoints(p, x, "INTERSECTION-PTS", "#FF5555", "INT"); SiteTools.PutInGroup(p, "INTERSECTIONS", made.Select(m => m.Id), false); } else { SiteTools.Layer(p, "INTERSECTION-PTS", "#FF5555"); p.Entities.AddRange(x.Select(v => new PointEnt(v) { Layer = "INTERSECTION-PTS" })); } });
            Say($"{s.Count} objects, {x.Count} {(cogo ? $"survey points ({made[0].Id} to {made[^1].Id}), group INTERSECTIONS" : "points")}, layer INTERSECTION-PTS.");
        }
        cmd.Add("PINT", "", () => Pint(false)); cmd.Add("PINTC", "", () => Pint(true));
        cmd.Add("PLCOGO", "", async () =>
        {
            var s = (await cmd.Choose("Select polylines / lines / arcs / circles", Curve, false)).E; Need(s.Count > 0, "Nothing selected."); var r = await Ask("Points on polylines", null, O("PLC_MODE", "Points at", "Vertices", "Interval", "Both"), N("PLC_STEP", "Interval (m)", "5"), ("PLC_DESC", "Description", "PL", null, false)); double st = r[0] == "Vertices" ? 0 : Pos(r[1], "Interval");
            var all = s.SelectMany(e => Curves.Along(e, r[0] != "Interval", st)).ToList(); var v = Curves.Merge(all, 1e-3); List<SurveyPoint> m = new(); doc.Edit("PLCOGO", p => m = SiteTools.AddPoints(p, v, "PL-COGO-PTS", "#5BE07A", r[2].Trim())); Say($"{m.Count} points ({m[0].Id} to {m[^1].Id}) on layer PL-COGO-PTS." + (all.Count > v.Count ? $" {all.Count - v.Count} shared location(s) merged." : ""));
        });
        cmd.Add("CPRENUM", "", async () => { var s = await Pts("points to renumber"); var r = await Dlg.Form(this, "Renumber points", $"{s.Count} point(s), in the order of their present numbers.", new Dlg.F("Start number", "1")); if (r == null) return; var n = D(r[0]); Need(n >= 1 && n == Math.Floor(n) && n < 1e15, "The start number must be a whole number of 1 or more."); (int C, string F, string L, bool S) o = default; doc.Edit("CPRENUM", p => o = SiteTools.Renumber(p, s, (long)n)); Say($"{o.C} points renumbered, {o.F} to {o.L}. Coordinates unchanged; point groups updated." + (o.S ? " Numbers used by other points were skipped." : "")); });
        cmd.Add("PGELEV", "", async () =>
        {
            var s = await Pts("points"); var r = await Ask("Point group by elevation", "Above uses the lowest value only; Below uses the highest value only.", O("PGE_MODE", "Elevation", "Between", "Above", "Below"), N("PGE_LO", "Lowest (from)", "0"), N("PGE_HI", "Highest (to)", "100")); double lo = r[0] == "Below" ? double.MinValue : D(r[1]), hi = r[0] == "Above" ? double.MaxValue : D(r[2]); if (lo > hi) (lo, hi) = (hi, lo);
            var hit = s.Where(q => q.Level() is { } z && z >= lo - 1e-6 && z <= hi + 1e-6).ToList(); var txt = r[0] == "Between" ? $"{SiteTools.F3(lo)} TO {SiteTools.F3(hi)}" : r[0] == "Above" ? "ABOVE " + SiteTools.F3(lo) : "BELOW " + SiteTools.F3(hi); if (hit.Count == 0) { Say($"No points with elevation {txt}."); return; } await Group(hit, "ELEV " + txt); doc.SelectPoints(hit); side.SelectedIndex = 4;
        });
        async Task Group(List<SurveyPoint> s, string def)
        {
            if (await Dlg.Form(this, "Point group", $"{s.Count} point(s).", new Dlg.F("Group name", def, null, false)) is not { } g || g[0].Trim().Length == 0) return; var name = g[0].Trim(); bool rep = true; if (doc.P.Groups.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { var a = await Dlg.Ask(this, "Group exists", $"The group \"{name}\" already exists.", "Replace its points", "Add to it", "Cancel"); if (a is < 0 or 2) return; rep = a == 0; }
            int n = 0; doc.Edit("Point group", p => n = SiteTools.PutInGroup(p, name, s.Select(q => q.Id), rep)); Say($"Point group \"{name}\": {n} points.");
        }
        cmd.Add("PEXP", "", async () =>
        {
            var s = await Pts("points to export"); var r = await Ask("Export points", $"{s.Count} point(s). Text columns: P number, E easting, N northing, Z elevation, D description.", O("PEXP_OUT", "Output", "Excel", "Text", "Both"), O("PEXP_FMT", "Text format", SiteTools.TextFormats), O("PEXP_SEP", "Delimiter", "Comma", "Space", "Tab"), ("PEXP_PROJ", "Project name", Base, null, false), ("PEXP_CS", "Coordinate system", "-", null, false), O("PEXP_GRP", "Make a point group", "Yes", "No"));
            if (r[0] != "Excel") { var ext = r[2] == "Comma" ? "csv" : "txt"; if (await SaveTo("Save points as text", Base + "_points", ext, "Point file", OtherText(ext)) is { } f) { await File.WriteAllTextAsync(f, SiteTools.PointText(s, r[1], r[2] == "Comma" ? "," : r[2] == "Tab" ? "\t" : " "), new System.Text.UTF8Encoding(false)); Say($"{s.Count} points saved to {f} ({r[1]})."); if (r[2] == "Space" && s.Any(q => q.NoZ)) Say("Warning: points without an elevation were written with 0.000."); } }
            if (r[0] != "Text") await SaveBook("Save survey report", Base + "_Survey Report", SiteTools.Report(s, r[3], doc.Path == null ? "Untitled" : Path.GetFileName(doc.Path), r[4], today)); if (r[5] == "Yes") await Group(s, "EXPORT " + today);
        });

        cmd.Add("COLOFF", "", async () =>
        {
            var t = (await cmd.Choose("Select the THEORETICAL column outlines (closed polylines / circles)", SiteTools.IsOutline, false)).E; Need(t.Count > 0, "No outlines selected."); var a = await cmd.Choose($"Select the AS BUILT outlines and / or points (Enter = points on layer {SiteTools.BuiltLayer})", Shape, true, true); var skip = t.ToHashSet<Entity>(ReferenceEqualityComparer.Instance); if (a.E.Count + a.P.Count == 0) a.P = doc.P.Points.Where(q => q.Layer() == SiteTools.BuiltLayer).ToList();
            var ab = SiteTools.AsBuilt(a.P, a.E.Where(e => !skip.Contains(e))); Need(ab.Count > 0, "No AS BUILT points or outlines, or they are the same objects as the THEORETICAL."); var r = await Ask("Column offset", "Differences are design - actual.", N("COL_SEARCH", "Search distance (m)", "0.3"), N("COL_TOL", "Tolerance (m), red above", "0.025"), N("LBL_H", "Text height (m)", DefH), O("COL_OUT", "Excel", "Summary", "Corners", "None"));
            double max = Pos(r[0], "Search distance"), tol = Pos(r[1], "Tolerance"), h = Pos(r[2], "Text height"); List<SiteTools.Column> c = new(); doc.Edit("COLOFF", p => c = SiteTools.ColumnOffset(p, t, ab, max, tol, h)); lastPairs = c.SelectMany(x => x.Corners).ToList(); lastTol = tol;
            Say($"{c.Count} columns, {c.Count(x => x.Found)} with as-built, {c.Count(x => x.Found && x.Max > tol)} over {Ui.N(tol)} m (red). Layer COL-OFFSET."); foreach (var x in c.Where(x => x.Found).Take(50)) Say($"  {x.Name}: {x.Used} corners  dE {SiteTools.Sgn(x.DE)}  dN {SiteTools.Sgn(x.DN)}  R {SiteTools.Rot(x.Rot)}  max {SiteTools.F3(x.Max)}"); if (r[3] != "None") await SaveBook("Save column offset", Base + "_Column offset", SiteTools.ColumnSheets(c, tol, r[3] == "Summary"));
        });
        cmd.Add("COLCMP", "", async () =>
        {
            List<SurveyPoint> On(string l) => doc.P.Points.Where(q => q.Layer() == l).ToList(); var t = await cmd.Choose($"Select THEORETICAL points and / or outlines (Enter = points on layer {SiteTools.TheoLayer})", Shape, true); if (t.E.Count + t.P.Count == 0) t.P = On(SiteTools.TheoLayer); Need(t.E.Count + t.P.Count > 0, "No THEORETICAL selected."); var a = await cmd.Choose($"Select AS BUILT points and / or outlines (Enter = points on layer {SiteTools.BuiltLayer})", Shape, true, true); if (a.E.Count + a.P.Count == 0) a.P = On(SiteTools.BuiltLayer); Need(a.E.Count + a.P.Count > 0, "No AS BUILT selected.");
            var r = await Ask("Corner comparison", "Differences are THEORETICAL - AS BUILT. A level of 0 counts as unknown.", N("COL_SEARCH", "Search distance (m)", "0.3"), N("COL_TOL", "Tolerance (m), red above", "0.025"), N("CMP_GROUP", "Column size (m)", "2"), N("LBL_H", "Text height (m)", DefH)); double max = Pos(r[0], "Search distance"), tol = Pos(r[1], "Tolerance"), size = Pos(r[2], "Column size"), h = Pos(r[3], "Text height");
            (List<SiteTools.CmpColumn> Res, int T, int A) o = (new(), 0, 0); doc.Edit("COLCMP", p => o = SiteTools.Compare(p, t, a, max, tol, size, h)); lastPairs = SiteTools.PairsOf(o.Res); lastTol = tol; int n = o.Res.Sum(c => c.Rows.Count), bad = lastPairs.Count(q => q.Dist > tol);
            Say($"{o.Res.Count} columns, {n} THEORETICAL points: {lastPairs.Count - bad} OK, {bad} OUT (> {Ui.N(tol)} m), {n - lastPairs.Count} with no AS BUILT."); Say($"New points: {o.T} on {SiteTools.TheoLayer}, {o.A} on {SiteTools.BuiltLayer}. Results on layer COL-CMP."); await SaveBook("Save comparison", Base + "_Comparison", SiteTools.CompareSheet(o.Res, tol));
        });
        cmd.Add("LVLCHK", "", async () =>
        {
            var s = await Pts("AS BUILT points", SiteTools.BuiltLayer); var sf = Surfs(); var r = await Ask("Level check", "Labels show design - actual.", O("LVL_SRC", "Design level from", sf.Select(x => x.Name).Prepend(OneLevel).ToArray()), N("LVL_VALUE", "Design level (if one level)", "0"), N("LVL_TOL", "Tolerance (m), red above", "0.01"), N("LBL_H", "Text height (m)", DefH)); double tol = Pos(r[2], "Tolerance"), h = Pos(r[3], "Text height"); var f = Level(r[0], r[1], sf);
            SiteTools.LevelResult o = null!; doc.Edit("LVLCHK", p => o = SiteTools.LevelCheck(p, s, f, tol, h)); lastPairs = o.Pairs; lastTol = tol; Say($"{o.Pairs.Count} points, largest difference {SiteTools.F3(o.Largest)}, mean {SiteTools.Sgn(o.Mean)}, {o.Over} over {Ui.N(tol)} m (red). Layer LVL-CHECK." + (o.Outside > 0 ? $" {o.Outside} outside the surface (?)." : "") + (o.NoLevel > 0 ? $" {o.NoLevel} without an elevation (?)." : ""));
        });
        cmd.Add("PPLABEL", "", async () =>
        {
            var proj = doc.P.Points.Where(q => q.Src != null).Select(q => new Pair(q.Src!.Id, new(q.Src.E, q.Src.N), q.Src.Z, q.Id, q.P(), q.Level())).ToList(); const string last = "Last COLOFF / COLCMP / LVLCHK", pr = "Projected points (PPROJ)"; var src = new List<string>(); if (lastPairs is { Count: > 0 }) src.Add(last); if (proj.Count > 0) src.Add(pr); Need(src.Count > 0, "Run COLOFF, COLCMP, LVLCHK or PPROJM first."); bool lvl = src[0] == last && lastPairs!.All(q => q.Dist < 1e-9); // a level check has no plan differences
            var r = await Dlg.Form(this, "Write deviations", "Differences are design - actual.", new Dlg.F("Points from", src[0], src.ToArray()), new Dlg.F("Show", lvl ? "Level" : Prefs.Get("PPL_MODE", "Components"), new[] { "Total", "Components", "Level", "All" }), new Dlg.F("Tolerance (m), red above", Ui.N(lastTol, 4)), new Dlg.F("Text height (m)", Prefs.Get("LBL_H", DefH))); if (r == null) return; double tol = Pos(r[2], "Tolerance"), h = Pos(r[3], "Text height"); if (!lvl) Prefs.Set("PPL_MODE", r[1]); Prefs.Set("LBL_H", r[3]);
            var l = r[0] == last ? lastPairs! : proj; int over = 0; doc.Edit("PPLABEL", p => over = SiteTools.LabelPairs(p, l, r[1], tol, h)); Say($"{l.Count} labels on layer MATCH-LABELS, {over} over {Ui.N(tol)} m in red.");
        });
        async Task Proj(bool many)
        {
            var s = (await cmd.Choose(many ? "Select the lines / polylines to project onto" : "Select one line / polyline to project onto", Curve, false)).E; Need(many ? s.Count > 0 : s.Count == 1, many ? "Nothing selected." : "Select exactly one object, or use PPROJM for many."); var c = (await cmd.Choose($"Select the points to project (Enter = all except layer {SiteTools.ProjLayer})", null, true, true)).P; if (c.Count == 0) c = doc.P.Points.Where(q => q.Layer() != SiteTools.ProjLayer).ToList(); Need(c.Count > 0, "There are no survey points.");
            var r = await Ask("Project points", "The two nearest points of each object, each point used once.", N("PPROJ_MAX", "Greatest distance (m)", "1")); var max = Pos(r[0], "Distance"); List<SurveyPoint> m = new(); doc.Edit("PPROJ", p => m = SiteTools.ProjectOnto(p, s, c, 2, max)); Say(m.Count == 0 ? $"No point is within {Ui.N(max)} m at right angles." : $"{m.Count} projected points ({m[0].Id} to {m[^1].Id}) on layer {SiteTools.ProjLayer}. PPDIFF makes the Excel report.");
        }
        cmd.Add("PPROJ", "", () => Proj(false)); cmd.Add("PPROJM", "", () => Proj(true));
        cmd.Add("PPDIFF", "", async () => { var s = await Pts("projected points", SiteTools.ProjLayer); var r = await Ask("Projection report", null, N("PPD_LIMIT", "Limit (m), red above", "0.2")); var lim = Pos(r[0], "Limit"); var (sh, over, g) = SiteTools.ProjectionSheet(doc.P, s, lim); Say($"{s.Count} points, {over} with offset over {Ui.N(lim)} m." + (g > 0 ? $" {g} without a stored original: the nearest point was used, side \"?\"." : "")); await SaveBook("Save projection report", Base + "_PPROJ differences", sh); });

        cmd.Add("LVLCMP", "", async () =>
        {
            const string pick = "Select in the drawing"; List<SurveyPoint> s; if (doc.P.Groups.Count > 0) { var g = await Dlg.Form(this, "Levels comparison", null, new Dlg.F("Points from", pick, doc.P.Groups.Select(x => x.Name).Prepend(pick).ToArray())); if (g == null) return; if (g[0] == pick) s = await Pts("points"); else { s = MembersOf(g[0]); Need(s.Count > 0, "That group has no points left."); } } else s = await Pts("points");
            var sf = Surfs(); var o = sf.Select(x => x.Name).Append(OneLevel).ToArray(); var r = await Ask("Levels comparison", $"{s.Count} point(s). Thickness = actual - previous. Save surfaces with SURFSAVE or SURFIMPORT to compare them.", O("LC_PREV", "PREVIOUS level from", o), N("LC_PREVV", "   value", "0"), O("LC_DES", "DESIGN level from", o), N("LC_DESV", "   value", "0"), O("LC_ACT", "ACTUAL level from", o), N("LC_ACTV", "   value", "0"), N("LC_ROWS", "Rows per table (0 = one table)", "30"), N("LC_H", "Text height (m)", "0.5"), ("LC_TITLE", "Table title", "LEVELS COMPARISON", null, false), N("LC_ROT", "Rotation (degrees)", "0"));
            var f = new[] { Level(r[0], r[1], sf), Level(r[2], r[3], sf), Level(r[4], r[5], sf) }; double h = Pos(r[7], "Text height"); int per = (int)Math.Clamp(D(r[6]), 0, 1e6); var rows = s.OrderBy(q => q.Id, SiteTools.ById).Select(q => new SiteTools.LevelRow(q.Id, q.E, q.N, f[0](q.P()), f[1](q.P()), f[2](q.P()))).ToList(); var at = await cmd.Point("Top-left corner of the table"); int n = 0;
            doc.Edit("LVLCMP", p => n = SiteTools.LevelTables(p, rows, r[8].Trim(), $"PREVIOUS: {LevelName(r[0], r[1])}     DESIGN: {LevelName(r[2], r[3])}     ACTUAL: {LevelName(r[4], r[5])}", per, h, at.P(), D(r[9]) * Math.PI / 180)); int miss = rows.Count(x => x.Prev == null || x.Design == null || x.Actual == null); Say($"{rows.Count} points in {n} table(s) on layer SIAC-LVLCMP." + (miss > 0 ? $" {miss} point(s) outside a surface (shown as -)." : ""));
        });
        cmd.Add("SURFSAVE", "", async () => { Need(doc.Surf != null, "Build a ground surface first."); var r = await Dlg.Form(this, "Save surface", "Keeps a copy of the current ground surface under a name, for LVLCMP and LVLCHK.", new Dlg.F("Name", Free("PREVIOUS"), null, false)); if (r == null || r[0].Trim().Length == 0) return; var n = Free(r[0].Trim()); var s = doc.Surf!; doc.Edit("Save surface", p => p.Surfaces.Add(new(n, new(s.V, s.T)))); Say($"Surface saved as \"{n}\"."); });
        cmd.Add("SURFIMPORT", "", async () => { if (await Open("Import a surface to compare", T("LandXML", "*.xml", "*.landxml")) is not { } f) return; var (_, m, n) = LandXml.Read(Doc.ReadText(f)); Need(m != null, "The file has no TIN surface."); n = Free(n is { Length: > 0 } ? n : Path.GetFileNameWithoutExtension(f)); doc.Edit("Import surface", p => p.Surfaces.Add(new(n, m!))); Say($"Surface \"{n}\" added with {m!.T.Length / 3} triangles. The ground surface is unchanged."); });

        async Task Offs(bool cogo)
        {
            var s = (await cmd.Choose("Select lines / polylines / arcs / circles to offset", Curve, false)).E; Need(s.Count > 0, "Nothing selected."); var r = await Ask(cogo ? "Offset many + points" : "Offset many", "Out / In work on closed objects only.", N("MOFF_D", "Distance (m)", "1"), O("MOFF_SIDE", "Side", "Pick", "Both", "Out", "In"), O("MOFF_ERASE", "Erase originals", "No", "Yes"), O("MOFF_LAYER", "New objects on layer", "Source", "Current"), O("MOFF_COLOR", "Colour", new[] { "Source" }.Concat(Colours.Keys).ToArray()), ("MOFF_DESC", cogo ? "Point description" : "Point description (MOFFC)", "OFS", null, false));
            double d = Pos(r[0], "Distance"); Pt at = default; if (r[1] == "Pick") at = (await cmd.Point("Pick a point on the side to offset to")).P(); var done = s.Select(e => (E: e, N: SiteTools.Offset(e, d, r[1], at))).ToList(); int skip = done.Count(x => x.N.Count == 0 || r[1] == "Both" && x.N.Count < 2), none = done.Count(x => x.N.Count == 0); if (none == s.Count) { Say("Nothing could be offset with that distance and side."); return; }
            var made = done.SelectMany(x => x.N).Select(e => e with { Layer = r[3] == "Current" ? doc.Current : e.Layer, Color = r[4] == "Source" ? e.Color : Colours[r[4]] }).ToList(); var gone = done.Where(x => x.N.Count > 0).Select(x => x.E).ToHashSet<Entity>(ReferenceEqualityComparer.Instance); int pts = 0; doc.Edit("MOFF", p => { p.Entities.AddRange(made); if (r[2] == "Yes") p.Entities.RemoveAll(gone.Contains); if (cogo) pts = SiteTools.AddPoints(p, Curves.Merge(made.SelectMany(Curves.Vertices).ToList(), 1e-3), "MOFF-COGO-PTS", "#FF9A4D", r[5].Trim()).Count; });
            Say($"{s.Count - none} object(s) offset by {Ui.N(d)} m{(r[1] == "Both" ? " on both sides" : "")}" + (skip > 0 ? $"; {skip} could not take the full offset (too large for the shape, varying levels, or open)" : "") + (r[2] == "Yes" ? "; originals erased" : "") + (cogo ? $"; {pts} points on layer MOFF-COGO-PTS" : "") + ".");
        }
        cmd.Add("MOFF", "", () => Offs(false)); cmd.Add("MOFFC", "", () => Offs(true));
        cmd.Add("PLAREA", "", async () =>
        {
            var s = (await cmd.Choose("Select closed polylines / circles", e => e is PolyEnt or CircleEnt, false)).E; Need(s.Count > 0, "Nothing selected."); double h = plan.Bounds.Height / plan.Scale / 40; var pat = Prefs.Get("AREA_PAT", "Lines"); SiteTools.AreaResult Make() => SiteTools.NetArea(s, pat == "Solid" ? 0 : h / 2, pat == "Cross"); var a = Make(); if (a.Crossing) Say("Warning: some outlines cross or touch each other. The area is only right for shapes that are apart or fully inside one another."); int open = s.Count - a.Used;
            var txt = FormattableString.Invariant($"{a.Area:0.00}"); Say($"{a.Used} outline(s)" + (a.Inside > 0 ? $", {a.Inside} inside others" : "") + (open > 0 ? $", {open} open one(s) skipped" : "") + $". Area = {txt} m² (copied to the clipboard)."); if (Clipboard is { } cb) await cb.SetTextAsync(txt);
            Vtx? at = null; while (true) { var r = await cmd.Get($"Place the text \"Area = {txt} m²\" (Enter = centre), pattern now {pat}", keys: new[] { "Lines", "Cross", "Solid" }); if (r.Key != null) { pat = r.Key; Prefs.Set("AREA_PAT", pat); a = Make(); continue; } at = r.P; break; }
            var b = a.Hatch.Bounds(); var t = $"Area = {txt} m²"; var c = at?.P() ?? new Pt((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); doc.Edit("PLAREA", p => { SiteTools.Layer(p, "SIAC-AREA-HATCH", "#FF9A4D"); p.Entities.Add(a.Hatch with { Layer = "SIAC-AREA-HATCH" }); p.Entities.Add(new TextEnt(Vtx.Of(c - new Pt(PlanView.TextWidth(t) * h / 2, h / 2)), h, 0, t) { Layer = "SIAC-AREA-HATCH", Color = "#FFFFFF" }); });
        });
        cmd.Add("LBLFIX", "", async () =>
        {
            var s = await Pts("points whose labels to arrange"); var r = await Ask("Arrange point labels", "Align: neat rows along lines and around clusters. Keep: move only labels that overlap. Line: parallel to a line you pick. Angle: one angle for all. Reset: normal position.", O("LBL_MODE", "Mode", "Align", "Keep", "Line", "Angle", "Reset"), N("LBL_ANG", "Angle (degrees)", "0")); double k = doc.P.Mm(1); var fix = doc.P.Points.Select(q => (G: doc.GroupOf(q), Q: q)).Select(x => PointLook.Label(PointLook.Label(doc.P, x.G), x.Q, k, PointLook.Size(PointLook.Point(doc.P, x.G), k))).ToList(); double h = fix.Where(x => x != null).Select(x => x!.Base).DefaultIfEmpty(0).Average(); Need(h > 0, "The label style of these points says nothing (POINTLABELSTYLE)."); var mode = Enum.Parse<LabelMode>(r[0]); Entity? ln = null;
            if (mode == LabelMode.Line) { ln = (await cmd.Choose("Select the line / polyline to turn the labels parallel to", Curve, false, true)).E.FirstOrDefault(); Need(ln != null, "No line selected."); }
            var pick = s.ToHashSet(); var all = doc.P.Points; var idx = Enumerable.Range(0, all.Count).Where(i => pick.Contains(all[i])).ToList(); var o = await Task.Run(() => Labels.Arrange(all, idx, h, i => fix[i], mode, D(r[1]) * Math.PI / 180, ln)); if (!ReferenceEquals(all, doc.P.Points)) { Say("The project changed meanwhile; run LBLFIX again."); return; }
            doc.Edit("LBLFIX", p => { foreach (var (i, l) in o.Pos) p.Points[i] = p.Points[i] with { Label = l }; }); Say(mode == LabelMode.Reset ? $"{o.Moved} label(s) reset." : $"{idx.Count} point(s), {o.Moved} label(s) moved" + (o.Touching > 0 ? $", {o.Touching} still touching (too crowded): use a smaller height (POINTLABELSTYLE) or a larger scale." : ", none overlapping."));
        });
    }
    internal static readonly Dictionary<string, string> Colours = new() { ["Red"] = "#FF5555", ["Yellow"] = "#FFD84D", ["Green"] = "#5BE07A", ["Cyan"] = "#4DDCF0", ["Blue"] = "#5B9BFF", ["Magenta"] = "#E07BFF", ["Orange"] = "#FF9A4D", ["White"] = "#FFFFFF" };
    static readonly Dictionary<string, (double W, double H)> Papers = new() { ["A3"] = (297, 420), ["A4"] = (210, 297), ["A2"] = (420, 594), ["A1"] = (594, 841), ["A0"] = (841, 1189) };

    // ---- interface ----
    Control SiteRibbon(Func<string, string, string, string, Button> B, Func<string, Button[], Control> G, Func<Control[], ScrollViewer> P)
    {
        const string col = "M6,6 L18,6 L18,18 L6,18 Z M9,9 L21,9 L21,21 L9,21 Z", lvl = "M2,18 L22,18 M6,18 L6,9 M12,18 L12,5 M18,18 L18,11", tab = "M3,4 L21,4 L21,20 L3,20 Z M3,9 L21,9 M3,14 L21,14 M10,4 L10,20", x = "M4,20 L20,4 M4,4 L20,20 M9,12 A3,3 0 1 1 15,12 A3,3 0 1 1 9,12", line = "M3,19 L10,8 L21,5 M2,18 L4,20 M9,7 L11,9 M20,4 L22,6", txt = "M4,7 L20,7 M4,12 L16,12 M4,17 L12,17";
        return P(new[] {
            G("Point groups", new[] { B("New", "M4,6 A2,2 0 1 1 8,6 A2,2 0 1 1 4,6 M4,18 A2,2 0 1 1 8,18 A2,2 0 1 1 4,18 M12,6 L21,6 M12,18 L21,18 M16,9 L16,15 M13,12 L19,12", "POINTGROUP", "Make a point group by number, description, layer or elevation"), B("Select", "M4,6 A2,2 0 1 1 8,6 A2,2 0 1 1 4,6 M12,6 L21,6 M4,18 L10,18 M12,11 L20,18 L16,18 L14,22 Z", "PGSELECT", "Select the points of a group") }), G("Points", new[] { B("PINT", x, "PINT", "Points at intersections"), B("PINTC", x, "PINTC", "Survey points at intersections"), B("PLCOGO", line, "PLCOGO", "Survey points on polylines"), B("CPRENUM", "M4,6 L8,4 L8,20 M12,8 A4,4 0 0 1 20,8 L12,20 L20,20", "CPRENUM", "Renumber points without gaps"), B("PGELEV", lvl, "PGELEV", "Point group by elevation"), B("LBLFIX", txt, "LBLFIX", "Arrange point labels"), B("PEXP", tab, "PEXP", "Export points: survey report and text") }),
            G("As-built", new[] { B("COLOFF", col, "COLOFF", "Column shift and rotation"), B("COLCMP", col, "COLCMP", "Column corner comparison"), B("LVLCHK", lvl, "LVLCHK", "Check levels against the design"), B("LVLCMP", tab, "LVLCMP", "Levels comparison table"), B("PPLABEL", txt, "PPLABEL", "Write deviations on the drawing") }),
            G("Projection", new[] { B("PPROJM", "M3,18 L21,18 M8,5 L8,18 M16,8 L16,18", "PPROJM", "Project points onto lines"), B("PPDIFF", tab, "PPDIFF", "Excel report of projected points") }),
            G("Surfaces", new[] { B("Save copy", "M2,20 L8,5 L15,17 L22,7 M2,20 L15,17", "SURFSAVE", "Keep the ground surface under a name"), B("Import", "M12,3 L12,15 M7,10 L12,15 L17,10 M4,20 L20,20", "SURFIMPORT", "Add a LandXML surface to compare") }),
            G("Drawing", new[] { B("MOFF", "M4,20 L4,4 M10,20 L10,4 M16,20 L16,4", "MOFF", "Offset many objects"), B("MOFFC", "M4,20 L4,4 M12,20 L12,4 M9,4 L15,4 M9,20 L15,20", "MOFFC", "Offset many + survey points"), B("PLAREA", "M4,4 L20,4 L20,20 L4,20 Z M4,12 L12,4 M4,20 L20,4 M12,20 L20,12", "PLAREA", "Net area with hatch"), B("PLOTW", "M6,9 L6,3 L18,3 L18,9 M3,9 L21,9 L21,17 L3,17 Z M7,14 L17,14 L17,21 L7,21 Z", "PLOTW", "Plot a window to PDF") }) });
    }
    readonly TextBlock ptInfo = Ui.Txt(""); readonly StackPanel groups = new() { Spacing = 2 }, saved = new() { Spacing = 2 };
    Control PointPane() => Ui.Col(ptInfo, Ui.Head("Point groups"), Ui.Txt("The first group in the list that holds a point decides its colour and whether it shows. Click a name to select its points.", Ui.Dim, 11), groups, Ui.Row(Ui.Btn("New group", () => cmd.Run("POINTGROUP"), "Selected survey points are put in it")));
    void FillPoints()
    {
        Control Row(string text, Action? click, Action del, string tip = "Select these points") { var g = new Grid { ColumnDefinitions = new("*,24") }; Control t = click == null ? Ui.Txt(text) : Ui.Btn(text, click, tip); if (t is Button b) { b.Background = Brushes.Transparent; b.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch; } var x = new Button { Content = "×", Background = Brushes.Transparent, Padding = new(5, 0) }; x.Click += (_, _) => del(); Grid.SetColumn(x, 1); g.Children.Add(t); g.Children.Add(x); return g; }
        int tool = doc.P.Points.Count(p => !p.Ground()); ptInfo.Text = $"{doc.P.Points.Count - tool} ground point(s), {tool} made by tools (never in the surface)."; saved.Children.Clear();
        FillGroups();
        foreach (var s in doc.P.Surfaces) saved.Children.Add(Row($"{s.Name}  ({s.Mesh.T.Length / 3} triangles{(s.Def == null ? ", fixed" : "")})", () => MakeCurrent(s), () => doc.Edit("Delete surface", p => p.Surfaces.Remove(s)), "Make this the current surface")); FillEdits(); if (doc.P.Surfaces.Count == 0) saved.Children.Add(Ui.Txt("None yet.", Ui.Dim));
    }
}
