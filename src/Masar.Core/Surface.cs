namespace Masar.Core;

/// <summary>Linear piece of a ground/design line: X is distance or offset, Z elevation.</summary>
public readonly record struct Seg(double X0, double Z0, double X1, double Z1)
{
    public double At(double x) => X1 == X0 ? Z0 : Z0 + (Z1 - Z0) * (x - X0) / (X1 - X0);
}

public sealed record Contour(double Z, List<Pt> Path, bool Closed);
public sealed record SurfaceStats(int Points, int Triangles, double MinZ, double MaxZ, double Area2D, double Area3D);

public sealed class Surface
{
    public Pt3[] V { get; }
    public int[] T { get; }
    public Box Bounds { get; }
    public List<string> Warnings { get; } = new();
    /// <summary>Manual edits that found nothing to change.</summary>
    public int Lost { get; set; }
    readonly List<int>[] grid; readonly int gw, gh; readonly double cell;

    public Surface(Pt3[] v, int[] t)
    {
        V = v; T = t; Bounds = Box.Of(v.Select(p => p.P()));
        double w = Math.Max(Bounds.X1 - Bounds.X0, 1e-6), h = Math.Max(Bounds.Y1 - Bounds.Y0, 1e-6);
        cell = Math.Max(Math.Sqrt(w * h / Math.Max(1, t.Length / 6.0)), Math.Max(w, h) / 2000);
        gw = (int)(w / cell) + 1; gh = (int)(h / cell) + 1; grid = new List<int>[gw * gh];
        for (int i = 0; i < t.Length; i += 3)
        {
            var b = Box.Of(new[] { v[t[i]].P(), v[t[i + 1]].P(), v[t[i + 2]].P() });
            for (int y = Cy(b.Y0); y <= Cy(b.Y1); y++) for (int x = Cx(b.X0); x <= Cx(b.X1); x++) (grid[y * gw + x] ??= new()).Add(i);
        }
    }
    int Cx(double x) => Math.Clamp((int)((x - Bounds.X0) / cell), 0, gw - 1);
    int Cy(double y) => Math.Clamp((int)((y - Bounds.Y0) / cell), 0, gh - 1);

    /// <param name="maxEdge">0 = keep all; otherwise long triangles are peeled inwards from the edge.</param>
    public static Surface Build(IEnumerable<Pt3> points, IEnumerable<IReadOnlyList<Pt3>> breaklines, IReadOnlyList<Pt>? boundary = null, double maxEdge = 0)
    {
        var src = points.ToList(); var lines = breaklines.Where(l => l.Count > 1).ToList();
        if (src.Count + lines.Sum(l => l.Count) < 3) throw new InvalidDataException("At least 3 points with elevations are needed to build a surface.");
        var (o, q) = Triangulator.Quantum(Box.Of(src.Concat(lines.SelectMany(l => l)).Select(p => p.P())));
        var ids = new Dictionary<(long, long), int>(); var v = new List<Pt3>(); int dup = 0, conflict = 0;
        int Id(Pt3 p, bool isLine)
        {
            var k = ((long)Math.Round((p.X - o.X) / q), (long)Math.Round((p.Y - o.Y) / q));
            if (ids.TryGetValue(k, out var i)) { if (!isLine) dup++; if (Math.Abs(v[i].Z - p.Z) > 0.001) conflict++; return i; }
            ids[k] = v.Count; v.Add(p); return v.Count - 1;
        }
        foreach (var p in src) Id(p, false);

        // split breaklines where they cross each other so both survive as edges
        var segs = lines.SelectMany(l => l.Zip(l.Skip(1))).ToList();
        var cuts = segs.Select(_ => new List<(double t, Pt3 p)>()).ToList(); int crossed = 0;
        var order = Enumerable.Range(0, segs.Count).OrderBy(i => Math.Min(segs[i].First.X, segs[i].Second.X)).ToArray();
        for (int ii = 0; ii < order.Length; ii++)
        {
            int i = order[ii]; var (a, b) = segs[i]; double xm = Math.Max(a.X, b.X);
            for (int jj = ii + 1; jj < order.Length; jj++)
            {
                int j = order[jj]; var (c, d) = segs[j]; if (Math.Min(c.X, d.X) > xm) break;
                if (Geo.Intersect(a.P(), b.P(), c.P(), d.P()) is not { } x) continue;
                if (new[] { a, b, c, d }.Count(e => e.P().Dist(x) < 2 * q) >= 2) continue; // shared end
                double t = x.Dist(a.P()) / a.P().Dist(b.P()), u = x.Dist(c.P()) / c.P().Dist(d.P());
                double z1 = a.Z + (b.Z - a.Z) * t, z2 = c.Z + (d.Z - c.Z) * u;
                if (Math.Abs(z1 - z2) > 0.01) crossed++;
                var m = new Pt3(x.X, x.Y, (z1 + z2) / 2); cuts[i].Add((t, m)); cuts[j].Add((u, m));
            }
        }
        var edges = new List<(int, int)>();
        for (int i = 0; i < segs.Count; i++)
        {
            int prev = Id(segs[i].First, true);
            foreach (var (_, p) in cuts[i].OrderBy(c => c.t)) { int k = Id(p, true); if (k != prev) edges.Add((prev, k)); prev = k; }
            int e = Id(segs[i].Second, true); if (e != prev) edges.Add((prev, e));
        }
        if (v.Count < 3) throw new InvalidDataException("At least 3 distinct points are needed to build a surface.");
        var tri = Triangulator.Run(v.Select(p => p.P()).ToList(), edges, out var warn);
        if (maxEdge > 0) tri = Peel(v, tri, maxEdge);
        if (tri.Length == 0) throw new InvalidDataException("No triangles are left: check the maximum edge length.");
        var s = new Surface(v.ToArray(), tri); if (boundary is { Count: > 2 }) s = s.Within(boundary);
        if (dup > 0) s.Warnings.Add($"{dup} duplicate point(s) at the same position were merged (first one kept).");
        if (conflict > 0) s.Warnings.Add($"{conflict} coincident point(s) had different elevations; the first was used.");
        if (crossed > 0) s.Warnings.Add($"{crossed} breakline crossing(s) have different elevations; the average was used.");
        s.Warnings.AddRange(warn.GroupBy(w => w).Select(g => $"{g.Key} (x{g.Count()})"));
        return s;
    }

