namespace Masar.Core;

/// <summary>Exact geometry of drawing objects: straight pieces and true arcs, never flattened.</summary>
public static class Curves
{
    /// <summary>One piece; R = 0 is a straight line A-B, otherwise an arc about C from angle S over sweep W.</summary>
    public readonly record struct Piece(Pt A, Pt B, Pt C, double R, double S, double W, double? Za, double? Zb)
    {
        public double Len() => R == 0 ? A.Dist(B) : R * W;
        public Vtx At(double d)
        {
            var l = Len(); var t = l == 0 ? 0 : d / l; return Vtx.Of(R == 0 ? A + (B - A) * t : C + Pt.Polar(S + W * t, R), Za + (Zb - Za) * t);
        }
        public Box Box() => R == 0 ? Core.Box.Of(new[] { A, B }) : new(C.X - R, C.Y - R, C.X + R, C.Y + R);
        public bool On(Pt p, double tol)
        {
            if (R == 0) return Geo.SegDist(p, A, B) <= tol; if (Math.Abs(p.Dist(C) - R) > tol) return false;
            return Geo.Norm((p - C).Angle() - S) <= W || p.Dist(A) <= tol || p.Dist(B) <= tol;
        }
        public double? ZAt(Pt p)
        {
            if (Za is not { } a || Zb is not { } b || a == b) return Za; var l = Len(); return l == 0 ? a : a + (b - a) * Math.Clamp(R == 0 ? p.Dist(A) / l : Geo.Norm((p - C).Angle() - S) / W, 0, 1);
        }
    }
    public static List<Piece> Of(Entity e)
    {
        Piece L(Vtx a, Vtx b) => new(a.P(), b.P(), default, 0, 0, 0, a.Z, b.Z); Piece A(Vtx c, double r, double s, double w) => new(c.P() + Pt.Polar(s, r), c.P() + Pt.Polar(s + w, r), c.P(), r, s, w, c.Z, c.Z);
        return e switch
        {
            LineEnt l => new() { L(l.A, l.B) },
            PolyEnt p => Enumerable.Range(0, p.V.Length - (p.Closed ? 0 : 1)).Select(i => L(p.V[i], p.V[(i + 1) % p.V.Length])).ToList(),
            CircleEnt c => new() { A(c.C, c.R, 0, 2 * Math.PI) },
            ArcEnt a => new() { A(a.C, a.R, a.Start, a.Sweep) },
            Compound c => c.Parts().SelectMany(Of).ToList(),
            SplineEnt s => s.Path(.0005).Zip(s.Path(.0005).Skip(1)).Select(q => new Piece(q.First, q.Second, default, 0, 0, 0, null, null)).ToList(),
            _ => new()
        };
    }

    /// <summary>Direction of the object where it passes closest to p, in the order it was drawn; null when it has none.</summary>
    public static double? Along(Entity e, Pt p)
    {
        var s = Of(e).Where(q => q.Len() > 1e-9).ToList(); if (s.Count == 0) return null; var b = s.MinBy(q => Nearest(q, p).P().Dist(p)); return b.R == 0 ? (b.B - b.A).Angle() : (Nearest(b, p).P() - b.C).Angle() + Math.PI / 2;
    }

