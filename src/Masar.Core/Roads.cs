namespace Masar.Core;

/// <summary>Straight lines and arcs that lie closest to measured points (least squares of the offsets).</summary>
public static class HorizontalFit
{
    public sealed record Result(Pi[] Pis, double Max, double Rms, double[] Offsets, bool Reached);
    readonly record struct Piece(Pt A, Pt B, double Len, bool Arc, Pt C, double R, double From, double Sweep, int Leg);

    /// <summary>Even points along a path, so that long pieces count more than places with many vertices.</summary>
    public static Pt[] Even(IReadOnlyList<Pt> p, int most = 400)
    {
        double L = 0; for (int i = 1; i < p.Count; i++) L += p[i].Dist(p[i - 1]); if (L < 1e-6) throw new InvalidDataException("The line has no length."); int n = Math.Clamp((int)Math.Ceiling(L), 20, most); var r = new Pt[n + 1]; double at = 0; int k = 0;
        for (int i = 0; i <= n; i++) { double s = L * i / n; while (k < p.Count - 2 && at + p[k].Dist(p[k + 1]) < s) { at += p[k].Dist(p[k + 1]); k++; } double d = p[k].Dist(p[k + 1]); r[i] = d < 1e-12 ? p[k] : p[k] + (p[k + 1] - p[k]) * Math.Min(1, (s - at) / d); } return r;
    }
    /// <summary>Puts scattered points of one line in order, from one end to the nearest next one.</summary>
    public static Pt[] Order(IReadOnlyList<Pt> p)
    {
        if (p.Count < 3) return p.ToArray(); Pt Far(Pt q) => p.MaxBy(x => x.Dist(q)); var at = Far(p[0]); var left = p.ToList(); var r = new List<Pt>(); while (left.Count > 0) { int k = 0; for (int i = 1; i < left.Count; i++) if (left[i].Dist(at) < left[k].Dist(at)) k = i; at = left[k]; r.Add(at); left.RemoveAt(k); } return r.ToArray();
    }

    static List<Piece> Pieces(double[] v, int n)
    {
        // v holds x, y, ln R of every PI; curves that do not fit between their neighbours are reduced
        Pt P(int i) => new(v[3 * i], v[3 * i + 1]); var T = new double[n]; var a = new double[n]; for (int i = 1; i < n - 1; i++) { a[i] = Geo.Wrap((P(i + 1) - P(i)).Angle() - (P(i) - P(i - 1)).Angle()); if (Math.Abs(a[i]) > 1e-9 && Math.Abs(a[i]) < 3) T[i] = Math.Exp(v[3 * i + 2]) * Math.Tan(Math.Abs(a[i]) / 2); }
        var f = Enumerable.Repeat(1.0, n).ToArray(); for (int i = 0; i + 1 < n; i++) { double d = P(i).Dist(P(i + 1)), t = T[i] + T[i + 1]; if (t > d && t > 0) { f[i] = Math.Min(f[i], d / t); f[i + 1] = Math.Min(f[i + 1], d / t); } } for (int i = 0; i < n; i++) T[i] *= f[i];
        var r = new List<Piece>(); for (int i = 0; i + 1 < n; i++)
        {
            Pt p = P(i), u = P(i + 1) - p; double L = u.Len(); if (L < 1e-9) continue; u *= 1 / L; r.Add(new(p + u * T[i], P(i + 1) - u * T[i + 1], Math.Max(0, L - T[i] - T[i + 1]), false, default, 0, 0, 0, i)); if (T[i + 1] <= 0) continue;
            double R = T[i + 1] / Math.Tan(Math.Abs(a[i + 1]) / 2), sg = Math.Sign(a[i + 1]); var s = P(i + 1) - u * T[i + 1]; var c = s + new Pt(-u.Y, u.X) * (sg * R); r.Add(new(s, default, R * Math.Abs(a[i + 1]), true, c, sg * R, (s - c).Angle(), Math.Abs(a[i + 1]), i));
        }
        return r;
    }
    /// <summary>Signed offset (+ = right). Both end lines run on without limit.</summary>
    static double Off(List<Piece> l, Pt p, out int leg, int near = -1)
    {
        leg = 0; double best = double.MaxValue, at = 0; for (int i = 0; i < l.Count; i++)
        {
            var q = l[i]; if (near >= 0 && Math.Abs(q.Leg - near) > 2) continue; double o, d; if (q.Arc) { var w = p - q.C; if (Geo.Norm(Math.Sign(q.R) * (w.Angle() - q.From)) > q.Sweep) continue; o = q.R > 0 ? w.Len() - q.R : -q.R - w.Len(); d = Math.Abs(o); }
            else { var u = q.B - q.A; double L = u.Len(); if (L < 1e-9) continue; u *= 1 / L; double t = (p - q.A).Dot(u); o = -u.Cross(p - q.A); double x = t < 0 && i > 0 ? -t : t > L && i < l.Count - 1 ? t - L : 0; d = x == 0 ? Math.Abs(o) : Math.Sqrt(o * o + x * x); if (x > 0) o = o < 0 ? -d : d; }
            if (d < best) { best = d; at = o; leg = q.Leg; }
        }
        return best == double.MaxValue ? 0 : at;
    }
    static double[] Res(double[] v, Pt[] p) => Res(v, p, out _);
    static double[] Res(double[] v, Pt[] p, out int[] legs) { var l = Pieces(v, v.Length / 3); var r = new double[p.Length]; legs = new int[p.Length]; for (int i = 0; i < p.Length; i++) r[i] = Off(l, p[i], out legs[i]); return r; }
    static double Sum(double[] r) => r.Sum(x => x * x);

