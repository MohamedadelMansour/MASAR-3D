namespace Masar.Core;

/// <summary>Horizontal PI. R = curve radius (0 = angle point), Ls = spiral length on both sides, or before the curve only when LsOut is given.</summary>
public readonly record struct Pi(double X, double Y, double R = 0, double Ls = 0) { public double? LsOut { get; init; } public double Out() => LsOut ?? Ls; public Pt P() => new(X, Y); }
/// <summary>Station equation: at the running station S (counted from the start without equations) the stations go on from Ahead.</summary>
public sealed record StaEq(double S, double Ahead);
/// <summary>Curve at a PI: deflection (+ = left), tangent lengths, external distance and stations of its ends.</summary>
public readonly record struct Bend(int Pi, Pt At, double Defl, double R, double L1, double L2, double T1, double T2, double E, double S0, double S1);

public enum ElemKind { Line, Arc, Spiral }

/// <summary>Alignment element with linearly varying signed curvature (+ = left).</summary>
public sealed record Elem(ElemKind Kind, double S0, double L, Pt P0, double H0, double K0, double K1)
{
    public double S1 => S0 + L;
    public double Heading(double d) => H0 + K0 * d + (K1 - K0) * d * d / (2 * L);
    public double Curv(double d) => K0 + (K1 - K0) * d / L;
    public Pt At(double d)
    {
        if (Kind == ElemKind.Line) return P0 + Pt.Polar(H0, d);
        if (Kind == ElemKind.Arc) { var c = P0 + Pt.Polar(H0 + Math.PI / 2, 1 / K0); return c + Pt.Polar(H0 - Math.PI / 2 + K0 * d, 1 / K0); }
        // 5-point Gauss quadrature on 8 panels: far below 1e-9 m for road spirals
        ReadOnlySpan<double> x = stackalloc[] { 0, 0.5384693101056831, -0.5384693101056831, 0.9061798459386640, -0.9061798459386640 };
        ReadOnlySpan<double> w = stackalloc[] { 0.5688888888888889, 0.4786286704993665, 0.4786286704993665, 0.2369268850561891, 0.2369268850561891 };
        double sx = 0, sy = 0, h = d / 16;
        for (int i = 0; i < 8; i++) for (int j = 0; j < 5; j++) { var a = Heading(h * (2 * i + 1 + x[j])); sx += w[j] * Math.Cos(a); sy += w[j] * Math.Sin(a); }
        return P0 + new Pt(sx * h, sy * h);
    }
}

public sealed class Alignment
{
    public List<Elem> Elems { get; } = new();
    public List<string> Errors { get; } = new();
    public List<Bend> Bends { get; } = new();
    public double Start { get; }
    public double End => Elems.Count == 0 ? Start : Elems[^1].S1;

