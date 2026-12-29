namespace Masar.Core;

/// <summary>Horizontal PI. R = curve radius (0 = angle point), Ls = spiral length on both sides, or before the curve only when LsOut is given.</summary>
public readonly record struct Pi(double X, double Y, double R = 0, double Ls = 0) { public double? LsOut { get; init; } public double Out() => LsOut ?? Ls; public Pt P() => new(X, Y); }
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

    public Alignment(IReadOnlyList<Pi> raw, double start)
    {
        Start = start;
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
    }

    Elem Find(double s) { foreach (var e in Elems) if (s <= e.S1) return e; return Elems[^1]; }
    public (Pt P, double H, double K) At(double s)
    {
        s = Math.Clamp(s, Start, End); var e = Find(s); var d = s - e.S0; return (e.At(d), e.Heading(d), e.Curv(d));
    }
    /// <summary>Point at station and offset (+ = right).</summary>
    public Pt At(double s, double offset) { var (p, h, _) = At(s); return p + Pt.Polar(h - Math.PI / 2, offset); }

    /// <summary>Nearest station and signed offset (+ = right).</summary>
    public (double S, double Off) Project(Pt p)
    {
        double best = double.MaxValue, bs = Start;
        foreach (var e in Elems)
        {
            int n = e.Kind == ElemKind.Line ? 1 : Math.Clamp((int)(e.L / 5), 4, 400);
            for (int i = 0; i < n; i++)
            {
                double lo = e.L * i / n, hi = e.L * (i + 1) / n;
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
