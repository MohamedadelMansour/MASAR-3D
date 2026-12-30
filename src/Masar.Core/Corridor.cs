namespace Masar.Core;

public sealed record PaveLayer(string Material, double T);
/// <summary>One strip of the typical section, from the centre outwards. Slope in percent (+ = rises outwards); Step = rise at its inner edge, for kerbs.</summary>
public sealed record Part(string Name, double W, double Slope)
{
    public double Step { get; init; }
    /// <summary>Takes its slope from the superelevation table where there is one.</summary>
    public bool Super { get; init; }
    /// <summary>Offset line that its outer edge follows; the width is used where the line does not run.</summary>
    public string? Target { get; init; }
    /// <summary>What the level of its outer edge follows: "surface:NAME" (no name = the ground) or "profile:NAME" of this road; the slope is used where that is missing.</summary>
    public string? Level { get; init; }
    public PaveLayer[] Layers { get; init; } = Array.Empty<PaveLayer>();
    public double Depth() => Layers.Sum(l => l.T);
}
public sealed record NamedAssembly(string Name, Assembly Section);
/// <summary>Stretch of a road with its own typical section; an empty name means no corridor there, as on a bridge.</summary>
public sealed record Region(double From, double To, string Assembly);
/// <summary>Cross slopes in percent at a station, + = rises away from the centreline; linear in between.</summary>
public sealed record SuperPoint(double S, double L, double R);
/// <summary>Stations at which sections are drawn and volumes counted; Left and Right are the widths of the lines.</summary>
public sealed record SampleLines(double Every, double Left, double Right) { public bool Geometry { get; init; } public double[] Extra { get; init; } = Array.Empty<double>(); }

/// <summary>Typical section. Slopes in percent (negative = falls away from centreline), side slopes as H:1V.</summary>
public sealed record Assembly
{
    public double LaneWidth { get; init; } = 3.65;
    public double LaneSlope { get; init; } = -2;
    public double ShoulderWidth { get; init; } = 2;
    public double ShoulderSlope { get; init; } = -4;
    public double Pavement { get; init; } = 0.4;
    public double CutSlope { get; init; } = 1.5;
    public double FillSlope { get; init; } = 2;
    public double DitchDepth { get; init; } = 0.5;
    public double DitchWidth { get; init; } = 0.5;
    public double MaxReach { get; init; } = 60;
    /// <summary>Strips of each side; null = one lane and a shoulder from the values above.</summary>
    public Part[]? Right { get; init; }
    public Part[]? Left { get; init; }
    /// <summary>Flat berm of this width after every such height in the side slopes; 0 = none.</summary>
    public double CutBenchH { get; init; }
    public double CutBenchW { get; init; }
    public double FillBenchH { get; init; }
    public double FillBenchW { get; init; }
    public Part[] Parts(bool right)
    {
        if ((right ? Right : Left) is { } p) return p; var l = Pavement > 0 ? new[] { new PaveLayer("Pavement", Pavement) } : Array.Empty<PaveLayer>(); var a = new Part("Lane", LaneWidth, LaneSlope) { Super = true, Layers = l };
        return ShoulderWidth > 0 ? new[] { a, new Part("Shoulder", ShoulderWidth, ShoulderSlope) { Layers = l } } : new[] { a };
    }
    public Assembly Mirror() => this with { Left = Right, Right = Left };
    public double Half() => Math.Max(Parts(true).Sum(p => p.W), Parts(false).Sum(p => p.W));
    /// <summary>Strips from a polyline drawn from the centre outwards; upright pieces become steps.</summary>
    public static Part[] FromLine(IReadOnlyList<Pt> v)
    {
        var r = new List<Part>(); double step = 0; int side = Math.Sign(v[^1].X - v[0].X); if (side == 0) throw new InvalidDataException("Draw the line from the centre outwards."); for (int i = 0; i + 1 < v.Count; i++)
        {
            double dx = (v[i + 1].X - v[i].X) * side, dz = v[i + 1].Y - v[i].Y; if (dx < -1e-6) throw new InvalidDataException("The line runs back towards the centre."); if (dx <= 1e-6) { step += dz; continue; } r.Add(new($"Part {r.Count + 1}", Math.Round(dx, 4), Math.Round(dz / dx * 100, 4)) { Step = Math.Round(step, 4) }); step = 0;
        }
        if (Math.Abs(step) > 1e-9) r.Add(new($"Part {r.Count + 1}", 0, 0) { Step = Math.Round(step, 4) }); return r.ToArray();
    }
    public string? Error() =>
        Right != null || Left != null ? Parts(true).Length + Parts(false).Length == 0 ? "The typical section has no parts." : Parts(true).Concat(Parts(false)).Any(p => !(p.W >= 0) || p.Layers.Any(l => !(l.T >= 0))) ? "Widths and layer thicknesses cannot be negative." : Slopes() ?? (MaxReach <= Half() ? "Maximum reach must be wider than the road." : null) :
        LaneWidth <= 0 ? "Lane width must be positive." :
        ShoulderWidth < 0 || Pavement < 0 || DitchDepth < 0 || DitchWidth < 0 ? "Section dimensions cannot be negative." :
        Slopes() ?? (MaxReach <= LaneWidth + ShoulderWidth ? "Maximum reach must be wider than the road." : null);
    string? Slopes() => CutSlope <= 0 || FillSlope <= 0 ? "Side slopes must be positive (H:1V)." : DitchDepth < 0 || DitchWidth < 0 || CutBenchH < 0 || CutBenchW < 0 || FillBenchH < 0 || FillBenchW < 0 ? "Ditch and berm dimensions cannot be negative." : null;
}

public sealed record Road(string Name, Pi[] Pis)
{
    public double Start { get; init; }
    public Pvi[] Pvis { get; init; } = Array.Empty<Pvi>();
    public Assembly Section { get; init; } = new();
    public double Interval { get; init; } = 20;
    public double Speed { get; init; } = 60;
    public double MaxGrade { get; init; } = 7;
    /// <summary>Lines that follow the alignment: edges, kerbs, widenings.</summary>
    public OffsetLine[] Offsets { get; init; } = Array.Empty<OffsetLine>();
    /// <summary>Name of the design profile in use, and the ones kept beside it.</summary>
    public string? ProfileName { get; init; }
    public NamedProfile[] Others { get; init; } = Array.Empty<NamedProfile>();
    public GroundRef[] Grounds { get; init; } = Array.Empty<GroundRef>();
    public ProfMark[] Marks { get; init; } = Array.Empty<ProfMark>();
    /// <summary>Alignments whose design profile is shown in this profile.</summary>
    public string[] Shown { get; init; } = Array.Empty<string>();
    /// <summary>Station equations; the stations stored in the project do not know them.</summary>
    public StaEq[] Equations { get; init; } = Array.Empty<StaEq>();
    /// <summary>Volumes on curves by the path of the centroid instead of the centre line.</summary>
    public bool CurveVolumes { get; init; }
    public IEnumerable<Part> AllParts() => Assemblies.Select(a => a.Section).Append(Section).SelectMany(m => m.Parts(true).Concat(m.Parts(false)));
    /// <summary>Strips that follow a profile keep to it when it gets another name.</summary>
    public Road Renamed(string was, string now) { Part[]? P(Part[]? v) => v?.Select(q => q.Level == "profile:" + was ? q with { Level = "profile:" + now } : q).ToArray(); Assembly A(Assembly m) => m with { Right = P(m.Right), Left = P(m.Left) }; return this with { Section = A(Section), Assemblies = Assemblies.Select(m => m with { Section = A(m.Section) }).ToArray() }; }
    public bool HasTargets() => Equations.Length > 0 || CurveVolumes || AllParts().Any(p => p.Level != null);
    public bool HasExtras() => Offsets.Length + Others.Length + Grounds.Length + Marks.Length + Shown.Length > 0 || ProfileName != null || Pis.Any(p => p.LsOut != null);
    /// <summary>Typical sections kept beside the main one, and where they are used.</summary>
    public NamedAssembly[] Assemblies { get; init; } = Array.Empty<NamedAssembly>();
    public Region[] Regions { get; init; } = Array.Empty<Region>();
    public SuperPoint[] Super { get; init; } = Array.Empty<SuperPoint>();
    /// <summary>Closer section interval on curves; 0 = the same.</summary>
    public double CurveInterval { get; init; }
    public SampleLines? Samples { get; init; }
    public bool HasCorridorExtras() => Assemblies.Length + Regions.Length + Super.Length > 0 || CurveInterval > 0 || Samples != null || Section.Right != null || Section.Left != null || Section.CutBenchH + Section.FillBenchH > 0;
    /// <summary>Compacted fill volume required per unit of excavation reused, e.g. 1.15.</summary>
    public double FillFactor { get; init; } = 1.0;
}

