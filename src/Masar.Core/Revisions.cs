using System.Text.Json;
using System.Text.Json.Nodes;
namespace Masar.Core;

/// <summary>A surface kept by a revision: its place in <see cref="Project.Kept"/>.</summary>
public sealed record KeptSurface(string Name, int Mesh);
/// <summary>The road design as it was on a date. Ground = its surface in <see cref="Project.Kept"/>, null = none.</summary>
public sealed record Revision(string Name, string Date, string Note, Road[] Roads, Junction[] Junctions, KeptSurface? Ground, KeptSurface[] Surfaces);

/// <summary>Everything the corridors of one design are made from.</summary>
public sealed class DesignState
{
    public string Title { get; private init; } = ""; public IReadOnlyList<Road> Roads { get; private init; } = Array.Empty<Road>(); public Surface? Ground { get; private init; } public IReadOnlyList<Junction> Junctions { get; private init; } = Array.Empty<Junction>();
    public Dictionary<string, MeshData> Meshes { get; } = new(); readonly Dictionary<string, Surface> made = new(); string? own;
    public static DesignState Of(Project p, Surface? ground, string title) { var d = new DesignState { Title = title, Roads = p.Roads.ToList(), Ground = ground, Junctions = p.Junctions.ToList(), own = p.SurfaceName }; foreach (var s in p.Surfaces) d.Meshes.TryAdd(s.Name, s.Mesh); return d; }
    public Surface? Named(string n) => Meshes.TryGetValue(n, out var m) ? made.TryGetValue(n, out var s) ? s : made[n] = new(m.V, m.T) : n == own ? Ground : null;
    /// <summary>Stretches of a road that its intersections take over.</summary>
    public List<Opening> Openings(string road, Action<string>? failed = null)
    {
        var r = new List<Opening>(); foreach (var j in Junctions) if ((j.Main == road || j.Side == road) && Roads.FirstOrDefault(x => x.Name == j.Main) is { } m && Roads.FirstOrDefault(x => x.Name == j.Side) is { } s) try { var q = Core.Junctions.Run(j, m, s, Ground); if (j.Main == road) r.AddRange(q.OnMain); if (j.Side == road) r.AddRange(q.OnSide); } catch (InvalidDataException e) { failed?.Invoke($"{Title}: the intersection {j.Name} cannot be made ({e.Message.TrimEnd('.')}), so {road} runs through it."); } return r;
    }
    /// <summary>Stored surfaces that strips of a road follow with their level.</summary>
    public static IEnumerable<string> Followed(Road r) => r.AllParts().Select(p => p.Level).OfType<string>().Where(l => l.StartsWith("surface:") && l.Length > 8).Select(l => l[8..]).Distinct();
}

/// <summary>Same places on two alignments. Where the new one lies too far from the old one there is no match.</summary>
public sealed class StationMap
{
    readonly List<(double Old, double New)> m = new(); const double Step = 10; public double Off { get; } public double OffAt { get; } public double Apart { get; } public bool Same { get; }
    public StationMap(Alignment a, Alignment b, bool same, double limit = 50)
    {
        Same = same; if (same) return; var l = new List<(double Old, double New, double Off)>(); int n = Math.Max(1, (int)Math.Ceiling((b.End - b.Start) / Step)); for (int i = 0; i <= n; i++) { double t = b.Start + (b.End - b.Start) * i / n; var p = b.At(t).P; var (s, o) = a.Project(p); if (Math.Abs(o) <= limit && a.At(s, o).Dist(p) < 1e-2) l.Add((s, t, o)); }
        // longest run of places that rise on both; a loop or a hairpin can throw single places far away
        var end = new List<int>(); var prev = new int[l.Count]; for (int i = 0; i < l.Count; i++) { int lo = 0, hi = end.Count; while (lo < hi) { int q = (lo + hi) / 2; if (l[end[q]].Old < l[i].Old - 1e-6) lo = q + 1; else hi = q; } prev[i] = lo > 0 ? end[lo - 1] : -1; if (lo == end.Count) end.Add(i); else end[lo] = i; }
        for (int i = end.Count > 0 ? end[^1] : -1; i >= 0; i = prev[i]) { m.Add((l[i].Old, l[i].New)); if (Math.Abs(l[i].Off) > Math.Abs(Off)) { Off = l[i].Off; OffAt = l[i].New; } } m.Reverse(); Apart = Math.Max(0, b.End - b.Start - Enumerable.Range(1, Math.Max(0, m.Count - 1)).Where(i => m[i].New - m[i - 1].New < 2.5 * Step).Sum(i => m[i].New - m[i - 1].New));
    }
    /// <summary>Old station of a place on the new alignment; null = it did not run there.</summary>
    public double? Old(double t) { if (Same) return t; int i = Find(t, q => q.New); if (i < 1 || i >= m.Count || m[i].New - m[i - 1].New > 2.5 * Step) return null; var (p, r) = (m[i - 1], m[i]); return p.Old + (r.Old - p.Old) * (t - p.New) / (r.New - p.New); }
    /// <summary>New station for something kept at an old one; always gives a value.</summary>
    public double New(double s) { if (Same || m.Count == 0) return s; int i = Find(s, q => q.Old); if (i < 1) return m[0].New + s - m[0].Old; if (i >= m.Count) return m[^1].New + s - m[^1].Old; var (p, r) = (m[i - 1], m[i]); return p.New + (r.New - p.New) * (s - p.Old) / (r.Old - p.Old); }
    /// <summary>First place not before v, never the very first one when v lies on it.</summary>
    int Find(double v, Func<(double Old, double New), double> f) { int lo = 0, hi = m.Count; while (lo < hi) { int q = (lo + hi) / 2; if (f(m[q]) < v - 1e-9) lo = q + 1; else hi = q; } return lo == 0 && m.Count > 1 && Math.Abs(f(m[0]) - v) <= 1e-9 ? 1 : lo; }
}

