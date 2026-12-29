namespace Masar.Core;

/// <summary>A feature line is a polyline with a name and a level at every vertex.</summary>
public static class Feature
{
    public static bool Is(Entity e) => e is PolyEnt { Name: not null };
    public static double[] Stations(PolyEnt p) { var r = new double[p.V.Length + (p.Closed ? 1 : 0)]; for (int i = 1; i < r.Length; i++) r[i] = r[i - 1] + p.V[i - 1].P().Dist(p.V[i % p.V.Length].P()); return r; }
    static double Z(Vtx v) => v.Z ?? throw new InvalidDataException("The line has a vertex without elevation.");
    /// <summary>Plan shape of a line, arc, circle or polyline as one polyline; levels are kept where there are any.</summary>
    public static PolyEnt From(Entity e)
    {
        if (e is PolyEnt q) { var v = new List<Vtx>(); var soft = new List<int>(); for (int i = 0; i < q.V.Length; i++) if (v.Count == 0 || v[^1].P().Dist(q.V[i].P()) > 1e-6) { if (q.Soft != null && Array.BinarySearch(q.Soft, i) >= 0) soft.Add(v.Count); v.Add(q.V[i]); } if (q.Closed && v.Count > 1 && v[0].P().Dist(v[^1].P()) <= 1e-6) v.RemoveAt(v.Count - 1); if (v.Count < 2) throw new InvalidDataException("The line has no length."); return q with { V = v.ToArray(), Soft = soft.Count > 0 ? soft.Where(i => i < v.Count).ToArray() : null, Closed = q.Closed && v.Count > 2 }; }
        if (e is LineEnt l) return new PolyEnt(new[] { l.A, l.B }) { Layer = e.Layer, Color = e.Color };
        var z = e switch { ArcEnt a => a.C.Z, CircleEnt c => c.C.Z, _ => throw new InvalidDataException("Use lines, polylines, arcs or circles.") }; var p = e.Path(.005).ToList(); bool closed = e is CircleEnt; if (closed) p.RemoveAt(p.Count - 1);
        return new PolyEnt(p.Select(x => Vtx.Of(x, z)).ToArray(), closed) { Layer = e.Layer, Color = e.Color, Soft = Enumerable.Range(closed ? 0 : 1, closed ? p.Count : Math.Max(0, p.Count - 2)).ToArray() };
    }
    /// <summary>Levels from a surface, with an elevation point at every change of grade when breaks is true.</summary>
    public static PolyEnt Drape(PolyEnt p, Surface s, bool breaks, double up = 0)
    {
        var v = new List<Vtx>(); var soft = new List<int>(); int n = p.V.Length; void Add(Pt q, bool sf) { if (sf) soft.Add(v.Count); v.Add(Vtx.Of(q, (s.ElevationAt(q) ?? throw new InvalidDataException("Part of the line is outside the surface.")) + up)); }
        for (int i = 0; i < n; i++)
        {
            Add(p.V[i].P(), p.Soft != null && Array.BinarySearch(p.Soft, i) >= 0); if (!breaks || i == n - 1 && !p.Closed) continue; Pt a = p.V[i].P(), b = p.V[(i + 1) % n].P(); var L = a.Dist(b); if (L < 1e-9) continue; var g = s.Section(a, b);
            for (int k = 0; k + 1 < g.Count; k++) { double g0 = (g[k].Z1 - g[k].Z0) / Math.Max(1e-12, g[k].X1 - g[k].X0), g1 = (g[k + 1].Z1 - g[k + 1].Z0) / Math.Max(1e-12, g[k + 1].X1 - g[k + 1].X0); if (Math.Abs(g1 - g0) > 1e-6 && g[k].X1 > 1e-3 && g[k].X1 < L - 1e-3) Add(a + (b - a) * (g[k].X1 / L), false); }
        }
        return p with { V = v.ToArray(), Soft = soft.Count > 0 ? soft.ToArray() : null };
    }
    /// <summary>New vertex at a distance along the line; z null = on the present grade.</summary>
    public static PolyEnt InsertAt(PolyEnt p, double s, double? z)
    {
        var st = Stations(p); if (s <= 1e-4 || s >= st[^1] - 1e-4) throw new InvalidDataException("The point must lie between the ends of the line."); int i = Array.FindLastIndex(st, x => x <= s + 1e-9); if (Math.Abs(st[i] - s) < 1e-4) { if (z == null) return p; var w = (Vtx[])p.V.Clone(); w[i % w.Length] = w[i % w.Length] with { Z = z }; return p with { V = w }; }
        Vtx a = p.V[i], b = p.V[(i + 1) % p.V.Length]; var t = (s - st[i]) / (st[i + 1] - st[i]); return Shapes.Insert(p, i, Vtx.Of(a.P() + (b.P() - a.P()) * t, z ?? a.Z + (b.Z - a.Z) * t));
    }
    /// <summary>Distance along the line of the place closest to q.</summary>
    public static double At(PolyEnt p, Pt q)
    {
        var st = Stations(p); double best = double.MaxValue, r = 0; for (int i = 0; i + 1 < st.Length; i++) { Pt a = p.V[i].P(), c = Geo.Closest(q, a, p.V[(i + 1) % p.V.Length].P()); var d = q.Dist(c); if (d < best) { best = d; r = st[i] + a.Dist(c); } } return r;
    }
    /// <summary>One grade (percent) from vertex i to vertex j, in drawing order, starting at the level of i.</summary>
    public static PolyEnt SetGrade(PolyEnt p, int i, int j, double percent)
    {
        var st = Stations(p); int n = p.V.Length; var v = (Vtx[])p.V.Clone(); var z = Z(v[i]); if (i == j) throw new InvalidDataException("Pick two different points."); int step = j > i ? 1 : -1; for (int k = i + step; ; k += step) { v[k] = v[k] with { Z = z + percent / 100 * Math.Abs(st[k] - st[i]) }; if (k == j) break; } return p with { V = v };
    }
    /// <summary>One straight grade between the levels of two vertices.</summary>
    public static PolyEnt Even(PolyEnt p, int i, int j) { if (i > j) (i, j) = (j, i); if (i == j) return p; var st = Stations(p); return SetGrade(p, i, j, (Z(p.V[j]) - Z(p.V[i])) / (st[j] - st[i]) * 100); }
    /// <summary>Highest or lowest point between two neighbouring vertices, where a grade from each of them meets (percent, up is positive).</summary>
    public static PolyEnt HighLow(PolyEnt p, int i, double g1, double g2)
    {
        int n = p.V.Length; Vtx a = p.V[i], b = p.V[(i + 1) % n]; double L = a.P().Dist(b.P()), x = (g1 + g2) == 0 ? double.NaN : (Z(b) - Z(a) + g2 / 100 * L) / ((g1 + g2) / 100); if (!(x > 1e-3 && x < L - 1e-3)) throw new InvalidDataException("Those grades do not meet between the two points."); return InsertAt(p, Stations(p)[i] + x, Z(a) + g1 / 100 * x);
    }
    /// <summary>Parallel line at a level difference, as for a kerb or a berm.</summary>
    public static PolyEnt Step(PolyEnt p, double dist, Pt side, double dz) { p = From(p); if (p.Offset(dist, side) is not PolyEnt o || o.V.Length != p.V.Length) throw new InvalidDataException("The line is too tight for that distance."); return o with { V = o.V.Select((v, i) => v with { Z = p.V[i].Z + dz }).ToArray() }; }
    /// <summary>Drops vertices that change neither the plan nor the level by more than the tolerances.</summary>
    public static PolyEnt Weed(PolyEnt p, double plan, double level)
    {
        int n = p.V.Length; var keep = new bool[n]; keep[0] = keep[n - 1] = true; var st = Stations(p); void Go(int a, int b)
        {
            if (b - a < 2) return; double worst = 1; int at = -1; for (int k = a + 1; k < b; k++) { var t = (st[k] - st[a]) / Math.Max(1e-12, st[b] - st[a]); var e = Math.Max(Geo.SegDist(p.V[k].P(), p.V[a].P(), p.V[b].P()) / plan, p.V[a].Z is { } za && p.V[b].Z is { } zb && p.V[k].Z is { } z ? Math.Abs(z - za - (zb - za) * t) / level : 0); if (e > worst) { worst = e; at = k; } } if (at < 0) return; keep[at] = true; Go(a, at); Go(at, b);
        }
        if (p.Closed && n > 3) { int far = Enumerable.Range(1, n - 1).MaxBy(k => p.V[k].P().Dist(p.V[0].P())); keep[far] = true; Go(0, far); Go(far, n - 1); if (keep.Count(k => k) < 3) return p; } else Go(0, n - 1);
        var ix = Enumerable.Range(0, n).Where(k => keep[k]).ToList(); var soft = p.Soft == null ? null : Enumerable.Range(0, ix.Count).Where(k => Array.BinarySearch(p.Soft, ix[k]) >= 0).ToArray(); return p with { V = ix.Select(k => p.V[k]).ToArray(), Soft = soft is { Length: > 0 } ? soft : null };
    }
    /// <summary>Gives b a vertex at the level of a wherever they cross in plan, and a one there too.</summary>
    public static (PolyEnt A, PolyEnt B, int N) Cross(PolyEnt a, PolyEnt b)
    {
        var x = Curves.Of(a).SelectMany(p => Curves.Of(b).SelectMany(q => Curves.Cross(p, q))).Select(v => v.P()).ToList(); var seen = new List<Pt>(); foreach (var p in x)
        {
            if (seen.Any(q => q.Dist(p) < 1e-3)) continue; seen.Add(p); var z = LevelAt(a, p); PolyEnt Ins(PolyEnt e) { int k = Array.FindIndex(e.V, v => v.P().Dist(p) < 1e-3); if (k >= 0) { var v = (Vtx[])e.V.Clone(); v[k] = v[k] with { Z = z }; return e with { V = v }; } return InsertAt(e, At(e, p), z); } a = Ins(a); b = Ins(b);
        }
        return (a, b, seen.Count);
    }
    public static double LevelAt(PolyEnt p, Pt q) { var s = At(p, q); var st = Stations(p); int i = Math.Clamp(Array.FindLastIndex(st, x => x <= s + 1e-9), 0, st.Length - 2); double a = Z(p.V[i]), b = Z(p.V[(i + 1) % p.V.Length]); return st[i + 1] == st[i] ? a : a + (b - a) * (s - st[i]) / (st[i + 1] - st[i]); }
    public static readonly string[] Head = { "Point", "Station", "Easting", "Northing", "Elevation", "Length", "Grade ahead %" };
    public static List<string[]> Table(PolyEnt p)
    {
        var st = Stations(p); string F(double v, string f = "0.000") => v.ToString(f, Geo.Inv); return Enumerable.Range(0, st.Length).Select(i => { var v = p.V[i % p.V.Length]; var last = i == st.Length - 1; var w = p.V[(i + 1) % p.V.Length]; var L = last ? 0 : st[i + 1] - st[i]; return new[] { (i + 1).ToString(Geo.Inv), Geo.Sta(st[i]), F(v.X), F(v.Y), v.Z is { } z ? F(z) : "", last ? "" : F(L), last || L == 0 || v.Z == null || w.Z == null ? "" : F((w.Z.Value - v.Z.Value) / L * 100, "0.00") }; }).ToList();
    }
}