/// <summary>Cross-section. Top is the finished surface, Datum the earthwork limit; X = offset (+ = right).</summary>
/// <summary>Strip of one pavement layer: its upper face and thickness.</summary>
public readonly record struct LayerSeg(string Material, double X0, double Z0, double X1, double Z1, double T) { public double Area => (X1 - X0) * T; }
public sealed record XSection(double S, double Cl, Pt3[] TopWorld, (double X, double Z)[] Top, List<Seg> Datum, List<Seg> Ground, double Cut, double Fill, bool Ok, double? GroundCl)
{
    /// <summary>Index of the centreline in Top, and the name of every point in Top (see <see cref="Corridor.Lines"/>).</summary>
    public int C { get; init; }
    public string[] Codes { get; init; } = Array.Empty<string>();
    public List<LayerSeg> Layers { get; init; } = new();
    public Pt3[] DatumWorld { get; init; } = Array.Empty<Pt3>();
    /// <summary>Place of each point across the section, -1 to 1, that matches points of neighbouring sections.</summary>
    public double[] TopF { get; init; } = Array.Empty<double>();
    public double[] DatumF { get; init; } = Array.Empty<double>();
    /// <summary>Weight of areas on a curve when volumes follow the centroid: 1 + K x.</summary>
    public double K { get; init; }
    /// <summary>Cut short where it meets the sections of other stations.</summary>
    public bool Short { get; init; }
    /// <summary>Sections with the same number belong to one unbroken stretch.</summary>
    public int Run { get; init; }
    public bool Sample { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Its station as written on drawings.</summary>
    public string Label { get; init; } = Geo.Sta(S);
    /// <summary>Pipes cut by the section, for drawing only.</summary>
    public (double X, double Z, double Rx, double Rz, string Name)[] Pipes { get; init; } = Array.Empty<(double, double, double, double, string)>();
}

public sealed record VolRow(double S, double CutA, double FillA, double Cut, double Fill, double CumCut, double CumFill, double Mass);

/// <summary>Stretch where an intersection takes over: Side 0 = the whole corridor, +1 / -1 = right / left of it beyond the edge strip.</summary>
public sealed record Opening(double From, double To, int Side, string? Edge = null);

public sealed class Corridor
{
    public List<XSection> Sections { get; } = new();
    public List<VolRow> Volumes { get; } = new();
    public List<string> Warnings { get; } = new();
    public double Cut => Volumes.Count == 0 ? 0 : Volumes[^1].CumCut;
    public double Fill => Volumes.Count == 0 ? 0 : Volumes[^1].CumFill;