    /// <summary>Levenberg-Marquardt with numeric derivatives; the end points only move square to their line. Only the PIs from..to move. A PI changes the line no farther than four stretches away, so its derivatives are worked out for the points there only.</summary>
    static double[] Fit(double[] v, Pt[] p, bool holdR, int rounds = 40, int from = 0, int to = int.MaxValue)
    {
        int n = v.Length / 3; var free = new List<int>(); for (int i = Math.Max(0, from); i < n && i <= to; i++) { free.Add(3 * i); free.Add(3 * i + 1); if (i > 0 && i < n - 1 && !holdR) free.Add(3 * i + 2); } int m = free.Count; var r = Res(v, p, out var legs); double s = Sum(r), mu = 1e-3;
        for (int k = 0; k < rounds; k++)
        {
            var J = new double[m][]; for (int j = 0; j < m; j++) { double h = free[j] % 3 == 2 ? 1e-5 : 1e-4; var w = (double[])v.Clone(); int pi = free[j] / 3; w[free[j]] += h; var a = Pieces(w, n); w[free[j]] -= 2 * h; var b = Pieces(w, n); var g0 = J[j] = new double[p.Length]; for (int q = 0; q < p.Length; q++) if (Math.Abs(legs[q] - pi) <= 4) g0[q] = (Off(a, p[q], out _, legs[q]) - Off(b, p[q], out _, legs[q])) / (2 * h); }
            var A = new double[m, m]; var g = new double[m]; for (int i = 0; i < m; i++) { for (int j = i; j < m; j++) { double t = 0; for (int q = 0; q < p.Length; q++) t += J[i][q] * J[j][q]; A[i, j] = A[j, i] = t; } for (int q = 0; q < p.Length; q++) g[i] -= J[i][q] * r[q]; }
            double before = s; for (int tries = 0; tries < 12; tries++)
            {
                var B = (double[,])A.Clone(); for (int i = 0; i < m; i++) B[i, i] += mu * Math.Max(B[i, i], 1e-6 * p.Length); var d = Solve(B, (double[])g.Clone()); if (d == null) { mu *= 10; continue; } var w = (double[])v.Clone(); bool sane = true; for (int i = 0; i < m; i++) { w[free[i]] += d[i]; if (!double.IsFinite(w[free[i]])) sane = false; } for (int i = 1; i < n - 1; i++) if (w[3 * i + 2] is < 0 or > 12) w[3 * i + 2] = Math.Clamp(w[3 * i + 2], 0, 12);
                // a PI that runs away along its line turns back on itself: such a step is not taken
                Pt W(int i) => new(w[3 * i], w[3 * i + 1]); for (int i = 1; i < n - 1 && sane; i++) if (i >= from - 1 && i <= to + 1L && Math.Abs(Geo.Wrap((W(i + 1) - W(i)).Angle() - (W(i) - W(i - 1)).Angle())) > 2.8) sane = false;
                if (sane) { var z = Res(w, p); var t = Sum(z); if (t < s) { v = w; r = z; s = t; mu = Math.Max(1e-9, mu / 5); break; } } mu *= 5;
            }
            Ends(v, p); r = Res(v, p, out legs); s = Sum(r); if (before - s < 1e-7 * before + 1e-14) break;
        }
        return v;
    }
    /// <summary>The first and last PI go to the foot of the first and last point.</summary>
    static void Ends(double[] v, Pt[] p)
    {
        int n = v.Length / 3; void One(int e, int o, Pt q) { Pt a = new(v[3 * e], v[3 * e + 1]), b = new(v[3 * o], v[3 * o + 1]), u = a - b; double L = u.Len(); if (L < 1e-9) return; u *= 1 / L; double t = (q - b).Dot(u); if (t < 1e-3) return; var f = b + u * t; v[3 * e] = f.X; v[3 * e + 1] = f.Y; } One(0, 1, p[0]); One(n - 1, n - 2, p[^1]);
    }
    internal static double[]? Solve(double[,] A, double[] b)
    {
        int n = b.Length; for (int i = 0; i < n; i++) { int p = i; for (int k = i + 1; k < n; k++) if (Math.Abs(A[k, i]) > Math.Abs(A[p, i])) p = k; if (Math.Abs(A[p, i]) < 1e-14) return null; if (p != i) { for (int c = 0; c < n; c++) (A[i, c], A[p, c]) = (A[p, c], A[i, c]); (b[i], b[p]) = (b[p], b[i]); } for (int k = i + 1; k < n; k++) { double f = A[k, i] / A[i, i]; if (f == 0) continue; for (int c = i; c < n; c++) A[k, c] -= f * A[i, c]; b[k] -= f * b[i]; } }
        for (int i = n - 1; i >= 0; i--) { for (int c = i + 1; c < n; c++) b[i] -= A[i, c] * b[c]; b[i] /= A[i, i]; } return b;
    }