/// <summary>What changed between two designs, what it does to the quantities, and which change does it.</summary>
public static class Compare
{
    public sealed record Item(string Name, string Unit, double Old, double New, double Rate) { public double Diff => New - Old; public double Money => Diff * Rate; }
    /// <summary>One change, with the difference it makes to every item in the order of <see cref="Result.Items"/>.</summary>
    public sealed record Cause(string Name, double[] Diff);
    public sealed record Change(string Cause, string What, string Old, string New);
    /// <summary>Differences of one stretch by cause and item; stations are those of the new design.</summary>
    public sealed record Stretch(double From, double To, double[][] Diff) { public double Sum(int item) => Diff.Sum(d => d[item]); }
    public sealed record Result(string Road, List<Item> Items, List<Cause> Causes, List<Change> Changes, List<Stretch> Stretches, List<string> Notes, Alignment? OldAl, Alignment? NewAl) { public double Money => Items.Sum(i => i.Money); }

    sealed record Mix(Road Road, Surface Ground, Func<string, Surface?> Named, List<Opening> Open) { public Corridor Build() => Corridor.Build(Road, Ground, Open, Named); }
    public const string Ground_ = "Ground", Align = "Alignment", Prof = "Profile", Sect = "Typical section", Reg = "Regions", Wide = "Offset lines", Super = "Superelevation", Cross = "Intersections", Count = "Way of counting";
    static string Js<T>(T v) => JsonSerializer.Serialize(v, Project.Compact); static bool Eq<T>(T a, T b) => Js(a) == Js(b);
    public static bool Eq(MeshData? a, MeshData? b) => ReferenceEquals(a, b) || a != null && b != null && (ReferenceEquals(a.V, b.V) || a.V.AsSpan().SequenceEqual(b.V)) && (ReferenceEquals(a.T, b.T) || a.T.AsSpan().SequenceEqual(b.T));
    static bool Eq(Surface? a, Surface? b) => ReferenceEquals(a, b) || a != null && b != null && Eq(new MeshData(a.V, a.T), new MeshData(b.V, b.T));
    static IEnumerable<string> Items(Corridor c) => c.Sections.SelectMany(x => LayerLevels.Lifts(x).Select(l => l.Name)).Distinct();
    static string F(double v, string f = "0.000") => (Math.Abs(v) < 5e-4 ? 0 : v).ToString(f, Geo.Inv);