    public static Corridor Build(Road road, Surface eg, IReadOnlyList<Opening>? open = null, Func<string, Surface?>? surfaces = null)
    {
        if (road.Section.Error() is { } err) throw new InvalidDataException(err);
        if (!(road.Interval >= 0.5)) throw new InvalidDataException("Section interval must be at least 0.5 m.");
        var al = Alignment.Of(road); var pr = new Profile(road.Pvis);
        if (al.Elems.Count == 0) throw new InvalidDataException(string.Join(" ", al.Errors));
        if (!pr.Valid) throw new InvalidDataException(string.Join(" ", pr.Errors));
        double a = Math.Max(al.Start, pr.Start), b = Math.Min(al.End, pr.End);
        if (b - a < 0.01) throw new InvalidDataException("The design profile does not overlap the alignment stations.");
        var c = new Corridor(); c.Warnings.AddRange(al.Errors);
        if (a > al.Start + 0.01 || b < al.End - 0.01) c.Warnings.Add($"The profile covers {al.Sta(a)} to {al.Sta(b)} only; the rest of the alignment has no corridor.");

        if (road.CurveInterval is > 0 and < .5) throw new InvalidDataException("Section interval on curves must be at least 0.5 m."); foreach (var n in road.Assemblies) if (n.Section.Error() is { } e2) throw new InvalidDataException($"{n.Name}: {e2}");
        var lost = road.Regions.Where(r => r.Assembly != "" && road.Assemblies.All(n => n.Name != r.Assembly)).Select(r => r.Assembly).Distinct().ToList(); if (lost.Count > 0) throw new InvalidDataException($"A region uses the typical section \"{lost[0]}\", which is not there.");
        const double eps = 1e-6; var st = new SortedSet<double> { a, b }; void Add(double s) { if (s > a && s < b && !st.GetViewBetween(s - .01, s + .01).Any()) st.Add(s); }
        (string Name, Assembly? A) Pick(double s) => road.Regions.LastOrDefault(r => s >= r.From && s <= r.To) is { } g ? (g.Assembly, g.Assembly == "" ? null : road.Assemblies.First(n => n.Name == g.Assembly).Section) : ("", road.Section);
        open ??= Array.Empty<Opening>(); foreach (var o in open) { Add(o.From); Add(o.To); } foreach (var r in road.Regions) { Add(r.From); Add(r.To); } var used = road.Regions.Select(r => r.Assembly).ToHashSet(); var targets = road.Assemblies.Where(n => used.Contains(n.Name)).Select(n => n.Section).Append(road.Section).SelectMany(m => m.Parts(true).Concat(m.Parts(false))).Select(p => p.Target).OfType<string>().ToHashSet();
        foreach (var t in targets) if (road.Offsets.All(o => o.Name != t)) c.Warnings.Add($"The offset line \"{t}\" that a width follows is not there; the fixed width is used.");
        foreach (var o in road.Offsets.Where(o => targets.Contains(o.Name))) { if (o.From is { } f) Add(f); if (o.To is { } t) Add(t); foreach (var w in o.Widths) { Add(w.S0); Add(w.S1); Add(w.S0 - w.In); Add(w.S1 + w.Out); } }
        foreach (var e in al.Elems) Add(e.S0); foreach (var p in road.Super) Add(p.S); foreach (var v in pr.Curves) { Add(v.Bvc); Add(v.Evc); }
        var smp = new SortedSet<double>(); if (road.Samples is { } sl) { if (!(sl.Every >= .5)) throw new InvalidDataException("The sample line interval must be at least 0.5 m."); smp.Add(a); smp.Add(b); foreach (var x in al.Ticks(sl.Every, a, b)) smp.Add(x); if (sl.Geometry) foreach (var e in al.Elems) smp.Add(e.S0); foreach (var x in sl.Extra.Concat(open.SelectMany(o => new[] { o.From, o.To })).Concat(road.Regions.Where(r => r.Assembly == "").SelectMany(r => new[] { r.From, r.To }))) if (x > a && x < b) smp.Add(x); foreach (var x in smp) Add(x); }
        var turns = st.ToHashSet(); foreach (var x in al.Ticks(road.Interval, a, b)) Add(x);
        if (road.CurveInterval > 0) { foreach (var e in al.Elems) if (e.Kind != ElemKind.Line) for (var k = Math.Ceiling(e.S0 / road.CurveInterval); k * road.CurveInterval < e.S1; k++) Add(k * road.CurveInterval); }
        var heights = new Dictionary<string, Func<double, double, double?>>(); foreach (var q in road.AllParts().Select(p => p.Level).OfType<string>().Distinct())
            if (q.StartsWith("profile:")) { if ((road.ProfileName ?? "Design") == q[8..]) heights[q] = new Profile(road.Pvis) is var own ? (s, _) => own.ZAt(s) : null!; else if (road.Others.FirstOrDefault(o => o.Name == q[8..]) is { } o && new Profile(o.Pvis) is { Valid: true } op) heights[q] = (s, _) => op.ZAt(s); else c.Warnings.Add($"The profile \"{q[8..]}\" that a level follows is not there; the slope is used."); }
            else if ((q == "surface:" ? eg : surfaces?.Invoke(q[8..])) is { } sf) heights[q] = (s, x) => sf.ElevationAt(al.Across(s, x)); else c.Warnings.Add($"The surface \"{q[8..]}\" that a level follows cannot be used here; the slope is used.");
        foreach (var e in heights.Keys.Where(k => k.StartsWith("profile:"))) foreach (var v in new Profile(road.Others.FirstOrDefault(o => o.Name == e[8..])?.Pvis ?? road.Pvis).V) Add(v.S); int off = 0; double? High(string t, double s, double x) { if (!heights.TryGetValue(t, out var f)) return null; var z = f(s, x); if (z == null) Interlocked.Increment(ref off); return z; }
        int missing = 0, fold = 0, squeezed = 0, run = 0; bool gap = false; al.Prepare(); IReadOnlyList<Opening> gaps = open; var at = st.ToArray(); var made = new (XSection? Before, XSection? After, bool One)[at.Length];
        // where something changes at once, there is a section for each side of the change
        XSection? One(double s, double q)
        {
            var (n, m) = Pick(q); Opening? Op(int k) => gaps.FirstOrDefault(o => o.Side == k && q > o.From && q < o.To); if (m == null || Op(0) != null) return null; double z = pr.ZAt(s)!.Value; int sq = 0; List<Strip> Shape(bool right) { var l = Strips(road, m, right, q, a, b, ref sq, z, High); return Op(right ? 1 : -1) is { } o ? l.Take(EdgeAt(l, o.Edge)).ToList() : l; }
            var x = Cut1(m, Shape(true), Shape(false), al, z, s, eg, road.Samples, Op(1) != null, Op(-1) != null, al.At(q).K, road.CurveVolumes) with { Sample = smp.Count > 0 && smp.GetViewBetween(s - .01, s + .01).Count > 0, Name = n, Label = al.Sta(s) }; if (sq > 0) Interlocked.Add(ref squeezed, sq); return x;
        }
        void Make(int i) { var s = at[i]; bool one = !turns.Contains(s) && s > a && s < b; made[i] = (one || s <= a ? null : One(s, s - eps), s < b ? One(s, s + eps) : null, one); }
        try { Parallel.For(0, at.Length, Make); } catch (AggregateException e) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw(); }
        for (int i = 0; i < at.Length; i++)
        {
            XSection? Next(XSection? x) { if (x == null) { gap = true; return null; } if (gap) { run++; gap = false; } return run == 0 ? x : x with { Run = run }; }
            var s = at[i]; var x0 = s > a && !made[i].One ? Next(made[i].Before) : null; var x1 = s < b ? Next(made[i].After) : null; bool same = x0 != null && x1 != null && Math.Abs(x0.K - x1.K) < 1e-7 && x0.Name == x1.Name && x0.Top.Length == x1.Top.Length && x0.Top.Zip(x1.Top).All(z => Math.Abs(z.First.X - z.Second.X) < 2e-3 && Math.Abs(z.First.Z - z.Second.Z) < 2e-3);
            foreach (var x in same ? new[] { x1! } : new[] { x0, x1 }.OfType<XSection>()) { c.Sections.Add(x); if (!x.Ok) missing++; if (x.Short) fold++; }
        }
        if (c.Sections.Count == 0) throw new InvalidDataException("The regions leave no part of the road with a corridor.");
        if (missing > 0) c.Warnings.Add($"{missing} section(s) did not reach the ground surface: their volumes are NOT included.");
        if (fold > 0) c.Warnings.Add($"{fold} section(s) run into each other on the inside of a tight bend; they end where they meet." + (road.CurveVolumes ? "" : " Volumes there are more correct with the curve correction (CORRIDOR)."));
        if (squeezed > 0) c.Warnings.Add("An offset line lies inside the strip before it in places; the width there is 0.");
        if (off > 0) c.Warnings.Add("The level that a strip follows is missing in places; the slope is used there.");
        double cc = 0, cf = 0; var vs = c.Counted(); if (road.Samples != null && c.Sections.Any(x => !x.Ok && !x.Sample)) c.Warnings.Add("Volumes are counted between sample lines only; incomplete sections between them do not show in the totals.");
        for (int i = 0; i < vs.Count; i++)
        {
            var x = vs[i]; double vc = 0, vf = 0; if (i > 0 && Joined(vs[i - 1], x)) { var p = vs[i - 1]; var L = x.S - p.S; vc = (x.Cut + p.Cut) / 2 * L; vf = (x.Fill + p.Fill) / 2 * L; }
            cc += vc; cf += vf; c.Volumes.Add(new(x.S, x.Cut, x.Fill, vc, vf, cc, cf, cc - cf * road.FillFactor));
        }
        return c;
    }
    static bool Joined(XSection p, XSection x) => p.Ok && x.Ok && p.Run == x.Run;
    /// <summary>The sections that volumes are counted from: those at sample lines when there are any.</summary>
    public List<XSection> Counted() => Sections.Any(x => x.Sample) ? Sections.Where(x => x.Sample).ToList() : Sections;
    static List<Strip> Strips(Road road, Assembly m, bool right, double s, double a, double b, ref int squeezed, double z = 0, Func<string, double, double, double?>? high = null)
    {
        var r = new List<Strip>(); double x = 0; double? sup = At(road.Super, s, right); foreach (var p in m.Parts(right))
        {
            double w = p.W; if (p.Target != null && road.Offsets.FirstOrDefault(o => o.Name == p.Target && o.Off > 0 == right) is { } o && s >= (o.From ?? a) - 1e-9 && s <= (o.To ?? b) + 1e-9) { w = Math.Abs(o.At(s)) - x; if (w < -1e-6) squeezed++; w = Math.Max(0, w); }
            double sl = p.Super && sup is { } v ? v : p.Slope; z += p.Step; if (p.Level != null && w > 1e-6 && high?.Invoke(p.Level, s, right ? x + w : -x - w) is { } lz) sl = (lz - z) / w * 100; r.Add(new(p.Name, w, sl, p.Step, p.Layers)); x += w; z += w * sl / 100;
        }
        return r;
    }
    /// <summary>Number of strips up to the named one; without it, up to the last one with pavement.</summary>
    static int EdgeAt(List<Strip> l, string? edge) { int i = edge == null ? -1 : l.FindLastIndex(p => p.Name == edge); if (i < 0) i = l.FindLastIndex(p => p.Layers.Length > 0); return i < 0 ? l.Count : i + 1; }
    /// <summary>One side of the typical section at a station: levels from the centre to the edge strip, the strips beyond it, and the pavement depth at the edge.</summary>
    public static (List<(double X, double Z)> In, List<(double W, double Dz, double Step, double Deep)> Out, double Deep, Assembly Section) Edge(Road road, Profile pr, double s, bool right, string? edge)
    {
        var g = road.Regions.LastOrDefault(r => s >= r.From && s <= r.To); if (g is { Assembly: "" }) throw new InvalidDataException($"{road.Name} has no typical section at {Geo.Sta(s)}."); var m = g == null ? road.Section : road.Assemblies.FirstOrDefault(n => n.Name == g.Assembly)?.Section ?? road.Section; if (pr.ZAt(s) is not { } z) throw new InvalidDataException($"{road.Name} has no design level at {Geo.Sta(s)}.");
        int q = 0; var l = Strips(road, m, right, s, double.MinValue, double.MaxValue, ref q, z, (t, u, _) => t.StartsWith("profile:") && road.Others.FirstOrDefault(o => o.Name == t[8..]) is { } o && new Profile(o.Pvis) is { Valid: true } op ? op.ZAt(u) : t == "profile:" + (road.ProfileName ?? "Design") ? pr.ZAt(u) : null); int n = EdgeAt(l, edge); if (m.Parts(right).Take(n).Any(p => p.Level?.StartsWith("surface:") == true)) throw new InvalidDataException($"{road.Name}: the level of a lane follows a surface at {Geo.Sta(s)}, which an intersection cannot take over. Use a region with a fixed section there."); var o = new List<(double, double)> { (0, z) }; double x = 0, deep = 0; foreach (var p in l.Take(n)) { if (p.Step != 0) o.Add((x, z += p.Step)); x += p.W; z += p.W * p.Slope / 100; o.Add((x, z)); if (p.Layers.Length > 0) deep = p.Layers.Sum(k => k.T); }
        return (o, l.Skip(n).Select(p => (p.W, p.W * p.Slope / 100, p.Step, p.Layers.Sum(k => k.T))).ToList(), deep, m);
    }
    static double? At(SuperPoint[] t, double s, bool right)
    {
        if (t.Length == 0 || s < t[0].S || s > t[^1].S) return null; int i = 0; while (i < t.Length - 2 && t[i + 1].S < s) i++; if (t.Length == 1) return right ? t[0].R : t[0].L; var (p, q) = (t[i], t[i + 1]); double k = q.S - p.S < 1e-9 ? 0 : (s - p.S) / (q.S - p.S); return right ? p.R + k * (q.R - p.R) : p.L + k * (q.L - p.L);
    }
    /// <summary>Volume of every pavement material by average end area, and its area at each counted section.</summary>
    public (List<string> Names, List<(double S, double[] Area)> Rows, double[] Total) Materials()
    {
        var v = Counted(); var n = v.SelectMany(x => x.Layers).Select(l => l.Material).Distinct().ToList(); var tot = new double[n.Count]; var rows = v.Select(x => { var a = new double[n.Count]; foreach (var l in x.Layers) a[n.IndexOf(l.Material)] += l.Area * Math.Max(0, 1 + x.K * (l.X0 + l.X1) / 2); return (x.S, a); }).ToList();
        for (int i = 1; i < v.Count; i++) if (v[i - 1].Run == v[i].Run) for (int k = 0; k < tot.Length; k++) tot[k] += (rows[i - 1].a[k] + rows[i].a[k]) / 2 * (v[i].S - v[i - 1].S); return (n, rows, tot);
    }

