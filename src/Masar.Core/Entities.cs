using System.Text.Json.Serialization;
namespace Masar.Core;

public enum PolyRole { None, Breakline, Boundary, Hole }

/// <summary>Immutable drawing entity; edits replace the instance, which keeps undo snapshots cheap.</summary>
[JsonDerivedType(typeof(LineEnt), "line")]
[JsonDerivedType(typeof(PolyEnt), "poly")]
[JsonDerivedType(typeof(CircleEnt), "circle")]
[JsonDerivedType(typeof(ArcEnt), "arc")]
[JsonDerivedType(typeof(TextEnt), "text")]
[JsonDerivedType(typeof(PointEnt), "point")]
[JsonDerivedType(typeof(HatchEnt), "hatch")]
[JsonDerivedType(typeof(InsertEnt), "insert")]
[JsonDerivedType(typeof(MTextEnt), "mtext")]
[JsonDerivedType(typeof(DimEnt), "dim")]
[JsonDerivedType(typeof(SplineEnt), "spline")]
[JsonDerivedType(typeof(ParcelEnt), "parcel")]
[JsonDerivedType(typeof(GroupEnt), "group")]
[JsonDerivedType(typeof(ImageEnt), "image")]
public abstract record Entity
{
    public string Layer { get; init; } = "0";
    /// <summary>Own colour as #RRGGBB; null = colour of the layer.</summary>
    public string? Color { get; init; }
    /// <summary>Number of the <see cref="Core.Link"/> that made it; null for an object of its own.</summary>
    public int? Link { get; init; }
    /// <summary>Text height in mm on paper for an object that follows the drawing scale; null = its size is fixed in metres.</summary>
    public double? Paper { get; init; }
    /// <summary>Outline as points; curves are flattened to the given chord tolerance.</summary>
    public abstract IReadOnlyList<Pt> Path(double tol);
    public abstract Entity Apply(Xf m);
    public abstract IReadOnlyList<Vtx> Grips();
    public abstract Entity MoveGrip(int i, Vtx to);
    public virtual Box Bounds() => Box.Of(Path(0.01));
    public virtual double DistTo(Pt p)
    {
        var a = Path(0.01); var d = double.MaxValue;
        for (int i = 0; i + 1 < a.Count; i++) d = Math.Min(d, Geo.SegDist(p, a[i], a[i + 1]));
        return d;
    }
    public virtual Entity? Offset(double dist, Pt side) => null;

    internal static List<Pt> ArcPath(Pt c, double r, double a0, double sweep, double tol)
    {
        var step = 2 * Math.Acos(Math.Clamp(1 - tol / Math.Max(r, 1e-9), 0.5, 1 - 1e-12));
        var n = Math.Clamp((int)Math.Ceiling(Math.Abs(sweep) / step), 2, 2000);
        return Enumerable.Range(0, n + 1).Select(i => c + Pt.Polar(a0 + sweep * i / n, r)).ToList();
    }
}

public record LineEnt(Vtx A, Vtx B) : Entity
{
    public override IReadOnlyList<Pt> Path(double tol) => new[] { A.P(), B.P() };
    public override Entity Apply(Xf m) => this with { A = m.Do(A), B = m.Do(B) };
    public override IReadOnlyList<Vtx> Grips() => new[] { A, B };
    public override Entity MoveGrip(int i, Vtx to) => i == 0 ? this with { A = to } : this with { B = to };
    public override Entity? Offset(double dist, Pt side)
    {
        var d = B.P() - A.P(); if (d.Len() == 0) return null;
        var n = new Pt(-d.Y, d.X) * (1 / d.Len()); if ((side - A.P()).Dot(n) < 0) n *= -1;
        return this with { A = Vtx.Of(A.P() + n * dist, A.Z), B = Vtx.Of(B.P() + n * dist, B.Z) };
    }
}