public enum GradeTo { Surface, Elevation, Relative, Distance }
public enum GradeSide { Left, Right, Outside, Inside }
/// <summary>One criterion. Cut (upwards) and Fill (downwards) are slopes in metres horizontal to 1 vertical; Value is the level, the level difference or the distance; Grade is percent, for a distance.</summary>
public sealed record GradeStep(GradeTo To, double Cut = 2, double Fill = 2, double Value = 0, double Grade = 0)
{
    public string Text(string target) { string F(double v) => v.ToString("0.###", Geo.Inv); return To switch { GradeTo.Surface => $"to {target}, cut {F(Cut)}:1, fill {F(Fill)}:1", GradeTo.Elevation => $"to level {F(Value)}, cut {F(Cut)}:1, fill {F(Fill)}:1", GradeTo.Relative => $"{(Value < 0 ? "down" : "up")} {F(Math.Abs(Value))} m at {F(Value < 0 ? Fill : Cut)}:1", _ => $"{F(Value)} m at {F(Grade)}%" }; }
}
/// <summary>Slopes that start at a feature line (found by its name) and follow it and the target surface when these change. Target null = the current ground.</summary>
public sealed record Grading(string Name, string Line, GradeSide Side, GradeStep[] Steps, string? Target = null, bool Infill = true) { public double Spacing { get; init; } = 5; }