    readonly record struct Strip(string Name, double W, double Slope, double Step, PaveLayer[] Layers);
    sealed class Half { public List<(double X, double Z)> Top = new(), Low = new(); public List<string> Code = new(); public int Road, LowRoad; public List<LayerSeg> Pave = new(); public bool Ok; }

    static XSection Cut1(Assembly m, List<Strip> pr, List<Strip> pl, Alignment al, double cl, double s, Surface eg, SampleLines? sw, bool openR = false, bool openL = false, double curve = 0, bool weigh = false)
    {
        double R = Math.Max(m.MaxReach, sw == null ? 0 : Math.Max(sw.Left, sw.Right)); var line = al.Line(s); var g = Ground(eg, al, s, R);
        var right = Side(m, pr, cl, g, openR); var left = Side(m, pl, cl, g.Select(q => new Seg(-q.X1, q.Z1, -q.X0, q.Z0)).Reverse().ToList(), openL); bool ok = right.Ok && left.Ok;
        List<(double X, double Z)> Flip(List<(double X, double Z)> v) => v.Select(p => (-p.X, p.Z)).Reverse().ToList(); Pt3[] World(IEnumerable<(double X, double Z)> v) => v.Select(p => { var w = line(p.X); return new Pt3(w.X, w.Y, p.Z); }).ToArray();
        static IEnumerable<double> F(int n, int road) { for (int i = 0; i < n; i++) yield return i < road ? .5 * (i + 1) / road : .5 + .5 * (i + 1 - road) / (n - road); }
        List<Seg> Segs() { var v = Flip(left.Low).Concat(right.Low).ToList(); var o = new List<Seg>(); for (int i = 0; i + 1 < v.Count; i++) if (v[i + 1].X - v[i].X > 1e-9) o.Add(new(v[i].X, v[i].Z, v[i + 1].X, v[i + 1].Z)); return o; }
        // beyond the centre of the curve there is no ground of this station to count
        double lim = curve == 0 ? double.MaxValue : 1 / Math.Abs(curve); var d = Segs(); double cut = 0, fill = 0; if (ok) (cut, fill) = Areas(g, curve == 0 ? d : d.Select(q => { double a = curve > 0 ? Math.Max(q.X0, -lim) : q.X0, b = curve < 0 ? Math.Min(q.X1, lim) : q.X1; return new Seg(a, q.At(a), b, q.At(b)); }).Where(q => q.X1 - q.X0 > 1e-9).ToList(), weigh ? curve : 0);
        bool cutR = Shorten(right, 1), cutL = Shorten(left, -1); if (cutR || cutL) d = Segs(); var top = Flip(left.Top).Append((0, cl)).Concat(right.Top).ToArray(); var low = Flip(left.Low).Concat(right.Low).ToList();
        bool Shorten(Half h, int side) { if (h.Top.Count == 0) return false; double x = h.Top[^1].X, room = al.Room(s, side * x); if (room >= x) return false; Trim(h, room, cl); return true; } double? gc = null; foreach (var q in g) if (q.X0 <= 0 && q.X1 >= 0) { gc = q.At(0); break; }
        return new(s, cl, World(top), top, d, g, cut, fill, ok, gc)
        {
            K = weigh ? curve : 0, Short = cutR || cutL, C = left.Top.Count, Codes = left.Code.AsEnumerable().Reverse().Select(k => "L " + k).Append("CL").Concat(right.Code.Select(k => "R " + k)).ToArray(), DatumWorld = World(low), Layers = left.Pave.Select(l => l with { X0 = -l.X1, X1 = -l.X0, Z0 = l.Z1, Z1 = l.Z0 }).Concat(right.Pave).ToList(),
            TopF = F(left.Top.Count, left.Road).Reverse().Select(f => -f).Append(0).Concat(F(right.Top.Count, right.Road)).ToArray(), DatumF = F(left.Low.Count, left.LowRoad).Reverse().Select(f => -f).Concat(F(right.Low.Count, right.LowRoad)).ToArray()
        };
    }