    /// <summary>Compares one road; a null road is one that the design does not have. The inputs are exchanged one after the other, so the differences of the causes add up to the whole difference; what two changes do only together counts with the later one.</summary>
    public static Result Run(DesignState a, Road? ra, DesignState b, Road? rb, IReadOnlyList<PayItem> rates, double every = 100)
    {
        if ((ra ?? rb) is not { } any) throw new InvalidDataException("There is no road to compare."); if (!(every >= 1)) throw new InvalidDataException("Stretches must be at least 1 m long."); var notes = new List<string>(); var changes = new List<Change>();
        Mix? One(DesignState d, Road? r) => r == null ? null : new(r, d.Ground ?? throw new InvalidDataException($"{d.Title} has no ground surface."), d.Named, d.Openings(r.Name, notes.Add)); Mix? ma = One(a, ra), mb = One(b, rb);
        Corridor Make(Mix m, DesignState d) { try { return m.Build(); } catch (InvalidDataException e) { throw new InvalidDataException($"{m.Road.Name} in {d.Title}: {e.Message}"); } } Corridor? ca = ma == null ? null : Make(ma, a), cb = mb == null ? null : Make(mb, b); foreach (var (c, d) in new[] { (ca, a), (cb, b) }) foreach (var w in c?.Warnings.Where(w => w.Contains("NOT included")) ?? Array.Empty<string>()) notes.Add($"{any.Name} in {d.Title}: {w}");
        var names = new[] { Acceptance.Cut, Acceptance.Fill }.Concat((ca == null ? Array.Empty<string>() : Items(ca)).Concat(cb == null ? Array.Empty<string>() : Items(cb)).Distinct()).ToList(); var pay = names.Select(n => rates.FirstOrDefault(r => r.Item == n) ?? new PayItem(n)).ToList();
        double[][] Areas(Corridor? c) => c == null ? names.Select(_ => Array.Empty<double>()).ToArray() : pay.Select(u => Acceptance.Areas(c, u.Item, u.Unit == "m2" ? "m2" : "m3", 0).Select(v => v * (u.Unit == "t" ? u.Density : 1)).ToArray()).ToArray();
        double[] Between(Corridor? c, double[][] f, double s, double t) => names.Select((n, i) => c == null ? 0 : Acceptance.Between(c.Counted(), f[i], n is Acceptance.Cut or Acceptance.Fill, s, t)).ToArray();
        const double No = double.NegativeInfinity, Inf = double.PositiveInfinity; var oldAl = ra == null ? null : Alignment.Of(ra); var newAl = rb == null ? null : Alignment.Of(rb); var steps = new List<(string Name, Corridor? C, bool New)> { ("", ca, false) }; StationMap map = oldAl != null && newAl != null ? new(oldAl, newAl, Eq(ra!.Pis, rb!.Pis) && ra.Start == rb.Start) : new(newAl ?? oldAl!, newAl ?? oldAl!, true);
        if (ma == null || mb == null) steps.Add((ma == null ? "New road" : "Road left out", cb, true));
        else
        {
            var m = ma; string wait = ""; bool moved = false; void Step(string name, bool changed, Func<Mix, Mix> f)
            {
                if (!changed) return; m = f(m); wait = wait == "" ? name : $"{wait} + {name}"; if (name == Align) moved = true; Corridor c; try { c = m.Build(); } catch (InvalidDataException) { return; } steps.Add((wait, c, moved)); wait = "";
            }
            Road x = ra!, y = rb!; var follow = DesignState.Followed(x).Union(DesignState.Followed(y)).ToList(); bool ground = !Eq(a.Ground, b.Ground); var other = follow.Where(n => !Eq(a.Named(n), b.Named(n))).ToList(); bool plan = !map.Same || !Eq(x.Equations, y.Equations), line = !Eq(x.Pvis, y.Pvis);
            var usedP = x.AllParts().Concat(y.AllParts()).Select(p => p.Level).OfType<string>().Where(l => l.StartsWith("profile:")).Select(l => l[8..]).ToHashSet(); // read-only properties are not written, so no anonymous objects here
            Dictionary<string, object?> Side(Road r) => new() { ["Name"] = usedP.Count > 0 ? r.ProfileName ?? "Design" : "", ["Others"] = r.Others.Where(o => usedP.Contains(o.Name)).ToArray() }; bool sides = !Eq(Side(x), Side(y)); bool sect = !Eq(x.Section, y.Section) || !Eq(x.Assemblies, y.Assemblies), reg = !Eq(x.Regions, y.Regions), wide = !Eq(x.Offsets, y.Offsets), sup = !Eq(x.Super, y.Super);
            List<Opening> Near(List<Opening> o) => o.Select(q => q with { From = Math.Round(q.From, 3), To = Math.Round(q.To, 3) }).ToList(); bool cross = !Eq(Near(ma.Open), Near(mb.Open)); Dictionary<string, object?> How(Road r) => new() { ["Interval"] = r.Interval, ["CurveInterval"] = r.CurveInterval, ["Samples"] = r.Samples, ["CurveVolumes"] = r.CurveVolumes }; bool count = !Eq(How(x), How(y));
            Step(Ground_, ground || other.Count > 0, q => q with { Ground = mb.Ground, Named = b.Named });
            // what is tied to stations and changes later stays at its place on the ground when the alignment moves
            Step(Align, plan, q => { double T(double s) => Math.Round(map.New(s), 4); var r = q.Road with { Pis = y.Pis, Start = y.Start, Equations = y.Equations }; if (map.Same) return q with { Road = r }; if (line) r = r with { Pvis = Carry(x, y, map, newAl!) }; if (reg) r = r with { Regions = r.Regions.Select(g => g with { From = T(g.From), To = T(g.To) }).ToArray() }; if (sup) r = r with { Super = r.Super.Select(p => p with { S = T(p.S) }).ToArray() }; if (wide) r = r with { Offsets = r.Offsets.Select(o => o with { From = o.From is { } f ? T(f) : null, To = o.To is { } t ? T(t) : null, Widths = o.Widths.Select(w => w with { S0 = T(w.S0), S1 = T(w.S1) }).ToArray() }).ToArray() }; return q with { Road = r, Open = q.Open.Select(o => o with { From = T(o.From), To = T(o.To) }).ToList() }; });
            Step(Prof, line || sides, q => q with { Road = q.Road with { Pvis = y.Pvis, Others = y.Others, ProfileName = y.ProfileName } }); Step(Sect, sect, q => q with { Road = q.Road with { Section = y.Section, Assemblies = y.Assemblies } }); Step(Reg, reg, q => q with { Road = q.Road with { Regions = y.Regions } }); Step(Wide, wide, q => q with { Road = q.Road with { Offsets = y.Offsets } }); Step(Super, sup, q => q with { Road = q.Road with { Super = y.Super } }); Step(Cross, cross, q => q with { Open = mb.Open });
            Step(Count, count, q => q with { Road = q.Road with { Interval = y.Interval, CurveInterval = y.CurveInterval, Samples = y.Samples, CurveVolumes = y.CurveVolumes } });
            if (wait != "") steps.Add((wait, cb, true)); else if (steps.Count > 1) steps[^1] = steps[^1] with { C = cb };
            // in words
            void Say(string c, string what, string o, string n) => changes.Add(new(c, what, o, n)); var pa = new Profile(x.Pvis); var pb = new Profile(y.Pvis);
            if (ground) Levels(Ground_, "Ground on the centre line", s => a.Ground!.ElevationAt(newAl!.At(s).P), s => b.Ground!.ElevationAt(newAl!.At(s).P)); foreach (var n in other) Say(Ground_, $"Surface \"{n}\" that a strip follows", a.Named(n) == null ? "not there" : "", b.Named(n) == null ? "not there" : "changed");
            void Levels(string c, string what, Func<double, double?> f, Func<double, double?> g) { double up = 0, dn = 0, su = 0, sd = 0; int k = Math.Clamp((int)((newAl!.End - newAl.Start) / 5), 10, 20000); for (int i = 0; i <= k; i++) { double s = newAl.Start + (newAl.End - newAl.Start) * i / k; if (f(s) is not { } p || g(s) is not { } q) continue; if (q - p > up + 1e-6) (up, su) = (q - p, s); if (q - p < dn - 1e-6) (dn, sd) = (q - p, s); } if (up > 5e-4) Say(c, $"{what}: highest rise", "", $"+{F(up)} m at {newAl.Sta(su)}"); if (dn < -5e-4) Say(c, $"{what}: greatest drop", "", $"{F(dn)} m at {newAl.Sta(sd)}"); }
            if (plan) { Say(Align, "Length m", F(oldAl!.End - oldAl.Start), F(newAl!.End - newAl.Start)); if (Math.Abs(map.Off) > 5e-4) Say(Align, "Greatest shift sideways", "", $"{F(Math.Abs(map.Off))} m {(map.Off > 0 ? "right" : "left")} at {newAl.Sta(map.OffAt)}"); if (map.Apart > 25) Say(Align, "Length without a match on the old alignment", "", $"{F(map.Apart, "0")} m"); Diff(Align, x.Pis, y.Pis, "PI"); Diff(Align, x.Equations, y.Equations, "Station equations"); if (x.Start != y.Start) Say(Align, "Start station", F(x.Start), F(y.Start)); }
            if (line) { if (pa.Valid && pb.Valid) Levels(Prof, "Design on the centre line", s => map.Old(s) is { } o ? pa.ZAt(o) : null, pb.ZAt); Diff(Prof, x.Pvis, y.Pvis, "PVI"); } if (sides) Diff(Prof, Side(x), Side(y), "Followed profiles");
            // with strips of its own a section does not use the simple values
            Assembly Full(Assembly m) { var d = new Assembly(); return m with { Right = m.Parts(true), Left = m.Parts(false), LaneWidth = d.LaneWidth, LaneSlope = d.LaneSlope, ShoulderWidth = d.ShoulderWidth, ShoulderSlope = d.ShoulderSlope, Pavement = d.Pavement }; } bool plain = x.Section.Right == null && x.Section.Left == null && y.Section.Right == null && y.Section.Left == null; if (sect) { Diff(Sect, plain ? x.Section : Full(x.Section), plain ? y.Section : Full(y.Section), "Main"); Diff(Sect, x.Assemblies, y.Assemblies, "Named"); }
            if (reg) Diff(Reg, x.Regions, y.Regions, "Region"); if (wide) Diff(Wide, x.Offsets, y.Offsets, "Line"); if (sup) Diff(Super, x.Super, y.Super, "Row"); if (cross) Diff(Cross, Near(ma.Open), Near(mb.Open), "Part taken over"); if (count) Diff(Count, How(x), How(y), "");
            void Diff(string c, object o, object n, string root) { int k = changes.Count; Walk(JsonNode.Parse(Js(o)), JsonNode.Parse(Js(n)), root, (w, p, q) => Say(c, w, p, q)); if (changes.Count - k > 40) { int more = changes.Count - k - 40; changes.RemoveRange(k + 40, more); Say(c, $"and {more} more", "", ""); } }
        }
        var areas = steps.Select(s => Areas(s.C)).ToList(); var tot = steps.Select((s, i) => Between(s.C, areas[i], No, Inf)).ToList(); var items = names.Select((n, i) => new Item(n, pay[i].Unit, tot[0][i], tot[^1][i], pay[i].Rate)).ToList(); var causes = Enumerable.Range(1, steps.Count - 1).Select(k => new Cause(steps[k].Name, names.Select((_, i) => tot[k][i] - tot[k - 1][i]).ToArray())).ToList();
        var cut = new List<(double New, double Old)> { (No, No) }; var last = newAl ?? oldAl!; for (double s = Math.Floor(last.Start / every + 1) * every; s < last.End - 1e-6; s += every) if (map.Old(s) is { } o) cut.Add((s, o)); cut.Add((Inf, Inf)); var rows = new List<Stretch>();
        double[][] parts(int q) => steps.Select((s, k) => Between(s.C, areas[k], s.New ? cut[q].New : cut[q].Old, s.New ? cut[q + 1].New : cut[q + 1].Old)).ToArray(); if (causes.Count > 0) for (int q = 0; q + 1 < cut.Count; q++) { var p = parts(q); rows.Add(new(q == 0 ? last.Start : cut[q].New, q + 2 == cut.Count ? last.End : cut[q + 1].New, Enumerable.Range(1, steps.Count - 1).Select(k => names.Select((_, i) => p[k][i] - p[k - 1][i]).ToArray()).ToArray())); }
        return new(any.Name, items, causes, changes, rows, notes, oldAl, newAl);
    }
    /// <summary>The old design levels at their places on the new alignment; where it leaves the old one, the new levels.</summary>
    static Pvi[] Carry(Road x, Road y, StationMap map, Alignment al)
    {
        var pa = new Profile(x.Pvis); var pb = new Profile(y.Pvis); var st = new SortedSet<double>(x.Pvis.Select(p => Math.Round(map.New(p.S), 3)).Concat(pa.Curves.SelectMany(c => new[] { c.Bvc, c.Evc }).Select(s => Math.Round(map.New(s), 3)))) { al.Start, al.End }; for (double s = al.Start; s < al.End; s += 5) st.Add(s); var r = new List<Pvi>();
        foreach (var s in st) if (s >= al.Start - 1e-9 && s <= al.End + 1e-9 && (r.Count == 0 || s - r[^1].S > .01) && (map.Old(s) is { } o ? pa.ZAt(o) : pb.ZAt(s)) is { } z) r.Add(new(s, z)); return r.ToArray();
    }
    /// <summary>Tells every value that differs; list items go by their name where they have one.</summary>
    static void Walk(JsonNode? a, JsonNode? b, string at, Action<string, string, string> say)
    {
        if (JsonNode.DeepEquals(a, b)) return; string V(JsonNode? n) => n switch { null => "-", JsonValue v when v.TryGetValue<double>(out var d) => d.ToString("0.####", Geo.Inv), JsonObject o => string.Join(", ", o.Where(k => k.Value is JsonValue).Take(5).Select(k => $"{k.Key} {V(k.Value)}")), JsonArray l => $"{l.Count} item(s)", _ => n.ToString() }; string P(string k) => at == "" ? k : $"{at}, {k}";
        if (a is JsonObject x && b is JsonObject y) { foreach (var k in x.Select(q => q.Key).Union(y.Select(q => q.Key))) Walk(x[k], y[k], P(k), say); return; }
        if (a is JsonArray l && b is JsonArray m)
        {
            string? N(JsonNode? n) => n is JsonObject o ? (o["Name"] ?? o["Material"])?.ToString() : null; bool named = l.Concat(m).All(n => N(n) != null) && l.Select(N).Distinct().Count() == l.Count && m.Select(N).Distinct().Count() == m.Count;
            if (named) { foreach (var n in l.Concat(m).Select(N).Distinct()) Walk(l.FirstOrDefault(q => N(q) == n), m.FirstOrDefault(q => N(q) == n), P(n!), say); if (l.Count == m.Count && !l.Select(N).SequenceEqual(m.Select(N)) && l.Select(N).ToHashSet().SetEquals(m.Select(N))) say(P("order"), string.Join(", ", l.Select(N)), string.Join(", ", m.Select(N))); }
            else for (int i = 0; i < Math.Max(l.Count, m.Count); i++) Walk(i < l.Count ? l[i] : null, i < m.Count ? m[i] : null, $"{at} {i + 1}", say); return;
        }
        say(at, V(a), V(b));
    }