    /// <summary>Station equations in order. All stations in the program are running stations; only <see cref="Sta"/> and <see cref="Read"/> know the equations.</summary>
    public StaEq[] Equations { get; }
    public static Alignment Of(Road r) => new(r.Pis, r.Start, r.Equations);
    int Region(double s) { int i = 0; while (i < Equations.Length && s >= Equations[i].S - 1e-9) i++; return i; }
    (double From, double To, double Shift) Part(int i) { double a = i == 0 ? Start : Equations[i - 1].S, b = i < Equations.Length ? Equations[i].S : End; return (a, b, i == 0 ? 0 : Equations[i - 1].Ahead - a); }
    /// <summary>Station as it is written on drawings. Where a number occurs twice the part of the road follows it in brackets.</summary>
    public string Sta(double s)
    {
        if (Equations.Length == 0) return Geo.Sta(s); int r = Region(s); double v = s + Part(r).Shift; bool twice = false; for (int i = 0; i <= Equations.Length; i++) if (i != r) { var (a, b, d) = Part(i); if (v >= a + d - .005 && v <= b + d + .005 && Math.Abs(v - d - s) > .02) twice = true; } return Geo.Sta(v) + (twice ? $" ({r + 1})" : "");
    }
    /// <summary>Running station of a written one; null when it is not a station. Throws when the number falls in a gap or occurs twice.</summary>
    public double? Read(string? text)
    {
        var t = text?.Trim() ?? ""; if (Equations.Length == 0) return Route.Station(t); int part = 0; if (t.EndsWith(')') && t.LastIndexOf('(') is > 0 and var k) { if (!int.TryParse(t[(k + 1)..^1], out part) || part < 1 || part > Equations.Length + 1) return null; t = t[..k]; } return Route.Station(t) is { } v ? Running(v, part) : null;
    }
    /// <summary>The same for a number, with the part of the road where it is known (0 = not said).</summary>
    public double Running(double v, int part = 0)
    {
        if (Equations.Length == 0) return v; var hit = new List<(int, double)>(); for (int i = 0; i <= Equations.Length; i++) { var (a, b, d) = Part(i); if ((part == 0 || part == i + 1) && v >= a + d - .006 && v <= b + d + .006 && hit.All(h => Math.Abs(h.Item2 - v + d) > .02)) hit.Add((i, Math.Clamp(v - d, a, b))); }
        if (hit.Count == 1) return hit[0].Item2; if (hit.Count == 0) throw new InvalidDataException($"Station {Geo.Sta(v)} is not on the alignment: {Range()}."); throw new InvalidDataException($"Station {Geo.Sta(v)} occurs {hit.Count} times because of the station equations. Write {string.Join(" or ", hit.Select(h => $"{Geo.Sta(v)} ({h.Item1 + 1})"))}.");
    }
    /// <summary>The stations that the alignment has, part by part.</summary>
    public string Range() => string.Join(", then ", Enumerable.Range(0, Equations.Length + 1).Select(i => { var (a, b, d) = Part(i); return $"{Geo.Sta(a + d)} to {Geo.Sta(b + d)}"; }));
    /// <summary>Running stations strictly between a and b whose written number is a multiple of the step.</summary>
    public IEnumerable<double> Ticks(double step, double a, double b)
    {
        if (!(step > 0) || !double.IsFinite(step)) yield break; // a zero or backwards step would never finish
        for (int i = 0; i <= Equations.Length; i++) { var (p, q, d) = Part(i); if (i == 0) p = Math.Min(p, a); if (i == Equations.Length) q = Math.Max(q, b); double lo = Math.Max(p, a), hi = Math.Min(q, b); for (var k = Math.Ceiling((lo + d) / step - 1e-9); k * step - d < hi; k++) if (k * step - d > a && (i == 0 || k * step - d > lo)) yield return k * step - d; }
    }
    /// <summary>What is wrong with the equations of a road, or null.</summary>
    public static string? Wrong(StaEq[] e, double start, double end) { for (int i = 0; i < e.Length; i++) { if (e[i].S <= (i == 0 ? start : e[i - 1].S) + .01 || e[i].S >= end - .01) return "Every station equation must lie inside the alignment, after the one before it."; if (!double.IsFinite(e[i].Ahead)) return "The station ahead is not a number."; } return null; }

    public Alignment(IReadOnlyList<Pi> raw, double start, StaEq[]? equations = null)
    {
        Start = start; Equations = equations ?? Array.Empty<StaEq>();
        var p = new List<Pi>(); foreach (var q in raw) if (p.Count == 0 || p[^1].P().Dist(q.P()) > 1e-6) p.Add(q);
        if (p.Count < 2) { Errors.Add("An alignment needs at least two PIs."); return; }
        int n = p.Count; var T = new double[n]; var U = new double[n]; var defl = new double[n]; // T before the PI, U after it
        for (int i = 1; i < n - 1; i++)
        {
            defl[i] = Geo.Wrap((p[i + 1].P() - p[i].P()).Angle() - (p[i].P() - p[i - 1].P()).Angle());
            if (p[i].R <= 0 || Math.Abs(defl[i]) < 1e-7) continue;
            double a = Math.Abs(defl[i]), l1 = Math.Max(0, p[i].Ls), l2 = Math.Max(0, p[i].Out()), th = (l1 + l2) / (4 * p[i].R);
            if (a > Math.PI - 0.01) { Errors.Add($"PI {i + 1}: deflection is too close to 180°, curve ignored."); continue; }
            if (2 * th > a) { Errors.Add($"PI {i + 1}: spirals are too long for the deflection angle, curve ignored."); continue; }
            double R = p[i].R; (double Shift, double K) Sp(double l) { if (l == 0) return (0, 0); var e = new Elem(ElemKind.Spiral, 0, l, new(0, 0), 0, 0, 1 / R).At(l); var t = l / (2 * R); return (e.Y - R * (1 - Math.Cos(t)), e.X - R * Math.Sin(t)); }
            var (p1, k1) = Sp(l1); var (p2, k2) = l2 == l1 ? (p1, k1) : Sp(l2); double h = Math.Tan(a / 2); T[i] = (R + p1) * h + (p2 - p1) / Math.Sin(a) + k1; U[i] = (R + p2) * h + (p1 - p2) / Math.Sin(a) + k2;
        }
        for (int i = 0; i < n - 1; i++)
        {
            double d = p[i].P().Dist(p[i + 1].P()); if (U[i] + T[i + 1] <= d + 1e-3) continue; // a millimetre: compound curves read from files are rounded
            Errors.Add($"PI {i + 1}-{i + 2}: curves need {U[i] + T[i + 1]:0.00} m of tangent but only {d:0.00} m is available. Reduce the radius.");
            if (U[i] >= T[i + 1]) T[i] = U[i] = 0; else T[i + 1] = U[i + 1] = 0;
        }
        double s = start;
        void Add(ElemKind k, double L, Pt at, double h, double k0, double k1) { if (L > 1e-6) { Elems.Add(new(k, s, L, at, h, k0, k1)); s += L; } }
        for (int i = 0; i < n - 1; i++)
        {
            Pt a = p[i].P(), d = p[i + 1].P() - a; double h = d.Angle(), len = d.Len();
            Add(ElemKind.Line, len - U[i] - T[i + 1], a + d * (U[i] / len), h, 0, 0);
            if (T[i + 1] == 0) continue;
            double R = p[i + 1].R, Ls = Math.Max(0, p[i + 1].Ls), Lo = Math.Max(0, p[i + 1].Out()), sg = Math.Sign(defl[i + 1]), th = (Ls + Lo) / (4 * R), from = s;
            Pt c = p[i + 1].P() - d * (T[i + 1] / len); double H = h;
            if (Ls > 0) { Add(ElemKind.Spiral, Ls, c, H, 0, sg / R); c = Elems[^1].At(Ls); H = Elems[^1].Heading(Ls); }
            double La = R * (Math.Abs(defl[i + 1]) - 2 * th);
            if (La > 1e-6) { Add(ElemKind.Arc, La, c, H, sg / R, sg / R); c = Elems[^1].At(La); H = Elems[^1].Heading(La); }
            var o = c + Pt.Polar(H + Math.PI / 2, sg * R); if (Lo > 0) Add(ElemKind.Spiral, Lo, c, H, sg / R, 0);
            Bends.Add(new(i + 1, p[i + 1].P(), defl[i + 1], R, Ls, Lo, T[i + 1], U[i + 1], p[i + 1].P().Dist(o) - R, from, s));
        }
        if (Equations.Length > 0 && Wrong(Equations, Start, End) is { } bad) { double last = Start; Equations = Equations.Where(e => { bool ok = double.IsFinite(e.Ahead) && e.S > last + .01 && e.S < End - .01; if (ok) last = e.S; return ok; }).ToArray(); Errors.Add($"{bad} The others are not used."); }
    }

