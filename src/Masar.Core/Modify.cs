namespace Masar.Core;

public static class Modify
{
    static List<double> Hits(IReadOnlyList<Pt> path, IEnumerable<Entity> others)
    {
        var r = new List<double>(); double s = 0;
        var box = Box.Of(path); var near = others.Where(o => o.Bounds().Hits(box)).Select(o => o.Path(0.0005)).ToList();
        for (int i = 0; i + 1 < path.Count; i++)
        {
            foreach (var o in near) for (int j = 0; j + 1 < o.Count; j++) if (Geo.Intersect(path[i], path[i + 1], o[j], o[j + 1]) is { } x) r.Add(s + x.Dist(path[i]));
            s += path[i].Dist(path[i + 1]);
        }
        r.Sort(); return r;
    }
    internal static double Along(IReadOnlyList<Pt> path, Pt p)
    {
        double s = 0, best = double.MaxValue, at = 0;
        for (int i = 0; i + 1 < path.Count; i++) { var q = Geo.Closest(p, path[i], path[i + 1]); if (q.Dist(p) < best) { best = q.Dist(p); at = s + q.Dist(path[i]); } s += path[i].Dist(path[i + 1]); }
        return at;
    }
    static Vtx[] Verts(Entity e) => e is LineEnt l ? new[] { l.A, l.B } : ((PolyEnt)e).V;
    internal static Entity? Piece(Entity e, Vtx[] v, double a, double b)
    {
        if (b - a < 1e-6) return null; var o = new List<Vtx>(); var soft = (e as PolyEnt)?.Soft; var keep = new List<int>(); double s = 0;
        for (int i = 0; i + 1 < v.Length; i++)
        {
            double L = v[i].P().Dist(v[i + 1].P()), e1 = s + L; if (L == 0) continue;
            Vtx At(double d) { var t = (d - s) / L; return Vtx.Of(v[i].P() + (v[i + 1].P() - v[i].P()) * t, v[i].Z + (v[i + 1].Z - v[i].Z) * t); }
            if (e1 > a && s < b) { if (o.Count == 0) o.Add(At(Math.Max(a, s))); if (soft != null && e1 < b && Array.BinarySearch(soft, i + 1) >= 0) keep.Add(o.Count); o.Add(At(Math.Min(b, e1))); }
            s = e1;
        }
        return o.Count < 2 ? null : e is LineEnt ln ? ln with { A = o[0], B = o[^1] } : (PolyEnt)e with { V = o.ToArray(), Soft = keep.Count > 0 ? keep.ToArray() : null };
    }

    /// <summary>Removes the picked part of a line or open polyline up to the nearest crossings. Null = nothing to trim.</summary>
    public static List<Entity>? Trim(Entity e, Pt pick, IEnumerable<Entity> others)
    {
        if (e is CircleEnt or ArcEnt)
        {
            var (c, r) = e is ArcEnt q ? (q.C.P(), q.R) : (((CircleEnt)e).C.P(), ((CircleEnt)e).R); double from = e is ArcEnt q1 ? q1.Start : 0, at0 = Geo.Norm((pick - c).Angle() - from), end = e is ArcEnt q2 ? q2.Sweep : 2 * Math.PI; var me = Curves.Of(e); var b0 = e.Bounds(); Pt On(double t) => c + Pt.Polar(from + t, r);
            var x = others.Where(o => o.Bounds().Hits(b0)).SelectMany(Curves.Of).SelectMany(o => me.SelectMany(m => Curves.Cross(m, o))).Select(v => Geo.Norm((v.P() - c).Angle() - from)).Where(t => e is CircleEnt || t * r > 1e-6 && (end - t) * r > 1e-6 && t < end).OrderBy(t => t).ToList(); if (x.Count == 0) return null;
            if (e is ArcEnt) return Shapes.Break(e, On(x.LastOrDefault(t => t <= at0, 0)), On(x.FirstOrDefault(t => t > at0, end))); if ((x[^1] - x[0]) * r < 1e-6) return null; return Shapes.Break(e, On(x.LastOrDefault(t => t <= at0, x[^1])), On(x.FirstOrDefault(t => t > at0, x[0])));
        }
        if (e is PolyEnt { Closed: true })
        {
            var p0 = e.Path(0); var x = Hits(p0, others); if (x.Count < 2 || x[^1] - x[0] < 1e-6) return null; var a0 = Along(p0, pick); Pt On(double t) { for (int i = 0; i + 1 < p0.Count; i++) { var l = p0[i].Dist(p0[i + 1]); if (t <= l && l > 0) return p0[i] + (p0[i + 1] - p0[i]) * (t / l); t -= l; } return p0[^1]; }
            return Shapes.Break(e, On(x.LastOrDefault(t => t <= a0, x[^1])), On(x.FirstOrDefault(t => t > a0, x[0])));
        }
        if (e is not LineEnt && e is not PolyEnt) return null;
        var path = e.Path(0); double len = path.Zip(path.Skip(1)).Sum(p => p.First.Dist(p.Second)), at = Along(path, pick);
        var h = Hits(path, others).Where(x => x > 1e-6 && x < len - 1e-6).ToList(); if (h.Count == 0) return null;
        double lo = h.LastOrDefault(x => x <= at, 0), hi = h.FirstOrDefault(x => x > at, len); var v = Verts(e);
        return new[] { Piece(e, v, 0, lo), Piece(e, v, hi, len) }.OfType<Entity>().ToList();
    }

    /// <summary>Extends the end nearest the pick to the first object ahead.</summary>
    public static Entity? Extend(Entity e, Pt pick, IEnumerable<Entity> others)
    {
        if (e is not LineEnt && e is not PolyEnt { Closed: false }) return null;
        var v = (Vtx[])Verts(e).Clone(); bool first = pick.Dist(v[0].P()) < pick.Dist(v[^1].P()); Pt a = first ? v[0].P() : v[^1].P(), b = first ? v[1].P() : v[^2].P();
        if (a.Dist(b) == 0) return null; var d = (a - b) * (1 / a.Dist(b)); double best = double.MaxValue;
        foreach (var o in others) { var p = o.Path(0.0005); for (int i = 0; i + 1 < p.Count; i++) if (Geo.Intersect(a, a + d * 1e6, p[i], p[i + 1]) is { } x) { var t = x.Dist(a); if (t > 1e-6 && t < best) best = t; } }
        if (best == double.MaxValue) return null; var n = Vtx.Of(a + d * best, first ? v[0].Z : v[^1].Z); if (first) v[0] = n; else v[^1] = n;
        return e is LineEnt l ? l with { A = v[0], B = v[1] } : (PolyEnt)e with { V = v };
    }
}