    /// <summary>Squared offsets of points i..j from their own best line and circle, for all i and j; circles that no curve of an alignment can be are left out.</summary>
    static (double[,] Line, double[,] Arc, double[,] R) Tables(Pt[] p)
    {
        int n = p.Length; var L = new double[n, n]; var A = new double[n, n]; var R = new double[n, n]; var run = new double[n]; for (int i = 1; i < n; i++) run[i] = run[i - 1] + p[i].Dist(p[i - 1]);
        Parallel.For(0, n, i =>
        {
            double c = 0, x = 0, y = 0, xx = 0, xy = 0, yy = 0, xz = 0, yz = 0, zz = 0; for (int j = i; j < n; j++)
            {
                var q = p[j] - p[i]; double z = q.X * q.X + q.Y * q.Y; c++; x += q.X; y += q.Y; xx += q.X * q.X; xy += q.X * q.Y; yy += q.Y * q.Y; xz += q.X * z; yz += q.Y * z; zz += z * z; A[i, j] = double.PositiveInfinity; if (j == i) continue;
                double a = xx - x * x / c, b = xy - x * y / c, d = yy - y * y / c, u = xx + yy; L[i, j] = Math.Max(0, (a + d) / 2 - Math.Sqrt((a - d) * (a - d) / 4 + b * b)); if (j - i < 2) continue;
                // x2 + y2 = 2 mx x + 2 my y + k, solved about the mean of the points
                double e = xz - x * u / c, g = yz - y * u / c, det = a * d - b * b; if (det < 1e-9 * a * d + 1e-12) continue; double s = (e * d - g * b) / det, t = (g * a - e * b) / det, k = (u - s * x - t * y) / c, r2 = k + (s * s + t * t) / 4; if (!(r2 > 1)) continue; double r = Math.Sqrt(r2); if (r > 3e4 || (run[j] - run[i]) / r > 2.4) continue;
                A[i, j] = Math.Max(0, zz - s * xz - t * yz - k * u) / (4 * r2); R[i, j] = Math.Sign((p[(i + j) / 2] - p[i]).Cross(p[j] - p[i])) * r;
            }
        }); return (L, A, R);
    }
    /// <summary>The cheapest chain of lines and arcs: squared offsets against the price of one more curve. Returns the PIs of the polygon of its tangents.</summary>
    static double[] Chain(Pt[] p, (double[,] Line, double[,] Arc, double[,] R) t, double scale)
    {
        // state 0 ends with a line, 1 with an arc; two lines in a row meet in a PI of their own
        int n = p.Length; const double price = 12; double w = 1 / (scale * scale); var cost = new double[n, 2]; var from = new (int I, int K)[n, 2]; cost[0, 0] = 0; cost[0, 1] = 0; for (int j = 1; j < n; j++)
        {
            cost[j, 0] = cost[j, 1] = double.PositiveInfinity; for (int i = 0; i < j; i++) for (int k = 0; k < 2; k++) { double had = cost[i, k], a = had + t.Line[i, j] * w + (k == 0 && i > 0 ? price : .01), b = had + t.Arc[i, j] * w + price; if (a < cost[j, 0]) { cost[j, 0] = a; from[j, 0] = (i, k); } if (b < cost[j, 1]) { cost[j, 1] = b; from[j, 1] = (i, k); } }
        }
        var g = new List<(int I, int J, bool Arc)>(); for (int j = n - 1, k = cost[n - 1, 0] <= cost[n - 1, 1] ? 0 : 1; j > 0;) { var (i, q) = from[j, k]; g.Insert(0, (i, j, k == 1)); (j, k) = (i, q); }
        var tan = new List<(Pt P, Pt U)>(); var rad = new List<double>(); Pt Along(int i, int j) { var m = new Pt(0, 0); for (int q = i; q <= j; q++) m += p[q]; m *= 1.0 / (j - i + 1); double a = 0, b = 0, d = 0; for (int q = i; q <= j; q++) { var v = p[q] - m; a += v.X * v.X; b += v.X * v.Y; d += v.Y * v.Y; } var u = Pt.Polar(Math.Atan2(2 * b, a - d) / 2); return u.Dot(p[j] - p[i]) < 0 ? u * -1 : u; } Pt Mean(int i, int j) { var m = new Pt(0, 0); for (int q = i; q <= j; q++) m += p[q]; return m * (1.0 / (j - i + 1)); }
        // direction of an arc at its first or last point: that of the chord turned by half the sweep
        Pt End((int I, int J, bool Arc) s, bool last) { var c = p[s.J] - p[s.I]; double r = t.R[s.I, s.J], h = Math.Asin(Math.Clamp(c.Len() / (2 * r), -1, 1)); return Pt.Polar(c.Angle() + (last ? h : -h)); }
        for (int i = 0; i < g.Count; i++)
        {
            var s = g[i]; if (!s.Arc) { if (i > 0 && !g[i - 1].Arc) rad.Add(1); tan.Add((Mean(s.I, s.J), Along(s.I, s.J))); continue; } if (i == 0) tan.Add((p[0], End(s, false))); rad.Add(Math.Abs(t.R[s.I, s.J])); if (i + 1 == g.Count) tan.Add((p[^1], End(s, true))); else if (g[i + 1].Arc) { var u = End(s, true) + End(g[i + 1], false); tan.Add((p[s.J], u * (1 / u.Len()))); }
        }
        var v = new List<double> { p[0].X, p[0].Y, 0 }; for (int i = 0; i + 1 < tan.Count; i++) { var (a, b) = (tan[i], tan[i + 1]); double turn = a.U.Cross(b.U); if (Math.Abs(turn) < 1e-6) continue; var x = a.P + a.U * ((b.P - a.P).Cross(b.U) / turn); if ((x - new Pt(v[^3], v[^2])).Dot(a.U) <= 0) continue; v.AddRange(new[] { x.X, x.Y, Math.Clamp(Math.Log(Math.Max(1, rad[i])), 0, 12) }); }
        v.AddRange(new[] { p[^1].X, p[^1].Y, 0 }); return v.ToArray();
    }