    internal static List<Seg> Ground(Surface eg, Alignment al, double s, double R) { var l = al.Line(s); Pt a = l(-R), b = l(R); double k = 2 * R / a.Dist(b); return eg.Section(a, b).Select(q => new Seg(q.X0 * k - R, q.Z0, q.X1 * k - R, q.Z1)).ToList(); }
    /// <summary>Ends a side at x; the last point is where the slopes of neighbouring sections meet.</summary>
    static void Trim(Half h, double x, double cl)
    {
        static int Cut(List<(double X, double Z)> l, double x, double z0) { int n = l.FindIndex(p => p.X > x); if (n < 0) return l.Count; var q = l[n]; var p = n == 0 ? (X: 0, Z: z0) : l[n - 1]; l[n] = (x, q.X - p.X < 1e-12 ? q.Z : p.Z + (q.Z - p.Z) * (x - p.X) / (q.X - p.X)); l.RemoveRange(n + 1, l.Count - n - 1); return n + 1; }
        int t = Cut(h.Top, x, cl); h.Code.RemoveRange(t, h.Code.Count - t); h.Code[^1] = "Daylight"; h.Road = Math.Min(h.Road, t); int w = Cut(h.Low, x, h.Low[0].Z); h.LowRoad = Math.Min(h.LowRoad, w);
    }

    /// <summary>One side, from the centre to where the slope meets the ground. Low is the underside of the pavement, then the slopes.</summary>
    static Half Side(Assembly m, List<Strip> parts, double cl, List<Seg> g, bool open = false)
    {
        var h = new Half(); double x = 0, z = cl; var seen = new Dictionary<string, int>(); void P(double px, double pz, string code) { var n = seen[code] = seen.GetValueOrDefault(code) + 1; h.Top.Add((px, pz)); h.Code.Add(n == 1 ? code : $"{code} {n}"); }
        foreach (var p in parts)
        {
            if (p.Step != 0) { z += p.Step; P(x, z, p.Name + " step"); } double x0 = x, z0 = z, dep = 0; x += p.W; z += p.W * p.Slope / 100; P(x, z, p.Name); if (p.W > 1e-9) foreach (var l in p.Layers) { h.Pave.Add(new(l.Material, x0, z0 - dep, x, z - dep, l.T)); dep += l.T; } else dep = p.Layers.Sum(l => l.T); h.Low.Add((x0, z0 - dep)); h.Low.Add((x, z - dep));
        }
        h.Road = h.Top.Count; h.LowRoad = h.Low.Count; if (open) { h.Ok = true; return h; } h.Low.Add((x, z)); h.Ok = Slope(); h.Low.AddRange(h.Top.Skip(h.Road)); return h;
        double? G(double o) { foreach (var q in g) if (o >= q.X0 - 1e-6 && o <= q.X1 + 1e-6) return q.At(o); return null; }
        bool Slope()
        {
            if (G(x) is not { } gz) return false;
            if (gz > z)
            {
                double bx = x + m.DitchDepth * m.FillSlope + m.DitchWidth, bz = z - m.DitchDepth;
                if (m.DitchDepth > 0 && G(bx) is { } gd && gd > bz) { P(x + m.DitchDepth * m.FillSlope, bz, "Ditch"); if (m.DitchWidth > 0) P(bx, bz, "Ditch out"); return Climb(bx, bz, 1 / m.CutSlope, m.CutBenchH, m.CutBenchW); }
                if (m.DitchDepth <= 0) return Climb(x, z, 1 / m.CutSlope, m.CutBenchH, m.CutBenchW);
            }
            return Climb(x, z, -1 / m.FillSlope, m.FillBenchH, m.FillBenchW); // fill, or a cut too shallow to hold the ditch
        }
        bool Climb(double px, double pz, double k, double bh, double bw)
        {
            while (px <= m.MaxReach)
            {
                var hit = Hit(g, px, pz, k); double run = bh > 0 && bw > 0 ? bh / Math.Abs(k) : double.MaxValue; if (hit is { } a && a.Item1 <= px + run + 1e-9) { if (a.Item1 > m.MaxReach + 1e-6) return false; P(a.Item1, a.Item2, "Daylight"); return true; } if (run == double.MaxValue) return false;
                px += run; pz += Math.Sign(k) * bh; P(px, pz, "Berm"); if (Hit(g, px, pz, 0) is { } b && b.Item1 <= px + bw + 1e-9) { if (b.Item1 > m.MaxReach + 1e-6) return false; P(b.Item1, b.Item2, "Daylight"); return true; } px += bw; P(px, pz, "Berm out");
            }
            return false;
        }
    }

    static (double, double)? Hit(List<Seg> g, double x0, double z0, double m)
    {
        double reach = x0;
        foreach (var q in g)
        {
            if (q.X1 <= x0) continue; double a = Math.Max(q.X0, x0); if (a > reach + 1e-3) return null; reach = q.X1;
            double d0 = q.At(a) - (z0 + m * (a - x0)), d1 = q.Z1 - (z0 + m * (q.X1 - x0));
            if (d0 == 0 && a > x0) return (a, q.At(a));
            if (d0 * d1 > 0 || d0 == d1) continue;
            var x = a + (q.X1 - a) * d0 / (d0 - d1); return (x, z0 + m * (x - x0));
        }
        return null;
    }

    /// <summary>Cut and fill area between ground and datum over the datum's extent; k weighs them by 1 + k x.</summary>
    public static (double Cut, double Fill) Areas(List<Seg> ground, List<Seg> datum, double k0 = 0)
    {
        double cut = 0, fill = 0; int i = 0;
        foreach (var d in datum)
        {
            while (i > 0 && ground[i].X0 > d.X0) i--;
            for (int k = i; k < ground.Count && ground[k].X0 < d.X1; k++)
            {
                var g = ground[k]; double a = Math.Max(g.X0, d.X0), b = Math.Min(g.X1, d.X1); if (b <= a) continue; i = k;
                double h0 = g.At(a) - d.At(a), h1 = g.At(b) - d.At(b), w = b - a;
                double A(double p, double u, double q, double v) => (q - p) * ((u + v) / 2 + (k0 == 0 ? 0 : k0 * (u * (2 * p + q) + v * (p + 2 * q)) / 6)); if (h0 >= 0 && h1 >= 0) cut += A(a, h0, b, h1);
                else if (h0 <= 0 && h1 <= 0) fill -= A(a, h0, b, h1);
                else { var m = a + w * h0 / (h0 - h1); if (h0 > 0) { cut += A(a, h0, m, 0); fill -= A(m, 0, b, h1); } else { fill -= A(a, h0, m, 0); cut += A(m, 0, b, h1); } }
            }
        }
        return (cut, fill);
    }