    /// <summary>The first element that ends at or after s.</summary>
    int Index(double s) { int lo = 0, hi = Elems.Count - 1; while (lo < hi) { int m = (lo + hi) / 2; if (s <= Elems[m].S1) hi = m; else lo = m + 1; } return lo; }
    Elem Find(double s) => Elems[Index(s)];
    public (Pt P, double H, double K) At(double s)
    {
        if (Elems.Count == 0) throw new InvalidDataException(Errors.Count > 0 ? string.Join(" ", Errors) : "The alignment has no elements.");
        s = Math.Clamp(s, Start, End); var e = Find(s); var d = s - e.S0; return (e.At(d), e.Heading(d), e.Curv(d));
    }
    /// <summary>Point at station and offset (+ = right).</summary>
    public Pt At(double s, double offset) { var (p, h, _) = At(s); return p + Pt.Polar(h - Math.PI / 2, offset); }

    static bool Far(Pt p, Pt c, double r) { double x = p.X - c.X, y = p.Y - c.Y; return r > 0 && x * x + y * y > r * r; }
    double[]? turns; (Pt C, double R)[]? reach; List<(Box B, Pt P, Pt Q)>[]? soft;
    /// <summary>Stations of angle points, with half the angle.</summary>
    double Turn(double s) { turns ??= Elems.Skip(1).Select((e, i) => Geo.Wrap(e.H0 - Elems[i].Heading(Elems[i].L))).ToArray(); for (int i = Math.Max(0, Index(s - 1e-4) - 1); i < turns.Length && Elems[i + 1].S0 <= s + 1e-4; i++) if (Math.Abs(turns[i]) > 1e-6 && Math.Abs(Elems[i + 1].S0 - s) < 1e-5) return turns[i]; return 0; }
    /// <summary>Point of a cross-section: as <see cref="At(double, double)"/>, but on the bisector at an angle point, so that the sections of both legs meet.</summary>
    public Pt Across(double s, double x) => Line(s)(x);
    /// <summary>The whole line of a cross-section: a point for every x. Much quicker than asking <see cref="Across"/> for each.</summary>
    public Func<double, Pt> Line(double s)
    {
        var a = Turn(s); var (p, h, _) = At(s); bool turn = a != 0 && Math.Abs(a) <= 2.1; var u = Pt.Polar(turn ? h + a / 2 - Math.PI / 2 : h - Math.PI / 2, turn ? 1 / Math.Cos(a / 2) : 1); return x => p + u * x;
    }
    /// <summary>Works out what is kept for later questions, so that several threads can ask afterwards.</summary>
    internal void Prepare() { if (Elems.Count == 0) return; Turn(Start); Nearer(Elems[0].P0, 0); }
    /// <summary>True when another place of the alignment is nearer to p than d.</summary>
    bool Nearer(Pt p, double d)
    {
        soft ??= Elems.Select(e => { var l = new List<(Box, Pt, Pt)>(); if (e.Kind != ElemKind.Spiral) return l; int n = Math.Clamp((int)Math.Ceiling(e.L / Math.Sqrt(8e-4 / Math.Max(Math.Abs(e.K0), Math.Abs(e.K1)))), 4, 2000); var q = e.At(0); for (int i = 1; i <= n; i++) { var r = e.At(e.L * i / n); l.Add((Box.Of(new[] { q, r }), q, r)); q = r; } return l; }).ToArray();
        // no point of an element is farther from its middle than half its length
        reach ??= Elems.Select(e => (e.At(e.L / 2), e.L / 2 + 1e-6)).ToArray();
        for (int i = 0; i < Elems.Count; i++)
        {
            if (Far(p, reach[i].C, reach[i].R + d)) continue; var e = Elems[i]; if (e.Kind == ElemKind.Line) { if (Geo.SegDist(p, e.P0, e.At(e.L)) < d) return true; continue; }
            if (e.Kind == ElemKind.Spiral) { foreach (var (b, u, v) in soft[i]) if (b.Grow(d).Has(p) && Geo.SegDist(p, u, v) < d) return true; continue; }
            double R = 1 / e.K0; var c = e.P0 + Pt.Polar(e.H0 + Math.PI / 2, R); var w = p - c; if (Math.Abs(w.Len() - Math.Abs(R)) >= d) continue; if (Geo.Norm(Math.Sign(R) * (w.Angle() - (e.P0 - c).Angle())) <= e.L / Math.Abs(R)) return true;
        }
        return false;
    }
    /// <summary>How far a cross-section reaches on one side before it runs into the section of another station (x signed, + = right).</summary>
    public double Room(double s, double x)
    {
        const double tol = 1e-3; if (Elems.Count < 2 && (Elems.Count == 0 || Elems[0].K0 == 0) || Math.Abs(x) < tol) return Math.Abs(x); var at = Line(s); bool Free(double t) => !Nearer(at(t), Math.Abs(t) - tol); if (Free(x)) return Math.Abs(x);
        double lo = 0, hi = 1; for (int i = 0; i < 40 && (hi - lo) * Math.Abs(x) > 1e-4; i++) { var m = (lo + hi) / 2; if (Free(m * x)) lo = m; else hi = m; } return Math.Max(0, lo * Math.Abs(x) - .02);
    }