public record PolyEnt(Vtx[] V, bool Closed = false, PolyRole Role = PolyRole.None) : Entity
{
    /// <summary>Indexes of vertices that only approximate an imported arc segment; vertex tools skip them.</summary>
    public int[]? Soft { get; init; }
    /// <summary>Name of a feature line; null for a plain polyline.</summary>
    public string? Name { get; init; }
    /// <summary>The real corners, in order.</summary>
    public IEnumerable<Vtx> Corners() => Soft == null ? V : V.Where((_, i) => Array.BinarySearch(Soft, i) < 0);
    public override IReadOnlyList<Pt> Path(double tol)
    {
        var r = V.Select(v => v.P()).ToList(); if (Closed && r.Count > 2) r.Add(r[0]); return r;
    }
    public override Entity Apply(Xf m) => this with { V = V.Select(m.Do).ToArray() };
    public override IReadOnlyList<Vtx> Grips() => V;
    public override Entity MoveGrip(int i, Vtx to) { var v = (Vtx[])V.Clone(); v[i] = to; return this with { V = v }; }
    public override Entity? Offset(double dist, Pt side)
    {
        var p = new List<Pt>(); foreach (var v in V) if (p.Count == 0 || p[^1].Dist(v.P()) > 1e-9) p.Add(v.P());
        if (Closed && p.Count > 1 && p[0].Dist(p[^1]) < 1e-9) p.RemoveAt(p.Count - 1);
        int n = p.Count, segs = Closed ? n : n - 1; if (segs < 1) return null;
        // the side is decided by the segment nearest to the picked point
        // (at a shared corner, by the one that faces the point most squarely)
        int best = 0; double bd = double.MaxValue, bp = 0;
        for (int i = 0; i < segs; i++)
        {
            Pt a = p[i], b = p[(i + 1) % n]; double d = Geo.SegDist(side, a, b), perp = Math.Abs((b - a).Cross(side - a)) / a.Dist(b);
            if (d < bd - 1e-9 || d < bd + 1e-9 && perp > bp) { bd = d; best = i; bp = perp; }
        }
        var s = (p[(best + 1) % n] - p[best]).Cross(side - p[best]) >= 0 ? 1 : -1;
        Pt N(int i) { var d = p[(i + 1) % n] - p[i % n]; return new Pt(-d.Y, d.X) * (s * dist / d.Len()); }
        var q = new Vtx[n];
        for (int i = 0; i < n; i++)
        {
            bool first = !Closed && i == 0, last = !Closed && i == n - 1;
            if (first || last) { q[i] = Vtx.Of(p[i] + N(first ? 0 : n - 2)); continue; }
            int a = (i - 1 + n) % n; Pt na = N(a), nb = N(i);
            q[i] = Vtx.Of(Geo.Intersect(p[a] + na, p[i] + na, p[i] + nb, p[(i + 1) % n] + nb, false) ?? p[i] + nb);
        }
        // a side that turned round means the distance is too large for this shape
        for (int i = 0; i < segs; i++) if ((q[(i + 1) % n].P() - q[i].P()).Dot(p[(i + 1) % n] - p[i]) <= 0) return null;
        if (n <= 1500 && Crosses(q.Select(v => v.P()).ToList(), Closed) && !Crosses(p, Closed)) return null;
        if (V[0].Z is { } z && V.All(v => v.Z == z)) for (int i = 0; i < n; i++) q[i] = q[i] with { Z = z };
        return this with { V = q, Role = PolyRole.None, Soft = n == V.Length ? Soft : null };
    }
    static bool Crosses(List<Pt> p, bool closed)
    {
        int n = p.Count, m = closed ? n : n - 1;
        for (int i = 0; i < m; i++)
        {
            var bi = Box.Of(new[] { p[i], p[(i + 1) % n] });
            for (int j = i + 2; j < m; j++)
            {
                if (closed && i == 0 && j == m - 1) continue; Pt c = p[j], d = p[(j + 1) % n];
                if (Math.Min(c.X, d.X) <= bi.X1 && Math.Max(c.X, d.X) >= bi.X0 && Math.Min(c.Y, d.Y) <= bi.Y1 && Math.Max(c.Y, d.Y) >= bi.Y0 && Geo.Intersect(p[i], p[(i + 1) % n], c, d) != null) return true;
            }
        }
        return false;
    }
    public double Length() { var a = Path(0); double s = 0; for (int i = 0; i + 1 < a.Count; i++) s += a[i].Dist(a[i + 1]); return s; }
}

