using Masar.Core;
namespace Masar.App;

/// <summary>Surface colours by elevation or slope.</summary>
public sealed record ShadeStyle(bool Slope, int Count)
{
    static readonly int[] Level = { 0x2B5C8A, 0x3F8F7F, 0x7FA650, 0xD1B24A, 0xC0733A, 0x8E3B3B }, Steep = { 0x2E7D4F, 0x9BB04A, 0xE0B83F, 0xD9772E, 0xB03030 };
    public string[] Colors { get; } = Enumerable.Range(0, Count).Select(i => { var s = Slope ? Steep : Level; double t = Count == 1 ? 0 : (double)i / (Count - 1) * (s.Length - 1); int k = Math.Min(s.Length - 2, (int)t); double f = t - k; int C(int b) => (int)Math.Round((s[k] >> b & 255) * (1 - f) + (s[k + 1] >> b & 255) * f); return $"#{C(16):X2}{C(8):X2}{C(0):X2}"; }).ToArray();
    public double[] Limits(Surface s) { double lo, hi; if (Slope) { lo = 0; hi = Enumerable.Range(0, s.T.Length / 3).Select(i => s.Gradient(3 * i).Len() * 100).DefaultIfEmpty(1).Max(); } else { var t = s.Stats(); lo = t.MinZ; hi = t.MaxZ; } if (hi - lo < 1e-9) hi = lo + 1; if (Slope && Count == 5) return new double[] { 0, 2, 5, 10, 25, Math.Max(hi, 26) }; return Enumerable.Range(0, Count + 1).Select(i => lo + (hi - lo) * i / Count).ToArray(); }
    public List<(Pt[] Poly, int Band)> Of(Surface s) => Terrain.Bands(s, Limits(s), Slope);
}