    /// <summary>As few curves as keep all points within tol. Points must be in order along the line. round = step to round radii to, 0 = none.</summary>
    public static Result Run(IReadOnlyList<Pt> points, double tol, double round = 0, int most = 30)
    {
        if (points.Count < 2) throw new InvalidDataException("At least two points are needed."); if (!(tol > 0)) throw new InvalidDataException("The tolerance must be positive."); var o = points[0]; var p = points.Select(q => q - o).ToArray(); if (p[0].Dist(p[^1]) < 1e-3) throw new InvalidDataException("A closed line cannot be fitted as one alignment."); double[] Off_(double[] w) => Res(w, p); double Max(double[] r) => r.Max(Math.Abs);
        var v = Fit(new[] { p[0].X, p[0].Y, 0, p[^1].X, p[^1].Y, 0 }, p, false); double far = Max(Off_(v)); if (far > tol && most > 0)
        {
            // from coarse to fine, until the points are near enough or the curves run out
            var t = Tables(p); int seen = 2; for (double k = Math.Max(1, far / tol); k > .04; k *= .7)
            {
                var w = Chain(p, t, k * tol / 2); int n = w.Length / 3; if (n < seen) continue; if (n > most + 2) break; seen = n; w = Fit(w, p, false, 60);
                for (int i = 1; i < w.Length / 3 - 1 && Max(Off_(w)) <= tol; i++) { var q = Fit(w.Take(3 * i).Concat(w.Skip(3 * i + 3)).ToArray(), p, false); if (Max(Off_(q)) <= tol) { w = q; i--; } }
                double m = Max(Off_(w)); if (m < far) { far = m; v = w; } if (far <= tol) break;
            }
        }
        // radii that do not fit between their neighbours were reduced while fitting: write what was used
        int c = v.Length / 3; var used = Pieces(v, c).Where(q => q.Arc).ToList(); int at = 0; for (int i = 1; i < c - 1; i++) { double a = Geo.Wrap(new Pt(v[3 * i + 3] - v[3 * i], v[3 * i + 4] - v[3 * i + 1]).Angle() - new Pt(v[3 * i] - v[3 * i - 3], v[3 * i + 1] - v[3 * i - 2]).Angle()); if (Math.Abs(a) > 1e-9 && at < used.Count) v[3 * i + 2] = Math.Log(Math.Max(1e-3, Math.Abs(used[at++].R))); }
        if (round > 0 && c > 2) { var t = (double[])v.Clone(); for (int i = 1; i < c - 1; i++) t[3 * i + 2] = Math.Log(Math.Max(round, Math.Round(Math.Exp(t[3 * i + 2]) / round) * round)); v = Fit(t, p, true, 60); }
        var e = Off_(v); Pi[] Write(Func<double, double> cut) => Enumerable.Range(0, c).Select(i => new Pi(v[3 * i] + o.X, v[3 * i + 1] + o.Y, i == 0 || i == c - 1 ? 0 : round > 0 ? Math.Round(Math.Exp(v[3 * i + 2]) / round) * round : cut(Math.Exp(v[3 * i + 2]) * 1000) / 1000)).ToArray();
        // curves that touch each other have no room for a radius rounded up
        var pis = Write(Math.Round); if (round <= 0 && new Alignment(pis, 0).Errors.Count > 0) pis = Write(x => Math.Floor(x) - 1); return new(pis, Max(e), Math.Sqrt(Sum(e) / e.Length), e, Max(e) <= tol);
    }
}

/// <summary>Haul between cut and fill from the mass curve.</summary>
public static class MassHaul
{
    /// <summary>One stretch between two places where the curve crosses the balance line. Volume is what is moved, Haul its moment in m³·m, Over the part of it beyond the free distance.</summary>
    public sealed record Loop(double From, double To, double Volume, double Haul, double OverVolume, double Over, bool Ahead) { public double Average => Volume > 0 ? Haul / Volume : 0; }
    public sealed record Result(List<Loop> Loops, double End, List<(double A, double B, double M)> Free);

