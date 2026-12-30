namespace Masar.Core;

public enum StructKind { Manhole, Inlet, Junction, Outfall }
/// <summary>Manhole, inlet or outfall. Rim is the cover level; Sump the depth of the floor below the lowest pipe.</summary>
public sealed record NetStruct(string Name, StructKind Kind, double X, double Y, double Rim)
{
    public double D { get; init; } = 1.2;
    public double Sump { get; init; }
    /// <summary>The rim follows the surface when the rules are applied.</summary>
    public bool Auto { get; init; } = true;
    /// <summary>Catchment that drains here: hectares, runoff coefficient and inlet time in minutes.</summary>
    public double Area { get; init; }
    public double C { get; init; } = .7;
    public double Tc { get; init; } = 10;
    /// <summary>Other flow that enters here, m3/s.</summary>
    public double Flow { get; init; }
    /// <summary>Water level outside an outfall; null = free.</summary>
    public double? Water { get; init; }
    /// <summary>Where its water comes from, when that was read from a surface.</summary>
    public Basin? Basin { get; init; }
    public Pt P() => new(X, Y);
}
/// <summary>Straight circular pipe. D = inside diameter; Z0 and Z1 = inverts at its ends, water runs from From to To.</summary>
public sealed record NetPipe(string Name, string From, string To, double D, double Z0, double Z1)
{
    public double Wall { get; init; } = .05;
    public double N { get; init; } = .013;
    public string Material { get; init; } = "Concrete";
}
public sealed record NetRules
{
    public double Cover { get; init; } = 1;
    /// <summary>Slopes in percent, speeds in m/s, Drop = fall of the invert across a structure.</summary>
    public double MinSlope { get; init; } = .5;
    public double MaxSlope { get; init; } = 8;
    public double Drop { get; init; } = .03;
    public double MinV { get; init; } = .6;
    public double MaxV { get; init; } = 3;
    /// <summary>Largest depth of flow as a part of the diameter, used when sizes are chosen.</summary>
    public double Fill { get; init; } = .8;
    public double[] Sizes { get; init; } = { .3, .4, .5, .6, .7, .8, .9, 1, 1.2, 1.4, 1.5, 1.6, 1.8, 2 };
    /// <summary>Head loss at a structure as a part of the velocity head.</summary>
    public double Loss { get; init; } = .5;
    public string? Error() => !(Cover >= 0) || !(MinSlope > 0) || !(MaxSlope >= MinSlope) || !(Drop >= 0) || !(Fill > 0 && Fill <= 1) || !(Loss >= 0) || !(MinV >= 0) || !(MaxV > MinV) ? "The rules contradict each other: slopes and speeds must be positive, the largest not below the smallest, and the filling between 0 and 100%." : Sizes == null || Sizes.Length == 0 || Sizes.Any(d => !(d > 0)) ? "Give at least one pipe size." : null;
}
/// <summary>Rain intensity i = A / (t + B)^C, mm/h with t in minutes. C = 0 gives the constant A.</summary>
public sealed record Rain(double A = 50, double B = 0, double C = 0) { public double At(double t) => C == 0 ? A : A / Math.Pow(Math.Max(t + B, .1), C); }
public sealed record PipeNetwork(string Name, NetStruct[] S, NetPipe[] P)
{
    public NetRules Rules { get; init; } = new();
    public Rain Rain { get; init; } = new();
    /// <summary>Surface for rims and cover; null = the current one.</summary>
    public string? Surface { get; init; }
    /// <summary>Roads in whose profile it is drawn.</summary>
    public string[] Shown { get; init; } = Array.Empty<string>();
    public NetStruct? Struct(string n) => S.FirstOrDefault(s => s.Name == n);
}

public sealed record PipeFlow(NetPipe P, double L, double Slope, double CA, double T, double I, double Q, double Full, double V, double Depth, double H0, double H1) { public double VFull => Full / (Math.PI * P.D * P.D / 4); public bool Over => Q > Full * 1.0001; }
public sealed record NetFlow(List<PipeFlow> Pipes, Dictionary<string, double> Head, List<string> Notes);
public sealed record Trench(NetPipe P, double L, double MinCover, double MaxDepth, double Dig, double Bed, double Pipe, double Back);