public record CircleEnt(Vtx C, double R) : Entity
{
    public override IReadOnlyList<Pt> Path(double tol) => ArcPath(C.P(), R, 0, 2 * Math.PI, tol);
    public override Entity Apply(Xf m) => this with { C = m.Do(C), R = R * m.Scale() };
    public override IReadOnlyList<Vtx> Grips() => new[] { C, Vtx.Of(C.P() + new Pt(R, 0)) };
    public override Entity MoveGrip(int i, Vtx to) => i == 0 ? this with { C = to } : this with { R = Math.Max(1e-6, C.P().Dist(to.P())) };
    public override Box Bounds() => new(C.X - R, C.Y - R, C.X + R, C.Y + R);
    public override double DistTo(Pt p) => Math.Abs(p.Dist(C.P()) - R);
    public override Entity? Offset(double d, Pt side)
    {
        var r = side.Dist(C.P()) > R ? R + d : R - d; return r > 0 ? this with { R = r } : null;
    }
}

/// <summary>Counter-clockwise arc from Start, angles in radians.</summary>
public record ArcEnt(Vtx C, double R, double Start, double Sweep) : Entity
{
    public Pt P0() => C.P() + Pt.Polar(Start, R);
    public Pt P1() => C.P() + Pt.Polar(Start + Sweep, R);
    public Pt Mid() => C.P() + Pt.Polar(Start + Sweep / 2, R);
    public override IReadOnlyList<Pt> Path(double tol) => ArcPath(C.P(), R, Start, Sweep, tol);
    public override Entity Apply(Xf m) => this with
    { C = m.Do(C), R = R * m.Scale(), Start = Geo.Norm(m.Angle(m.Mirrored() ? Start + Sweep : Start)) };
    public override IReadOnlyList<Vtx> Grips() => new[] { Vtx.Of(P0()), Vtx.Of(Mid()), Vtx.Of(P1()) };
    public override Entity MoveGrip(int i, Vtx to)
    {
        var g = Grips().Select(v => v.P()).ToArray(); g[i] = to.P();
        return Through(g[0], g[1], g[2]) is { } a ? a with { Layer = Layer } : this;
    }
    public override double DistTo(Pt p)
    {
        var a = Geo.Norm((p - C.P()).Angle() - Start);
        return a <= Sweep ? Math.Abs(p.Dist(C.P()) - R) : Math.Min(p.Dist(P0()), p.Dist(P1()));
    }
    public override Entity? Offset(double d, Pt side)
    {
        var r = side.Dist(C.P()) > R ? R + d : R - d; return r > 0 ? this with { R = r } : null;
    }
    public static ArcEnt? Through(Pt a, Pt b, Pt c)
    {
        Pt u = b - a, v = c - a; var d = 2 * u.Cross(v);
        if (Math.Abs(d) < 1e-9 * u.Len() * v.Len() || d == 0) return null;
        var o = a + new Pt(v.Y * u.Dot(u) - u.Y * v.Dot(v), u.X * v.Dot(v) - v.X * u.Dot(u)) * (1 / d);
        if (d < 0) (a, c) = (c, a);
        double s = (a - o).Angle(), e = (c - o).Angle();
        return new ArcEnt(Vtx.Of(o), o.Dist(a), Geo.Norm(s), Geo.Norm(e - s));
    }
}

public record TextEnt(Vtx P, double H, double Angle, string Text) : Entity
{
    /// <summary>Font as written in drawings: "arial.ttf", "simplex.shx" or "simplex.shx,special.shx" (with a big font), or "*Family|b|i". Null = the program's own font.</summary>
    public string? Font { get; init; }
    /// <summary>Width factor.</summary>
    public double Wf { get; init; } = 1;
    /// <summary>Slant from vertical, radians.</summary>
    public double Slant { get; init; }
    /// <summary>Real width of a text in a font for a height of 1; set by the program that owns the fonts.</summary>
    public static Func<string, string?, double>? Measure;
    /// <summary>Font of texts that name none, while something is being made for a kind of text with a font of its own.</summary>
    [ThreadStatic] internal static string? Own;
    public static double Wide(string s, string? font) => Measure?.Invoke(s, font ?? Own) ?? Labels.Width(s);
    public override IReadOnlyList<Pt> Path(double tol)
    {
        double w = Math.Max(.3, Wide(Text, Font)) * H * Wf; Pt o = P.P(), u = Pt.Polar(Angle), v = new(-u.Y, u.X);
        return new[] { o, o + u * w, o + u * w + v * H, o + v * H, o };
    }
    public override Entity Apply(Xf m) => this with { P = m.Do(P), H = H * m.Scale(), Paper = Paper * m.Scale(), Angle = m.Mirrored() ? Angle : m.Angle(Angle) };
    public override IReadOnlyList<Vtx> Grips() => new[] { P };
    public override Entity MoveGrip(int i, Vtx to) => this with { P = to };
    public override double DistTo(Pt p) => Geo.Inside(p, Path(0)) ? 0 : base.DistTo(p);
}

