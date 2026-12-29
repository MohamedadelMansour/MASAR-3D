using System.Text.Json.Serialization;
namespace Masar.Core;

public enum EditKind { AddPoint, DeletePoint, MovePoint, DeleteLine, SwapLine, Raise, Paste }
/// <summary>One manual change of a surface, found again by position each time the surface is built. P, Q: point and its new place, or the ends of a triangle side; Raise uses Q.Z.</summary>
public sealed record SurfaceEdit(EditKind Kind, Pt3 P, Pt3 Q = default) { public MeshData? Mesh { get; init; } public string? Name { get; init; } }
/// <summary>What a surface that is not the current one is built from, so it can be made current again.</summary>
public sealed record SurfaceDef(string? Group, double MaxEdge, MeshData? Imported, SurfaceEdit[] Edits, string? Lines);
/// <summary>Points whose description matches go to this layer.</summary>
public sealed record DescKey(string Pattern, string Layer, string Color = "#FFFFFF");

/// <summary>Calculations on triangulated surfaces.</summary>
public static class Terrain
{
    const double Same = 1e-3;
    /// <summary>Editable copy of a mesh.</summary>
    sealed class Tin
    {
        public readonly List<Pt3> V; public readonly List<(int A, int B, int C)> T;
        public Tin(MeshData m) { V = m.V.ToList(); T = new(); for (int i = 0; i < m.T.Length; i += 3) Add(m.T[i], m.T[i + 1], m.T[i + 2]); }
        double Turn(int a, int b, int c) => (V[b].P() - V[a].P()).Cross(V[c].P() - V[a].P());
        void Add(int a, int b, int c) { var k = Turn(a, b, c); if (Math.Abs(k) > 1e-12) T.Add(k > 0 ? (a, b, c) : (a, c, b)); }
        public MeshData Mesh()
        {
            var id = new Dictionary<int, int>(); var v = new List<Pt3>(); var t = new List<int>(); foreach (var (a, b, c) in T) foreach (var i in new[] { a, b, c }) { if (!id.TryGetValue(i, out var k)) { id[i] = k = v.Count; v.Add(V[i]); } t.Add(k); } return new(v.ToArray(), t.ToArray());
        }
        int Find(Pt3 p) { int best = -1; double d = Same; foreach (var i in T.SelectMany(t => new[] { t.A, t.B, t.C })) { var e = V[i].P().Dist(p.P()); if (e < d) { d = e; best = i; } } return best; }
        static bool Has((int A, int B, int C) t, int i) => t.A == i || t.B == i || t.C == i;
        static int Other((int A, int B, int C) t, int a, int b) => t.A != a && t.A != b ? t.A : t.B != a && t.B != b ? t.B : t.C;
        public bool Insert(Pt3 p)
        {
            if (Find(p) is >= 0 and var same) { V[same] = V[same] with { Z = p.Z }; return true; } var q = p.P();
            var hit = T.Where(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) }.All(e => (V[e.Item2].P() - V[e.Item1].P()).Cross(q - V[e.Item1].P()) >= -1e-9 * V[e.Item1].P().Dist(V[e.Item2].P()))).ToList(); if (hit.Count == 0) return false;
            int n = V.Count; V.Add(p); foreach (var t in hit) { T.Remove(t); foreach (var (a, b) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) }) if (Geo.SegDist(q, V[a].P(), V[b].P()) > 1e-6) Add(a, b, n); } return true;
        }
        public bool Delete(Pt3 p)
        {
            int v = Find(p); if (v < 0) return false; var star = T.Where(t => Has(t, v)).ToList(); var next = new Dictionary<int, int>(); foreach (var t in star) { var (a, b) = t.A == v ? (t.B, t.C) : t.B == v ? (t.C, t.A) : (t.A, t.B); if (!next.TryAdd(a, b)) return false; }
            int first = next.Keys.FirstOrDefault(k => !next.ContainsValue(k), -1); bool closed = first < 0; if (closed) first = next.Keys.First(); var ring = new List<int> { first }; while (next.TryGetValue(ring[^1], out var n) && n != first) ring.Add(n); if (ring.Count != next.Count + (closed ? 0 : 1)) return false;
            T.RemoveAll(t => Has(t, v)); var at = V[v].P();
            // the hole is closed with the roundest triangle first; at the rim nothing may reach beyond the old edge
            while (ring.Count > 2)
            {
                int best = -1; double size = double.MaxValue, m = ring.Count; for (int i = closed ? 0 : 1; i < ring.Count - (closed ? 0 : 1); i++)
                {
                    int a = ring[(i - 1 + ring.Count) % ring.Count], b = ring[i], c = ring[(i + 1) % ring.Count]; var k = Turn(a, b, c); if (k <= 1e-9) continue; bool In(Pt x) => (V[b].P() - V[a].P()).Cross(x - V[a].P()) > 1e-9 && (V[c].P() - V[b].P()).Cross(x - V[b].P()) > 1e-9 && (V[a].P() - V[c].P()).Cross(x - V[c].P()) > 1e-9;
                    if (ring.Any(x => x != a && x != b && x != c && In(V[x].P())) || !closed && In(at)) continue; var r = V[a].P().Dist(V[b].P()) * V[b].P().Dist(V[c].P()) * V[c].P().Dist(V[a].P()) / k; if (r < size) { size = r; best = i; }
                }
                if (best < 0) break; Add(ring[(best - 1 + ring.Count) % ring.Count], ring[best], ring[(best + 1) % ring.Count]); ring.RemoveAt(best);
            }
            return true;
        }
        public bool Cut(Pt3 p, Pt3 q) { int a = Find(p), b = Find(q); return a >= 0 && b >= 0 && a != b && T.RemoveAll(t => Has(t, a) && Has(t, b)) > 0; }
        public bool Swap(Pt3 p, Pt3 q)
        {
            int a = Find(p), b = Find(q); if (a < 0 || b < 0 || a == b) return false; var s = T.Where(t => Has(t, a) && Has(t, b)).ToList(); if (s.Count != 2) return false; int c = Other(s[0], a, b), d = Other(s[1], a, b);
            if (Turn(c, d, a) * Turn(c, d, b) >= -1e-12) return false; T.RemoveAll(s.Contains); Add(c, d, a); Add(c, d, b); return true;
        }
        public bool Apply(SurfaceEdit e)
        {
            switch (e.Kind)
            {
                case EditKind.AddPoint: return Insert(e.P); case EditKind.DeletePoint: return Delete(e.P); case EditKind.DeleteLine: return Cut(e.P, e.Q); case EditKind.SwapLine: return Swap(e.P, e.Q);
                case EditKind.MovePoint: { var i = Find(e.P); if (i < 0) return false; if (e.P.P().Dist(e.Q.P()) < Same) { V[i] = V[i] with { Z = e.Q.Z }; return true; } return Delete(e.P) && Insert(e.Q); }
                case EditKind.Raise: for (int i = 0; i < V.Count; i++) V[i] = V[i] with { Z = V[i].Z + e.Q.Z }; return true; default: return false;
            }
        }
    }
    /// <summary>Applies the changes in order. Returns how many no longer fit, for example because their point is gone.</summary>
    public static (MeshData Mesh, int Lost) Edit(MeshData m, IEnumerable<SurfaceEdit> edits)
    {
        int lost = 0; Tin? t = null; foreach (var e in edits) { if (e.Kind == EditKind.Paste) { if (t != null) { m = t.Mesh(); t = null; } if (e.Mesh == null) lost++; else m = Paste(m, e.Mesh); continue; } t ??= new(m); if (!t.Apply(e)) lost++; }
        if (t != null) m = t.Mesh(); if (m.T.Length == 0) throw new InvalidDataException("The edits leave no triangles in the surface."); return (m, lost);
    }

    static IEnumerable<(int A, int B)> Sides(int[] t) { for (int i = 0; i < t.Length; i++) { int a = t[i], b = t[i % 3 == 2 ? i - 2 : i + 1]; yield return a < b ? (a, b) : (b, a); } }
    /// <summary>Puts one surface into another: inside the pasted one only it counts, around it the other is fitted to its rim.</summary>
    public static MeshData Paste(MeshData into, MeshData from)
    {
        var a = new Surface(into.V, into.T); var b = new Surface(from.V, from.T); var v = new List<Pt3>(); var ids = new Dictionary<(long, long), int>(); int Id(Pt3 p) { var k = ((long)Math.Round((p.X - b.Bounds.X0) / Same), (long)Math.Round((p.Y - b.Bounds.Y0) / Same)); if (!ids.TryGetValue(k, out var i)) { ids[k] = i = v.Count; v.Add(p); } return i; }
        var fb = b.V.Select(Id).ToArray(); int n = v.Count; var rim = Sides(b.T).GroupBy(x => x).Where(g => g.Count() == 1).Select(g => (P: b.V[g.Key.A].P(), Q: b.V[g.Key.B].P())).ToList(); bool OnRim(Pt p) => b.Bounds.Grow(Same).Has(p) && rim.Any(r => Geo.SegDist(p, r.P, r.Q) < Same); var fa = a.V.Select(p => b.Find(p.P()) >= 0 || OnRim(p.P()) ? ids.GetValueOrDefault(((long)Math.Round((p.X - b.Bounds.X0) / Same), (long)Math.Round((p.Y - b.Bounds.Y0) / Same)), -1) : Id(p)).ToArray();
        var edges = Sides(b.T).Distinct().Select(e => (fb[e.A], fb[e.B])).Where(e => e.Item1 != e.Item2).ToList();
        foreach (var (i, j) in Sides(a.T).Distinct())
        {
            if (fa[i] < 0 || fa[j] < 0 || fa[i] == fa[j]) continue; Pt p = a.V[i].P(), q = a.V[j].P(); if (Box.Of(new[] { p, q }).Hits(b.Bounds) && (b.Find((p + q) * .5) >= 0 || rim.Any(r => Geo.Intersect(p, q, r.P, r.Q) is { } x && x.Dist(p) > Same && x.Dist(q) > Same || Geo.SegDist(r.P, p, q) < Same && r.P.Dist(p) > Same && r.P.Dist(q) > Same))) continue; edges.Add((fa[i], fa[j]));
        }
        var t = Triangulator.Run(v.Select(p => p.P()).ToList(), edges, out _); var r2 = new List<int>(); for (int i = 0; i < t.Length; i += 3) { var c = (v[t[i]].P() + v[t[i + 1]].P() + v[t[i + 2]].P()) * (1 / 3.0); if (b.Find(c) >= 0 || a.Find(c) >= 0) r2.AddRange(new[] { t[i], t[i + 1], t[i + 2] }); } return new(v.ToArray(), r2.ToArray());
    }

    /// <summary>Pieces common to a triangle of each surface; together they cover exactly the shared area.</summary>
    static IEnumerable<(Pt[] Poly, int A, int B)> Overlay(Surface a, Surface b)
    {
        var o = new Pt(a.Bounds.X0, a.Bounds.Y0); Pt[] Tri(Surface s, int i) { Pt p = s.V[s.T[i]].P() - o, q = s.V[s.T[i + 1]].P() - o, r = s.V[s.T[i + 2]].P() - o; return (q - p).Cross(r - p) >= 0 ? new[] { p, q, r } : new[] { p, r, q }; }
        var kb = new (Pt[] T, Box B)[b.T.Length / 3]; for (int i = 0; i < kb.Length; i++) { var q = Tri(b, 3 * i); kb[i] = (q, Box.Of(q)); } // most triangles of a cell do not touch
        for (int i = 0; i < a.T.Length; i += 3)
        {
            var t = Tri(a, i); var bt = Box.Of(t); foreach (var j in b.Near(Box.Of(t.Select(p => p + o))))
            {
                var (k, kx) = kb[j / 3]; if (!kx.Hits(bt)) continue; var poly = t.ToList(); for (int e = 0; e < 3 && poly.Count > 2; e++)
                {
                    Pt s = k[e], d = k[(e + 1) % 3] - s; var L = d.Len(); if (L == 0) { poly.Clear(); break; } d *= 1 / L; var h = poly.Select(p => d.Cross(p - s)).ToArray(); var n = new List<Pt>(); for (int x = 0; x < poly.Count; x++) { int y = (x + 1) % poly.Count; bool u = h[x] >= -1e-9, w = h[y] >= -1e-9; if (u) n.Add(poly[x]); if (u != w && Math.Abs(h[x]) > 1e-9 && Math.Abs(h[y]) > 1e-9) n.Add(poly[x] + (poly[y] - poly[x]) * (h[x] / (h[x] - h[y]))); } poly = n;
                }
                if (poly.Count > 2 && Geo.Area(poly) > 1e-10) yield return (poly.Select(p => p + o).ToArray(), i, j);
            }
        }
    }
    static MeshData FromPieces(IEnumerable<(Pt[] Poly, int A, int B)> pieces, Func<int, int, Pt, double> z)
    {
        const double cell = 1e-4; var grid = new Dictionary<(long, long), int>(); var v = new List<Pt3>(); var t = new List<int>(); Pt? o = null;
        int Id(Pt p, double h)
        {
            o ??= p; double x = (p.X - o.Value.X) / cell, y = (p.Y - o.Value.Y) / cell; long i = (long)Math.Floor(x), j = (long)Math.Floor(y); for (long a = i - 1; a <= i + 1; a++) for (long b = j - 1; b <= j + 1; b++) if (grid.TryGetValue((a, b), out var k) && v[k].P().Dist(p) < cell / 2) return k; grid[(i, j)] = v.Count; v.Add(new(p.X, p.Y, h)); return v.Count - 1;
        }
        foreach (var (poly, a, b) in pieces) { var id = poly.Select(p => Id(p, z(a, b, p))).ToArray(); for (int i = 1; i + 1 < id.Length; i++) if (id[0] != id[i] && id[i] != id[i + 1] && id[0] != id[i + 1] && Math.Abs((v[id[i]].P() - v[id[0]].P()).Cross(v[id[i + 1]].P() - v[id[0]].P())) > 1e-12) t.AddRange(new[] { id[0], id[i], id[i + 1] }); }
        return new(v.ToArray(), t.ToArray());
    }

    public sealed record Volumes(double Cut, double Fill, double Area, Lazy<MeshData> Mesh)
    {
        public double Net => Fill - Cut;
        /// <summary>The difference as a surface; only made when somebody asks for it.</summary>
        public MeshData Diff => Mesh.Value;
    }
    /// <summary>Volumes needed to go from the existing to the design surface, over the area they share (and inside the outline). Exact for the triangles as they are.</summary>
    public static Volumes Between(Surface existing, Surface design, IReadOnlyList<Pt>? inside = null)
    {
        if (inside != null) { var c = Crop(existing, inside, true); existing = new(c.V, c.T); } double cut = 0, fill = 0, area = 0; var all = Overlay(existing, design).ToList(); if (all.Count == 0) throw new InvalidDataException("The two surfaces do not overlap there."); double D(int a, int b, Pt p) => design.PlaneZ(b, p) - existing.PlaneZ(a, p);
        foreach (var (p, a, b) in all) for (int i = 1; i + 1 < p.Length; i++) { var A = Math.Abs((p[i] - p[0]).Cross(p[i + 1] - p[0])) / 2; area += A; Surface.Prism(A, D(a, b, p[0]), D(a, b, p[i]), D(a, b, p[i + 1]), ref fill, ref cut); }
        return new(cut, fill, area, new(() => FromPieces(all, D)));
    }
    /// <summary>The part of a surface inside (or outside) a closed outline, cut exactly along it.</summary>
    public static MeshData Crop(Surface s, IReadOnlyList<Pt> outline, bool inside)
    {
        var o = new List<Pt>(); foreach (var p in outline) if (o.Count == 0 || o[^1].Dist(p) > Same) o.Add(p); if (o.Count > 1 && o[0].Dist(o[^1]) <= Same) o.RemoveAt(o.Count - 1); if (o.Count < 3 || Geo.Area(o) < 1e-6) throw new InvalidDataException("The outline has no area."); int n = o.Count;
        for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++) if ((i > 0 || j < n - 1) && Geo.Intersect(o[i], o[i + 1], o[j], o[(j + 1) % n]) != null) throw new InvalidDataException("The outline crosses itself.");
        var b = s.Bounds.Add(Box.Of(o)); b = b.Grow(1 + .1 * Math.Max(b.X1 - b.X0, b.Y1 - b.Y0)); var v = o.Concat(Area.Rect(new(b.X0, b.Y0), new(b.X1, b.Y1))).ToList(); var t = Triangulator.Run(v, Enumerable.Range(0, n).Select(i => (i, (i + 1) % n)), out _);
        var k = new List<int>(); for (int i = 0; i < t.Length; i += 3) if (Geo.Inside((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) * (1 / 3.0), o) == inside) k.AddRange(new[] { t[i], t[i + 1], t[i + 2] });
        var m = k.Count == 0 ? new(Array.Empty<Pt3>(), Array.Empty<int>()) : FromPieces(Overlay(s, new Surface(v.Select(p => new Pt3(p.X, p.Y, 0)).ToArray(), k.ToArray())), (a, _, p) => s.PlaneZ(a, p)); if (m.T.Length == 0) throw new InvalidDataException("Nothing of the surface is left by that outline."); return m;
    }

    /// <summary>Surface divided by elevation (cut exactly along the limits) or by slope in percent (whole triangles). Band i lies between limits i and i + 1.</summary>
    public static List<(Pt[] Poly, int Band)> Bands(Surface s, IReadOnlyList<double> lim, bool slope)
    {
        var r = new List<(Pt[], int)>(); int n = lim.Count - 1; for (int i = 0; i < s.T.Length; i += 3)
        {
            Pt3[] t = { s.V[s.T[i]], s.V[s.T[i + 1]], s.V[s.T[i + 2]] }; if (slope) { var g = s.Gradient(i).Len() * 100; int b = 0; while (b < n - 1 && g >= lim[b + 1]) b++; r.Add((t.Select(p => p.P()).ToArray(), b)); continue; }
            double lo = t.Min(p => p.Z), hi = t.Max(p => p.Z); for (int b = 0; b < n; b++)
            {
                double z0 = b == 0 ? double.MinValue : lim[b], z1 = b == n - 1 ? double.MaxValue : lim[b + 1]; if (hi < z0 || lo > z1 || lo == hi && (lo < z0 || lo >= z1)) continue; if (lo >= z0 && hi <= z1) { r.Add((t.Select(p => p.P()).ToArray(), b)); break; } var poly = Cut(Cut(t.ToList(), z0, 1), z1, -1); if (poly.Count > 2) r.Add((poly.Select(p => p.P()).ToArray(), b));
            }
        }
        return r;
        static List<Pt3> Cut(List<Pt3> p, double z, int sign) { if (Math.Abs(z) == double.MaxValue) return p; var o = new List<Pt3>(); for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; double u = (a.Z - z) * sign, w = (b.Z - z) * sign; if (u >= 0) o.Add(a); if (u > 0 && w < 0 || u < 0 && w > 0) { var k = u / (u - w); o.Add(new(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k, z)); } } return o; }
    }
    /// <summary>Way of water from a point: steepest descent until a low point, a flat area or the edge.</summary>
    public static (List<Pt3> Path, string End) WaterDrop(Surface s, Pt from) => Falls(s)(from);
    /// <summary>The same for many drops on one surface; may be used from several threads.</summary>
    public static Func<Pt, (List<Pt3> Path, string End)> Falls(Surface s)
    {
        var by = new Dictionary<(int, int), List<int>>(); var at = new Dictionary<int, List<int>>(); (int, int) K(int a, int b) => a < b ? (a, b) : (b, a);
        for (int i = 0; i < s.T.Length; i += 3) for (int j = 0; j < 3; j++) { var k = K(s.T[i + j], s.T[i + (j + 1) % 3]); if (!by.TryGetValue(k, out var l)) by[k] = l = new(2); l.Add(i); if (!at.TryGetValue(s.T[i + j], out var m)) at[s.T[i + j]] = m = new(); m.Add(i); }
        return from =>
        {
        int t = s.Find(from); if (t < 0) throw new InvalidDataException("That point is outside the surface.");
        var path = new List<Pt3> { new(from.X, from.Y, s.PlaneZ(t, from)) }; var p = from; int vertex = -1; void Go(Pt q, double z) { p = q; if (path[^1].P().Dist(q) > 1e-6) path.Add(new(q.X, q.Y, z)); }
        for (int step = 0; step < 200000; step++)
        {
            if (vertex >= 0)
            {
                var o = s.V[vertex]; double best = 1e-9; int to = -1, tri = -1;
                foreach (var i in at[vertex])
                {
                    int j = Array.IndexOf(s.T, vertex, i, 3) - i; int a = s.T[i + (j + 1) % 3], b = s.T[i + (j + 2) % 3]; foreach (var e in new[] { a, b }) { var L = s.V[e].P().Dist(o.P()); if (L > 0 && (o.Z - s.V[e].Z) / L is var q && q > best) { best = q; to = e; tri = -1; } }
                    var g = s.Gradient(i) * -1; Pt u = s.V[a].P() - o.P(), w = s.V[b].P() - o.P(); var c = u.Cross(w); if (u.Cross(g) * c > 0 && g.Cross(w) * c > 0 && g.Len() > best) { best = g.Len(); tri = i; to = -1; }
                }
                if (tri >= 0) { t = tri; vertex = -1; } else if (to >= 0) { vertex = to; Go(s.V[to].P(), s.V[to].Z); continue; } else return (path, "low point");
            }
            var d = s.Gradient(t) * -1; if (d.Len() < 1e-9) return (path, "flat area"); d *= 1 / d.Len(); double run = double.MaxValue; int ea = -1, eb = -1; var mid = (s.V[s.T[t]].P() + s.V[s.T[t + 1]].P() + s.V[s.T[t + 2]].P()) * (1 / 3.0);
            for (int j = 0; j < 3; j++) { int a = s.T[t + j], b = s.T[t + (j + 1) % 3]; Pt A = s.V[a].P(), n = s.V[b].P() - A; n = new(n.Y, -n.X); if ((mid - A).Dot(n) > 0) n *= -1; n *= 1 / n.Len(); var v = d.Dot(n); if (v <= 1e-9) continue; var r = Math.Max(0, (A - p).Dot(n) / v); if (r < run) { run = r; ea = a; eb = b; } }
            if (ea < 0) return (path, "low point"); var x = p + d * run; if (x.Dist(s.V[ea].P()) < 1e-6) { vertex = ea; Go(s.V[ea].P(), s.V[ea].Z); continue; } if (x.Dist(s.V[eb].P()) < 1e-6) { vertex = eb; Go(s.V[eb].P(), s.V[eb].Z); continue; } Go(x, s.PlaneZ(t, x));
            var nb = by[K(ea, eb)].FirstOrDefault(i => i != t, -1); if (nb < 0) return (path, "edge of the surface"); { Pt A = s.V[ea].P(), n = s.V[eb].P() - A; int f = s.T[nb] != ea && s.T[nb] != eb ? s.T[nb] : s.T[nb + 1] != ea && s.T[nb + 1] != eb ? s.T[nb + 1] : s.T[nb + 2]; var g = s.Gradient(nb) * -1; if (n.Cross(g) * n.Cross(s.V[f].P() - A) > 1e-12) { t = nb; continue; } }
            // both sides slope to this line: the water follows it down
            if (Math.Abs(s.V[ea].Z - s.V[eb].Z) < 1e-9) return (path, "flat valley"); vertex = s.V[ea].Z < s.V[eb].Z ? ea : eb; Go(s.V[vertex].P(), s.V[vertex].Z);
        }
        return (path, "too many steps");
        };
    }

    /// <summary>Places where breaklines cross at different levels, with both levels.</summary>
    public static List<(Pt P, double Z1, double Z2)> Crossings(IEnumerable<PolyEnt> lines, double tol = .01)
    {
        var s = lines.SelectMany((p, id) => Enumerable.Range(0, p.V.Length - (p.Closed ? 0 : 1)).Select(i => (A: p.V[i], B: p.V[(i + 1) % p.V.Length], id))).Where(x => x.A.Z != null && x.B.Z != null).OrderBy(x => Math.Min(x.A.X, x.B.X)).ToList(); var r = new List<(Pt, double, double)>(); double Z(Vtx a, Vtx b, Pt x) => a.Z!.Value + (b.Z!.Value - a.Z.Value) * (a.P().Dist(b.P()) is var l && l > 0 ? x.Dist(a.P()) / l : 0);
        for (int i = 0; i < s.Count; i++) for (int j = i + 1; j < s.Count && Math.Min(s[j].A.X, s[j].B.X) <= Math.Max(s[i].A.X, s[i].B.X); j++) if (Geo.Intersect(s[i].A.P(), s[i].B.P(), s[j].A.P(), s[j].B.P()) is { } x) { double a = Z(s[i].A, s[i].B, x), b = Z(s[j].A, s[j].B, x); if (Math.Abs(a - b) > tol && r.All(q => q.Item1.Dist(x) > Same)) r.Add((x, a, b)); } return r;
    }

    /// <summary>Elevation grid in ESRI ASCII format (.asc). Large ones are thinned to about half a million points.</summary>
    public static (MeshData Mesh, int Step) Dem(string text)
    {
        var h = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); int at = 0; string? Word() { while (at < text.Length && char.IsWhiteSpace(text[at])) at++; if (at >= text.Length) return null; int s = at; while (at < text.Length && !char.IsWhiteSpace(text[at])) at++; return text[s..at]; } double Num(string? w) => double.TryParse(w, System.Globalization.NumberStyles.Float, Geo.Inv, out var v) ? v : throw new InvalidDataException("Not an ESRI ASCII grid (.asc) file.");
        while (true) { int was = at; var w = Word(); if (w == null || !char.IsLetter(w[0])) { at = was; break; } h[w] = Num(Word()); } if (!h.TryGetValue("ncols", out var nc) || !h.TryGetValue("nrows", out var nr) || !h.TryGetValue("cellsize", out var cs) || cs <= 0 || nc < 2 || nr < 2 || nc * nr > 4e8) throw new InvalidDataException("Not an ESRI ASCII grid (.asc) file."); int C = (int)nc, R = (int)nr;
        double x0 = h.TryGetValue("xllcenter", out var x) ? x : h.GetValueOrDefault("xllcorner") + cs / 2, y0 = h.TryGetValue("yllcenter", out var y) ? y : h.GetValueOrDefault("yllcorner") + cs / 2, no = h.GetValueOrDefault("NODATA_value", -9999); int k = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(nc * nr / 5e5))), W = (C - 1) / k + 1, H = (R - 1) / k + 1; var id = new int[W * H]; Array.Fill(id, -1); var v = new List<Pt3>(); var t = new List<int>();
        for (int r = 0; r < R; r++) for (int c = 0; c < C; c++) { var z = Num(Word()); if (r % k != 0 || c % k != 0 || z == no || !double.IsFinite(z)) continue; id[r / k * W + c / k] = v.Count; v.Add(new(x0 + c * cs, y0 + (R - 1 - r) * cs, z)); }
        for (int r = 0; r + 1 < H; r++) for (int c = 0; c + 1 < W; c++) { int a = id[r * W + c], b = id[r * W + c + 1], d = id[(r + 1) * W + c], e = id[(r + 1) * W + c + 1]; if (a >= 0 && d >= 0 && b >= 0) t.AddRange(new[] { a, d, b }); if (b >= 0 && d >= 0 && e >= 0) t.AddRange(new[] { b, d, e }); else if (a >= 0 && d >= 0 && e >= 0 && b < 0) t.AddRange(new[] { a, d, e }); else if (a >= 0 && b >= 0 && e >= 0 && d < 0) t.AddRange(new[] { a, e, b }); }
        if (t.Count == 0) throw new InvalidDataException("The grid has no elevations."); return (new(v.ToArray(), t.ToArray()), k);
    }
}