    /// <summary>Finished surface as a mesh stitched between consecutive sections.</summary>
    public (Pt3[] V, int[] T) Mesh() { var (v, t, _) = Stitch(x => (x.TopWorld, x.TopF)); return (v, t); }
    /// <summary>The same with the name of the strip that every triangle belongs to.</summary>
    public (Pt3[] V, int[] T, string[] Of) MeshNamed() { var (v, t, k) = Stitch(x => (x.TopWorld, x.TopF)); return (v, t, k.Select(q => { var x = Sections[q.Sec]; var n = x.Codes[q.I + 1 <= x.C ? q.I : q.I + 1]; return n.Length > 2 ? n[2..] : n; }).ToArray()); }
    /// <summary>Finished surface or earthwork limit without upright faces, usable as a ground surface.</summary>
    public MeshData Terrain(bool datum)
    {
        var (v, t, _) = Stitch(x => datum ? (x.DatumWorld, x.DatumF) : (x.TopWorld, x.TopF)); var r = new List<int>(); for (int i = 0; i < t.Length; i += 3) { Pt a = v[t[i]].P(), b = v[t[i + 1]].P(), c = v[t[i + 2]].P(); var k = (b - a).Cross(c - a); if (Math.Abs(k) > 1e-7) r.AddRange(k > 0 ? new[] { t[i], t[i + 1], t[i + 2] } : new[] { t[i], t[i + 2], t[i + 1] }); }
        var id = new Dictionary<int, int>(); var pv = new List<Pt3>(); for (int i = 0; i < r.Count; i++) { if (!id.TryGetValue(r[i], out var n)) { id[r[i]] = n = pv.Count; pv.Add(v[r[i]]); } r[i] = n; } return new(pv.ToArray(), r.ToArray());
    }
    (Pt3[] V, int[] T, List<(int Sec, int I)> K) Stitch(Func<XSection, (Pt3[] P, double[] F)> of)
    {
        var v = new List<Pt3>(); var t = new List<int>(); var k = new List<(int, int)>(); int at = -1, n0 = 0; double[] pf = Array.Empty<double>();
        for (int q = 0; q < Sections.Count; q++)
        {
            var x = Sections[q]; if (!x.Ok) { at = -1; continue; } var (p, f) = of(x); int n1 = v.Count; v.AddRange(p);
            if (at >= 0 && Sections[at].Run == x.Run && x.S - Sections[at].S > 1e-6) for (int i = 0, j = 0; i + 1 < pf.Length || j + 1 < f.Length;)
                    if (j + 1 >= f.Length || i + 1 < pf.Length && pf[i + 1] <= f[j + 1] + 1e-12) { t.AddRange(new[] { n0 + i, n0 + i + 1, n1 + j }); k.Add((at, i++)); } else { t.AddRange(new[] { n0 + i, n1 + j + 1, n1 + j }); k.Add((q, j++)); }
            at = q; n0 = n1; pf = f;
        }
        return (v.ToArray(), t.ToArray(), k);
    }

    /// <summary>Lines through points of the same name, broken where a section is incomplete or lacks the point.</summary>
    public List<(string Code, List<(double S, Pt3 P)> P)> Lines()
    {
        var r = new List<(string, List<(double, Pt3)>)>(); var open = new Dictionary<string, List<(double, Pt3)>>(); int run = 0; void Close(string k) { if (open.Remove(k, out var l) && l.Count > 1) r.Add((k, l)); }
        foreach (var x in Sections)
        {
            if (!x.Ok || x.Run != run) foreach (var k in open.Keys.ToList()) Close(k); run = x.Run; if (!x.Ok) continue; foreach (var k in open.Keys.Except(x.Codes).ToList()) Close(k);
            for (int i = 0; i < x.Codes.Length; i++) { if (!open.TryGetValue(x.Codes[i], out var l)) open[x.Codes[i]] = l = new(); var p = x.TopWorld[i]; if (l.Count == 0 || l[^1].Item2 != p) l.Add((x.S, p)); }
        }
        foreach (var k in open.Keys.ToList()) Close(k); return r;
    }

    /// <summary>Plan outlines between the daylight lines, one for each unbroken stretch.</summary>
    public List<List<Pt>> Footprints() => Sections.Where(s => s.Ok).GroupBy(s => s.Run).Where(g => g.Count() > 1).Select(g => g.Select(s => s.TopWorld[0].P()).Concat(g.Reverse().Select(s => s.TopWorld[^1].P())).ToList()).ToList();