public static class Drainage
{
    const double G = 9.80665;
    public static string Free(IEnumerable<string> used, string stem) { var u = used.ToHashSet(StringComparer.OrdinalIgnoreCase); for (int i = 1; ; i++) if (!u.Contains(stem + i)) return stem + i; }
    public static double Len(PipeNetwork n, NetPipe p) => n.Struct(p.From)!.P().Dist(n.Struct(p.To)!.P());
    public static double Bottom(PipeNetwork n, NetStruct s) => n.P.Where(p => p.From == s.Name || p.To == s.Name).Select(p => p.From == s.Name ? p.Z0 : p.Z1).DefaultIfEmpty(s.Rim - 1).Min() - s.Sump;
    /// <summary>Text when the network is damaged: a pipe without its structure, two of the same name.</summary>
    public static string? Error(PipeNetwork n)
    {
        var s = n.S.Select(x => x.Name).ToHashSet(); if (s.Count < n.S.Length) return "Two structures have the same name."; if (n.P.Select(p => p.Name).Distinct().Count() < n.P.Length) return "Two pipes have the same name.";
        foreach (var p in n.P) { if (!s.Contains(p.From) || !s.Contains(p.To)) return $"Pipe {p.Name} has lost a structure."; if (p.From == p.To || Len(n, p) < .01) return $"Pipe {p.Name} has no length."; if (!(p.D > 0) || !(p.N > 0) || !(p.Wall >= 0)) return $"Pipe {p.Name} needs a diameter and a roughness."; } return n.Rules.Error();
    }
    /// <summary>Pipes from the heads down to the outlets.</summary>
    public static List<NetPipe> Order(PipeNetwork n)
    {
        if (Error(n) is { } e) throw new InvalidDataException(e); var left = n.S.ToDictionary(s => s.Name, s => n.P.Count(p => p.To == s.Name)); var r = new List<NetPipe>(); var ready = new Queue<string>(n.S.Where(s => left[s.Name] == 0).Select(s => s.Name));
        while (ready.TryDequeue(out var s)) foreach (var p in n.P.Where(p => p.From == s)) { r.Add(p); if (--left[p.To] == 0) ready.Enqueue(p.To); }
        if (r.Count < n.P.Length) throw new InvalidDataException($"The flow runs in a ring at {string.Join(", ", n.P.Except(r).Take(4).Select(p => p.Name))}. Turn one of these pipes (PIPEFLIP)."); return r;
    }
    /// <summary>Ground along a pipe as distance and level.</summary>
    static List<(double X, double Z)> Ground(PipeNetwork n, NetPipe p, Surface? g)
    {
        NetStruct a = n.Struct(p.From)!, b = n.Struct(p.To)!; double L = a.P().Dist(b.P()); var r = new List<(double, double)> { (0, a.Rim) }; if (g != null) foreach (var q in g.Section(a.P(), b.P())) { if (q.X0 > 1e-6 && q.X0 < L - 1e-6) r.Add((q.X0, q.Z0)); if (q.X1 > 1e-6 && q.X1 < L - 1e-6) r.Add((q.X1, q.Z1)); } r.Add((L, b.Rim)); return r;
    }
    /// <summary>Rims from the surface, then inverts from the heads down: cover, smallest slope, falls at structures, crowns of incoming pipes not below the outgoing one.</summary>
    public static (PipeNetwork N, List<string> Notes) Apply(PipeNetwork n, Surface? g)
    {
        var u = n.Rules; var notes = new List<string>(); var s = n.S.Select(x => { if (!x.Auto || g == null) return x; if (g.ElevationAt(x.P()) is { } z) return x with { Rim = z }; notes.Add($"{x.Name} is outside the surface; its rim stays {x.Rim:0.00}."); return x; }).ToArray(); n = n with { S = s }; var done = new Dictionary<string, NetPipe>();
        foreach (var p in Order(n))
        {
            var line = Ground(n, p, g); double L = line[^1].X, lo = u.MinSlope / 100, hi = u.MaxSlope / 100, own = u.Cover + p.D + p.Wall; double Lim((double X, double Z) q) => q.Z - own;
            double top = double.MaxValue; foreach (var i in done.Values.Where(i => i.To == p.From)) top = Math.Min(top, Math.Min(i.Z1 - u.Drop, i.Z1 + i.D - p.D));
            double z0 = Math.Min(Lim(line[0]), top), k = lo; foreach (var q in line.Skip(1)) if (q.X > 1e-9) k = Math.Max(k, (z0 - Lim(q)) / q.X);
            if (k > hi + 1e-12) { k = hi; z0 = Math.Min(z0, line.Min(q => Lim(q) + hi * q.X)); }
            done[p.Name] = p with { Z0 = z0, Z1 = z0 - k * L };
        }
        var r = n with { P = n.P.Select(p => done[p.Name]).ToArray() };
        foreach (var x in r.S) { var d = x.Rim - Bottom(r, x); if (d > 6) notes.Add($"{x.Name} is {d:0.0} m deep."); } return (r, notes);
    }