    /// <summary>The part inside a closed outline. Triangles that the outline crosses are cut along it with their own levels; the others stay as they are.</summary>
    public Surface Within(IReadOnlyList<Pt> outline)
    {
        var o = outline.ToList(); if (o.Count < 3) throw new InvalidDataException("A boundary needs at least three points."); if (o[0].Dist(o[^1]) > 1e-9) o.Add(o[0]); var hit = new HashSet<int>();
        for (int i = 0; i + 1 < o.Count; i++) { Pt a = o[i], b = o[i + 1]; foreach (var k in Near(Box.Of(new[] { a, b }))) if (!hit.Contains(k) && Enters(k, a, b)) hit.Add(k); }
        var t = new List<int>(); for (int i = 0; i < T.Length; i += 3) if (!hit.Contains(i) && Geo.Inside((V[T[i]].P() + V[T[i + 1]].P() + V[T[i + 2]].P()) * (1 / 3.0), o)) for (int j = 0; j < 3; j++) t.Add(T[i + j]);
        var v = V.ToList();
        if (hit.Count > 0)
        {
            // triangulate the crossed ones again with their sides and the outline as fixed edges
            var cut = new Surface(V, hit.SelectMany(i => new[] { T[i], T[i + 1], T[i + 2] }).ToArray()); var (oq, q) = Triangulator.Quantum(Bounds); var ids = new Dictionary<(long, long), int>(); var local = new List<int>();
            int Id(Pt3 p) { var k = ((long)Math.Round((p.X - oq.X) / q), (long)Math.Round((p.Y - oq.Y) / q)); if (ids.TryGetValue(k, out var i)) return i; ids[k] = local.Count; local.Add(v.Count); v.Add(p); return local.Count - 1; }
            foreach (var i in cut.T.Distinct()) { var p = V[i]; var k = ((long)Math.Round((p.X - oq.X) / q), (long)Math.Round((p.Y - oq.Y) / q)); if (ids.TryAdd(k, local.Count)) local.Add(i); }
            var sides = new HashSet<(int, int)>(); for (int i = 0; i < cut.T.Length; i++) sides.Add(Key(cut.T[i], cut.T[i % 3 == 2 ? i - 2 : i + 1])); var on = sides.ToDictionary(e => e, _ => new List<(double T, int I)>()); var edges = new HashSet<(int, int)>();
            for (int i = 0; i + 1 < o.Count; i++)
            {
                Pt a = o[i], b = o[i + 1]; double len = a.Dist(b); if (len < 1e-9) continue; var at = new List<(double T, int I)>(); foreach (var (e, tt) in new[] { (a, 0.0), (b, 1.0) }) if (cut.ElevationAt(e) is { } z) at.Add((tt, Id(new(e.X, e.Y, z))));
                foreach (var k in cut.Near(Box.Of(new[] { a, b }))) for (int j = 0; j < 3; j++)
                    {
                        var e = Key(cut.T[k + j], cut.T[k + (j + 1) % 3]); Pt3 A = V[e.Item1], B = V[e.Item2]; if (Geo.Intersect(a, b, A.P(), B.P()) is not { } x) continue; double u = x.Dist(A.P()) / A.P().Dist(B.P()); int id = Id(new(x.X, x.Y, A.Z + (B.Z - A.Z) * u)); at.Add((x.Dist(a) / len, id)); on[e].Add((u, id));
                    }
                at.Sort(); for (int j = 0; j + 1 < at.Count; j++) if (at[j].I != at[j + 1].I && cut.Find(a + (b - a) * ((at[j].T + at[j + 1].T) / 2)) >= 0) edges.Add(Key(at[j].I, at[j + 1].I));
            }
            foreach (var (e, l) in on) { int prev = Id(V[e.Item1]), end = Id(V[e.Item2]); foreach (var (_, i) in l.OrderBy(x => x.T)) { if (i != prev) edges.Add(Key(prev, i)); prev = i; } if (end != prev) edges.Add(Key(prev, end)); }
            var m = Triangulator.Run(local.Select(i => v[i].P()).ToList(), edges.ToList(), out _);
            for (int i = 0; i < m.Length; i += 3) { var c = (v[local[m[i]]].P() + v[local[m[i + 1]]].P() + v[local[m[i + 2]]].P()) * (1 / 3.0); if (Geo.Inside(c, o) && cut.Find(c) >= 0) for (int j = 0; j < 3; j++) t.Add(local[m[i + j]]); }
        }
        if (t.Count == 0) throw new InvalidDataException("No triangles are left: check the boundary and the maximum edge length.");
        var used = new Dictionary<int, int>(); var nv = new List<Pt3>(); var nt = t.Select(i => { if (!used.TryGetValue(i, out var k)) { used[i] = k = nv.Count; nv.Add(v[i]); } return k; }).ToArray(); var r = new Surface(nv.ToArray(), nt); r.Warnings.AddRange(Warnings); return r;
    }
    /// <summary>The line passes through the inside of the triangle, not only along a side.</summary>
    bool Enters(int i, Pt a, Pt b)
    {
        double t0 = 0, t1 = 1; Pt d = b - a; Pt[] p = { V[T[i]].P(), V[T[i + 1]].P(), V[T[i + 2]].P() }; double w = (p[1] - p[0]).Cross(p[2] - p[0]); if (w == 0) return false; if (w < 0) (p[1], p[2]) = (p[2], p[1]);
        for (int k = 0; k < 3; k++) { Pt e = p[(k + 1) % 3] - p[k]; double el = e.Len(), s = e.Cross(a - p[k]) / el - 1e-7, c = e.Cross(d) / el; if (Math.Abs(c) < 1e-12) { if (s <= 0) return false; continue; } var t = -s / c; if (c > 0) t0 = Math.Max(t0, t); else t1 = Math.Min(t1, t); }
        return (t1 - t0) * d.Len() > 1e-7;
    }