/// <summary>Results that follow the design: what each of them depends on, how it is made, and when it is made again.</summary>
public sealed partial class Doc
{
    public sealed record Sheet_(string Name, string[] Head, List<string[]> Rows);
    static readonly Dictionary<string, string> Kinds = new()
    {
        ["road-surface"] = "Corridor surface", ["road-lines"] = "Corridor lines", ["road-points"] = "Corridor points", ["road-boundary"] = "Corridor boundary", ["road-sections"] = "Cross-sections", ["road-profileview"] = "Profile drawing", ["road-station"] = "Station label", ["road-mass"] = "Mass haul diagram", ["road-haul"] = "Mass haul table", ["road-progress"] = "Progress strip", ["road-checks"] = "Inspection list", ["check-table"] = "Inspection report", ["check-draw"] = "Inspection marks", ["cert-table"] = "Payment certificate", ["net-clash"] = "Utility check", ["net-clashmarks"] = "Utility marks", ["road-design"] = "Design check", ["road-designmarks"] = "Design marks", ["roundabout"] = "Roundabout", ["road-align"] = "Alignment table", ["road-profile"] = "Profile table", ["road-quantities"] = "Quantities table", ["road-super"] = "Superelevation table",
        ["grading-surface"] = "Grading surface", ["grading-lines"] = "Grading edge lines", ["gradings-list"] = "Gradings table", ["junction-surface"] = "Intersection surface", ["junction-label"] = "Intersection label", ["junction-returns"] = "Curb return table", ["junctions-list"] = "Intersections table", ["net-draw"] = "Network drawing", ["net-parts"] = "Pipe table", ["net-flow"] = "Flow table", ["net-trench"] = "Trench table", ["net-storms"] = "Return period table", ["net-catch"] = "Catchment table",
        ["storm-list"] = "Rain table", ["storm-graph"] = "Rain curves", ["road-inlets"] = "Inlet table", ["surface-catch"] = "Catchment", ["pond-stages"] = "Pond storage table", ["pond-route"] = "Pond table", ["pond-graph"] = "Pond graph", ["hydro-table"] = "Hydrograph table", ["hydro-graph"] = "Hydrograph",
        ["line-points"] = "Feature line table", ["parcel-list"] = "Parcels table", ["parcel-labels"] = "Parcel labels", ["parcel-sides"] = "Table of parcel sides", ["sheets-list"] = "Sheets table", ["point-list"] = "Points table", ["volume-table"] = "Volume table", ["volume-surface"] = "Volume surface", ["surface-legend"] = "Surface legend", ["surface-spot"] = "Spot level", ["surface-spots"] = "Spot levels", ["surface-slope"] = "Slope label", ["surface-contours"] = "Extracted contours", ["surface-contourline"] = "Contour labels"
    };
    public static string KindName(Link l) => Kinds.GetValueOrDefault(l.Kind, l.Kind) + (l.Source == "" ? "" : $" of {l.Source}");
    /// <summary>False: changed results are only marked, until UPDATEALL.</summary>
    public bool Auto { get; set; } = true;
    /// <summary>Something to tell after a change: what was updated or let go.</summary>
    public event Action<string>? Notice;
    public int Waiting => P.Links.Count(l => l.Stale != null);
    Dictionary<int, object?[]> keys = new(); HashSet<int>? force;
    static string F(double v, string f = "0.000") => v.ToString(f, Geo.Inv); static string F3(double v) => v.ToString("0.###", Geo.Inv); static string N(double v, int d) => v.ToString("0." + new string('#', d), Geo.Inv); static double D(string s) => double.Parse(s, Geo.Inv);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }

    Road RoadBy(string n) => P.Roads.FirstOrDefault(r => r.Name == n) ?? throw new InvalidDataException($"The road \"{n}\" is not in the project.");
    Grading GradingBy(string n) => P.Gradings.FirstOrDefault(r => r.Name == n) ?? throw new InvalidDataException($"The grading \"{n}\" is not in the project.");
    Junction JunctionBy(string n) => P.Junctions.FirstOrDefault(r => r.Name == n) ?? throw new InvalidDataException($"The intersection \"{n}\" is not in the project.");
    PipeNetwork NetBy(string n) => P.Networks.FirstOrDefault(r => r.Name == n) ?? throw new InvalidDataException($"The network \"{n}\" is not in the project.");
    RoadCalc Al(string n) { var k = Of(RoadBy(n)); Need(k.Al.Elems.Count > 0, $"{n} has no valid alignment."); return k; }
    Corridor CorBy(string n) { var k = Of(RoadBy(n)); return k.Cor ?? throw new InvalidDataException(k.CorridorError ?? $"{n} has no corridor."); }
    Surface Ground_() => Surf ?? throw new InvalidDataException(SurfError ?? "There is no current surface.");
    /// <summary>A surface by its name; empty = the current one, "road design" = the finished level of a corridor.</summary>
    public Surface SurfaceBy(string n) { if (n == "" || n == P.SurfaceName) return Ground_(); if (P.Surfaces.FirstOrDefault(s => s.Name == n) is { } o) return meshes.GetValue(o.Mesh, m => new(m.V, m.T)); if (n.EndsWith(" design") && P.Roads.Any(r => r.Name == n[..^7])) { var (v, t) = CorBy(n[..^7]).Terrain(false); return new(v, t); } throw new InvalidDataException($"The surface \"{n}\" is not in the project."); }
    object? SurfaceKey(string n) => n == "" || n == P.SurfaceName ? Surf : P.Surfaces.FirstOrDefault(s => s.Name == n)?.Mesh as object ?? (n.EndsWith(" design") && P.Roads.FirstOrDefault(r => r.Name == n[..^7]) is { } r ? Of(r) : null);
    /// <summary>Parcels of a link: "*" = all of them, otherwise their titles.</summary>
    List<ParcelEnt> LotsBy(IEnumerable<string> names) { var all = P.Entities.OfType<ParcelEnt>(); var n = names.ToHashSet(); return n.Contains("*") ? all.ToList() : all.Where(p => n.Contains(p.Title())).ToList(); }
    static string Ratio(Layout l) => string.Join(", ", l.Charts.Length > 0 ? l.Charts.Select(Charts.Ratio).Distinct() : l.Views.Select(v => "1:" + N(v.Scale, 3)).Distinct());

    /// <summary>What a result depends on. When one of these is another object, or another value, the result is made again.</summary>
    object?[] Inputs(Link l)
    {
        object? R() => P.Roads.FirstOrDefault(r => r.Name == l.Source) is { } r ? Of(r) : null; IEnumerable<object?> all = l.Kind switch
        {
            "net-clash" or "net-clashmarks" => P.Networks.Cast<object?>().Concat(P.Clearances), "road-design" or "road-designmarks" => P.Networks.Cast<object?>().Prepend(R()), "road-progress" or "road-checks" => P.Checks.Where(c => c.Road == l.Source).Cast<object?>().Prepend(R()), "check-table" or "check-draw" => P.Checks.FirstOrDefault(c => c.Name == l.Source) is { } ck ? new object?[] { ck, P.Roads.FirstOrDefault(r => r.Name == ck.Road)?.Equations } : new object?[] { null }, "cert-table" => new object?[] { P.Certificates.FirstOrDefault(c => $"{c.No}" == l.Source) }, "road-inlets" => new[] { R(), P.Storms.FirstOrDefault(s => s.Name == l.Args[9]) }, "road-sections" => P.Networks.Cast<object?>().Prepend(R()), "road-profileview" => P.Roads.Select(r => (object?)Of(r)).Concat(P.Networks).Concat(P.Surfaces.Where(s => RoadGrounds(l.Source).Contains(s.Name)).Select(s => s.Mesh)).Append(R()),
            "grading-surface" or "grading-lines" => P.Gradings.FirstOrDefault(g => g.Name == l.Source) is { } g ? new object?[] { g, P.FeatureLine(g.Line), TargetOf(g), l.Args.Contains("both") ? Surf : null } : new object?[] { null },
            "gradings-list" => P.Gradings.SelectMany(g => new object?[] { g, P.FeatureLine(g.Line), TargetOf(g) }), "junctions-list" => P.Junctions.SelectMany(Of_).Append(Surf), "junction-surface" or "junction-label" or "junction-returns" => P.Junctions.FirstOrDefault(j => j.Name == l.Source) is { } j ? Of_(j).Append(Surf) : new object?[] { null },
            "net-trench" => P.Networks.FirstOrDefault(n => n.Name == l.Source) is { } n ? new object?[] { n, SurfaceOf(n) } : new object?[] { null }, "net-draw" or "net-parts" or "net-flow" or "net-catch" => new object?[] { P.Networks.FirstOrDefault(n => n.Name == l.Source) }, "line-points" => new object?[] { P.FeatureLine(l.Source) }, "net-storms" => P.Storms.Cast<object?>().Prepend(P.Networks.FirstOrDefault(n => n.Name == l.Source)), "storm-list" or "storm-graph" => P.Storms, "pond-stages" => new[] { SurfaceKey(l.Args[3]) }, "pond-route" or "pond-graph" => new[] { SurfaceKey(l.Args[3]), P.Storms.FirstOrDefault(s => s.Name == l.Args[17]) }, "hydro-table" or "hydro-graph" => new object?[] { P.Storms.FirstOrDefault(s => s.Name == l.Args[7]) },
            "parcel-list" or "parcel-labels" or "parcel-sides" => LotsBy(l.Args.Skip(l.Kind == "parcel-sides" ? 4 : 3)), "sheets-list" => P.Layouts.Select(x => (object?)$"{x.Name}|{x.Title.Number}|{x.Title.Drawing}|{Ratio(x)}|{x.W}|{x.H}|{x.Title.Rev}"), "point-list" => PointsBy(l).Select(q => (object?)(q.Id, q.E, q.N, q.Z, q.NoZ, q.Desc)),
            "volume-table" or "volume-surface" => new[] { SurfaceKey(l.Args[1]), SurfaceKey(l.Args[2]) }, "surface-contours" => new object?[] { Contours }, "surface-contourline" => new object?[] { Contours, P.Major }, "roundabout" => P.Roads.Select(r => (object?)Of(r)), _ => l.Family == "surface" ? new object?[] { Surf } : new[] { R() }
        }; return all.ToArray();
        IEnumerable<object?> Of_(Junction j) => new object?[] { j }.Concat(new[] { j.Main, j.Side }.Select(n => P.Roads.FirstOrDefault(r => r.Name == n) is { } r ? (object?)Of(r) : null));
    }
    /// <summary>Other results that this one is made from.</summary>
    int[] Sources(Link l)
    {
        int? S(string? n) => P.Surfaces.FirstOrDefault(s => s.Name == n)?.Link; IEnumerable<int?> G(Grading g) => new[] { S(g.Target), P.FeatureLine(g.Line)?.Link };
        return (l.Kind switch { "volume-table" or "volume-surface" => l.Args.Skip(1).Take(2).Select(S), "pond-stages" or "pond-route" or "pond-graph" => new[] { S(l.Args[3]) }, "grading-surface" or "grading-lines" => P.Gradings.Where(g => g.Name == l.Source).SelectMany(G), "gradings-list" => P.Gradings.SelectMany(G), "line-points" => new[] { P.FeatureLine(l.Source)?.Link }, "net-trench" => P.Networks.Where(n => n.Name == l.Source).Select(n => S(n.Surface)), "road-profileview" => RoadGrounds(l.Source).Concat(Targets(l.Source)).Select(S), "junction-surface" or "junction-label" or "junction-returns" => P.Junctions.Where(j => j.Name == l.Source).SelectMany(j => Targets(j.Main).Concat(Targets(j.Side))).Select(S), _ => l.Family == "road" ? Targets(l.Source).Select(S) : Array.Empty<int?>() }).OfType<int>().ToArray();
    }
    IEnumerable<string> Targets(string road) => P.Roads.FirstOrDefault(r => r.Name == road) is { } r ? TargetNames(r) : Array.Empty<string>();
    IEnumerable<string> RoadGrounds(string road) => P.Roads.FirstOrDefault(r => r.Name == road)?.Grounds.Select(g => g.Surface).OfType<string>() ?? Array.Empty<string>();
    List<SurveyPoint> PointsBy(Link l) { var n = l.Args.Skip(5).ToHashSet(); return P.Points.Where(q => n.Contains(q.Id)).OrderBy(q => q.Id, SiteTools.ById).ToList(); }
    static bool Same(object?[] a, object?[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (!ReferenceEquals(a[i], b[i]) && !(a[i] is string or ValueType && a[i]!.Equals(b[i]))) return false; return true; }

    // ---- making ----
    /// <summary>Tables that a link of a table kind consists of; args after the first three are the settings of that table.</summary>
    public List<Sheet_> Tables(Link l)
    {
        var r = new List<Sheet_>(); void T(string n, string[] h, List<string[]> w) => r.Add(new(n, h, w)); static string Mm(double d) => N(d * 1000, 1); static string A(double v) => F(v, "0.00"); var a = l.Args;
        switch (l.Kind)
        {
            case "road-align": { var k = Al(l.Source); T("Curves", Route.CurveHead, Route.CurveTable(k.Al)); T("Elements", Route.ElemHead, Route.ElemTable(k.Al)); break; }
            case "road-profile":
                {
                    var k = Al(l.Source); Need(k.Pr.Valid && k.Road.Pvis.Length > 1, $"{l.Source} has no valid design profile."); var lv = new List<string[]>(); double st = k.Road.Interval; var at = new SortedSet<double> { k.Pr.Start, k.Pr.End }; foreach (var i in k.Al.Ticks(st, k.Pr.Start, k.Pr.End)) at.Add(i); foreach (var c in k.Pr.Curves) { at.Add(c.Bvc); at.Add(c.Evc); if (c.ExtremeS is { } x) at.Add(x); }
                    foreach (var s in at) { if (s < k.Al.Start - 1e-6 || s > k.Al.End + 1e-6) continue; var g = Surf?.ElevationAt(k.Al.At(s).P); var d = k.Pr.ZAt(s); lv.Add(new[] { k.Al.Sta(s), g is { } e ? F3(e) : "", d is { } b ? F3(b) : "", g != null && d != null ? F3(d.Value - g.Value) : "", F3((k.Pr.GradeAt(s) ?? 0) * 100) }); } T("Vertical points", Grade.Head, Grade.Table(k.Pr, k.Al)); T("Levels", new[] { "Station", "Ground", "Design", "Design - ground", "Grade %" }, lv); break;
                }
            case "road-super": { var q = RoadBy(l.Source); T("Cross slopes", new[] { "Station", "Left %", "Right %" }, q.Super.Select(p => new[] { Of(q).Al.Sta(p.S), F3(p.L), F3(p.R) }).ToList()); break; }
            case "road-quantities":
                {
                    var c = CorBy(l.Source); var kf = RoadBy(l.Source).FillFactor; var (n, rows, t) = c.Materials(); var tot = new List<string[]> { new[] { "Cut", A(c.Cut) }, new[] { "Fill", A(c.Fill) }, new[] { $"Net (cut - fill x {N(kf, 3)})", A(c.Cut - c.Fill * kf) } }; tot.AddRange(n.Select((m, i) => new[] { m, A(t[i]) }));
                    T("Totals", new[] { "Item", "Volume m3" }, tot); T("Earthwork", new[] { "Station", "Cut m2", "Fill m2", "Cut m3", "Fill m3", "Total cut", "Total fill", "Mass" }, c.Volumes.Select(v => new[] { Of(RoadBy(l.Source)).Al.Sta(v.S), A(v.CutA), A(v.FillA), A(v.Cut), A(v.Fill), A(v.CumCut), A(v.CumFill), A(v.Mass) }).ToList()); T("Pavement areas", n.Select(m => m + " m2").Prepend("Station").ToArray(), n.Count == 0 ? new() : rows.Select(x => x.Area.Select(A).Prepend(Of(RoadBy(l.Source)).Al.Sta(x.S)).ToArray()).ToList()); break;
                }
            case "road-haul": { var c = CorBy(l.Source); T("Mass haul", MassHaul.Head, MassHaul.Table(MassHaul.Run(c.Volumes.Select(v => (v.S, v.Mass)).ToList(), D(a[3])), Al(l.Source).Al)); break; }
            case "net-clash" or "road-design": CheckTables(l, T); break;
            case "check-table" or "road-checks" or "cert-table": WorkTables(l, T); break;
            case "junction-returns": foreach (var c in (Joined(JunctionBy(l.Source)) is var (q, e) ? q ?? throw new InvalidDataException(e ?? "The intersection cannot be made.") : null!).Returns) { double d = 0; var rows = new List<string[]>(); for (int i = 0; i < c.Edge.Count; i++) { double g = i + 1 < c.Edge.Count ? (c.Edge[i + 1].Z - c.Edge[i].Z) / c.Edge[i].P().Dist(c.Edge[i + 1].P()) * 100 : 0; rows.Add(new[] { $"{i + 1}", F(d), F(c.Edge[i].X), F(c.Edge[i].Y), F(c.Edge[i].Z), i + 1 < c.Edge.Count ? F(g, "0.00") : "" }); if (i + 1 < c.Edge.Count) d += c.Edge[i].P().Dist(c.Edge[i + 1].P()); } T($"{c.Name}, R {N(c.R, 3)}, L {N(c.Length, 2)}", new[] { "Point", "Distance", "Easting", "Northing", "Level", "Grade ahead %" }, rows); } break;
            case "junctions-list": T("Intersections", new[] { "Name", "Main road", "Station", "Side road", "Station", "Angle", "Radii", "Pavement m2", "Cut m3", "Fill m3", "Note" }, P.Junctions.Select(j => { var (r, e) = Joined(j); var t = new[] { j.Name, j.Main, "", j.Side, "", "", "", "", "", "", e ?? "" }; if (r == null) return t; t[2] = Of(RoadBy(j.Main)).Al.Sta(r.SMain); t[4] = Of(RoadBy(j.Side)).Al.Sta(r.SSide); t[5] = N(r.Skew, 1); t[6] = string.Join(" ", r.Returns.Select(c => N(c.R, 3))); t[7] = N(new Surface(r.Pave.V, r.Pave.T).Stats().Area2D, 1); if (Surf is { } g) try { var v = Junctions.Volumes(r, g); t[8] = N(v.Cut, 1); t[9] = N(v.Fill, 1); } catch (InvalidDataException x) { t[10] = x.Message; } if (r.Notes.Count > 0) t[10] = string.Join(" ", r.Notes); return t; }).ToList()); break;
            case "gradings-list": T("Gradings", new[] { "Name", "Feature line", "Side", "Criteria", "Cut m3", "Fill m3", "Note" }, P.Gradings.Select(g => { var t = new[] { g.Name, g.Line, g.Side.ToString(), string.Join("; ", g.Steps.Select(s => s.Text(g.Target ?? "ground"))), "", "", "" }; var (r, e) = Graded(g); if (r == null) { t[6] = e ?? ""; return t; } if (TargetOf(g) is { } tg) if (r.Mesh.T.Length == 0) t[6] = "The grading has no triangles."; else try { var v = Terrain.Between(tg, new(r.Mesh.V, r.Mesh.T)); t[4] = N(v.Cut, 1); t[5] = N(v.Fill, 1); } catch (InvalidDataException x) { t[6] = x.Message; } if (r.Missed > .01 && t[6] == "") t[6] = $"{F3(r.Missed)} m does not reach the target"; return t; }).ToList()); break;
            case "net-parts":
                {
                    var n = NetBy(l.Source); T("Pipes", new[] { "Pipe", "From", "To", "Diameter mm", "Material", "Length m", "Slope %", "Invert start", "Invert end" }, n.P.Select(p => { double L = Drainage.Len(n, p); return new[] { p.Name, p.From, p.To, Mm(p.D), p.Material, N(L, 2), F((p.Z0 - p.Z1) / L * 100), F(p.Z0), F(p.Z1) }; }).ToList());
                    T("Structures", new[] { "Structure", "Kind", "Easting", "Northing", "Rim", "Bottom", "Depth m" }, n.S.Select(s => { var b = Drainage.Bottom(n, s); return new[] { s.Name, s.Kind.ToString(), F(s.X), F(s.Y), F(s.Rim), F(b), A(s.Rim - b) }; }).ToList()); break;
                }
            case "net-flow":
                {
                    var m = NetBy(l.Source); var f = Drainage.Analyze(m); T("Pipes", new[] { "Pipe", "From", "To", "Diameter mm", "Length m", "Slope %", "C x A ha", "Time min", "Rain mm/h", "Flow l/s", "Capacity l/s", "Used %", "Speed m/s", "Depth %", "Water start", "Water end" }, f.Pipes.Select(p => new[] { p.P.Name, p.P.From, p.P.To, Mm(p.P.D), A(p.L), F(p.Slope * 100), F(p.CA, "0.0000"), A(p.T), F(p.I, "0.0"), F(p.Q * 1000, "0.0"), F(p.Full * 1000, "0.0"), p.Full > 0 ? F(p.Q / p.Full * 100, "0") : "-", A(p.V), F(p.Depth * 100, "0"), A(p.H0), A(p.H1) }).ToList());
                    T("Structures", new[] { "Structure", "Rim", "Bottom", "Water level", "Below the rim m" }, m.S.Select(s => { bool h = f.Head.TryGetValue(s.Name, out var w); return new[] { s.Name, A(s.Rim), A(Drainage.Bottom(m, s)), h ? A(w) : "-", h ? A(s.Rim - w) : "-" }; }).ToList()); break;
                }
            case "net-trench":
                {
                    var n = NetBy(l.Source); var t = Drainage.Trenches(n, SurfaceOf(n), D(a[3]), D(a[4]), D(a[5])); var rows = t.Select(x => new[] { x.P.Name, Mm(x.P.D), A(x.L), A(x.MinCover), A(x.MaxDepth), A(x.Dig), A(x.Bed), A(x.Pipe), A(x.Back) }).ToList(); rows.Add(new[] { "Total", "", A(t.Sum(x => x.L)), "", "", A(t.Sum(x => x.Dig)), A(t.Sum(x => x.Bed)), A(t.Sum(x => x.Pipe)), A(t.Sum(x => x.Back)) });
                    T("Trenches", new[] { "Pipe", "Diameter mm", "Length m", "Least cover m", "Deepest m", "Excavation m3", "Bed m3", "Pipe m3", "Backfill m3" }, rows); T("Lengths", new[] { "Diameter mm", "Material", "Length m", "Pipes" }, n.P.GroupBy(p => (p.D, p.Material)).OrderBy(g => g.Key.D).Select(g => new[] { Mm(g.Key.D), g.Key.Material, A(g.Sum(p => Drainage.Len(n, p))), $"{g.Count()}" }).ToList()); break;
                }
            case "net-storms" or "net-catch" or "storm-list" or "road-inlets" or "pond-stages" or "pond-route" or "hydro-table": RainTables(l, T); break;
            case "line-points": T("Points", Feature.Head, Feature.Table(P.FeatureLine(l.Source) ?? throw new InvalidDataException($"The feature line \"{l.Source}\" is not in the drawing."))); break;
            case "parcel-list": { var s = LotsBy(a.Skip(3)); Need(s.Count > 0, "The parcels of the table are gone."); T($"Total {F(s.Sum(p => p.Area()), "#,0.00")} m2", Parcels.ListHead, Parcels.List(s)); break; }
            case "parcel-sides": ParcelSides(LotsBy(a.Skip(4)), true, 1, D(a[3]), out var ln, out var cv); T("Lines", new[] { "Line", "Length", "Azimuth" }, ln); T("Curves", new[] { "Curve", "Radius", "Delta", "Length", "Chord", "Chord azimuth" }, cv); break;
            case "sheets-list": T("Sheets", new[] { "No", "Sheet", "Drawing number", "Title", "Scale", "Paper mm", "Rev" }, P.Layouts.Select((x, i) => new[] { $"{i + 1}", x.Name, x.Title.Number, x.Title.Drawing, Ratio(x), $"{N(x.W, 3)} x {N(x.H, 3)}", x.Title.Rev }).ToList()); break;
            default: throw new InvalidDataException($"Unknown kind of result \"{l.Kind}\". It may come from a newer version of the program.");
        }
        return r;
    }
    /// <summary>Settings of a roundabout from the settings of its link.</summary>
    public static Roundabout.Setup Round(string[] a) => new(D(a[0]), D(a[1]), D(a[2]), D(a[3]), D(a[4]), D(a[5]), D(a[6]), D(a[7]), D(a[8]), D(a[9]), a[10] != "Left");
    /// <summary>Approaches that the alignments of the project make at a place; the width of each road is that of its lanes.</summary>
    public (List<Roundabout.Leg> Legs, List<string> Notes) Legs(Pt c, Roundabout.Setup u) => Roundabout.Legs(c, P.Roads.Select(r => { var k = Of(r); return (r.Name, k.Al, (Func<double, bool, double>)((s, right) => { try { return Corridor.Edge(r, new(new Pvi[] { new(k.Al.Start, 0), new(k.Al.End, 0) }), Math.Clamp(s, k.Al.Start, k.Al.End), right, null).In[^1].X; } catch (InvalidDataException) { return r.Section.LaneWidth; } })); }), u.Diameter / 2, u.Reach);
    static readonly (string, string)[] SurfText = { ("C-TOPO-TEXT", "#E8B878") };
    static TextEnt Lbl(Pt centre, double h, double angle, string s) { var u = Pt.Polar(angle); return new(Vtx.Of(centre - u * (TextEnt.Wide(s, null) * h / 2) - new Pt(-u.Y, u.X) * (h / 2)), h, angle, s); }
    static Made On(string layer, string color, IEnumerable<Entity> e) => new(e.Select(x => x with { Layer = layer }).ToList()) { Layers = new[] { (layer, color) } };
    /// <summary>Makes a result from the design as it is now. Nothing is stored.</summary>
    public Made Make(Link l) { var font = TextLooks.Of(P, TextLooks.OfLink(l.Kind)).Font; if (font == null) return Make_(l); var m = TextLooks.Under(font, () => Make_(l)); return m with { Items = TextLooks.Dress(font, m.Items) }; }
    /// <summary>The label of a result in the style of its kind; null when the kind looks as usual.</summary>
    IReadOnlyList<Entity>? Styled(string kind, Link l, double h, Pt at, double dir, Func<string, object?> get) => LabelKinds.Of(P, kind) is not { } s ? null : LabelKinds.Put(s, at, dir, l.Paper is { } mm && mm > 0 ? h / mm : P.Mm(1), get)?.Items() ?? new List<Entity>();
    Func<string, object?> AtRoad(string road, double s) { var k = Al(road); return LabelKinds.OfStation(k.Road, k.Al, s, "", Surf is { } g ? g.ElevationAt : null, k.Pr.ZAt); }
    Made Make_(Link l)
    {
        var a = l.Args; const string gold = "#E8B878", text = "C-TOPO-TEXT"; static Made Mesh(MeshData m) { Need(m.T.Length > 0, "The result has no triangles."); return new(Array.Empty<Entity>()) { Mesh = m }; } static PolyEnt Poly(IEnumerable<Vtx> v, bool closed = false) => new(v.ToArray(), closed);
        switch (l.Kind)
        {
            case "road-surface": return Mesh(CorBy(l.Source).Terrain(a[0] == "datum"));
            case "road-lines": { var e = CorBy(l.Source).Lines().Where(x => a[0] == "" || x.Code == a[0]).Select(x => (Entity)Poly(x.P.Select(q => Vtx.Of(q.P.P(), q.P.Z)))).ToList(); Need(e.Count > 0, $"The corridor has no line \"{a[0]}\" now."); return On("C-CORRIDOR-LINES", "#4DC4E8", e); }
            case "road-points": { var pt = new List<(Vtx, string)>(); foreach (var q in CorBy(l.Source).Counted().Where(q => q.Ok)) for (int i = 0; i < q.Codes.Length; i++) if (a[0] == "" || q.Codes[i] == a[0]) pt.Add((Vtx.Of(q.TopWorld[i].P(), q.TopWorld[i].Z), a[1] == "station" ? $"{q.Codes[i]} {q.Label}" : q.Codes[i])); Need(pt.Count > 0, "The corridor has no such points now."); return new(Array.Empty<Entity>()) { Points = pt }; }
            case "road-boundary": { var f = CorBy(l.Source).Footprints(); Need(f.Count > 0, "The corridor has no complete sections."); return On("C-CORRIDOR-BOUNDARY", "#FF9A4D", f.Select(p => (Entity)Poly(p.Select(q => Vtx.Of(q)), true))); }
            case "road-sections":
                {
                    var r = RoadBy(l.Source); double from = a[6] == "" ? double.MinValue : D(a[6]), to = a[7] == "" ? double.MaxValue : D(a[7]); var list = CorBy(l.Source).Counted().Where(x => x.S >= from - 1e-6 && x.S <= to + 1e-6).ToList(); Need(list.Count > 0, "There is no section between those stations.");
                    return new(SectionSheet.Many(list.Select(x => WithPipes(r, x)).ToList(), l.At, new SectionSheet.Setup(D(a[0]), D(a[1]), D(a[2]), a[4] == "Yes") { Level = D(a[3]) }, (int)D(a[5]))) { Layers = SectionSheet.Layers };
                }
            case "net-clashmarks" or "road-designmarks": return CheckMarks(l);
            case "road-progress": return Progress(l);
            case "check-draw": return new(Acceptance.Marks(CheckBy(l.Source), D(a[0]))) { Layers = Acceptance.Layers };
            case "road-mass": { var c = CorBy(l.Source).Volumes.Select(v => (v.S, v.Mass)).ToList(); return new(MassHaul.Draw(l.Source, Al(l.Source).Al, c, MassHaul.Run(c, D(a[1])), D(a[1]), l.At, D(a[0]), D(a[2]), D(a[3]))) { Layers = MassHaul.Layers }; }
            case "roundabout": { var u = Round(a); return new(Roundabout.Draw(l.At, Legs(l.At, u).Legs, u)) { Layers = Roundabout.Layers }; }
            case "road-profileview":
                {
                    var k = Al(l.Source); double h = D(a[1]), len = D(a[4]), p0 = a[5] == "" ? k.Al.Start : Math.Max(D(a[5]), k.Al.Start), p1 = a[6] == "" ? k.Al.End : Math.Min(D(a[6]), k.Al.End); Need(p1 - p0 > .01, "The first station must be before the last."); int n = len > 0 ? (int)Math.Ceiling((p1 - p0) / len - 1e-6) : 1; Need(n <= 200, "That makes more than 200 pieces.");
                    return ProfilePieces(l.Source, k.Al, k.Pr, GroundLines(k.Road), k.Road.Marks.Concat(Extra(k.Road).Cross).ToArray(), l.At, new(D(a[0]), h, D(a[2]), D(a[3])), p0, p1, n, len, out _);
                }
            case "road-station":
                {
                    var k = Al(l.Source); double h = D(a[0]); Pt p = l.Area[0], at = l.At; var (s, o) = k.Al.Project(p); var t = new[] { $"STA {k.Al.Sta(s)}", FormattableString.Invariant($"OFF {Math.Abs(o):0.000} {(Math.Abs(o) < 5e-4 ? "" : o < 0 ? "L" : "R")}").Trim() }; double w = t.Max(x => TextEnt.Wide(x, null)) * h; bool left = at.X < p.X;
                    if (LabelKinds.Of(P, LabelKinds.Offset) is { } so) { var get = AtRoad(l.Source, s); var e = Styled(LabelKinds.Offset, l, h, at, left ? Math.PI : 0, f => f == "offset" ? Math.Abs(o) : f == "side" ? Math.Abs(o) < 5e-4 ? "" : o < 0 ? "L" : "R" : get(f))!; var bx = e.Aggregate(Box.Empty, (b, x) => b.Add(x.Bounds())); return On("C-STATION-TEXT", "#C8D3DF", e.Append(new LineEnt(Vtx.Of(p), Vtx.Of(at))).Concat(bx.IsEmpty() ? Array.Empty<Entity>() : new Entity[] { new LineEnt(Vtx.Of(at), new(left ? Math.Min(bx.X0, at.X) : Math.Max(bx.X1, at.X), at.Y)) })); }
                    return On("C-STATION-TEXT", "#C8D3DF", new Entity[] { new LineEnt(Vtx.Of(p), Vtx.Of(at)), new LineEnt(Vtx.Of(at), Vtx.Of(at + new Pt(left ? -w : w, 0))), new TextEnt(Vtx.Of(at + new Pt(left ? -w : 0, h * .4)), h, 0, t[0]), new TextEnt(Vtx.Of(at + new Pt(left ? -w : 0, -h * 1.4)), h, 0, t[1]) });
                }
            case "grading-surface": { var (r, e) = Graded(GradingBy(l.Source)); Need(r != null, e ?? ""); if (a[0] != "both") return Mesh(r!.Mesh); Need(r!.Mesh.T.Length > 0, "The grading has no triangles."); var g = Ground_(); return Mesh(Terrain.Paste(new(g.V, g.T), r.Mesh)); }
            case "grading-lines": { var (r, e) = Graded(GradingBy(l.Source)); Need(r != null, e ?? ""); var x = r!.Ends.Where(q => q.Line.Count > 1).Select(q => (Entity)(Feature.Weed(Poly(q.Line.Select(v => new Vtx(v.X, v.Y, v.Z)), q.Closed && q.Line.Count > 2), .005, .005) with { Name = $"{l.Source} edge" })).ToList(); Need(x.Count > 0, "The grading has no end line."); return On("C-FEATURE", "#4DDCF0", x); }
            case "junction-surface":
                {
                    var j = JunctionBy(l.Source); var (r, e) = Joined(j); Need(r != null, e ?? "The intersection cannot be made."); if (a[0] == "only") return Mesh(r!.Top()); var parts = new[] { j.Main, j.Side }.Select(n => CorBy(n).Terrain(false)).Append(r!.Top()).ToList(); if (a[0] == "roads") return Mesh(Junctions.Join(parts)); var g = Ground_(); return Mesh(parts.Aggregate(new MeshData(g.V, g.T), Terrain.Paste));
                }
            case "junction-label":
                {
                    var j = JunctionBy(l.Source); var (r, e) = Joined(j); Need(r != null, e ?? "The intersection cannot be made."); var h = D(a[0]); var p = Al(j.Main).Al.At(r!.SMain).P; var t = new[] { j.Name, $"{j.Main} {Al(j.Main).Al.Sta(r.SMain)}", $"{j.Side} {Al(j.Side).Al.Sta(r.SSide)}", FormattableString.Invariant($"E {p.X:0.000}  N {p.Y:0.000}"), FormattableString.Invariant($"ANGLE {r.Skew:0.0}") };
                    if (Styled(LabelKinds.Crossing, l, h, l.At, 0, f => f switch { "name" => j.Name, "main road" => j.Main, "main station" => Al(j.Main).Al.Sta(r.SMain), "side road" => j.Side, "side station" => Al(j.Side).Al.Sta(r.SSide), "angle" => r.Skew, "easting" => p.X, "northing" => p.Y, _ => null }) is { } own) return On("C-INTERSECTION-TEXT", "#FFFFFF", own.Append(new LineEnt(Vtx.Of(p), Vtx.Of(l.At))));
                    return On("C-INTERSECTION-TEXT", "#FFFFFF", t.Select((s, i) => (Entity)new TextEnt(Vtx.Of(l.At + new Pt(h, -1.6 * h * i)), h, 0, s)).Append(new LineEnt(Vtx.Of(p), Vtx.Of(l.At))));
                }
            case "net-draw": return new(Drainage.Draw(NetBy(l.Source), D(a[0]), true, x => LabelKinds.Of(P, x), l.Paper is { } pm && pm > 0 ? D(a[0]) / pm : P.Mm(1))) { Layers = Drainage.Layers };
            case "parcel-labels": return On("C-PARCEL-TEXT", "#C8D3DF", ParcelSides(LotsBy(a.Skip(3)), a[0] == "tag", D(a[1]), D(a[2]), out _, out _, LabelKinds.Of(P, LabelKinds.Side), l.Paper is { } sm && sm > 0 ? D(a[1]) / sm : P.Mm(1)));
            case "point-list":
                {
                    var s = PointsBy(l); Need(s.Count > 0, "The points of the table are gone."); double h = D(a[0]), x = 0; int per = (int)D(a[4]); if (per <= 0) per = s.Count; var all = new List<Entity>(); for (int i = 0; i < s.Count; i += per) { var t = Survey.Table(l.At + new Pt(x, 0), h, a[3], new[] { "No", "Easting", "Northing", "Elevation", "Description" }, s.Skip(i).Take(per).Select(q => new[] { q.Id, F(q.E), F(q.N), q.NoZ ? "-" : F(q.Z), q.Desc }).ToList(), "V-NODE-TABL"); all.AddRange(t); x = t.OfType<LineEnt>().Max(q => q.B.X) - l.At.X + 2 * h; } return On("V-NODE-TABL", "#9AA5B1", all);
                }
            case "volume-table" or "volume-surface":
                {
                    var v = Terrain.Between(SurfaceBy(a[1]), SurfaceBy(a[2]), l.Area.Length > 2 ? l.Area.ToList() : null); if (l.Kind == "volume-surface") return Mesh(v.Diff); double kc = D(a[3]), kf = D(a[4]); string Q(double x) => F(x, "#,0.0"); string T(string n) => n == "" ? P.SurfaceName ?? "Ground" : n;
                    return On(text, gold, Survey.Table(l.At, D(a[0]), $"{T(a[1])} to {T(a[2])}", new[] { "Item", "Quantity" }, new List<string[]> { new[] { "Area (m2)", Q(v.Area) }, new[] { "Cut (m3)", Q(v.Cut) }, new[] { "Fill (m3)", Q(v.Fill) }, new[] { "Cut factor / fill factor", $"{F3(kc)} / {F3(kf)}" }, new[] { "Balance (m3)", Q(v.Cut * kc - v.Fill * kf) } }, text));
                }
            case "surface-catch" or "storm-graph" or "pond-graph" or "hydro-graph": return RainDraw(l);
            case "surface-legend":
                {
                    var s = Ground_(); var y = new ShadeStyle(a[1] == "Slope", (int)D(a[2])); var li = y.Limits(s); var area = new double[y.Count]; foreach (var (p, b) in y.Of(s)) area[b] += Geo.Area(p); var all = area.Sum(); var f = y.Slope ? "0.0" : "0.00";
                    return On(text, gold, Survey.Table(l.At, D(a[0]), y.Slope ? "SLOPE (%)" : "ELEVATION", new[] { "No", "From", "To", "Area (m2)", "%" }, area.Select((q, i) => new[] { (i + 1).ToString(), F(li[i], f), F(li[i + 1], f), F(q, "#,0.0"), F(100 * q / all, "0.0") }).ToList(), text, 0, y.Colors));
                }
            case "surface-spot": { var h = D(a[0]); var q = l.At; if (Ground_().ElevationAt(q) is not { } z) throw new InvalidDataException("The place is outside the surface."); return On(text, gold, new Entity[] { new LineEnt(Vtx.Of(q - new Pt(h / 3, h / 3)), Vtx.Of(q + new Pt(h / 3, h / 3))), new LineEnt(Vtx.Of(q - new Pt(h / 3, -h / 3)), Vtx.Of(q + new Pt(h / 3, -h / 3))) }.Concat(Styled(LabelKinds.Spot, l, h, q, 0, LabelKinds.OfSpot(q, z)) ?? new Entity[] { new TextEnt(new(q.X + h * .7, q.Y - h / 2), h, 0, F(z, "0.00")) })); }
            case "surface-spots": { var h = D(a[0]); var s = Ground_(); var x = l.Area.Select(p => (p, z: s.ElevationAt(p))).Where(p => p.z != null).ToList(); Need(x.Count > 0, "No grid point falls on the surface."); return On(text, gold, x.SelectMany(p => new Entity[] { new LineEnt(Vtx.Of(p.p - new Pt(h / 3, 0)), Vtx.Of(p.p + new Pt(h / 3, 0))), new LineEnt(Vtx.Of(p.p - new Pt(0, h / 3)), Vtx.Of(p.p + new Pt(0, h / 3))) }.Concat(Styled(LabelKinds.Spot, l, h, p.p, 0, LabelKinds.OfSpot(p.p, p.z!.Value)) ?? new Entity[] { new TextEnt(new(p.p.X + h * .5, p.p.Y + h * .3), h, 0, F(p.z!.Value, "0.00")) }))); }
            case "surface-slope":
                {
                    var h = D(a[0]); var s = Ground_(); var i = s.Find(l.At); Need(i >= 0, "The place is outside the surface."); var d = s.Gradient(i) * -1; Func<string, object?> about = f => f switch { "slope" => d.Len() * 100, "ratio" => d.Len() < 1e-6 ? "" : "1:" + N(1 / d.Len(), 1), "elevation" => s.ElevationAt(l.At), _ => null }; if (d.Len() < 1e-6) return On(text, gold, Styled(LabelKinds.Slope, l, h, l.At, 0, about) ?? new Entity[] { Lbl(l.At, h, 0, "0.00%") }); var u = d * (1 / d.Len()); Pt p = l.At - u * (3 * h), b = l.At + u * (3 * h), n = new(-u.Y, u.X); var ang = Labels.Upright(u.Angle()); var up = Pt.Polar(ang + Math.PI / 2);
                    return On(text, gold, new Entity[] { new LineEnt(Vtx.Of(p), Vtx.Of(b)), Poly(new[] { Vtx.Of(b - u * h + n * (h / 3)), Vtx.Of(b), Vtx.Of(b - u * h - n * (h / 3)) }) }.Concat(Styled(LabelKinds.Slope, l, h, l.At, ang, about) ?? new Entity[] { Lbl(l.At + up * h, h, ang, F(d.Len() * 100, "0.00") + "%") }));
                }
            case "surface-contours": Need(Contours.Count > 0, "There are no contours."); return On("C-TOPO-CONT", "#8C7355", Contours.Select(k => Poly((k.Closed && k.Path[0].Dist(k.Path[^1]) < 1e-9 ? k.Path.SkipLast(1) : k.Path).Select(p => Vtx.Of(p, k.Z)), k.Closed)));
            case "surface-contourline": { var h = D(a[0]); var m = new List<Entity>(); foreach (var k in Contours.Where(k => a[1] == "All" || Export.IsMajor(k.Z, P.Major))) for (int i = 1; i < k.Path.Count; i++) if (Geo.Intersect(l.Area[0], l.Area[1], k.Path[i - 1], k.Path[i]) is { } x) { var t = Labels.Upright((k.Path[i] - k.Path[i - 1]).Angle()); m.AddRange(Styled(LabelKinds.Contour, l, h, x, t, LabelKinds.OfSpot(x, k.Z)) ?? new Entity[] { Lbl(x, h, t, N(k.Z, 3)) }); } Need(m.Count > 0, "The line crosses no contours."); return On(text, gold, m); }
        }
        // the rest are tables: text height, which one ("" = all), "sheet" when it stands on paper
        var tb = Tables(l); if (a[1] != "") { int i = (int)D(a[1]); Need(i < tb.Count, "The table is no longer there."); tb = new() { tb[i] }; } tb = tb.Where(t => t.Rows.Count > 0).ToList(); Need(tb.Count > 0, "There is nothing to list."); double th = D(a[0]);
        if (a[2] == "sheet") { var g = new GroupEnt(Survey.Table(new(0, 0), th, tb[0].Name.ToUpperInvariant(), tb[0].Head, tb[0].Rows, "0").ToArray()); var b = g.Bounds(); return new(new[] { g.Apply(Xf.Move(l.At - new Pt(b.X0, b.Y1))) }); }
        var made = new List<Entity>(); var w0 = l.At; foreach (var t in tb) { var e = Survey.Table(w0, th, t.Name.ToUpperInvariant(), t.Head, t.Rows, "0"); made.AddRange(e); var b = Box.Empty; foreach (var x in e) b = b.Add(x.Bounds()); w0 = new(w0.X, b.Y0 - 3 * th); } return On("C-TABLES", "#C8D3DF", made);
    }
    public static Made ProfilePieces(string name, Alignment al, Profile pr, List<ProfileSheet.Line> lines, IReadOnlyList<ProfMark> marks, Pt at, ProfileSheet.Setup u, double a, double b, int n, double len, out int none)
    {
        none = 0; var made = new List<Entity>(); for (int i = 0; i < n; i++) { try { var e = ProfileSheet.Draw(name, al, pr, lines, marks, at, u with { From = n == 1 ? a : a + i * len, To = n == 1 ? b : Math.Min(b, a + (i + 1) * len) }); made.AddRange(e); var bx = Box.Empty; foreach (var x in e) bx = bx.Add(x.Bounds()); at = new(at.X, bx.Y0 - (e.Max(x => x.Bounds().Y1) - at.Y) * (i < n - 1 ? 1 : 0) - 8 * u.H); } catch (InvalidDataException x) when (n > 1 && x.Message.StartsWith("There is no ground")) { none++; } }
        Need(made.Count > 0, "There is nothing to draw between those stations."); return new(made) { Layers = ProfileSheet.Layers };
    }
    /// <summary>Labels of parcel sides, each shared side once, and the rows of their tables.</summary>
    public static List<Entity> ParcelSides(List<ParcelEnt> s, bool tag, double h, double min, out List<string[]> lines, out List<string[]> curves, PointLabelStyle? style = null, double mm = 0)
    {
        var u = Parcels.Unique(s).Where(x => x.Len() >= min).ToList(); Need(u.Count > 0, "There is no such side."); int l = 0, c = 0; var made = new List<Entity>(); lines = new(); curves = new();
        foreach (var x in u) { bool a = x.Bulge != 0; var name = a ? $"C{++c}" : $"L{++l}"; var az = Geo.Azimuth((x.B - x.A).Angle()); if (a) curves.Add(new[] { name, F3(x.Radius()), Parcels.Angle(x.Theta()), F3(x.Len()), F3(x.A.Dist(x.B)), az }); else lines.Add(new[] { name, F3(x.Len()), az }); var m = x.At(.5); var ang = Labels.Upright(x.Dir(.5)); var up = Pt.Polar(ang + Math.PI / 2); if (tag) made.Add(Lbl(m + up * h, h, ang, name)); else if (style != null) { if (LabelKinds.Put(style, m, ang, mm, f => f switch { "length" => x.Len(), "azimuth" => a ? "" : az, "arc" => a ? $"R {F3(x.Radius())}" : "", "radius" => a ? x.Radius() : "", "delta" => a ? Parcels.Angle(x.Theta()) : "", "chord" => a ? x.A.Dist(x.B) : "", _ => null }) is { } lb) made.AddRange(lb.Items()); } else { made.Add(Lbl(m + up * h, h, ang, x.Len().ToString("0.00", Geo.Inv) + (a ? $"  R {F3(x.Radius())}" : ""))); if (!a && TextEnt.Wide(az, null) * h < x.Len()) made.Add(Lbl(m - up * h, h, ang, az)); } } return made;
    }

    // ---- following ----
    object?[] Key(Link l) { try { return Inputs(l); } catch (Exception e) when (e is InvalidDataException or FormatException or IndexOutOfRangeException) { return new object?[] { e.Message }; } }
    /// <summary>Takes the results as they are for up to date: after opening, UNDO and REDO.</summary>
    void Settled() { keys.Clear(); foreach (var l in P.Links) keys[l.Id] = Key(l); }
    /// <summary>Makes results again whose design changed. One may be the design of another, so this goes on until nothing changes.</summary>
    void Follow(Project was, List<string> say)
    {
        var times = new Dictionary<int, int>(); int n = 0; bool any = Stored(was, say); if (any) Compute();
        while (P.Links.Count > 0)
        {
            any = false; foreach (var id in P.Links.Select(l => l.Id).ToList())
            {
                int i = P.Links.FindIndex(l => l.Id == id); if (i < 0) continue; var l = P.Links[i]; var k = Key(l); bool must = force?.Remove(id) == true; if (!keys.TryGetValue(id, out var o)) { keys[id] = k; if (!must) continue; } else if (!must && Same(o, k)) continue; keys[id] = k;
                if (!must && (!Auto || l.Manual)) { if (l.Stale == null) P.Links[i] = l with { Stale = Linker.Waiting }; continue; }
                if ((times[id] = times.GetValueOrDefault(id) + 1) > 3) { P.Links[i] = l with { Stale = "It depends on itself, so it cannot follow." }; say.Add($"{KindName(l)} depends on itself; it is not updated."); continue; }
                try { Linker.Put(P, l, Make(l)); P.Links[i] = l with { Stale = null }; any = true; if (times[id] == 1) n++; }
                catch (Exception e) when (e is not OutOfMemoryException) { var why = e is InvalidDataException ? e.Message : "It cannot be made: " + e.Message; P.Links[i] = l with { Stale = why }; if (l.Stale != why) say.Add($"Warning: {KindName(l)} stays as it was. {why}"); }
            }
            if (!any) break; Compute();
        }
        // what is made from an old result is old too, also when only its source waits
        for (bool more = true; more;) { more = false; for (int i = 0; i < P.Links.Count; i++) if (P.Links[i] is { Stale: null } l && Sources(l) is { Length: > 0 } s && P.Links.Any(x => x.Stale != null && s.Contains(x.Id))) { P.Links[i] = l with { Stale = "What it is made from is not up to date." }; more = true; } }
        foreach (var id in keys.Keys.Where(k => P.Links.All(l => l.Id != k)).ToList()) keys.Remove(id); if (n > 0) say.Add(n == 1 ? "1 result made from the design was updated." : $"{n} results made from the design were updated.");
    }
    /// <summary>Surfaces that are not the current one but know their points and lines are built again when those change. One made of "all points" is left alone: points added later usually belong to another survey.</summary>
    bool Stored(Project was, List<string> say)
    {
        bool any = false; for (int i = 0; i < P.Surfaces.Count; i++)
        {
            var s = P.Surfaces[i]; if (s.Link != null || s.Def is not { Imported: null, Group: not null } d || !was.Surfaces.Any(x => ReferenceEquals(x, s))) continue; Project With(Project p) { var t = p.Snapshot(); t.StartSurface(s.Name, d); return t; } var a = With(was); var b = With(P); if (a.SurfaceParts().SequenceEqual(b.SurfaceParts(), ReferenceEqualityComparer.Instance) && Same(Ground(a), Ground(b))) continue;
            if (!Auto) { say.Add($"\"{s.Name}\" was built before this change. SETSURFACE or automatic updating builds it again."); continue; } try { var n = b.BuildSurface(); P.Surfaces[i] = s with { Mesh = new(n.V, n.T) }; any = true; say.Add($"Surface \"{s.Name}\" was built again."); } catch (Exception e) when (e is InvalidDataException or ArgumentException) { say.Add($"Warning: surface \"{s.Name}\" stays as it was. {e.Message}"); }
        }
        return any; static bool Same(List<Pt3>? a, List<Pt3>? b) => a == null || b == null ? a == b : a.SequenceEqual(b);
    }
    /// <summary>Another drawing scale; results that follow it are made again in their new size. One that waits for an update keeps waiting.</summary>
    public void SetScale(double n) { if (n == P.Scale) return; force = P.Links.Where(l => l.Paper != null && l.Stale == null).Select(l => l.Id).ToHashSet(); try { Edit($"Drawing scale 1:{N(n, 3)}", p => Annotation.Set(p, n)); } finally { force = null; } }
    /// <summary>Another look for some kinds of text; results that have such texts are written again. Returns how many of them wait for an update instead.</summary>
    public int SetLooks(IReadOnlyList<LookChange> c)
    {
        var t = P.Snapshot(); force = TextLooks.Apply(t, c); int old = P.Links.Count(l => l.Stale != null && c.Any(x => x.Kind == TextLooks.OfLink(l.Kind)) && Annotation.HeightArg(l.Kind) >= 0); try { Edit("Label properties", p => TextLooks.Apply(p, c)); } finally { force = null; }
        if (c.Any(x => x.Kind == TextLooks.Text && (x.Name ?? x.Weight?.ToString() ?? x.Italic?.ToString()) != null)) Font = null; return old;
    }
    /// <summary>Other styles for some kinds of label, null = as usual; results that have such labels are written again. Returns how many of them wait for an update instead.</summary>
    public int SetStyles(IReadOnlyDictionary<string, PointLabelStyle?> c)
    {
        bool Mine(Link l) => LabelKinds.OfLink(l.Kind).Any(c.ContainsKey); force = P.Links.Where(l => l.Stale == null && Mine(l)).Select(l => l.Id).ToHashSet(); int old = P.Links.Count(l => l.Stale != null && Mine(l));
        try { Edit("Label styles", p => { p.KindStyles.RemoveAll(k => c.ContainsKey(k.Kind)); p.KindStyles.AddRange(c.Where(x => x.Value != null).Select(x => new KindStyle(x.Key, x.Value!))); }); } finally { force = null; } return old;
    }
    /// <summary>Updates the given results, also those that wait for it. Returns how many are up to date afterwards.</summary>
    public int UpdateLinks(ICollection<int> ids) { force = ids.ToHashSet(); try { Edit("Update results", _ => { }); } finally { force = null; } return P.Links.Count(l => ids.Contains(l.Id) && l.Stale == null); }
}