    /// <summary>Manning capacity of a full pipe, m3/s.</summary>
    public static double Capacity(double d, double slope, double n) => slope <= 0 ? 0 : Math.PI * d * d / 4 * Math.Pow(d / 4, 2.0 / 3) * Math.Sqrt(slope) / n;
    /// <summary>Discharge and speed at a depth y, as parts of the full pipe.</summary>
    public static (double Q, double V) Part(double y) { if (y <= 0) return (0, 0); if (y >= 1) return (1, 1); var t = 2 * Math.Acos(1 - 2 * y); double a = (t - Math.Sin(t)) / (2 * Math.PI), v = Math.Pow((t - Math.Sin(t)) / t, 2.0 / 3); return (a * v, v); }
    /// <summary>Depth as a part of the diameter for a discharge as a part of the full one.</summary>
    public static double Depth(double q) { if (q >= 1) return 1; double a = 0, b = .9381; for (int i = 0; i < 60; i++) { var m = (a + b) / 2; if (Part(m).Q < q) a = m; else b = m; } return (a + b) / 2; }

    /// <summary>Rational method from the heads down, then water levels from the outlets up.</summary>
    public static NetFlow Analyze(PipeNetwork n)
    {
        var order = Order(n); var notes = new List<string>(); foreach (var g in n.P.GroupBy(p => p.From)) if (g.Count() > 1) throw new InvalidDataException($"{g.Key} has {g.Count()} outgoing pipes ({string.Join(", ", g.Select(p => p.Name))}). The flow of a branch that divides cannot be worked out by this method.");
        foreach (var s in n.S) if (!(s.Area >= 0) || !(s.C is >= 0 and <= 1) || !(s.Tc >= 0) || !double.IsFinite(s.Flow)) throw new InvalidDataException($"{s.Name}: the catchment needs an area, a coefficient between 0 and 1 and a time.");
        var ca = n.S.ToDictionary(s => s.Name, s => s.Area * s.C); var tc = n.S.ToDictionary(s => s.Name, s => s.Area > 0 ? s.Tc : 0); var add = n.S.ToDictionary(s => s.Name, s => s.Flow); var got = new Dictionary<string, PipeFlow>();
        foreach (var p in order)
        {
            double L = Len(n, p), k = (p.Z0 - p.Z1) / L, t = tc[p.From], i = n.Rain.At(t), q = ca[p.From] * i / 360 + add[p.From], full = Capacity(p.D, k, p.N), a = Math.PI * p.D * p.D / 4; if (k <= 0) notes.Add($"{p.Name} does not run downhill."); double y = full > 0 ? Depth(q / full) : 1, v = q <= 0 ? 0 : full > 0 && q <= full ? full / a * Part(y).V : q / a;
            if (q <= 0) y = 0; got[p.Name] = new(p, L, k, ca[p.From], t, i, q, full, v, y, 0, 0); ca[p.To] += ca[p.From]; add[p.To] += add[p.From]; tc[p.To] = Math.Max(tc[p.To], t + (v > 1e-6 ? L / v / 60 : 0));
        }
        var head = new Dictionary<string, double>(); foreach (var s in n.S) if (s.Water is { } w) head[s.Name] = w;
        foreach (var p in Enumerable.Reverse(order))
        {
            var f = got[p.Name]; double d1 = Math.Max(head.GetValueOrDefault(p.To, double.MinValue), p.Z1 + f.Depth * p.D), a = Math.PI * p.D * p.D / 4, sf = Math.Pow(f.Q * p.N / (a * Math.Pow(p.D / 4, 2.0 / 3)), 2), u = p.Z0 + f.Depth * p.D; if (f.Over || f.Slope <= 0 || d1 > p.Z1 + p.D) u = Math.Max(u, d1 + sf * f.L); else u = Math.Max(u, d1);
            got[p.Name] = f with { H0 = u, H1 = d1 }; var h = u + n.Rules.Loss * f.V * f.V / (2 * G); head[p.From] = Math.Max(head.GetValueOrDefault(p.From, double.MinValue), h); if (!head.TryGetValue(p.To, out var w) || w < d1) head[p.To] = d1;
        }
        foreach (var f in order.Select(p => got[p.Name])) { if (f.Over && f.Slope > 0) notes.Add($"{f.P.Name} is too small: {f.Q * 1000:0} l/s for a capacity of {f.Full * 1000:0} l/s."); if (f.Q > 0 && f.V < n.Rules.MinV) notes.Add($"{f.P.Name}: {f.V:0.00} m/s is below {n.Rules.MinV:0.##} m/s."); if (f.V > n.Rules.MaxV) notes.Add($"{f.P.Name}: {f.V:0.00} m/s is above {n.Rules.MaxV:0.##} m/s."); }
        foreach (var s in n.S) if ((s.Area > 0 || s.Flow > 0) && n.P.Length > 0 && n.P.All(p => p.From != s.Name && p.To != s.Name)) notes.Add($"{s.Name} takes water but no pipe is joined to it."); foreach (var s in n.S) if (s.Kind != StructKind.Outfall && head.TryGetValue(s.Name, out var h) && h > s.Rim) notes.Add($"{s.Name} floods: water at {h:0.00}, rim at {s.Rim:0.00}."); return new(order.Select(p => got[p.Name]).ToList(), head, notes);
    }
    /// <summary>Smallest listed size that carries the flow at the allowed filling, never below the pipes upstream; the levels follow the rules.</summary>
    public static (PipeNetwork N, List<string> Notes) Resize(PipeNetwork n, Surface? g)
    {
        var sizes = n.Rules.Sizes.Order().ToArray(); var big = new HashSet<string>(); var (r, notes) = Apply(n, g); double part = Part(Math.Min(n.Rules.Fill, .9381)).Q;
        for (int pass = 0; pass < 12; pass++)
        {
            big.Clear(); var flow = Analyze(r).Pipes; var d = new Dictionary<string, double>(); foreach (var f in flow) { double min = flow.Where(x => x.P.To == f.P.From).Select(x => d[x.P.Name]).DefaultIfEmpty(0).Max(); var k = sizes.FirstOrDefault(z => z >= min - 1e-9 && Capacity(z, f.Slope, f.P.N) * part >= f.Q); if (k == 0) { k = Math.Max(min, sizes[^1]); big.Add(f.P.Name); } d[f.P.Name] = k; }
            bool same = r.P.All(p => p.D == d[p.Name]); if (pass > 5) foreach (var p in r.P) d[p.Name] = Math.Max(d[p.Name], p.D); if (same) break; (r, notes) = Apply(r with { P = r.P.Select(p => p with { D = d[p.Name] }).ToArray() }, g);
        }
        if (big.Count > 0) notes.Add($"No listed size carries the flow in {string.Join(", ", big)}."); return (r, notes);
    }