    /// <summary>Nearest station and signed offset (+ = right).</summary>
    public (double S, double Off) Project(Pt p)
    {
        double best = double.MaxValue, bs = Start, near = double.MaxValue; foreach (var e in Elems) near = Math.Min(near, p.Dist(e.P0));
        foreach (var e in Elems)
        {
            if (p.Dist(e.P0) - e.L > near + 1e-6) continue;
            // no point of a piece lies farther from its middle than half its length
            bool Far(double a, double b) => p.Dist(e.At((a + b) / 2)) - (b - a) / 2 > Math.Min(best, near) + 1e-6; if (Far(0, e.L)) continue; int n = e.Kind == ElemKind.Line ? 1 : Math.Clamp((int)(e.L / 5), 4, 400);
            for (int i = 0; i < n; i++)
            {
                double lo = e.L * i / n, hi = e.L * (i + 1) / n; if (Far(lo, hi)) continue;
                double F(double d) => (p - e.At(d)).Dot(Pt.Polar(e.Heading(d)));
                double d; if (F(lo) <= 0) d = lo; else if (F(hi) >= 0) d = hi;
                else { for (int k = 0; k < 50; k++) { var m = (lo + hi) / 2; if (F(m) > 0) lo = m; else hi = m; } d = (lo + hi) / 2; }
                var r = p.Dist(e.At(d)); if (r < best) { best = r; bs = e.S0 + d; }
            }
        }
        var (q, h, _) = At(bs); return (bs, Pt.Polar(h).Cross(p - q) > 0 ? -best : best);
    }

    public List<Pt> Path(double tol = 0.02)
    {
        var r = new List<Pt>();
        foreach (var e in Elems)
        {
            double k = Math.Max(Math.Abs(e.K0), Math.Abs(e.K1));
            int n = k == 0 ? 1 : Math.Clamp((int)Math.Ceiling(e.L / Math.Sqrt(8 * tol / k)), 2, 1000);
            for (int i = r.Count == 0 ? 0 : 1; i <= n; i++) r.Add(e.At(e.L * i / n));
        }
        return r;
    }
}