    public static Result Run(IReadOnlyList<(double S, double M)> c, double free)
    {
        var loops = new List<Loop>(); var chords = new List<(double, double, double)>(); if (c.Count < 2) return new(loops, 0, chords); var p = new List<(double S, double M)> { c[0] }; for (int i = 1; i < c.Count; i++) { var (a, b) = (p[^1], c[i]); if (a.M * b.M < 0) p.Add((a.S + (b.S - a.S) * a.M / (a.M - b.M), 0)); p.Add(b); }
        // the part of the curve that never comes back to zero is waste or borrow, not haul
        double end = p[^1].M; int from = 0; for (int i = 1; i < p.Count; i++) if (p[i].M == 0 || i == p.Count - 1) { One(p.GetRange(from, i - from + 1)); from = i; } return new(loops, end, chords);
        void One(List<(double S, double M)> l)
        {
            double sg = Math.Sign(l.MaxBy(q => Math.Abs(q.M)).M); if (sg == 0) return; double low = Math.Min(Math.Abs(l[0].M), Math.Abs(l[^1].M)); if (l[^1].M != 0) low = 0; var h = l.Select(q => (q.S, M: sg * q.M)).ToList(); double rest = h[^1].M;
            // at every level the chord across the curve is the distance that the next cubic metre is moved
            var lev = h.Select(q => q.M).Append(0).Distinct().OrderBy(x => x).ToList(); double vol = 0, haul = 0, ov = 0, over = 0; (double A, double B, double M)? cut = null; for (int i = 0; i + 1 < lev.Count; i++)
            {
                int n = Math.Clamp((int)Math.Ceiling((lev[i + 1] - lev[i]) / lev[^1] * 200), 1, 200); double dm = (lev[i + 1] - lev[i]) / n; for (int k = 0; k < n; k++)
                {
                    double m = lev[i] + (k + .5) * dm; double? up = h[0].M > m ? h[0].S : null; for (int j = 1; j < h.Count; j++) { var (a, b) = (h[j - 1], h[j]); if ((a.M > m) == (b.M > m)) continue; double s = a.S + (b.S - a.S) * (m - a.M) / (b.M - a.M); if (b.M > m) up = s; else if (up is { } u) { double L = s - u; vol += dm; haul += L * dm; if (free > 0 && L > free) { ov += dm; over += (L - free) * dm; } else if (free > 0 && (cut == null || m < cut.Value.M)) cut = (u, s, m); up = null; } }
                }
            }
            if (vol <= 1e-9) return; double last = l[^1].S; if (rest > 0) for (int j = h.Count - 1; j > 0; j--) if (h[j].M <= 1e-12) { last = h[j].S; break; } loops.Add(new(l[0].S, last, vol, haul, ov, over, sg > 0)); if (ov > 0 && cut is { } z) chords.Add((z.A, z.B, sg * z.M));
        }
    }
    public static readonly string[] Head = { "From", "To", "Direction", "Volume m3", "Average haul m", "Haul m3 x km", "Beyond free m3", "Overhaul m3 x km" };
    public static List<string[]> Table(Result r, Alignment al) { string F(double v, string f = "0.00") => v.ToString(f, Geo.Inv); var o = r.Loops.Select(l => new[] { al.Sta(l.From), al.Sta(l.To), l.Ahead ? "Ahead" : "Back", F(l.Volume), F(l.Average, "0.0"), F(l.Haul / 1000), F(l.OverVolume), F(l.Over / 1000) }).ToList(); o.Add(new[] { "Total", "", "", F(r.Loops.Sum(l => l.Volume)), r.Loops.Sum(l => l.Volume) is > 0 and var v ? F(r.Loops.Sum(l => l.Haul) / v, "0.0") : "", F(r.Loops.Sum(l => l.Haul) / 1000), F(r.Loops.Sum(l => l.OverVolume)), F(r.Loops.Sum(l => l.Over) / 1000) }); o.Add(new[] { r.End >= 0 ? "Left over (waste)" : "Missing (borrow)", "", "", F(Math.Abs(r.End)), "", "", "", "" }); return o; }