    /// <summary>Shortest distance between two straight pieces in space, and the middle of it.</summary>
    public static (double D, Pt3 At) Gap(Pt3 a, Pt3 b, Pt3 c, Pt3 d)
    {
        static Pt3 Sub(Pt3 p, Pt3 q) => new(p.X - q.X, p.Y - q.Y, p.Z - q.Z); static double Dot(Pt3 p, Pt3 q) => p.X * q.X + p.Y * q.Y + p.Z * q.Z; static Pt3 On(Pt3 p, Pt3 v, double t) => new(p.X + v.X * t, p.Y + v.Y * t, p.Z + v.Z * t);
        Pt3 u = Sub(b, a), v = Sub(d, c), w = Sub(a, c); double A = Dot(u, u), B = Dot(u, v), C = Dot(v, v), D = Dot(u, w), E = Dot(v, w), det = A * C - B * B; (double, Pt3) best = (double.MaxValue, a); void Try(double s, double t) { s = Math.Clamp(s, 0, 1); t = Math.Clamp(t, 0, 1); var p = On(a, u, s); var q = On(c, v, t); var e = Sub(p, q); var l = Math.Sqrt(Dot(e, e)); if (l < best.Item1) best = (l, new((p.X + q.X) / 2, (p.Y + q.Y) / 2, (p.Z + q.Z) / 2)); }
        if (det > 1e-12 * A * C) { double s = (B * E - C * D) / det, t = (A * E - B * D) / det; if (s is >= 0 and <= 1 && t is >= 0 and <= 1) { Try(s, t); return best; } } if (C > 0) { Try(0, E / C); Try(1, (E + B) / C); } if (A > 0) { Try(-D / A, 0); Try((B - D) / A, 1); } return best;
    }
    public sealed record Clash(string A, string B, double Gap, Pt3 At);
    public static (Pt3 A, Pt3 B) Axis(PipeNetwork n, NetPipe p) { NetStruct a = n.Struct(p.From)!, b = n.Struct(p.To)!; return (new(a.X, a.Y, p.Z0 + p.D / 2), new(b.X, b.Y, p.Z1 + p.D / 2)); }
    /// <summary>Pipes and structures closer than the clearance, measured between outer faces; parts that are joined do not count.</summary>
    public static List<Clash> Clashes(IReadOnlyList<PipeNetwork> nets, double clear)
    {
        var r = new List<Clash>(); var all = nets.SelectMany(n => n.P.Select(p => (N: n, P: p, X: Axis(n, p)))).ToList(); string T(PipeNetwork n, string s) => nets.Count > 1 ? $"{n.Name}: {s}" : s;
        for (int i = 0; i < all.Count; i++)
        {
            var (n, p, x) = all[i]; double rp = p.D / 2 + p.Wall; for (int j = i + 1; j < all.Count; j++) { var (m, q, y) = all[j]; if (ReferenceEquals(n, m) && (p.From == q.From || p.From == q.To || p.To == q.From || p.To == q.To)) continue; var (d, at) = Gap(x.A, x.B, y.A, y.B); d -= rp + q.D / 2 + q.Wall; if (d < clear) r.Add(new(T(n, p.Name), T(m, q.Name), d, at)); }
            foreach (var m in nets) foreach (var s in m.S)
                {
                    if (ReferenceEquals(n, m) && (p.From == s.Name || p.To == s.Name) || s.Kind == StructKind.Junction) continue; var lo = Bottom(m, s); var (d, at) = Gap(x.A, x.B, new(s.X, s.Y, Math.Min(lo, s.Rim)), new(s.X, s.Y, Math.Max(lo, s.Rim))); d -= rp + s.D / 2; if (d < clear) r.Add(new(T(n, p.Name), T(m, s.Name), d, at));
                }
        }
        return r.OrderBy(c => c.Gap).ToList();
    }
    /// <summary>Digging for the pipes: width = outside diameter + a working space on each side, sides sloped H:1V, a bed under the pipe. Structures are not included.</summary>
    public static List<Trench> Trenches(PipeNetwork n, Surface? g, double space, double slope, double bed) => n.P.Select(p =>
    {
        var line = Ground(n, p, g); double L = line[^1].X, w = p.D + 2 * p.Wall + 2 * space, dig = 0, cover = double.MaxValue, deep = 0; double Inv(double x) => p.Z0 + (p.Z1 - p.Z0) * x / L; double H((double X, double Z) q) => Math.Max(0, q.Z - (Inv(q.X) - p.Wall - bed)); double A(double h) => h * (w + slope * h);
        for (int i = 0; i < line.Count; i++) { cover = Math.Min(cover, line[i].Z - Inv(line[i].X) - p.D - p.Wall); deep = Math.Max(deep, H(line[i])); if (i > 0) { double a = H(line[i - 1]), b = H(line[i]); dig += (line[i].X - line[i - 1].X) * (A(a) + 4 * A((a + b) / 2) + A(b)) / 6; } }
        double under = L * bed * (w + slope * bed), tube = L * Math.PI * Math.Pow(p.D / 2 + p.Wall, 2); return new Trench(p, L, cover, deep, dig, under, tube, Math.Max(0, dig - under - tube));
    }).ToList();