    static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
    static int[] Peel(List<Pt3> v, int[] t, double max)
    {
        var by = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < t.Length; i++) { int a = t[i], b = t[i % 3 == 2 ? i - 2 : i + 1]; if (!by.TryGetValue(Key(a, b), out var l)) by[Key(a, b)] = l = new(2); l.Add(i / 3); }
        var dead = new bool[t.Length / 3]; var todo = new Stack<(int, int)>(by.Where(e => e.Value.Count == 1).Select(e => e.Key));
        while (todo.Count > 0)
        {
            var e = todo.Pop(); if (v[e.Item1].P().Dist(v[e.Item2].P()) <= max) continue;
            foreach (var k in by[e]) if (!dead[k])
                {
                    dead[k] = true;
                    for (int j = 0; j < 3; j++) { var f = Key(t[3 * k + j], t[3 * k + (j + 1) % 3]); if (f != e) todo.Push(f); }
                }
        }
        // only rim edges are pushed: a dead triangle exposes its other two edges
        return t.Where((_, i) => !dead[i / 3]).ToArray();
    }

    /// <summary>Triangles whose cell touches the box, each once; index of the first corner in T.</summary>
    public IEnumerable<int> Near(Box b)
    {
        if (!b.Hits(Bounds)) yield break; int x0 = Cx(b.X0), y0 = Cy(b.Y0), x1 = Cx(b.X1), y1 = Cy(b.Y1); var seen = x0 == x1 && y0 == y1 ? null : new HashSet<int>();
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (grid[y * gw + x] is { } l) foreach (var i in l) if (seen == null || seen.Add(i)) yield return i;
    }
    /// <summary>Triangle under a point, -1 when outside.</summary>
    public int Find(Pt p)
    {
        if (!Bounds.Has(p) || grid[Cy(p.Y) * gw + Cx(p.X)] is not { } l) return -1;
        foreach (var i in l) { Pt a = V[T[i]].P(), u = V[T[i + 1]].P() - a, w = V[T[i + 2]].P() - a, d = p - a; double den = u.Cross(w); if (den == 0) continue; double s = d.Cross(w) / den, t = u.Cross(d) / den; if (s >= -1e-9 && t >= -1e-9 && s + t <= 1 + 1e-9) return i; } return -1;
    }
    /// <summary>Rise per metre towards east and north.</summary>
    public Pt Gradient(int i) { Pt3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]]; Pt u = b.P() - a.P(), w = c.P() - a.P(); double k = u.Cross(w), p = b.Z - a.Z, q = c.Z - a.Z; return k == 0 ? new(0, 0) : new((p * w.Y - q * u.Y) / k, (q * u.X - p * w.X) / k); }
    public double PlaneZ(int i, Pt p) => V[T[i]].Z + Gradient(i).Dot(p - V[T[i]].P());
    public double? ElevationAt(Pt p)
    {
        if (!Bounds.Has(p) || grid[Cy(p.Y) * gw + Cx(p.X)] is not { } l) return null;
        foreach (var i in l)
        {
            Pt3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]]; Pt u = b.P() - a.P(), w = c.P() - a.P(), d = p - a.P();
            double den = u.Cross(w); if (den == 0) continue;
            double s = d.Cross(w) / den, t = u.Cross(d) / den;
            if (s >= -1e-9 && t >= -1e-9 && s + t <= 1 + 1e-9) return a.Z + (b.Z - a.Z) * s + (c.Z - a.Z) * t;
        }
        return null;
    }

    /// <summary>Exact ground line from a to b (X = distance from a). Holes appear as gaps between pieces.</summary>
    public List<Seg> Section(Pt a, Pt b)
    {
        var r = new List<Seg>(); double len = a.Dist(b); if (len == 0) return r;
        var dir = (b - a) * (1 / len); var seen = new HashSet<int>();
        int n = (int)Math.Ceiling(len / cell);
        for (int k = 0; k < n; k++)
        {
            Pt p = a + dir * (len * k / n), q = a + dir * (len * (k + 1) / n); var bb = Box.Of(new[] { p, q });
            if (!bb.Hits(Bounds)) continue;
            for (int y = Cy(bb.Y0); y <= Cy(bb.Y1); y++) for (int x = Cx(bb.X0); x <= Cx(bb.X1); x++)
                    if (grid[y * gw + x] is { } l) foreach (var i in l) if (seen.Add(i)) Clip(i, a, dir, len, r);
        }
        r.Sort((p, q) => p.X0 != q.X0 ? p.X0.CompareTo(q.X0) : p.X1.CompareTo(q.X1));
        // drop pieces repeated when the line runs along a shared triangle edge
        var o = new List<Seg>(); double reach = double.MinValue;
        foreach (var s in r) if (s.X1 > reach + 1e-9) { o.Add(s); reach = s.X1; }
        return o;
    }

    void Clip(int i, Pt o, Pt dir, double len, List<Seg> r)
    {
        double t0 = 0, t1 = len; Span<Pt3> p = stackalloc[] { V[T[i]], V[T[i + 1]], V[T[i + 2]] };
        for (int k = 0; k < 3; k++)
        {
            Pt a = p[k].P(), e = p[(k + 1) % 3].P() - a; double s = e.Cross(o - a), d = e.Cross(dir), el = e.Len();
            if (Math.Abs(d) < 1e-12 * el) { if (s < -1e-9 * el) return; continue; }
            var t = -s / d; if (d > 0) t0 = Math.Max(t0, t); else t1 = Math.Min(t1, t);
        }
        if (t1 - t0 < 1e-9) return;
        Pt3 A = p[0]; Pt u = p[1].P() - A.P(), w = p[2].P() - A.P(); double den = u.Cross(w), dz1 = p[1].Z - A.Z, dz2 = p[2].Z - A.Z;
        double Z(double t) { var d = o + dir * t - A.P(); return A.Z + (dz1 * d.Cross(w) + dz2 * u.Cross(d)) / den; }
        r.Add(new(t0, Z(t0), t1, Z(t1)));
    }

    public List<Contour> Contours(double step)
    {
        if (!(step > 0)) throw new ArgumentException("Contour interval must be positive.");
        double z0 = V.Min(p => p.Z), z1 = V.Max(p => p.Z);
        if ((z1 - z0) / step > 5000) throw new ArgumentException("Contour interval is too small for this surface.");
        var lev = new SortedDictionary<long, List<((int, int) a, (int, int) b)>>();
        for (int i = 0; i < T.Length; i += 3)
        {
            int a = T[i], b = T[i + 1], c = T[i + 2]; double za = V[a].Z, zb = V[b].Z, zc = V[c].Z;
            for (var k = (long)Math.Floor(Math.Min(za, Math.Min(zb, zc)) / step); k * step <= Math.Max(za, Math.Max(zb, zc)); k++)
            {
                double z = k * step; bool A = za >= z, B = zb >= z, C = zc >= z; if (A == B && B == C) continue;
                Span<(int, int)> e = new (int, int)[2]; int m = 0;
                if (A != B) e[m++] = Key(a, b); if (B != C) e[m++] = Key(b, c); if (C != A) e[m++] = Key(c, a);
                if (!lev.TryGetValue(k, out var l)) lev[k] = l = new(); l.Add((e[0], e[1]));
            }
        }
        var res = new List<Contour>();
        foreach (var (k, segs) in lev)
        {
            double z = k * step; var at = new Dictionary<(int, int), (int s1, int s2)>();
            for (int i = 0; i < segs.Count; i++) foreach (var e in new[] { segs[i].a, segs[i].b })
                    at[e] = at.TryGetValue(e, out var o) ? (o.s1, i) : (i, -1);
            Pt P((int, int) e) { Pt3 a = V[e.Item1], b = V[e.Item2]; return a.P() + (b.P() - a.P()) * ((z - a.Z) / (b.Z - a.Z)); }
            var used = new bool[segs.Count];
            void Trace((int, int) start, int seg, bool closed)
            {
                var path = new List<Pt> { P(start) }; var e = start;
                while (seg >= 0 && !used[seg])
                {
                    used[seg] = true; e = segs[seg].a == e ? segs[seg].b : segs[seg].a;
                    var p = P(e); if (p.Dist(path[^1]) > 1e-6) path.Add(p);
                    var (s1, s2) = at[e]; seg = s1 == seg ? s2 : s1;
                }
                if (path.Count > 1) res.Add(new(z, path, closed));
            }
            foreach (var (e, s) in at) if (s.s2 < 0 && !used[s.s1]) Trace(e, s.s1, false);
            for (int i = 0; i < segs.Count; i++) if (!used[i]) Trace(segs[i].a, i, true);
        }
        return res;
    }

    public SurfaceStats Stats()
    {
        double a2 = 0, a3 = 0;
        for (int i = 0; i < T.Length; i += 3)
        {
            Pt3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]];
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
            double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
            a2 += Math.Abs(nz) / 2; a3 += Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
        }
        return new(V.Length, T.Length / 3, V.Min(p => p.Z), V.Max(p => p.Z), a2, a3);
    }

    /// <summary>Exact volumes between the surface and a horizontal plane.</summary>
    public (double Cut, double Fill) VolumeToLevel(double level)
    {
        double cut = 0, fill = 0;
        for (int i = 0; i < T.Length; i += 3)
        {
            Pt3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]];
            double A = Math.Abs((b.P() - a.P()).Cross(c.P() - a.P())) / 2; Prism(A, a.Z - level, b.Z - level, c.Z - level, ref cut, ref fill);
        }
        return (cut, fill);
    }
    /// <summary>Volume above and below zero of a triangle of plan area A with heights x, y, z.</summary>
    public static void Prism(double A, double x, double y, double z, ref double cut, ref double fill)
    {
            double net = A * (x + y + z) / 3;
            if (x >= 0 && y >= 0 && z >= 0) { cut += net; return; }
            if (x <= 0 && y <= 0 && z <= 0) { fill -= net; return; }
            // rotate so x is the vertex alone on its side
            if (y > 0 != x > 0 && y > 0 != z > 0) (x, y, z) = (y, z, x); else if (z > 0 != x > 0 && z > 0 != y > 0) (x, y, z) = (z, x, y);
            double part = A * x * x / ((x - y) * (x - z)) * x / 3;
            if (part > 0) { cut += part; fill -= net - part; } else { fill -= part; cut += net - part; }
    }
}