/// <summary>Result: triangles (with the filled inside), the lines where each step ends, slope rays for drawing, and the length of footprint that did not reach its target.</summary>
public sealed record GradeResult(MeshData Mesh, List<(List<Pt3> Line, bool Closed)> Ends, List<(Pt3 A, Pt3 B, bool Cut)> Rays, double Missed);

public static class Grader
{
    enum How { End, Crease, Miss }
    readonly record struct Ray(Pt3 Q, Pt3 E, How How, int Sign, int Item, double U, int ToItem, double ToU);
    sealed class Item { public Pt A, D, N; public double ZA, M, L, Sweep, A0; public bool Fan; public int V0, V1; }

    public static GradeResult Run(PolyEnt line, GradeSide side, IReadOnlyList<GradeStep> steps, Surface? ground, bool infill, double spacing = 5)
    {
        line = Feature.From(line); if (line.V.Any(v => v.Z == null)) throw new InvalidDataException("The feature line has a vertex without elevation."); if (steps.Count == 0) throw new InvalidDataException("There is no grading criterion.");
        bool closed = line.Closed; if (!closed && side is GradeSide.Inside or GradeSide.Outside && !closed) throw new InvalidDataException("Inside and outside need a closed feature line."); var foot = line.V.Select(v => new Pt3(v.X, v.Y, v.Z!.Value)).ToList();
        if (closed && Crossing(foot)) throw new InvalidDataException("The feature line crosses itself."); double ar = 0; for (int i = 0; i < foot.Count; i++) ar += (foot[i].P() - foot[0].P()).Cross(foot[(i + 1) % foot.Count].P() - foot[0].P());
        int left = side switch { GradeSide.Left => 1, GradeSide.Right => -1, GradeSide.Inside => ar > 0 ? 1 : -1, _ => ar > 0 ? -1 : 1 }; if (closed && side is GradeSide.Left or GradeSide.Right && closed) side = left * ar > 0 ? GradeSide.Inside : GradeSide.Outside;
        var mesh = new Net(); var ends = new List<(List<Pt3>, bool)>(); var rays = new List<(Pt3, Pt3, bool)>(); double missed = 0; var from = foot; bool ring = closed;
        for (int k = 0; k < steps.Count; k++)
        {
            var one = Step(from, ring, left, steps[k], ground, Math.Clamp(spacing, .25, 100), mesh, rays); missed += one.Missed; ends.AddRange(one.Ends); if (k == steps.Count - 1) break;
            if (one.Ends.Count != 1 || one.Ends[0].Closed != ring || one.Ends[0].Line.Count < (ring ? 3 : 2) || ring && Crossing(one.Ends[0].Line)) throw new InvalidDataException($"Step {k + 1} does not end in one line, so step {k + 2} cannot start from it.");
            from = one.Ends[0].Line; if (ring && from[0].P().Dist(from[^1].P()) < 1e-3) from = from.Take(from.Count - 1).ToList();
        }
        if (closed && infill) mesh.Fill(foot.Select(p => p.P()).ToList()); return new(mesh.Mesh(), ends, rays, missed);
    }
    static bool Crossing(List<Pt3> p) { int n = p.Count; if (n > 3000) return false; for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++) if ((i > 0 || j < n - 1) && Geo.Intersect(p[i].P(), p[i + 1].P(), p[j].P(), p[(j + 1) % n].P()) is { } x && x.Dist(p[i].P()) > 1e-6 && x.Dist(p[i + 1].P()) > 1e-6) return true; return false; }

    /// <summary>Triangles with shared corners.</summary>
    sealed class Net
    {
        const double Cell = 2e-4; readonly Dictionary<(long, long), int> grid = new(); readonly List<Pt3> v = new(); readonly List<int> t = new(); Pt? o;
        int Id(Pt3 p) { o ??= p.P(); long i = (long)Math.Floor((p.X - o.Value.X) / Cell), j = (long)Math.Floor((p.Y - o.Value.Y) / Cell); for (long a = i - 1; a <= i + 1; a++) for (long b = j - 1; b <= j + 1; b++) if (grid.TryGetValue((a, b), out var k) && v[k].P().Dist(p.P()) < Cell) return k; grid[(i, j)] = v.Count; v.Add(p); return v.Count - 1; }
        public void Tri(Pt3 a, Pt3 b, Pt3 c) { int i = Id(a), j = Id(b), k = Id(c); if (i == j || j == k || i == k) return; var w = (v[j].P() - v[i].P()).Cross(v[k].P() - v[i].P()); if (Math.Abs(w) < 1e-10) return; t.Add(i); if (w > 0) { t.Add(j); t.Add(k); } else { t.Add(k); t.Add(j); } }
        /// <summary>Closes the part of the outline that has no triangles yet.</summary>
        public void Fill(List<Pt> outline)
        {
            var have = t.Count == 0 ? null : new Surface(v.ToArray(), t.ToArray()); var rim = new Dictionary<(int, int), int>(); for (int i = 0; i < t.Count; i++) { int a = t[i], b = t[i % 3 == 2 ? i - 2 : i + 1]; var k = a < b ? (a, b) : (b, a); rim[k] = rim.GetValueOrDefault(k) + 1; }
            var id = new Dictionary<int, int>(); var p = new List<int>(); int M(int i) { if (!id.TryGetValue(i, out var k)) { id[i] = k = p.Count; p.Add(i); } return k; } var e = rim.Where(r => r.Value == 1).Select(r => (M(r.Key.Item1), M(r.Key.Item2))).ToList(); if (e.Count == 0) return;
            var n = Triangulator.Run(p.Select(i => v[i].P()).ToList(), e, out _); for (int i = 0; i < n.Length; i += 3) { var c = (v[p[n[i]]].P() + v[p[n[i + 1]]].P() + v[p[n[i + 2]]].P()) * (1 / 3.0); if (Geo.Inside(c, outline) && have!.Find(c) < 0) Tri(v[p[n[i]]], v[p[n[i + 1]]], v[p[n[i + 2]]]); }
        }
        public MeshData Mesh() { var id = new Dictionary<int, int>(); var u = new List<Pt3>(); var r = new int[t.Count]; for (int i = 0; i < r.Length; i++) { if (!id.TryGetValue(t[i], out var k)) { id[t[i]] = k = u.Count; u.Add(v[t[i]]); } r[i] = k; } return new(u.ToArray(), r); }
    }

    static (List<(List<Pt3> Line, bool Closed)> Ends, double Missed) Step(List<Pt3> f, bool closed, int left, GradeStep st, Surface? ground, double spacing, Net net, List<(Pt3, Pt3, bool)> show)
    {
        if (st.To != GradeTo.Distance && !(st.Cut > 0 && st.Fill > 0)) throw new InvalidDataException("Slopes must be positive."); if (st.To == GradeTo.Distance && !(st.Value > 0)) throw new InvalidDataException("The distance must be positive."); if (st.To == GradeTo.Surface && ground == null) throw new InvalidDataException("The target surface is not there.");
        int n = f.Count, segs = closed ? n : n - 1; var items = new List<Item>(); var dir = Enumerable.Range(0, segs).Select(i => { var d = f[(i + 1) % n].P() - f[i].P(); return d * (1 / d.Len()); }).ToArray(); Pt Nor(int i) => new Pt(-dir[i].Y, dir[i].X) * left;
        for (int i = 0; i < segs; i++)
        {
            if (closed || i > 0) { int b = (i - 1 + segs) % segs; double sw = Geo.Wrap(Nor(i).Angle() - Nor(b).Angle()); if (sw * left < -1e-7 || Math.Abs(Math.Abs(sw) - Math.PI) < 1e-9) items.Add(new() { Fan = true, A = f[i].P(), ZA = f[i].Z, A0 = Nor(b).Angle(), Sweep = -left * Math.Abs(sw), L = 1, V0 = i, V1 = i }); }
            var L = f[i].P().Dist(f[(i + 1) % n].P()); items.Add(new() { A = f[i].P(), D = dir[i], N = Nor(i), ZA = f[i].Z, M = (f[(i + 1) % n].Z - f[i].Z) / L, L = L, V0 = i, V1 = (i + 1) % n });
        }
        // the slope from a place of the footprint: rise per metre and, where it is known beforehand, the length
        (double G, double Len)? Mode(Pt q, double z)
        {
            double d; switch (st.To) { case GradeTo.Distance: return (st.Grade / 100, st.Value); case GradeTo.Relative: d = st.Value; break; case GradeTo.Elevation: d = st.Value - z; break; default: { if (ground!.ElevationAt(q) is not { } h) return null; d = h - z; return Math.Abs(d) < 1e-6 ? (1 / st.Cut, 0) : (d > 0 ? 1 / st.Cut : -1 / st.Fill, double.NaN); } }
            return Math.Abs(d) < 1e-9 ? (1 / st.Cut, 0) : d > 0 ? (1 / st.Cut, d * st.Cut) : (-1 / st.Fill, -d * st.Fill);
        }
        double reach = ground == null ? 0 : new Pt(ground.Bounds.X1 - ground.Bounds.X0, ground.Bounds.Y1 - ground.Bounds.Y0).Len();
        double Hit(Pt q, double z, Pt d, double g)
        {
            for (double L = Math.Max(5, 3 * Math.Abs(ground!.ElevationAt(q)!.Value - z) / Math.Abs(g)); ; L *= 3)
            {
                double at = 0; foreach (var s in ground.Section(q, q + d * L)) { if (s.X0 > at + 1e-6) return double.NaN; double a = z + g * s.X0 - s.Z0, b = z + g * s.X1 - s.Z1; if (g < 0 ? b <= 0 : b >= 0) return a == b ? s.X0 : Math.Clamp(s.X0 + (s.X1 - s.X0) * (a / (a - b)), s.X0, s.X1); at = Math.Max(at, s.X1); } if (at < L - 1e-6 || L > reach) return double.NaN;
            }
        }
        Ray Cast(int k, double u)
        {
            var it = items[k]; Pt q = it.Fan ? it.A : it.A + it.D * u, d = it.Fan ? Pt.Polar(it.A0 + it.Sweep * u) : it.N; double z = it.Fan ? it.ZA : it.ZA + it.M * u; var Q = new Pt3(q.X, q.Y, z); if (Mode(q, z) is not { } m) return new(Q, Q, How.Miss, 0, k, u, -1, 0); int sign = Math.Sign(m.G); if (m.Len == 0) return new(Q, Q, How.End, 0, k, u, -1, 0);
            // corners that close towards the slope: the slopes of both sides meet at once
            if (!it.Fan) foreach (var (at, v, other) in new[] { (0.0, it.V0, k - 1), (it.L, it.V1, k + 1) }) if (Math.Abs(u - at) < 1e-9 && (closed || other >= 0 && other < items.Count)) { int o = (other + items.Count) % items.Count; if (o != k && !items[o].Fan && it.N.Cross(items[o].N) * (at == 0 ? -1 : 1) * left > 1e-7) return new(Q, Q, How.Crease, sign, k, u, o, at == 0 ? items[o].L : 0); }
            double end = double.IsNaN(m.Len) ? Hit(q, z, d, m.G) : m.Len, best = double.IsNaN(end) ? double.MaxValue : end; int to = -1; double tu = 0; bool Try(double t, double dist, int j, double w, bool same)
            {
                if (!(t > 1e-7 && t < best - 1e-9)) return false; var o = items[j]; Pt a = o.Fan ? o.A : o.A + o.D * w; if (Mode(a, o.Fan ? o.ZA : o.ZA + o.M * w) is not { } y) return false; if (same != (y.G == m.G) || y.Len + 1e-6 < dist) return false; best = t; to = j; tu = w; return true;
            }
            for (int j = 0; j < items.Count; j++)
            {
                if (j == k) continue; var o = items[j]; if (o.Fan ? it.Fan ? o.V0 == it.V0 : o.V0 == it.V0 || o.V0 == it.V1 : it.Fan && (o.V0 == it.V0 || o.V1 == it.V0)) continue; var w0 = q - o.A;
                if (o.Fan)
                {
                    bool Go(double c, bool same) { var h = 2 * (c - w0.Dot(d)); if (Math.Abs(h) < 1e-12) return false; double t = (w0.Dot(w0) - c * c) / h, r = t + c; if (r < 0) return false; var e = w0 + d * t; var x = Geo.Wrap(e.Angle() - o.A0) / o.Sweep; return x >= -1e-9 && x <= 1 + 1e-9 && Try(t, r, j, Math.Clamp(x, 0, 1), same); }
                    if (!Go(m.G == 0 ? 0 : (z - o.ZA) / m.G, true)) Go(0, false); continue;
                }
                double u0 = w0.Dot(o.D), u1 = d.Dot(o.D), s0 = w0.Dot(o.N), s1 = d.Dot(o.N); bool Seg(double c0, double c1, bool same) { var h = s1 - 1 - c1; if (Math.Abs(h) < 1e-12) return false; double t = (c0 - s0) / h, w = u0 + u1 * t, s = s0 + s1 * t; return w >= -1e-7 && w <= o.L + 1e-7 && s >= -1e-7 && Try(t, s, j, Math.Clamp(w, 0, o.L), same); }
                if (!Seg(m.G == 0 ? 0 : (z - o.ZA - o.M * u0) / m.G, m.G == 0 ? 0 : -o.M * u1 / m.G, true)) Seg(0, 0, false);
                // never across the footprint itself
                if (Math.Abs(s1) > 1e-12) { double t = -s0 / s1, w = u0 + u1 * t; if (t > 1e-7 && t < best && w > 1e-7 && w < o.L - 1e-7) { best = t; to = j; tu = w; } }
            }
            if (best == double.MaxValue) return new(Q, Q, How.Miss, sign, k, u, -1, 0); var E = q + d * best; return new(Q, new(E.X, E.Y, z + m.G * best), to >= 0 ? How.Crease : How.End, sign, k, u, to, tu);
        }
        var all = items.Select(_ => new SortedDictionary<double, Ray>()).ToArray(); void Refine(int k, Ray a, Ray b, int depth)
        {
            double w = b.U - a.U; double size = items[k].Fan ? Math.Max(a.E.P().Dist(b.E.P()), w) : w; if (depth > 22) return; bool diff = a.How != b.How || a.ToItem != b.ToItem || a.Sign * b.Sign < 0; if (size < (diff ? 1e-4 : .02)) return; var mid = Cast(k, (a.U + b.U) / 2);
            bool bend = mid.How != a.How || mid.ToItem != a.ToItem; if (!diff && !bend) { Pt p = a.E.P(), r = b.E.P(); var c = Geo.Closest(mid.E.P(), p, r); var L = p.Dist(r); var h = L < 1e-9 ? a.E.Z : a.E.Z + (b.E.Z - a.E.Z) * p.Dist(c) / L; bend = c.Dist(mid.E.P()) > .005 || Math.Abs(h - mid.E.Z) > .005 || L > 2 * spacing + a.Q.P().Dist(b.Q.P()); } if (!diff && !bend) return;
            all[k][mid.U] = mid; Refine(k, a, mid, depth + 1); Refine(k, mid, b, depth + 1);
        }
        for (int k = 0; k < items.Count; k++) { var it = items[k]; int c = (int)Math.Ceiling(it.Fan ? Math.Abs(it.Sweep) / (Math.PI / 18) : it.L / spacing); c = Math.Clamp(c, 1, 20000); Ray last = Cast(k, 0); all[k][0] = last; for (int i = 1; i <= c; i++) { var r = Cast(k, it.L * i / c); all[k][r.U] = r; Refine(k, last, r, 0); last = r; } }
        // both slopes of a crease get the same points
        foreach (var r in all.SelectMany(x => x.Values).Where(r => r.How == How.Crease && r.ToItem >= 0).ToList()) { var m = all[r.ToItem]; if (m.ContainsKey(r.ToU)) continue; var o = Cast(r.ToItem, r.ToU); if (o.How == How.Crease && o.E.P().Dist(r.E.P()) < .01) m[r.ToU] = o with { E = r.E }; }
        double missed = 0; var ends = new List<(List<Pt3>, bool)>(); var run = new List<Pt3>(); bool broken = false; void Cut() { broken = true; if (run.Count > 1) ends.Add((run, false)); run = new(); } void Out(Pt3 p) { if (run.Count == 0 || run[^1].P().Dist(p.P()) > 1e-3) run.Add(p); }
        for (int k = 0; k < items.Count; k++)
        {
            Ray? a = null; double tick = double.MinValue; foreach (var r in all[k].Values)
            {
                if (r.How == How.Miss) Cut(); else if (r.How == How.End) Out(r.E); if (a is { } b) { if (b.How == How.Miss || r.How == How.Miss) { if (!items[k].Fan) missed += r.U - b.U; } else { net.Tri(b.Q, r.Q, r.E); net.Tri(b.Q, r.E, b.E); } }
                var at = items[k].Fan ? r.U * Math.Abs(items[k].Sweep) / (Math.PI / 9) : r.U / (spacing / 2); if (r.How != How.Miss && at >= tick + 1 - 1e-9 && r.Q.P().Dist(r.E.P()) > .05) { show.Add((r.Q, r.E, r.Sign > 0)); tick = at; } a = r;
            }
        }
        if (!broken && closed) { if (run.Count > 2 && run[0].P().Dist(run[^1].P()) <= 1e-3) run.RemoveAt(run.Count - 1); if (run.Count > 1) ends.Add((run, true)); } else { if (closed && ends.Count > 0 && run.Count > 0 && ends[0].Item1[0].P().Dist(run[^1].P()) < 1e-3) { run.AddRange(ends[0].Item1.Skip(1)); ends[0] = (run, false); } else if (run.Count > 1) ends.Add((run, false)); }
        return (ends, missed);
    }

    /// <summary>Raises the footprint so that fill x factor minus cut comes to the wanted net volume. Returns the rise and the volumes there.</summary>
    public static (double Dz, Terrain.Volumes V) Balance(Func<double, Terrain.Volumes> at, double net, double factor, double range = 50)
    {
        double F(Terrain.Volumes v) => v.Fill * factor - v.Cut - net; double step = .5, a = 0, b = 0; var va = at(0); double fa = F(va), fb = fa; if (Math.Abs(fa) < .5) return (0, va); int s = fa > 0 ? -1 : 1; Terrain.Volumes vb; do { a = b; fa = fb; b += s * step; if (Math.Abs(b) > range) throw new InvalidDataException("No level within 50 m gives that volume."); try { vb = at(b); } catch (InvalidDataException) { throw new InvalidDataException("The slopes leave the surface before the volumes balance."); } fb = F(vb); step *= 1.6; } while (fa * fb > 0);
        for (int i = 0; i < 40; i++) { var m = (a + b) / 2; vb = at(m); var fm = F(vb); if (Math.Abs(fm) < .5 || Math.Abs(b - a) < 1e-4) { b = m; break; } if (fm * fa > 0) { a = m; fa = fm; } else b = m; } return (b, vb);
    }
}