    public static readonly (string Name, string Color)[] Layers = { ("M-GRID", "#808080"), ("M-CURVE", "#FFB454"), ("M-ZERO", "#FFFFFF"), ("M-FREE", "#5CE1E6"), ("M-TEXT", "#FFFFFF") };
    static double Nice(double v) { double p = Math.Pow(10, Math.Floor(Math.Log10(v))), m = v / p; return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p; }
    /// <summary>The diagram with its lower left corner at the given place. tall = height of the grid in drawing metres.</summary>
    public static List<Entity> Draw(string name, Alignment al, IReadOnlyList<(double S, double M)> c, Result r, double free, Pt at, double h, double tall, double every)
    {
        if (!(h > 0 && tall > 0 && every > 0)) throw new InvalidDataException("Text height, height and interval must be positive."); if (c.Count < 2) throw new InvalidDataException("There are no volumes to draw."); double s0 = c[0].S, s1 = c[^1].S; if ((s1 - s0) / every > 2000) throw new InvalidDataException("The station interval is too small."); double top = Math.Max(0, c.Max(q => q.M)), low = Math.Min(0, c.Min(q => q.M)); if (top - low < 1e-6) throw new InvalidDataException("There is no earthwork to draw."); double step = Nice((top - low) / 8); top = Math.Ceiling(top / step - 1e-9) * step; low = Math.Floor(low / step + 1e-9) * step; double k = tall / (top - low);
        var o = new List<Entity>(); Pt Q(double s, double m) => at + new Pt(s - s0, (m - low) * k); void L(string y, Pt a, Pt b) => o.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b)) { Layer = y }); double W(string t) => TextEnt.Wide(t, null) * h; void T(Pt p, string t, double ang = 0, double z = 1) => o.Add(new TextEnt(Vtx.Of(p), h * z, ang, t) { Layer = "M-TEXT" }); string N(double v) => v.ToString("#,0.##", Geo.Inv);
        for (int i = 0; low + i * step <= top + step * 1e-6; i++) { var m = low + i * step; L(Math.Abs(m) < step / 1e3 ? "M-ZERO" : "M-GRID", Q(s0, m), Q(s1, m)); var t = N(Math.Abs(m) < step / 1e3 ? 0 : m); T(Q(s0, m) + new Pt(-W(t) - h, -h / 2), t); }
        void Col(double s) { L("M-GRID", Q(s, low), Q(s, top)); var t = al.Sta(s); T(Q(s, low) + new Pt(h / 2, -W(t) - h), t, Math.PI / 2); } Col(s0); foreach (var s in al.Ticks(every, s0, s1)) if (s - s0 > 1.6 * h && s1 - s > 1.6 * h) Col(s); Col(s1);
        o.Add(new PolyEnt(c.Select(q => Vtx.Of(Q(q.S, q.M))).ToArray()) { Layer = "M-CURVE" }); foreach (var (a, b, m) in r.Free) { L("M-FREE", Q(a, m), Q(b, m)); var t = $"free {N(free)} m"; T(Q((a + b) / 2, m) + new Pt(-W(t) / 2, m > 0 ? -1.5 * h : h / 2), t); }
        foreach (var l in r.Loops) { double mid = (l.From + l.To) / 2; string t1 = $"{N(Math.Round(l.Volume))} m3 {(l.Ahead ? "ahead" : "back")}", t2 = $"average {N(Math.Round(l.Average))} m"; if (Math.Max(W(t1), W(t2)) > l.To - l.From) continue; double y = l.Ahead ? 1 : -1; T(Q(mid, 0) + new Pt(-W(t1) / 2, y > 0 ? 2 * h : -2.9 * h), t1); T(Q(mid, 0) + new Pt(-W(t2) / 2, y > 0 ? .5 * h : -1.4 * h), t2); }
        T(Q(s0, top) + new Pt(0, 2 * h), $"MASS HAUL - {name}   {al.Sta(s0)} to {al.Sta(s1)}", 0, 1.6); T(Q(s0, top) + new Pt(0, .6 * h), $"Rising: cut, falling: fill (m3).  {(r.End >= 0 ? "Left over" : "Missing")} at the end: {N(Math.Round(Math.Abs(r.End)))} m3"); return o;
    }
}

/// <summary>Lines of a roundabout in plan: outer kerb, splitter islands, central island and yield lines.</summary>
public static class Roundabout
{
    /// <summary>Lengths in metres. Diameter is that of the outer kerb. Reach is where the approaches meet the present road, measured from the centre.</summary>
    public sealed record Setup(double Diameter = 40, double Ring = 6, double Apron = 2, double Entry = 4.5, double Exit = 5, double EntryR = 20, double ExitR = 25, double Splitter = 15, double Island = 5, double Reach = 60, bool Right = true);
    /// <summary>An approach: direction outwards from the centre and half the width of its road.</summary>
    public sealed record Leg(string Name, double Angle, double Half);
    public static readonly (string Name, string Color)[] Layers = { ("C-ROUNDABOUT", "#5CE1E6"), ("C-ROUNDABOUT-ISLAND", "#7FD88F"), ("C-ROUNDABOUT-MARK", "#FFFFFF") };

    /// <summary>The legs that alignments make around the centre, in order of direction.</summary>
    public static (List<Leg> Legs, List<string> Notes) Legs(Pt c, IEnumerable<(string Name, Alignment Al, Func<double, bool, double> Half)> roads, double radius, double reach)
    {
        var r = new List<Leg>(); var n = new List<string>(); foreach (var (name, al, half) in roads)
        {
            if (al.Elems.Count == 0) continue; var (s, off) = al.Project(c); if (al.At(s).P.Dist(c) > radius / 2) continue; foreach (var d in new[] { 1, -1 })
            {
                double e = s + d * reach; if (e > al.End + 1e-6 || e < al.Start - 1e-6) { if ((d > 0 ? al.End - s : s - al.Start) > radius) n.Add($"{name} is too short for an approach of {reach:0.#} m on one side; that side is left out."); continue; } var p = al.At(e).P; double a = (p - c).Angle(); r.Add(new(name, a, Math.Max(half(e, true), half(e, false))));
                double dev = Enumerable.Range(0, 11).Max(i => { var q = al.At(s + d * (radius + (reach - radius) * i / 10)).P - c; return Math.Abs(q.Cross(Pt.Polar(a))); }); if (dev > .5) n.Add(string.Create(Geo.Inv, $"{name}: the approach is drawn straight, but the alignment runs up to {dev:0.0} m beside it."));
            }
        }
        return (r.OrderBy(l => Geo.Norm(l.Angle)).ToList(), n);
    }