    /// <summary>The network beside an alignment as profile lines (crown, invert, structures), and the pipes that cross it.</summary>
    public static (List<(double S, double Z)> Lines, List<ProfMark> Cross) Onto(PipeNetwork n, Alignment al, double within = 10, NetFlow? flow = null, List<(double S, double Z)>? water = null)
    {
        var r = new List<(double, double)>(); var x = new List<ProfMark>(); if (al.Elems.Count == 0) return (r, x); var at = n.S.ToDictionary(s => s.Name, s => { var (st, off) = al.Project(s.P()); var foot = al.At(st).P; return (S: st, Off: off, In: Math.Abs(off) <= within && Math.Abs(foot.Dist(s.P()) - Math.Abs(off)) < .01 && (st > al.Start + 1e-6 && st < al.End - 1e-6 || Math.Abs((s.P() - foot).Dot(Pt.Polar(al.At(st).H))) < .5)); }); void Run(params (double, double)[] p) { r.AddRange(p); r.Add((p[^1].Item1, double.NaN)); }
        var path = al.Path(); var used = new HashSet<string>(); foreach (var p in n.P)
        {
            var (a, b) = (at[p.From], at[p.To]); double L = Len(n, p); if (a.In && b.In && Math.Abs(a.S - b.S) > L / 2) { used.Add(p.From); used.Add(p.To); if (water != null && flow?.Pipes.FirstOrDefault(f => f.P == p) is { Q: > 0 } wf) { water.Add(a.S > b.S ? (b.S, wf.H1) : (a.S, wf.H0)); water.Add(a.S > b.S ? (a.S, wf.H0) : (b.S, wf.H1)); water.Add((Math.Max(a.S, b.S), double.NaN)); } if (a.S > b.S) { Run((b.S, p.Z1), (a.S, p.Z0)); Run((b.S, p.Z1 + p.D), (a.S, p.Z0 + p.D)); } else { Run((a.S, p.Z0), (b.S, p.Z1)); Run((a.S, p.Z0 + p.D), (b.S, p.Z1 + p.D)); } continue; }
            Pt u = n.Struct(p.From)!.P(), v = n.Struct(p.To)!.P(); for (int i = 0; i + 1 < path.Count; i++) if (Geo.Intersect(path[i], path[i + 1], u, v) is { } c) { var s = al.Project(c).S; if (x.Any(m => m.Name.StartsWith(p.Name + " ") && Math.Abs(m.S - s) < .01)) continue; x.Add(new(FormattableString.Invariant($"{p.Name} ø{p.D * 1000:0}"), s, p.Z0 + (p.Z1 - p.Z0) * u.Dist(c) / L)); }
        }
        foreach (var s in n.S.Where(s => used.Contains(s.Name))) { var st = at[s.Name].S; Run((st, Bottom(n, s)), (st, s.Rim)); } return (r, x);
    }
    /// <summary>Pipes cut by a cross-section: offset (+ = right), centre level, half width of the cut (longer when it is skew) and radius.</summary>
    public static List<(double X, double Z, double Rx, double Rz, string Name)> InSection(IEnumerable<PipeNetwork> nets, Alignment al, double s, double half)
    {
        var r = new List<(double, double, double, double, string)>(); Pt a = al.At(s, -half), b = al.At(s, half); foreach (var n in nets) foreach (var p in n.P) { var (u, v) = Axis(n, p); if (Geo.Intersect(a, b, u.P(), v.P()) is not { } c) continue; double L = u.P().Dist(v.P()), t = u.P().Dist(c) / L, sin = Math.Abs((b - a).Cross(v.P() - u.P())) / (b - a).Len() / L, o = p.D / 2 + p.Wall; if (sin < .02) continue; r.Add((a.Dist(c) - half, u.Z + t * (v.Z - u.Z), Math.Min(o / sin, 5 * o), o, p.Name)); } return r;
    }
    /// <summary>Structures on the way down from one of them.</summary>
    public static List<NetStruct> Down(PipeNetwork n, string from) { Order(n); var r = new List<NetStruct> { n.Struct(from)! }; while (n.P.Where(p => p.From == r[^1].Name).MinBy(p => p.Z0) is { } p) r.Add(n.Struct(p.To)!); return r; }
    /// <summary>Tubes and shafts for the 3D view.</summary>
    public static MeshData Mesh(PipeNetwork n, int sides = 12)
    {
        var v = new List<Pt3>(); var t = new List<int>(); void Ring(Func<double, Pt3> a, Func<double, Pt3> b, bool cap) { int k = v.Count; for (int i = 0; i < sides; i++) { double w = 2 * Math.PI * i / sides; v.Add(a(w)); v.Add(b(w)); } for (int i = 0; i < sides; i++) { int p = k + 2 * i, q = k + 2 * ((i + 1) % sides); t.AddRange(new[] { p, p + 1, q + 1, p, q + 1, q }); if (cap && i > 0 && i + 1 < sides) t.AddRange(new[] { k + 1, p + 1, q + 1 }); } }
        foreach (var p in n.P) { var (a, b) = Axis(n, p); double r = p.D / 2 + p.Wall; var d = b.P() - a.P(); d *= 1 / d.Len(); var m = new Pt(-d.Y, d.X); Ring(w => new(a.X + m.X * r * Math.Cos(w), a.Y + m.Y * r * Math.Cos(w), a.Z + r * Math.Sin(w)), w => new(b.X + m.X * r * Math.Cos(w), b.Y + m.Y * r * Math.Cos(w), b.Z + r * Math.Sin(w)), false); }
        foreach (var s in n.S.Where(s => s.Kind != StructKind.Junction)) { var lo = Bottom(n, s); Ring(w => new(s.X + Math.Cos(w) * s.D / 2, s.Y + Math.Sin(w) * s.D / 2, lo), w => new(s.X + Math.Cos(w) * s.D / 2, s.Y + Math.Sin(w) * s.D / 2, s.Rim), true); } return new(v.ToArray(), t.ToArray());
    }
    /// <summary>Plan symbols and labels as drawing objects; h = text height.</summary>
    public static List<Entity> Draw(PipeNetwork n, double h, bool labels, Func<string, PointLabelStyle?>? style = null, double mm = 0, double view = 0)
    {
        var o = new List<Entity>(); string F(double z, string f = "0.00") => z.ToString(f, Geo.Inv); PointLabelStyle? sp = style?.Invoke(LabelKinds.Pipe), ss = style?.Invoke(LabelKinds.Structure), sc = style?.Invoke(LabelKinds.Catchment); void Put(PointLabelStyle s, Pt at, double dir, string layer, double most, Func<string, object?> get) { if (LabelKinds.Put(s, at, dir, mm, get, view) is { } l && l.L.W <= most) o.AddRange(l.Items().Select(e => e with { Layer = layer })); } foreach (var p in n.P)
        {
            NetStruct a = n.Struct(p.From)!, b = n.Struct(p.To)!; var d = b.P() - a.P(); double L = d.Len(); if (L < 1e-9) continue; d *= 1 / L; double ra = Edge(a), rb = Edge(b); if (L <= ra + rb) continue; Pt u = a.P() + d * ra, v = b.P() - d * rb, m = new Pt(-d.Y, d.X) * (p.D / 2); double Z(double x) => p.Z0 + (p.Z1 - p.Z0) * x / L; foreach (var k in new[] { 1, -1 }) o.Add(new LineEnt(Vtx.Of(u + m * k), Vtx.Of(v + m * k)) { Layer = PipeLayer }); o.Add(new LineEnt(Vtx.Of(u, Z(ra)), Vtx.Of(v, Z(L - rb))) { Layer = AxisLayer });
            if (!labels) continue; var mid = (a.P() + b.P()) * .5; var w = Math.Max(h * 1.2, p.D); o.Add(new LineEnt(Vtx.Of(mid - d * w), Vtx.Of(mid + d * w)) { Layer = NetText }); foreach (var k in new[] { 1, -1 }) o.Add(new LineEnt(Vtx.Of(mid + d * w), Vtx.Of(mid + d * (w - .6 * h) + new Pt(-d.Y, d.X) * (.35 * h * k))) { Layer = NetText });
            if (sp != null) { double up = Labels.Upright(d.Angle() + view) - view; Put(sp, mid + Pt.Polar(up + Math.PI / 2, p.D / 2), up, NetText, L * 1.5, f => f switch { "name" => p.Name, "diameter" => p.D * 1000, "length" => L, "slope" => (p.Z0 - p.Z1) / L * 100, "material" => p.Material, "from" => p.From, "to" => p.To, "invert start" => p.Z0, "invert end" => p.Z1, _ => null }); continue; }
            var t = FormattableString.Invariant($"{p.Name}  ø{p.D * 1000:0}  L={L:0.00}  S={(p.Z0 - p.Z1) / L * 100:0.00}%"); double wd = TextEnt.Wide(t, null) * h, ang = Labels.Upright(d.Angle()); if (wd > L * 1.5) continue; o.Add(new TextEnt(Vtx.Of(mid + Pt.Polar(ang + Math.PI / 2, p.D / 2 + .7 * h) - Pt.Polar(ang, wd / 2)), h, ang, t) { Layer = NetText });
        }
        foreach (var s in n.S)
        {
            if (s.Kind == StructKind.Inlet) { double q = s.D / 2; o.Add(new PolyEnt(new[] { new Vtx(s.X - q, s.Y - q), new Vtx(s.X + q, s.Y - q), new Vtx(s.X + q, s.Y + q), new Vtx(s.X - q, s.Y + q) }, true) { Layer = StructLayer }); } else o.Add(new CircleEnt(Vtx.Of(s.P()), Edge(s)) { Layer = StructLayer });
            if (s.Kind == StructKind.Outfall) { double q = s.D / 2 * Math.Sqrt(.5); o.Add(new LineEnt(new(s.X - q, s.Y - q), new(s.X + q, s.Y + q)) { Layer = StructLayer }); o.Add(new LineEnt(new(s.X - q, s.Y + q), new(s.X + q, s.Y - q)) { Layer = StructLayer }); }
            if (!labels || s.Kind == StructKind.Junction) continue; var t = new List<string> { s.Name, $"RIM {F(s.Rim)}" }; foreach (var p in n.P) { if (p.To == s.Name) t.Add($"IN {F(p.Z1)} ({p.Name})"); } foreach (var p in n.P) if (p.From == s.Name) t.Add($"OUT {F(p.Z0)} ({p.Name})"); if (ss != null) { var low = Bottom(n, s); Put(ss, new(s.X + s.D / 2, s.Y - s.D / 2), 0, NetText, 1e9, f => f switch { "name" => s.Name, "kind" => s.Kind.ToString(), "rim" => s.Rim, "bottom" => low, "depth" => s.Rim - low, "pipes" => string.Join("\n", t.Skip(2)), "easting" => s.X, "northing" => s.Y, _ => null }); continue; } for (int i = 0; i < t.Count; i++) o.Add(new TextEnt(new(s.X + s.D / 2 + h, s.Y - s.D / 2 - h * (1 + 1.5 * i)), h, 0, t[i]) { Layer = NetText });
        }
        foreach (var s in n.S) if (s.Basin is { } b)
            {
                if (b.Ring.Length > 2) o.Add(new PolyEnt(b.Ring.Select(q => Vtx.Of(q)).ToArray(), true) { Layer = BasinLayer }); if (b.Path.Length > 1) o.Add(new PolyEnt(b.Path.Select(q => new Vtx(q.X, q.Y, q.Z)).ToArray()) { Layer = FlowLayer }); if (!labels || b.Ring.Length < 3) continue;
                var m = Basins.Inside(b.Ring); if (sc != null) { Put(sc, m, 0, BasinLayer, 1e9, f => f switch { "name" => s.Name, "area" => s.Area, "c" => s.C, "tc" => s.Tc, _ => null }); continue; } var t = new[] { s.Name, FormattableString.Invariant($"A={s.Area:0.000} ha  C={s.C:0.##}"), FormattableString.Invariant($"Tc={s.Tc:0.0} min") }; for (int i = 0; i < 3; i++) o.Add(new TextEnt(Vtx.Of(m + new Pt(-TextEnt.Wide(t[i], null) * h / 2, h * (1 - 1.5 * i))), h, 0, t[i]) { Layer = BasinLayer });
            }
        return o; static double Edge(NetStruct s) => s.Kind == StructKind.Junction ? Math.Min(.1, s.D / 2) : s.D / 2;
    }
    public const string PipeLayer = "C-PIPE", AxisLayer = "C-PIPE-AXIS", StructLayer = "C-STRUCTURE", NetText = "C-PIPE-TEXT", BasinLayer = "C-CATCHMENT", FlowLayer = "C-CATCHMENT-FLOW";
    public static readonly (string Name, string Color)[] Layers = { (PipeLayer, "#4DA3FF"), (AxisLayer, "#2F6FD0"), (StructLayer, "#FFD84D"), (NetText, "#FFFFFF"), (BasinLayer, "#7FE08A"), (FlowLayer, "#4DDCF0") };