    /// <summary>Ground with the road footprint cut out, for display together with <see cref="Mesh"/>.</summary>
    public Surface? GroundAround(Surface eg)
    {
        var f = Footprints(); if (f.Count == 0) return eg; var fb = f.Select(l => new Ring(l)).ToList(); bool In(Pt p) { foreach (var q in fb) if (q.Has(p)) return true; return false; }
        var pts = eg.V.Where(v => !In(v.P())).ToList(); var rim = new List<IReadOnlyList<Pt3>>(); foreach (var g in Sections.Where(s => s.Ok).GroupBy(s => s.Run)) { var ok = g.ToList(); if (ok.Count > 1) rim.AddRange(new IReadOnlyList<Pt3>[] { ok.Select(s => s.TopWorld[0]).ToList(), ok.Select(s => s.TopWorld[^1]).ToList(), ok[0].TopWorld.ToList(), ok[^1].TopWorld.ToList() }); }
        var s = Surface.Build(pts, rim); var t = new List<int>();
        for (int i = 0; i < s.T.Length; i += 3)
        {
            Pt3 a = s.V[s.T[i]], b = s.V[s.T[i + 1]], c = s.V[s.T[i + 2]]; var m = new Pt((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3);
            if (In(m) || eg.ElevationAt(m) == null) continue; t.Add(s.T[i]); t.Add(s.T[i + 1]); t.Add(s.T[i + 2]);
        }
        return t.Count == 0 ? null : new Surface(s.V, t.ToArray());
    }
}

/// <summary>Superelevation: rates, runoff lengths and the table of cross slopes. The section turns about the centreline.</summary>
public static class Superelevation
{
    public enum Rule { Irc, Aashto1, Fixed }
    /// <summary>Rate in percent. Irc: V²/225R; Aashto1: distributed in proportion to curvature (method 1).</summary>
    public static double Rate(Rule rule, double r, double v, double emax)
    {
        if (rule == Rule.Fixed) return emax; double f = v * v / (127 * DesignCheck.MinRadius(v)) - .08, e = rule == Rule.Irc ? v * v / (2.25 * r) : emax * (v * v / (127 * (emax / 100 + f))) / r; return Math.Min(emax, Math.Ceiling(e * 10 - 1e-6) / 10);
    }
    /// <summary>Greatest slope of the edge against the centreline in percent (AASHTO), by speed.</summary>
    public static double Gradient(double v) { double[] t = { .80, .75, .70, .65, .60, .55, .50, .47, .44, .41, .38, .35 }; double i = Math.Clamp(v / 10 - 2, 0, t.Length - 1); int k = Math.Min((int)i, t.Length - 2); return t[k] + (t[k + 1] - t[k]) * (i - k); }
    /// <summary>Runoff length for a side of this width and number of lanes.</summary>
    public static double Runoff(double width, int lanes, double e, double v) => Math.Ceiling(width * e / Gradient(v) * (lanes <= 1 ? 1 : lanes == 2 ? .75 : .67) - 1e-6);
    public static (SuperPoint[] Table, List<string> Notes) Compute(Alignment al, Assembly m, double v, Rule rule, double emax)
    {
        var notes = new List<string>(); double N(bool right) => m.Parts(right).FirstOrDefault(p => p.Super)?.Slope ?? throw new InvalidDataException("No strip of the typical section takes superelevation."); double nl = N(false), nr = N(true); var sides = new[] { true, false }.Select(b => m.Parts(b).Where(p => p.Super).ToList()).ToList(); double wid = sides.Max(p => p.Sum(q => q.W)); int lanes = sides.Max(p => p.Count);
        var c = new List<(List<SuperPoint> In, List<SuperPoint> Out)>(); var el = al.Elems; for (int i = 0; i < el.Count; i++)
        {
            var a = el[i]; if (a.Kind != ElemKind.Arc) continue; double R = 1 / Math.Abs(a.K0), e = Rate(rule, R, v, emax); bool left = a.K0 > 0; double no = left ? nr : nl, ni = left ? nl : nr; var w = FormattableString.Invariant($"{al.Sta(a.S0)}, R {R:0.#}"); if (e <= Math.Max(Math.Abs(no), Math.Abs(ni)) + 1e-9) { notes.Add($"{w}: the normal cross slope is enough ({e.ToString("0.0", Geo.Inv)}%)."); continue; }
            double need = Runoff(wid, lanes, e, v); SuperPoint P(double s, double o, double n) => left ? new(s, n, o) : new(s, o, n);
            // station of a point that lies x along the runoff, counted from where the outer side is level
            List<SuperPoint> Ramp(bool entry) { int k = entry ? i - 1 : i + 1; double sp = k >= 0 && k < el.Count && el[k].Kind == ElemKind.Spiral ? el[k].L : 0, L = sp > 0 ? sp : need, end = entry ? a.S0 : a.S1, d = entry ? 1 : -1, z = sp > 0 ? end - d * L : end - d * L * 2 / 3; if (sp > 0 && sp < need - .5) notes.Add(FormattableString.Invariant($"{w}: the {(entry ? "entry" : "exit")} spiral of {sp:0.#} m is shorter than the runoff of {need:0} m.")); var r = new List<SuperPoint>(); if (no < 0 && ni < 0) { r.Add(P(z - d * L * -no / e, no, ni)); r.Add(P(z, 0, ni)); r.Add(P(z + d * L * -ni / e, -ni, ni)); } else r.Add(P(z - d * L * Math.Abs(no) / e, no, ni)); r.Add(P(z + d * L, e, -e)); return r; }
            var (p, q) = (Ramp(true), Ramp(false)); if (p[^1].S > q[^1].S) { double mid = (a.S0 + a.S1) / 2; notes.Add($"{w}: the curve is too short to hold the full superelevation; it is reached at its middle only."); p[^1] = p[^1] with { S = mid }; q[^1] = q[^1] with { S = mid }; p = p.Where((x, k) => k == p.Count - 1 || x.S < mid).ToList(); q = q.Where((x, k) => k == q.Count - 1 || x.S > mid).ToList(); }
            q.Reverse(); if (c.Count > 0 && c[^1].Out[^1].S > p[0].S) { notes.Add($"{w}: too close to the curve before it for a normal crown in between; the slope runs straight from one to the other."); var o = c[^1].Out; o.RemoveRange(1, o.Count - 1); p.RemoveRange(0, p.Count - 1); } c.Add((p, q)); notes.Add(FormattableString.Invariant($"{w}, {(left ? "left" : "right")}: e {e:0.0}%, runoff {need:0} m needed.")); foreach (var side in new[] { true, false }) { var ps = m.Parts(side); int k = Array.FindLastIndex(ps, x => x.Super); if (k + 1 < ps.Length && side == left && Math.Abs(e - ps[k + 1].Slope) > 8 + 1e-9) notes.Add(FormattableString.Invariant($"{w}: the slope changes by {e - ps[k + 1].Slope:0.0}% between lane and {ps[k + 1].Name.ToLowerInvariant()} on the high side; 8% is the usual limit.")); }
        }
        var t = new List<SuperPoint>(); foreach (var x in c.SelectMany(x => x.In.Concat(x.Out)).OrderBy(x => x.S)) if (t.Count == 0 || x.S - t[^1].S > .002) t.Add(x with { S = Math.Round(x.S, 3) }); return (t.ToArray(), notes);
    }
}

/// <summary>Cross-sections as drawing objects.</summary>
public static class SectionSheet
{
    public static readonly (string Name, string Color)[] Layers = { ("X-GRID", "#808080"), ("X-GROUND", "#00FF00"), ("X-DESIGN", "#FF0000"), ("X-DATUM", "#00FFFF"), ("X-PAVE", "#FFB454"), ("X-PIPE", "#4DA3FF"), ("X-TEXT", "#FFFFFF") };
    /// <summary>Half = drawn width on each side (0 = as the section needs); Labels adds levels and slopes.</summary>
    public sealed record Setup(double H = 0.5, double Ve = 1, double Half = 0, bool Labels = true, bool Datum = true) { public double Off { get; init; } = 5; public double Level { get; init; } = 1; }
    static (double L, double R) Span(XSection x, Setup u) { if (u.Half > 0) return (u.Half, u.Half); double e = Math.Max(-x.Top[0].X, x.Top[^1].X); var w = Math.Ceiling((e + 1) / u.Off) * u.Off; return (w, w); }
    static (double Lo, double Hi) Levels(XSection x, Setup u) { var (l, r) = Span(x, u); var z = x.Top.Where(p => p.X >= -l && p.X <= r).Select(p => p.Z).Append(x.Cl).ToList(); if (u.Datum) z.AddRange(x.Datum.Where(d => d.X1 >= -l && d.X0 <= r).Select(d => Math.Min(d.Z0, d.Z1))); foreach (var p in x.Pipes.Where(p => p.X >= -l && p.X <= r)) { z.Add(p.Z - p.Rz); z.Add(p.Z + p.Rz); } foreach (var g in x.Ground) { double a = Math.Max(g.X0, -l), b = Math.Min(g.X1, r); if (b > a) { z.Add(g.At(a)); z.Add(g.At(b)); } } return (Math.Floor(z.Min() / u.Level) * u.Level - u.Level, Math.Ceiling(z.Max() / u.Level) * u.Level + u.Level); }
    /// <summary>Width and height that a drawn section takes, and the place of its grid corner in that frame.</summary>
    public static (double W, double Up, double Down) Size(XSection x, Setup u) { var (l, r) = Span(x, u); var (lo, hi) = Levels(x, u); return (l + r + 9 * u.H, (hi - lo) * u.Ve + (u.Labels ? 5 : 1) * u.H, 7 * u.H); }
    /// <summary>at is the centreline on the lowest grid line.</summary>
    public static List<Entity> Draw(XSection x, Pt at, Setup u)
    {
        if (!(u.H > 0 && u.Ve > 0 && u.Off > 0 && u.Level > 0 && u.Half >= 0)) throw new InvalidDataException("Text height, scale and intervals must be positive."); var (l, r) = Span(x, u); var (lo, hi) = Levels(x, u); if ((hi - lo) / u.Level > 1000 || (l + r) / u.Off > 1000) throw new InvalidDataException("The grid interval is too small.");
        var o = new List<Entity>(); double h = u.H; Pt Q(double a, double z) => at + new Pt(a, (z - lo) * u.Ve); void L(string y, Pt p, Pt q) => o.Add(new LineEnt(Vtx.Of(p), Vtx.Of(q)) { Layer = y }); double Wd(string t) => TextEnt.Wide(t, null) * h; void T(string y, Pt p, string t, double ang = 0) => o.Add(new TextEnt(Vtx.Of(p), h, ang, t) { Layer = y }); string F(double v, string f = "0.00") => v.ToString(f, Geo.Inv);
        void Seg(string y, double a, double za, double b, double zb) { double p = Math.Max(a, -l), q = Math.Min(b, r); if (b - a < 1e-9) { if (a >= -l && a <= r) L(y, Q(a, za), Q(b, zb)); return; } if (q > p) L(y, Q(p, za + (zb - za) * (p - a) / (b - a)), Q(q, za + (zb - za) * (q - a) / (b - a))); }
        for (int i = 0; lo + i * u.Level <= hi + 1e-9; i++) { var z = lo + i * u.Level; L("X-GRID", Q(-l, z), Q(r, z)); var t = F(z, "0.##"); T("X-TEXT", Q(-l, z) + new Pt(-Wd(t) - h, -h / 2), t); } for (int i = (int)Math.Ceiling(-l / u.Off - 1e-9); i * u.Off <= r + 1e-9; i++) { L("X-GRID", Q(i * u.Off, lo), Q(i * u.Off, hi)); var t = F(Math.Abs(i * u.Off), "0.##"); T("X-TEXT", Q(i * u.Off, lo) + new Pt(-Wd(t) / 2, -2 * h), t); }
        foreach (var g in x.Ground) Seg("X-GROUND", g.X0, g.Z0, g.X1, g.Z1); foreach (var p in x.Layers) { Seg("X-PAVE", p.X0, p.Z0 - p.T, p.X1, p.Z1 - p.T); L("X-PAVE", Q(p.X0, p.Z0), Q(p.X0, p.Z0 - p.T)); L("X-PAVE", Q(p.X1, p.Z1), Q(p.X1, p.Z1 - p.T)); } if (u.Datum) foreach (var d in x.Datum) Seg("X-DATUM", d.X0, d.Z0, d.X1, d.Z1); for (int i = 0; i + 1 < x.Top.Length; i++) Seg("X-DESIGN", x.Top[i].X, x.Top[i].Z, x.Top[i + 1].X, x.Top[i + 1].Z);
        foreach (var p in x.Pipes.Where(p => p.X - p.Rx >= -l && p.X + p.Rx <= r)) { o.Add(new PolyEnt(Enumerable.Range(0, 24).Select(i => Vtx.Of(Q(p.X + p.Rx * Math.Cos(i * Math.PI / 12), p.Z + p.Rz * Math.Sin(i * Math.PI / 12)))).ToArray(), true) { Layer = "X-PIPE" }); if (u.Labels) T("X-TEXT", Q(p.X + p.Rx, p.Z) + new Pt(.4 * h, -h / 2), p.Name); }
        if (u.Labels)
        {
            double last = double.MinValue; for (int i = 0; i < x.Top.Length; i++) { var (a, z) = x.Top[i]; if (a < -l || a > r || a - last < 1.5 * h && i != x.C) continue; bool line = Math.Abs(a / u.Off - Math.Round(a / u.Off)) * u.Off < h / 2; last = line ? a + .3 * h : a; L("X-TEXT", Q(a, z), Q(a, z) + new Pt(0, h)); T("X-TEXT", Q(a, z) + new Pt(line ? 1.25 * h : h / 2, 1.3 * h), F(z), Math.PI / 2); }
            for (int i = 0; i + 1 < x.Top.Length; i++) { var (p, q) = (x.Top[i], x.Top[i + 1]); double dx = q.X - p.X, dz = q.Z - p.Z; if (dx < 1e-6 || p.X < -l || q.X > r) continue; bool road = Math.Abs(dz / dx) < .2; var t = road ? F(dz / dx * (p.X + q.X < 0 ? -100 : 100), "0.0#;-0.0#;0.0") + "%" : dz == 0 ? "" : F(Math.Abs(dx / dz), "0.##") + ":1"; if (t == "" || Wd(t) > dx) continue; var m = Q((p.X + q.X) / 2, (p.Z + q.Z) / 2); T("X-TEXT", m + new Pt(-Wd(t) / 2, -1.6 * h - (u.Datum ? x.Layers.Where(k => k.X0 <= (p.X + q.X) / 2 && k.X1 >= (p.X + q.X) / 2).Sum(k => k.T) * u.Ve : 0)), t); }
        }
        var c = new[] { x.Label + (x.GroundCl is { } gc ? $"   GROUND {F(gc)}" : "") + $"   DESIGN {F(x.Cl)}", x.Ok ? $"CUT {F(x.Cut)} m2   FILL {F(x.Fill)} m2" : "INCOMPLETE: DOES NOT REACH THE GROUND" }; for (int i = 0; i < 2; i++) T("X-TEXT", Q(0, lo) + new Pt(-Wd(c[i]) / 2, -(4 + 1.6 * i) * h), c[i]); return o;
    }
    /// <summary>Sections in columns, first one at the lower left, as they are usually plotted. at = lower left corner.</summary>
    public static List<Entity> Many(IReadOnlyList<XSection> x, Pt at, Setup u, int perColumn)
    {
        var o = new List<Entity>(); double left = at.X; foreach (var col in x.Chunk(Math.Max(1, perColumn))) { var z = col.Select(q => Size(q, u)).ToList(); double w = z.Max(q => q.W), y = at.Y; for (int i = 0; i < col.Length; i++) { y += z[i].Down; o.AddRange(Draw(col[i], new(left + w / 2 + 2 * u.H, y), u)); y += z[i].Up + 2 * u.H; } left += w + 6 * u.H; } return o;
    }
}

/// <summary>A closed outline with very many corners that is asked for very many points: as <see cref="Geo.Inside"/>, but looking only at the sides beside the point.</summary>
public sealed class Ring
{
    readonly IReadOnlyList<Pt> p; readonly Box b; readonly bool flat; readonly double from, step; readonly List<int>[] cell;
    public Ring(IReadOnlyList<Pt> outline)
    {
        p = outline; b = Box.Of(outline); flat = b.X1 - b.X0 > b.Y1 - b.Y0; from = flat ? b.X0 : b.Y0; int n = Math.Clamp(p.Count / 4, 1, 100000); step = Math.Max(1e-9, (flat ? b.X1 - b.X0 : b.Y1 - b.Y0) / n); cell = new List<int>[n];
        for (int i = 0; i < p.Count; i++) { double u = U(p[i]), v = U(p[(i + 1) % p.Count]); int k1 = At(Math.Max(u, v)); for (int k = At(Math.Min(u, v)); k <= k1; k++) (cell[k] ??= new(4)).Add(i); }
    }
    double U(Pt q) => flat ? q.X : q.Y; double V(Pt q) => flat ? q.Y : q.X; int At(double u) => Math.Clamp((int)((u - from) / step), 0, cell.Length - 1);
    public bool Has(Pt q)
    {
        if (!b.Has(q) || cell[At(U(q))] is not { } l) return false; double u = U(q), v = V(q); bool r = false;
        foreach (var i in l) { Pt s = p[i], t = p[(i + 1) % p.Count]; if (U(s) > u != U(t) > u && v < (V(t) - V(s)) * (u - U(s)) / (U(t) - U(s)) + V(s)) r = !r; } return r;
    }
}