public record PointEnt(Vtx P) : Entity
{
    public override IReadOnlyList<Pt> Path(double tol) => new[] { P.P(), P.P() };
    public override Entity Apply(Xf m) => this with { P = m.Do(P) };
    public override IReadOnlyList<Vtx> Grips() => new[] { P };
    public override Entity MoveGrip(int i, Vtx to) => this with { P = to };
}

/// <summary>Filled area between closed loops (even-odd): parallel lines Gap apart, or solid when Gap is 0.</summary>
public record HatchEnt(Pt[][] Loops, double Gap, double Angle = Math.PI / 4, bool Cross = false) : Entity
{
    public override IReadOnlyList<Pt> Path(double tol) => Loops.SelectMany(l => l.Append(l[0])).ToList();
    public override Box Bounds() => Box.Of(Loops.SelectMany(l => l));
    public override Entity Apply(Xf m) => this with { Loops = Loops.Select(l => l.Select(m.Do).ToArray()).ToArray(), Gap = Gap * m.Scale(), Angle = m.Angle(Angle) };
    public override IReadOnlyList<Vtx> Grips() => Array.Empty<Vtx>();
    public override Entity MoveGrip(int i, Vtx to) => this;
    /// <summary>Solid fill without transparency (arrowheads); not saved.</summary>
    [JsonIgnore] public bool Full { get; init; }
    public bool Inside(Pt p) => Loops.Count(l => Geo.Inside(p, l)) % 2 == 1;
    public override double DistTo(Pt p) => Inside(p) ? 0 : double.MaxValue;
    public IEnumerable<(Pt A, Pt B)> Lines()
    {
        if (Gap <= 0) yield break;
        foreach (var ang in Cross ? new[] { Angle, Angle + Math.PI / 2 } : new[] { Angle })
        {
            Xf to = Xf.Rotate(new(0, 0), -ang), back = Xf.Rotate(new(0, 0), ang); var ls = Loops.Select(l => l.Select(to.Do).ToArray()).ToList(); var b = Box.Of(ls.SelectMany(l => l));
            var gap = Math.Max(Gap, (b.Y1 - b.Y0) / 4000); if (gap <= 0) continue;
            for (var k = Math.Ceiling(b.Y0 / gap); k * gap <= b.Y1; k++)
            {
                double y = k * gap; var x = Cuts(ls, y); for (int i = 0; i + 1 < x.Count; i += 2) if (x[i + 1] - x[i] > 1e-9) yield return (back.Do(new Pt(x[i], y)), back.Do(new Pt(x[i + 1], y)));
            }
        }
    }
    static List<double> Cuts(List<Pt[]> loops, double y)
    {
        var x = new List<double>();
        foreach (var l in loops) for (int i = 0, j = l.Length - 1; i < l.Length; j = i++) if (l[i].Y > y != l[j].Y > y) x.Add(l[i].X + (l[j].X - l[i].X) * (y - l[i].Y) / (l[j].Y - l[i].Y));
        x.Sort(); return x;
    }
    /// <summary>The area as trapezoids, for formats without hatches.</summary>
    public IEnumerable<Pt[]> Quads()
    {
        var ys = Loops.SelectMany(l => l.Select(p => p.Y)).Distinct().OrderBy(y => y).ToList(); var edges = Loops.SelectMany(l => l.Select((p, i) => (A: p, B: l[(i + 1) % l.Length]))).Where(e => e.A.Y != e.B.Y).ToList();
        for (int k = 0; k + 1 < ys.Count; k++)
        {
            double a = ys[k], b = ys[k + 1], m = (a + b) / 2; if (b - a < 1e-9) continue; double At((Pt A, Pt B) e, double y) => e.A.X + (e.B.X - e.A.X) * (y - e.A.Y) / (e.B.Y - e.A.Y);
            var c = edges.Where(e => e.A.Y > m != e.B.Y > m).OrderBy(e => At(e, m)).ToList();
            for (int i = 0; i + 1 < c.Count; i += 2) yield return new Pt[] { new(At(c[i], a), a), new(At(c[i + 1], a), a), new(At(c[i + 1], b), b), new(At(c[i], b), b) };
        }
    }
}