    // ---- changes; each returns a new network ----
    public static PipeNetwork Turn(PipeNetwork n, NetPipe p) => n with { P = n.P.Select(q => q == p ? p with { From = p.To, To = p.From, Z0 = p.Z1, Z1 = p.Z0 } : q).ToArray() };
    public static PipeNetwork Without(PipeNetwork n, NetStruct s) => n with { S = n.S.Where(x => x != s).ToArray(), P = n.P.Where(p => p.From != s.Name && p.To != s.Name).ToArray() };
    public static PipeNetwork Rename(PipeNetwork n, NetStruct was, NetStruct now) { if (now.Basin != null && ReferenceEquals(now.Basin, was.Basin) && (now.P() != was.P() || now.Area != was.Area)) now = now with { Basin = null }; return n with { S = n.S.Select(s => s == was ? now : s).ToArray(), P = n.P.Select(p => p with { From = p.From == was.Name ? now.Name : p.From, To = p.To == was.Name ? now.Name : p.To }).ToArray() }; }
    /// <summary>Structures at the corners of lines, joined where the ends of lines meet.</summary>
    public static PipeNetwork FromLines(PipeNetwork n, IEnumerable<IReadOnlyList<Pt>> lines, double d, Surface? g, double tol = .05)
    {
        var s = n.S.ToList(); var p = n.P.ToList(); string At(Pt q) { var f = s.FirstOrDefault(x => x.P().Dist(q) <= tol); if (f == null) s.Add(f = new(Free(s.Select(x => x.Name), "S-"), StructKind.Manhole, q.X, q.Y, g?.ElevationAt(q) ?? 0)); return f.Name; }
        foreach (var l in lines) for (int i = 0; i + 1 < l.Count; i++) { string a = At(l[i]), b = At(l[i + 1]); if (a == b || p.Any(x => x.From == a && x.To == b || x.From == b && x.To == a)) continue; double ra = s.First(x => x.Name == a).Rim, rb = s.First(x => x.Name == b).Rim, own = n.Rules.Cover + d; p.Add(new(Free(p.Select(x => x.Name), "P-"), a, b, d, ra - own, rb - own)); } return n with { S = s.ToArray(), P = p.ToArray() };
    }
}