    // ---- tables ----
    static string Q(double v) => (Math.Abs(v) < .005 ? 0 : v).ToString("0.00", Geo.Inv); static string D(double v) => (v >= .005 ? "+" : "") + Q(v);
    static IEnumerable<string> R(bool many, Result r) => many ? new[] { r.Road } : Array.Empty<string>();
    static bool Paid(List<Result> l) => l.Any(r => r.Items.Any(i => i.Rate > 0));
    public static List<(string Name, string[] Head, List<string[]> Rows)> Tables(List<Result> l, string from, string to, double least, IEnumerable<string> notes)
    {
        bool many = l.Count > 1, paid = Paid(l); string[] road = many ? new[] { "Road" } : Array.Empty<string>(), money = paid ? new[] { "Money" } : Array.Empty<string>(); var t = new List<(string, string[], List<string[]>)>();
        string[] Row(string? r, Item i) => (r == null ? Array.Empty<string>() : new[] { r }).Concat(new[] { i.Name, i.Unit, Q(i.Old), Q(i.New), D(i.Diff), Math.Abs(i.Old) < 1e-9 ? "-" : D(i.Diff / i.Old * 100) }).Concat(paid ? new[] { Q(i.Rate), D(i.Money) } : Array.Empty<string>()).ToArray(); var head = new[] { "Item", "Unit", from, to, "Difference", "%" }.Concat(paid ? new[] { "Rate", "Money" } : Array.Empty<string>()).ToArray();
        var all = l.SelectMany(r => r.Items).GroupBy(i => (i.Name, i.Unit)).Select(g => Row(null, g.First() with { Old = g.Sum(i => i.Old), New = g.Sum(i => i.New) })).ToList(); if (paid) all.Add(new[] { "Total", "", "", "", "", "", "", D(l.Sum(r => r.Money)) }); t.Add(("Quantities", head, all)); if (many) t.Add(("Quantities by road", road.Concat(head).ToArray(), l.SelectMany(r => r.Items.Select(i => Row(r.Road, i))).ToList()));
        var why = l.SelectMany(r => r.Causes.SelectMany(c => c.Diff.Select((d, i) => (d, i)).Where(q => Math.Abs(q.d) >= .005).Select(q => R(many, r).Concat(new[] { c.Name, r.Items[q.i].Name, r.Items[q.i].Unit, D(q.d) }).Concat(paid ? new[] { D(q.d * r.Items[q.i].Rate) } : Array.Empty<string>()).ToArray()).DefaultIfEmpty(R(many, r).Concat(new[] { c.Name, "no difference", "", "" }).Concat(paid ? new[] { "" } : Array.Empty<string>()).ToArray()))).ToList(); t.Add(("Why", road.Concat(new[] { "Changed", "Item", "Unit", "Difference" }).Concat(money).ToArray(), why));
        t.Add(("What changed", road.Concat(new[] { "Part", "What", from, to }).ToArray(), l.SelectMany(r => r.Changes.Select(c => R(many, r).Concat(new[] { c.Cause, c.What, c.Old, c.New }).ToArray())).ToList()));
        t.Add(("Where", road.Concat(new[] { "From", "To", "Cut m3", "Fill m3", "Mostly by" }).ToArray(), l.SelectMany(r => Big(r, least).Select(s => R(many, r).Concat(new[] { (r.NewAl ?? r.OldAl)!.Sta(s.From), (r.NewAl ?? r.OldAl)!.Sta(s.To), D(s.Sum(0)), D(s.Sum(1)), Main(r, s) }).ToArray())).ToList()));
        var n = notes.Concat(l.SelectMany(r => r.Notes)).ToList(); n.Add("Changes are taken in the order of the table \"Why\". Another order can move a part of the difference from one change to another, but not the total."); t.Add(("Remarks", new[] { "" }, n.Select(x => new[] { x }).ToList())); return t;
    }
    /// <summary>Stretches whose cut and fill change by more than an amount.</summary>
    public static IEnumerable<Stretch> Big(Result r, double least) => r.Stretches.Where(s => Math.Abs(s.Sum(0)) + Math.Abs(s.Sum(1)) > Math.Max(least, .005));
    static string Main(Result r, Stretch s) { int k = Enumerable.Range(0, s.Diff.Length).MaxBy(i => Math.Abs(s.Diff[i][0]) + Math.Abs(s.Diff[i][1])); return r.Causes[k].Name; }