    const double Tol = 1e-6;
    static IEnumerable<Pt> Meet(Piece p, Piece q)
    {
        var r = new List<Pt>();
        if (p.R == 0 && q.R == 0)
        {
            if (Geo.Intersect(p.A, p.B, q.A, q.B, false) is { } x) r.Add(x);
            else foreach (var a in new[] { p.A, p.B }) if (a.Dist(q.A) <= Tol || a.Dist(q.B) <= Tol) r.Add(a); // in line, end to end
        }
        else if (p.R == 0 || q.R == 0)
        {
            var (l, c) = p.R == 0 ? (p, q) : (q, p); var d = l.B - l.A; var len = d.Len(); if (len == 0) return r; d *= 1 / len;
            var f = l.A + d * (c.C - l.A).Dot(d); var h = f.Dist(c.C); if (h > c.R + Tol) return r; var k = Math.Sqrt(Math.Max(0, c.R * c.R - h * h));
            if (Math.Abs(h - c.R) <= Tol) r.Add(f); else { r.Add(f - d * k); r.Add(f + d * k); }
        }
        else
        {
            var d = q.C - p.C; var len = d.Len(); if (len < Tol || len > p.R + q.R + Tol || len < Math.Abs(p.R - q.R) - Tol) return r;
            var a = (p.R * p.R - q.R * q.R + len * len) / (2 * len); var h = Math.Sqrt(Math.Max(0, p.R * p.R - a * a)); d *= 1 / len; var m = p.C + d * a; var n = new Pt(-d.Y, d.X);
            if (Math.Abs(len - p.R - q.R) <= Tol || Math.Abs(len - Math.Abs(p.R - q.R)) <= Tol) r.Add(m); else { r.Add(m + n * h); r.Add(m - n * h); }
        }
        return r.Where(x => p.On(x, Tol) && q.On(x, Tol));
    }

    public static IEnumerable<Vtx> Cross(Piece a, Piece b) => Meet(a, b).Select(x => { double? za = a.ZAt(x), zb = b.ZAt(x); return Vtx.Of(x, za is { } u && zb is { } v && Math.Abs(u - v) > 1e-3 ? null : za ?? zb); });

    // ---- object snaps on one piece ----
    /// <summary>The point of the piece closest to p.</summary>
    public static Vtx Nearest(Piece q, Pt p)
    {
        Pt f; if (q.R == 0) { var d = q.B - q.A; var l = d.Dot(d); f = l == 0 ? q.A : q.A + d * Math.Clamp((p - q.A).Dot(d) / l, 0, 1); }
        else { var d = p.Dist(q.C); f = d < 1e-9 ? q.A : q.C + (p - q.C) * (q.R / d); if (!q.On(f, 1e-9)) f = p.Dist(q.A) <= p.Dist(q.B) ? q.A : q.B; }
        return Vtx.Of(f, q.ZAt(f));
    }
    /// <summary>Where a line from o meets the piece at a right angle.</summary>
    public static IEnumerable<Vtx> Perp(Piece q, Pt o)
    {
        var f = new List<Pt>(); if (q.R == 0) { var d = q.B - q.A; if (d.Dot(d) > 0) f.Add(q.A + d * ((o - q.A).Dot(d) / d.Dot(d))); } else if (o.Dist(q.C) is > 1e-9 and var r) { var d = (o - q.C) * (q.R / r); f.Add(q.C + d); f.Add(q.C - d); }
        return f.Where(x => q.On(x, 1e-6)).Select(x => Vtx.Of(x, q.ZAt(x)));
    }
    /// <summary>Where a line from o touches the arc.</summary>
    public static IEnumerable<Vtx> Tangent(Piece q, Pt o)
    {
        var d = o.Dist(q.C); if (q.R == 0 || d <= q.R) yield break; double a = (o - q.C).Angle(), w = Math.Acos(q.R / d);
        foreach (var x in new[] { q.C + Pt.Polar(a + w, q.R), q.C + Pt.Polar(a - w, q.R) }) if (q.On(x, 1e-6)) yield return Vtx.Of(x, q.ZAt(x));
    }