    public static List<Entity> Draw(Pt c, IReadOnlyList<Leg> legs, Setup u)
    {
        double R = u.Diameter / 2, ri = R - u.Ring; if (!(u.Diameter > 0 && u.Ring > 0 && u.Entry > 0 && u.Exit > 0 && u.EntryR > 0 && u.ExitR > 0) || u.Apron < 0 || u.Splitter < 0 || u.Island < 0) throw new InvalidDataException("Widths and radii must be positive."); if (ri - u.Apron < .5) throw new InvalidDataException("The ring and the apron leave no central island. Enlarge the circle or make them narrower."); if (legs.Count < 2) throw new InvalidDataException("A roundabout needs at least two approaches. Alignments must pass near its centre and reach beyond the approach length."); if (u.Reach <= R + u.Splitter) throw new InvalidDataException("The approaches must be longer than the splitter islands.");
        var o = new List<Entity>(); void Add(string l, Entity e) => o.Add(e with { Layer = l }); const string K = "C-ROUNDABOUT", I = "C-ROUNDABOUT-ISLAND", M = "C-ROUNDABOUT-MARK"; Add(I, new CircleEnt(Vtx.Of(c), ri - u.Apron)); if (u.Apron > 0) Add(I, new CircleEnt(Vtx.Of(c), ri));
        var g = legs.Select(l => (L: l, Left: Side(l, 1, u.Right), Right: Side(l, -1, !u.Right))).ToList(); static double Bulge(double sweep) => Math.Tan(sweep / 4);
        for (int i = 0; i < g.Count; i++)
        {
            // from the edge on the left of one approach along the circle to the right edge of the next
            var (a, b) = (g[i], g[(i + 1) % g.Count]); double t0 = (a.Left.On - c).Angle(), t1 = (b.Right.On - c).Angle(), gap = Geo.Norm(b.L.Angle - a.L.Angle); if (gap == 0) gap = 2 * Math.PI; double x0 = Geo.Wrap(t0 - a.L.Angle), x1 = Geo.Wrap(b.L.Angle - t1), sweep = gap - x0 - x1; if (sweep < -1e-9) throw new InvalidDataException($"The kerbs between {a.L.Name} and {b.L.Name} ({gap * 180 / Math.PI:0}° apart) overlap. Enlarge the circle or reduce the radii.");
            Add(K, Curved(new PolyEnt(new[] { Vtx.Of(a.Left.Far), Vtx.Of(a.Left.Tan), Vtx.Of(a.Left.On), Vtx.Of(b.Right.On), Vtx.Of(b.Right.Tan), Vtx.Of(b.Right.Far) }), new[] { 0, a.Left.Bulge, Bulge(sweep), b.Right.Bulge, 0, 0 }));
        }
        foreach (var x in g)
        {
            double th = x.L.Angle; var ax = Pt.Polar(th); var nx = new Pt(-ax.Y, ax.X); double w = u.Island / 2, ph = Math.Asin(w / R); if (u.Splitter > 0 && w > 0) Add(I, Curved(new PolyEnt(new[] { Vtx.Of(c + Pt.Polar(th - ph, R)), Vtx.Of(c + ax * (R + u.Splitter)), Vtx.Of(c + Pt.Polar(th + ph, R)) }, true), new[] { 0, 0, -Bulge(2 * ph) }));
            var on = u.Right ? x.Left.On : x.Right.On; double t = Geo.Wrap((on - c).Angle() - th); if (Math.Abs(t) > ph) Add(M, new ArcEnt(Vtx.Of(c), R, t > 0 ? th + ph : th + t, Math.Abs(t) - ph)); if (x.L.Half > 0) Add(M, new LineEnt(Vtx.Of(c + ax * (R + u.Splitter)), Vtx.Of(c + ax * u.Reach)));
        }
        return o;
        // side +1 = left of the outward direction. The edge is a straight taper from the present road, then an arc that touches it and the circle
        (Pt Far, Pt Tan, Pt On, double Bulge) Side(Leg l, int side, bool entry)
        {
            double w = u.Island / 2 + (entry ? u.Entry : u.Exit), r = entry ? u.EntryR : u.ExitR; if (w >= R) throw new InvalidDataException("The entries and exits are wider than the circle."); var ax = Pt.Polar(l.Angle); var nx = new Pt(-ax.Y, ax.X) * side; Pt far = c + ax * u.Reach + nx * (l.Half > 0 ? l.Half : w), near = c + ax * R + nx * w, d = near - far; double len = d.Len(); d *= 1 / len; var outw = new Pt(-d.Y, d.X); if (outw.Dot(nx) < 0) outw *= -1;
            // centre of the arc: r beside the line and R + r from the centre of the circle
            var q = far + outw * r; double b = (q - c).Dot(d), k = (q - c).Dot(q - c) - (R + r) * (R + r), disc = b * b - k; if (disc < 0) throw new InvalidDataException($"No arc of {r:0.#} m touches the edge of {l.Name} and the circle."); double s = -b - Math.Sqrt(disc); if (s < 0) throw new InvalidDataException($"{l.Name}: the approach is too short for an edge radius of {r:0.#} m."); var m = q + d * s; Pt tan = m - outw * r, on = c + (m - c) * (R / (R + r)); double turn = Geo.Wrap((on - m).Angle() - (tan - m).Angle()); return (far, tan, on, Bulge(side > 0 ? turn : -turn));
        }
        // bulges become vertices close enough together to look round; they are marked, so that a DWG gets true arcs
        static PolyEnt Curved(PolyEnt p, double[] b)
        {
            var v = new List<Vtx>(); var soft = new List<int>(); int n = p.V.Length; for (int i = 0; i < n; i++) { v.Add(p.V[i]); if (i == n - 1 && !p.Closed || Math.Abs(b[i]) < 1e-12) continue; Pt a = p.V[i].P(), z = p.V[(i + 1) % n].P(); double t = 4 * Math.Atan(b[i]), ch = a.Dist(z); if (ch < 1e-9) continue; double rr = ch / (2 * Math.Sin(t / 2)); var e = new Elem(ElemKind.Arc, 0, rr * t, a, (z - a).Angle() - t / 2, 1 / rr, 1 / rr); int m = Math.Clamp((int)Math.Ceiling(Math.Abs(e.L) / Math.Sqrt(8 * .002 * Math.Abs(rr))), 3, 400); for (int k = 1; k < m; k++) { soft.Add(v.Count); v.Add(Vtx.Of(e.At(e.L * k / m))); } }
            return p with { V = v.ToArray(), Soft = soft.Count > 0 ? soft.ToArray() : null };
        }
    }
}

