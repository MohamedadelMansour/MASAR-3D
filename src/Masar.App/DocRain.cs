using Masar.Core;
namespace Masar.App;

/// <summary>Tables and drawings of rain, catchments, inlets and ponds.</summary>
public sealed partial class Doc
{
    public Rain RainOf(string storm, string i) => storm == "" ? new(D(i)) : (P.Storms.FirstOrDefault(s => s.Name == storm) ?? throw new InvalidDataException($"The rain \"{storm}\" is not in the project (RAINDATA).")).Rain;
    public static string Ring(IEnumerable<Pt> p) => string.Join(";", p.Select(q => FormattableString.Invariant($"{q.X:R},{q.Y:R}")));
    public static Pt[]? RingOf(string s) => s == "" ? null : s.Split(';').Select(q => { var v = q.Split(','); return new Pt(D(v[0]), D(v[1])); }).ToArray();
    /// <summary>a = method, area ha, CN or C, time, storm, intensity, duration, step.</summary>
    Hydro HydroOf(string[] a, double? duration = null)
    {
        var r = RainOf(a[4], a[5]); double t = duration ?? D(a[6]), dt = D(a[7]); return a[0] == "SCS" ? Hydrology.Scs(D(a[1]), D(a[2]), D(a[3]), Hydrology.Blocks(r, t, dt), dt) : Hydrology.Rational(D(a[1]), D(a[2]), D(a[3]), r, t, dt);
    }
    /// <summary>a = surface, outline, step, hole level, diameter, coefficient, weir level, length, coefficient, start level, then the hydrograph.</summary>
    (List<Stage> S, Outlet O, double? Start) PondOf(string[] a) { static double? Z(string s) => s == "" ? null : D(s); return (Pond.Stages(SurfaceBy(a[0]), RingOf(a[1]), D(a[2])), new(Z(a[3]), D(a[4]), D(a[5]), Z(a[6]), D(a[7]), D(a[8])), Z(a[9])); }
    static readonly double[] Durations = { 15, 30, 60, 120, 180, 360, 720, 1440 };
    static string Hm(double min) => F(min, "0.##");
    void RainTables(Link l, Action<string, string[], List<string[]>> T)
    {
        var a = l.Args.Skip(3).ToArray(); static string A(double v) => F(v, "0.00"); switch (l.Kind)
        {
            case "storm-list":
                {
                    Need(P.Storms.Count > 0, "There is no rain data yet (RAINDATA)."); var d = new double[] { 5, 10, 15, 20, 30, 60, 120 }; T("Rain i = A / (t + B)^C, mm/h with t in minutes", new[] { "Name", "A", "B", "C", "Values", "Largest difference %" }, P.Storms.Select(s => new[] { s.Name, F(s.Rain.A), F(s.Rain.B), F(s.Rain.C, "0.0000"), s.T.Length > 0 ? $"{s.T.Length}" : "-", s.T.Length > 0 ? F(s.Off() * 100, "0.0") : "-" }).ToList()); T("Intensity mm/h", d.Select(x => $"{x:0} min").Prepend("Name").ToArray(), P.Storms.Select(s => d.Select(x => F(s.Rain.At(x), "0.0")).Prepend(s.Name).ToArray()).ToList());
                    foreach (var s in P.Storms.Where(s => s.T.Length > 0)) T($"{s.Name}: values and curve", new[] { "Minutes", "Given mm/h", "Curve mm/h", "Difference %" }, s.T.Select((t, i) => new[] { Hm(t), A(s.I[i]), A(s.Rain.At(t)), F((s.Rain.At(t) / s.I[i] - 1) * 100, "0.0") }).ToList()); break;
                }
            case "net-catch":
                {
                    var n = NetBy(l.Source); var s = n.S.Where(x => x.Area > 0).ToList(); Need(s.Count > 0, $"No structure of \"{n.Name}\" has a catchment yet."); var rows = s.Select(x => { double way = 0; var p = x.Basin?.Path ?? Array.Empty<Pt3>(); for (int i = 1; i < p.Length; i++) way += p[i].P().Dist(p[i - 1].P()); return new[] { x.Name, F(x.Area, "0.0000"), A(x.C), F(x.Area * x.C, "0.0000"), way > 0 ? F(way, "0.0") : "-", way > 0 ? F((p[0].Z - p[^1].Z) / way * 100, "0.00") : "-", F(x.Tc, "0.0"), F(x.Flow * 1000, "0.0"), x.Basin != null ? "Surface" : "Given" }; }).ToList();
                    rows.Add(new[] { "Total", F(s.Sum(x => x.Area), "0.0000"), A(s.Sum(x => x.Area * x.C) / s.Sum(x => x.Area)), F(s.Sum(x => x.Area * x.C), "0.0000"), "", "", "", F(s.Sum(x => x.Flow) * 1000, "0.0"), "" }); T("Catchments", new[] { "Structure", "Area ha", "C", "C x A ha", "Longest way m", "Fall %", "Inlet time min", "Other flow l/s", "From" }, rows); break;
                }
            case "net-storms":
                {
                    var n = NetBy(l.Source); Need(P.Storms.Count > 0, "There is no rain data yet (RAINDATA)."); var f = P.Storms.Select(s => (S: s, F: Drainage.Analyze(n with { Rain = s.Rain }))).ToList(); double Free(NetFlow q, NetStruct s) => s.Kind != StructKind.Outfall && q.Head.TryGetValue(s.Name, out var h) ? s.Rim - h : double.MaxValue; var end = n.P.Select(p => p.To).Where(t => n.P.All(p => p.From != t)).ToHashSet();
                    T("Return periods", new[] { "Rain", "Flow at the outlets l/s", "Pipes too small", "Structures that flood", "Least depth of water below a rim m", "At" }, f.Select(x => { var w = n.S.MinBy(s => Free(x.F, s))!; var d = Free(x.F, w); return new[] { x.S.Name, F(x.F.Pipes.Where(p => end.Contains(p.P.To)).Sum(p => p.Q) * 1000, "0.0"), $"{x.F.Pipes.Count(p => p.Over)}", $"{n.S.Count(s => Free(x.F, s) < 0)}", d < 1e9 ? A(d) : "-", d < 1e9 ? w.Name : "-" }; }).ToList());
                    T("Flow as % of the full pipe", P.Storms.Select(s => s.Name).Prepend("Pipe").ToArray(), f[0].F.Pipes.Select((p, i) => f.Select(x => x.F.Pipes[i] is var q && q.Full > 0 ? F(q.Q / q.Full * 100, "0") : "-").Prepend(p.P.Name).ToArray()).ToList()); T("Water below the rim m (minus = it floods)", P.Storms.Select(s => s.Name).Prepend("Structure").ToArray(), n.S.Where(s => s.Kind != StructKind.Outfall).Select(s => f.Select(x => Free(x.F, s) is < 1e9 and var d ? A(d) : "-").Prepend(s.Name).ToArray()).ToList()); break;
                }
            case "road-inlets":
                {
                    var k = Al(l.Source); var (at, ends, _) = InletsOf(l); T($"Inlets {a[0].ToLowerInvariant()}", new[] { "Inlet", "Station", "Easting", "Northing", "Gutter level", "Road fall %", "Own area m2", "Arrives l/s", "Taken l/s", "Runs on l/s", "To", "Width of water m", "Depth at curb m", "Place" }, at.Select((x, i) => { var p = k.Al.At(x.S, Side(a)); return new[] { $"{i + 1}", k.Al.Sta(x.S), F(p.X), F(p.Y), F(GutterZ(l.Source, a, x.S)), A(Math.Abs(k.Pr.GradeAt(x.S) ?? 0) * 100), F(x.Own * 1e4, "0.0"), F(x.Q * 1000, "0.0"), F(x.Got * 1000, "0.0"), F((x.Q - x.Got) * 1000, "0.0"), x.Next >= 0 ? $"{x.Next + 1}" : x.Q - x.Got > 1e-9 ? "end" : "", A(x.Spread), F(x.Depth), x.Sag ? "Low point" : "Slope" }; }).ToList()); T("Water that leaves at the ends", new[] { "Station", "Flow l/s" }, ends.Where(e => e.Q > 0).Select(e => new[] { k.Al.Sta(e.S), F(e.Q * 1000, "0.0") }).ToList()); break;
                }
            case "pond-stages": T("Storage", new[] { "Level", "Depth m", "Water area m2", "Volume m3" }, Pond.Stages(SurfaceBy(a[0]), RingOf(a[1]), D(a[2])) is var st ? st.Select(x => new[] { F(x.Z), A(x.Z - st[0].Z), F(x.Area, "0.0"), F(x.V, "0.0") }).ToList() : new()); break;
            case "pond-route":
                {
                    var (s, o, z) = PondOf(a); var h = a[10..]; var q = HydroOf(h); var r = Pond.Route(s, o, q, z); T("Result", new[] { "Item", "Value" }, new List<string[]> { new[] { "Largest inflow l/s", F(q.Peak * 1000, "0.0") }, new[] { "Volume of the inflow m3", F(q.Volume, "0.0") }, new[] { "Largest outflow l/s", F(r.Peak * 1000, "0.0") }, new[] { "at minute", Hm(Array.IndexOf(r.Out, r.Peak) * r.Dt) }, new[] { "Highest water", F(r.Top) }, new[] { "Volume held m3", F(r.Held, "0.0") }, new[] { "Top of the pond", F(s[^1].Z) }, new[] { "Free above the water m", r.Over ? "It overflows" : A(s[^1].Z - r.Top) } });
                    var dur = new List<string[]>(); foreach (var d in Durations) { try { var w = Pond.Route(s, o, HydroOf(h, d), z); dur.Add(new[] { Hm(d), F(HydroOf(h, d).Peak * 1000, "0.0"), F(w.Peak * 1000, "0.0"), F(w.Top), F(w.Held, "0.0"), w.Over ? "Overflows" : "" }); } catch (InvalidDataException) { } } T("Other durations of the same rain", new[] { "Rain min", "Largest inflow l/s", "Largest outflow l/s", "Highest water", "Volume held m3", "" }, dur); int step = Math.Max(1, (r.Z.Length + 199) / 200); T("Course", new[] { "Minute", "Inflow l/s", "Outflow l/s", "Level", "Volume m3" }, Enumerable.Range(0, r.Z.Length).Where(i => i % step == 0).Select(i => new[] { Hm(i * r.Dt), F(r.In[i] * 1000, "0.0"), F(r.Out[i] * 1000, "0.0"), F(r.Z[i]), F(r.V[i], "0.0") }).ToList()); break;
                }
            case "hydro-table": { var q = HydroOf(a); T("Result", new[] { "Item", "Value" }, new List<string[]> { new[] { "Largest flow l/s", F(q.Peak * 1000, "0.0") }, new[] { "at minute", Hm(q.PeakAt) }, new[] { "Volume m3", F(q.Volume, "0.0") } }); int step = Math.Max(1, (q.Q.Length + 199) / 200); T("Flow", new[] { "Minute", "l/s" }, Enumerable.Range(0, q.Q.Length).Where(i => i % step == 0).Select(i => new[] { Hm(i * q.Dt), F(q.Q[i] * 1000, "0.0") }).ToList()); break; }
        }
    }
    // a = side, from, to, offset, width, C, rain, intensity, time, n, cross slope %, kind, length, width, clogged %, widest water
    static double Side(string[] a) => a[0] == "Left" ? -D(a[3]) : D(a[3]);
    public double GutterZ(string road, string[] a, double s) => Al(road).Pr.ZAt(s)!.Value - D(a[10]) / 100 * D(a[3]);
    public (List<InletAt> At, List<(double S, double Q)> Ends, List<string> Notes) InletsOf(Link l) { var a = l.Args.Skip(3).ToArray(); var k = Al(l.Source); Need(k.Pr.Valid && k.Road.Pvis.Length > 1, $"{l.Source} has no valid design profile."); return Inlets.Place(k.Pr, D(a[1]), D(a[2]), D(a[4]), D(a[5]), RainOf(a[6], a[7]).At(D(a[8])), new(D(a[10]) / 100, D(a[9]), a[11] == "Grate" ? InletKind.Grate : InletKind.Curb, D(a[12]), D(a[13]), D(a[14]) / 100), D(a[15])); }
    Made RainDraw(Link l)
    {
        var a = l.Args; var h = D(a[0]); Made G(string title, string y, params (string, double[], double[])[] s) => new(Graph.Draw(title, y == "mm/h" ? "Duration, min" : "Time, min", y, s, l.At, h)) { Layers = new[] { (Graph.Lines, "#8A94A6"), (Graph.Text, "#FFFFFF") } }; static double[] Tm(int n, double dt) => Enumerable.Range(0, n).Select(i => i * dt).ToArray(); static double[] Ls(double[] q) => q.Select(v => v * 1000).ToArray();
        switch (l.Kind)
        {
            case "storm-graph": { Need(P.Storms.Count > 0, "There is no rain data yet (RAINDATA)."); double top = P.Storms.SelectMany(s => s.T).DefaultIfEmpty(120).Max(); var t = Enumerable.Range(0, 101).Select(i => 5 + (top - 5) * i / 100.0).ToArray(); return G("Rain intensity", "mm/h", P.Storms.Select(s => (s.Name, t, t.Select(s.Rain.At).ToArray())).ToArray()); }
            case "hydro-graph": { var q = HydroOf(a[3..]); return G("Hydrograph", "Flow, l/s", ("Flow", Tm(q.Q.Length, q.Dt), Ls(q.Q))); }
            case "pond-graph": { var (s, o, z) = PondOf(a[3..]); var r = Pond.Route(s, o, HydroOf(a[13..]), z); var t = Tm(r.Z.Length, r.Dt); return G($"Pond: highest water {F(r.Top, "0.00")}, {F(r.Held, "0")} m3", "Flow, l/s", ("Inflow", t, Ls(r.In)), ("Outflow", t, Ls(r.Out))); }
            default: { double c = D(a[4]); var k = Basins.Find(Ground_(), new[] { ("Catchment", l.At, D(a[3])) }, D(a[1]), D(a[2])).At[0]; Need(k.Basin.Ring.Length > 2, "No water runs to that point."); double tc = Basins.Kirpich(k.L, k.Slope), ha = k.Area / 1e4; var n = new PipeNetwork("", new[] { new NetStruct($"L={F(k.L, "0")} m  S={F(k.Slope * 100, "0.0")}%", StructKind.Junction, l.At.X, l.At.Y, 0) { Area = ha, C = c, Tc = tc, D = h, Basin = k.Basin } }, Array.Empty<NetPipe>()); return new(Drainage.Draw(n, h, true).Where(e => e.Layer is Drainage.BasinLayer or Drainage.FlowLayer).ToList()) { Layers = Drainage.Layers.Where(x => x.Name is Drainage.BasinLayer or Drainage.FlowLayer).ToArray() }; }
        }
    }
}