    public static readonly (string Name, string Color)[] Layers = { ("REV-OLD", "#808080"), ("REV-MORE", "#FF8A4C"), ("REV-LESS", "#4CA8FF"), ("REV-TEXT", "#FFFFFF") };
    /// <summary>The old centre line where it moved, and a band along the stretches that differ: more earthwork or less.</summary>
    public static List<Entity> Draw(Result r, double least, double h)
    {
        var o = new List<Entity>(); var al = r.NewAl ?? r.OldAl!; if (!(h > 0)) throw new InvalidDataException("The text height must be positive."); static PolyEnt Line(IEnumerable<Pt> p, bool closed, string layer) => new(p.Select(q => Vtx.Of(q)).ToArray(), closed) { Layer = layer }; if (r.OldAl != null && r.NewAl != null && r.Changes.Any(c => c.Cause == Align && c.What.StartsWith("Greatest"))) o.Add(Line(r.OldAl.Path(), false, "REV-OLD"));
        foreach (var s in Big(r, least))
        {
            int n = Math.Clamp((int)Math.Ceiling((s.To - s.From) / 5), 1, 5000); var st = Enumerable.Range(0, n + 1).Select(i => s.From + (s.To - s.From) * i / n).ToList(); double c = s.Sum(0), f = s.Sum(1); o.Add(Line(st.Select(t => al.At(t, -h)).Concat(st.AsEnumerable().Reverse().Select(t => al.At(t, h))), true, c + f > 0 ? "REV-MORE" : "REV-LESS"));
            var (p, a, _) = al.At((s.From + s.To) / 2); var txt = $"Cut {D(c)}  Fill {D(f)}  {Main(r, s)}"; double w = TextEnt.Wide(txt, null) * h; bool flip = Math.Cos(a) < -1e-9; if (flip) a += Math.PI; o.Add(new TextEnt(Vtx.Of(p + Pt.Polar(a, -w / 2) + Pt.Polar(a + Math.PI / 2, 1.8 * h)), h, a, txt) { Layer = "REV-TEXT" });
        }
        return o;
    }
}