/// <summary>New pavement over an old one, and roads joined to roads.</summary>
public static class RoadTools
{
    /// <summary>Lowest design level at each station that leaves at least this thickness over the ground under the lanes.</summary>
    public static List<(double S, double Z)> Over(Road road, Alignment al, Surface old, double thick, double step)
    {
        if (!(step >= .5)) throw new InvalidDataException("The interval must be at least 0.5 m."); var flat = new Profile(new Pvi[] { new(al.Start, 0), new(al.End, 0) }); var r = new List<(double, double)>(); var at = new SortedSet<double>(al.Ticks(step, al.Start, al.End)) { al.Start, al.End }; foreach (var e in al.Elems) at.Add(e.S0); foreach (var q in road.Super) if (q.S > al.Start && q.S < al.End) at.Add(q.S); double last = double.MinValue;
        foreach (var s in at)
        {
            if (s - last < 1e-6) continue; last = s; if (road.Regions.LastOrDefault(g => s >= g.From && s <= g.To) is { Assembly: "" }) continue; var line = new List<(double X, double Z)>(); foreach (var right in new[] { false, true }) { var e = Corridor.Edge(road, flat, s, right, null).In; line.AddRange(right ? e : e.Select(q => (-q.X, q.Z)).Reverse()); }
            double x0 = line[0].X, x1 = line[^1].X; if (x1 - x0 < .01) throw new InvalidDataException("The typical section has no strips with pavement layers."); Pt a = al.At(s, x0), b = al.At(s, x1); double most = double.MinValue, seen = 0; double D(double x) { for (int i = 0; i + 1 < line.Count; i++) if (x <= line[i + 1].X + 1e-9 && line[i + 1].X - line[i].X > 1e-9) return line[i].Z + (line[i + 1].Z - line[i].Z) * (x - line[i].X) / (line[i + 1].X - line[i].X); return line[^1].Z; }
            foreach (var g in old.Section(a, b)) { seen += g.X1 - g.X0; foreach (var x in line.Select(q => q.X - x0).Where(x => x > g.X0 && x < g.X1).Append(g.X0).Append(g.X1)) most = Math.Max(most, g.At(x) - D(x + x0)); } if (seen > (x1 - x0) * .98) r.Add((s, most + thick));
        }
        return r;
    }
    /// <summary>Grades that stay on or above all needed levels: best fit first, then raised by the largest shortage.</summary>
    public static (Pvi[] V, double Raised) Above(List<(double S, double Z)> need, double spacing, double speed)
    {
        if (need.Count < 2) throw new InvalidDataException("The old surface does not lie under the whole width of the lanes."); double a = need[0].S, b = need[^1].S; int n = Math.Max(1, (int)Math.Round((b - a) / spacing)); var at = Enumerable.Range(0, n + 1).Select(i => i == 0 ? a : i == n ? b : Math.Round(a + (b - a) * i / n)).ToArray(); var v = Grade.MinCurves(Grade.Fit(need, at, false), speed, true).V; var p = new Profile(v); if (!p.Valid) throw new InvalidDataException(string.Join(" ", p.Errors)); double up = need.Max(q => q.Z - (p.ZAt(Math.Clamp(q.S, p.Start, p.End)) ?? q.Z)); up = Math.Ceiling(up * 1000) / 1000; return (v.Select(q => q with { Z = Math.Round(q.Z + up, 3) }).ToArray(), up);
    }
    /// <summary>PIs of a road that leaves one alignment and joins another with a single curve.</summary>
    public static Pi[] Connect(Alignment a, double sa, Alignment b, double sb, double radius)
    {
        if (!(radius > 0)) throw new InvalidDataException("The radius must be positive."); var (p, h, _) = a.At(sa); var (q, g, _) = b.At(sb); if (p.Dist(q) < .01) throw new InvalidDataException("The two places are the same."); Pt u = Pt.Polar(h), v = Pt.Polar(g); if (Geo.Intersect(p, p + u, q, q + v, false) is not { } x) throw new InvalidDataException("The two roads are parallel there, so one curve cannot join them."); if (x.Dist(p) < .01 || x.Dist(q) < .01) throw new InvalidDataException("One of the places lies on the line of the other road. Pick places away from the crossing.");
        var r = new Pi[] { new(p.X, p.Y), new(x.X, x.Y, radius), new(q.X, q.Y) }; var al = new Alignment(r, 0); if (al.Errors.Count > 0) { double turn = Math.Abs(Geo.Wrap((q - x).Angle() - (x - p).Angle())), room = Math.Min(p.Dist(x), q.Dist(x)) / Math.Tan(turn / 2); throw new InvalidDataException(string.Create(Geo.Inv, $"There is no room for R {radius:0.##} m between these places: {room:0.0} m at most.")); } return r;
    }
}