    /// <summary>All crossings between different objects, each location once. Z is kept only when the objects agree on it.</summary>
    public static List<Vtx> Intersections(IEnumerable<Entity> ents, double merge = 1e-4)
    {
        var all = ents.SelectMany((e, i) => Of(e).Select(p => (Id: i, P: p, B: p.Box().Grow(Tol)))).OrderBy(x => x.B.X0).ToList(); var r = new List<Vtx>(); var open = new List<int>();
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i]; open.RemoveAll(k => all[k].B.X1 < a.B.X0);
            foreach (var k in open)
            {
                var b = all[k]; if (b.Id == a.Id || !a.B.Hits(b.B)) continue;
                r.AddRange(Cross(a.P, b.P));
            }
            open.Add(i);
        }
        return Merge(r, merge).OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
    }

    /// <summary>Drops points that repeat an earlier one within tol (plan and level), keeping the order.</summary>
    public static List<Vtx> Merge(IReadOnlyList<Vtx> p, double tol)
    {
        var grid = new Dictionary<(long, long), List<Vtx>>(); var r = new List<Vtx>(); var c = Math.Max(tol, 1e-9);
        foreach (var v in p)
        {
            long i = (long)Math.Floor(v.X / c), j = (long)Math.Floor(v.Y / c); bool dup = false;
            for (long a = i - 1; a <= i + 1 && !dup; a++) for (long b = j - 1; b <= j + 1 && !dup; b++) if (grid.TryGetValue((a, b), out var l)) dup = l.Any(q => q.P().Dist(v.P()) <= tol && (q.Z == null || v.Z == null || Math.Abs(q.Z.Value - v.Z.Value) <= tol));
            if (dup) continue; if (!grid.TryGetValue((i, j), out var cell)) grid[(i, j)] = cell = new(); cell.Add(v); r.Add(v);
        }
        return r;
    }

    public static List<Vtx> Vertices(Entity e) => e switch
    {
        PolyEnt p => p.Corners().ToList(), LineEnt l => new() { l.A, l.B }, ArcEnt a => new() { Vtx.Of(a.P0(), a.C.Z), Vtx.Of(a.P1(), a.C.Z) }, CircleEnt c => new() { Vtx.Of(c.C.P() + new Pt(c.R, 0), c.C.Z) }, PointEnt p => new() { p.P }, _ => new()
    };
    /// <summary>Points along one object in order: its vertices and / or one every step metres (plan distance) plus the end.</summary>
    public static List<Vtx> Along(Entity e, bool vertices, double step)
    {
        if (step <= 0) return vertices ? Vertices(e) : new(); var ps = Of(e); var r = new List<(double S, Vtx V)>(); double s = 0; long k = 0; var real = Vertices(e).Select(v => v.P()).ToHashSet();
        if (ps.Count == 0) return new(); if (ps.Sum(p => p.Len()) / step > 100000) throw new InvalidDataException("The interval is too small: more than 100,000 points on one object.");
        foreach (var p in ps)
        {
            var l = p.Len(); if (vertices && real.Contains(p.At(0).P())) r.Add((s, p.At(0)));
            for (; k * step < s + l - 1e-9; k++) r.Add((k * step, p.At(k * step - s))); s += l;
        }
        r.Add((s, ps[^1].At(ps[^1].Len()))); return r.OrderBy(x => x.S).Select(x => x.V).ToList();
    }
    /// <summary>Foot of the perpendicular from p inside the object; signed offset + left, - right. Null when p is beyond its ends.</summary>
    public static (Vtx Foot, double Offset)? Project(Entity e, Pt p)
    {
        (Vtx, double)? best = null; double bd = double.MaxValue;
        foreach (var q in Of(e))
        {
            Pt f, d; if (q.R == 0) { d = q.B - q.A; if (d.Len() == 0) continue; var t = (p - q.A).Dot(d) / d.Dot(d); if (t < -1e-9 || t > 1 + 1e-9) continue; f = q.A + d * t; }
            else { if (p.Dist(q.C) < 1e-9) continue; f = q.C + (p - q.C) * (q.R / p.Dist(q.C)); if (!q.On(f, 1e-9)) continue; d = new(-(f - q.C).Y, (f - q.C).X); }
            var o = p.Dist(f); if (o < bd) { bd = o; best = (Vtx.Of(f, q.ZAt(f)), d.Cross(p - f) >= 0 ? o : -o); }
        }
        return best;
    }
}
