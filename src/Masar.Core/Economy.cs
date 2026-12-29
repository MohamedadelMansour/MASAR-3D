namespace Masar.Core;

/// <summary>Prices of earthwork: per m³, and per m³·km for haul. Usable = share of the excavation that is good for fill.</summary>
public sealed record EarthPrices(double Cut, double Fill, double Borrow, double Waste, double Haul, double Usable = 1);
public sealed record EarthBill(double Cut, double Fill, double Borrow, double Waste, double Haul, EarthPrices P)
{
    public double Cost => Cut * P.Cut + Fill * P.Fill + Borrow * P.Borrow + Waste * P.Waste + Haul * P.Haul;
}
/// <summary>Cheapest way to move the earth along a road when material can be borrowed and thrown away anywhere: exact for a given mass curve.</summary>
public sealed class HaulSolver
{
    readonly double[] pos, del, lo, hi; public HaulSolver(int n) { pos = new double[n + 2]; del = new double[n + 2]; lo = new double[n + 2]; hi = new double[n + 2]; }
    /// <summary>Cost of haul, waste and borrow. d = lengths, m = mass curve in the middle of each, end = its last value. h is the price per m³·m.</summary>
    public double Run(ReadOnlySpan<double> d, ReadOnlySpan<double> m, double end, double h, double waste, double borrow)
    {
        // V(u) = least cost so far when u m³ net were thrown away; convex, made of straight pieces with slopes from -borrow to +waste
        int a = 0, z = 1; pos[0] = 0; del[0] = waste + borrow; double v = 0; if (waste + borrow <= 0) { for (int i = 0; i < d.Length; i++) lo[i] = hi[i] = m[i]; return 0; }
        for (int i = 0; i < d.Length; i++)
        {
            double k = h * d[i], x = m[i]; if (k <= 0) { lo[i] = double.MinValue; hi[i] = double.MaxValue; continue; }
            if (x < pos[a]) v += borrow * (pos[a] - x); else v += k * (x - pos[a]);
            int j = z++; while (j > a && pos[j - 1] > x) { pos[j] = pos[j - 1]; del[j] = del[j - 1]; j--; } pos[j] = x; del[j] = 2 * k;
            double rest = k; while (a < z - 1 && del[a] <= rest) { rest -= del[a]; v += (-borrow - rest) * (pos[a + 1] - pos[a]); a++; } del[a] = Math.Max(0, del[a] - rest);
            rest = k; while (a < z - 1 && del[z - 1] <= rest) { rest -= del[z - 1]; z--; } del[z - 1] = Math.Max(0, del[z - 1] - rest); lo[i] = pos[a]; hi[i] = pos[z - 1];
        }
        if (end <= pos[a]) return v + borrow * (pos[a] - end); double s = -borrow, at = pos[a]; for (int i = a; i < z; i++) { double to = i + 1 < z ? Math.Min(end, pos[i + 1]) : end; s += del[i]; if (to > at) v += s * (to - at); at = Math.Max(at, to); if (at >= end) break; } return v;
    }
    /// <summary>What that way consists of, after Run: thrown away, borrowed, and moved (m³·m).</summary>
    public (double Waste, double Borrow, double Moment) Parts(ReadOnlySpan<double> d, ReadOnlySpan<double> m, double end)
    {
        double u = end, w = 0, b = 0, q = 0; for (int i = d.Length - 1; i >= 0; i--) { double p = Math.Clamp(u, lo[i], hi[i]); if (u > p) w += u - p; else b += p - u; q += Math.Abs(p - m[i]) * d[i]; u = p; } if (u > 0) w += u; else b -= u; return (w, b, q);
    }
}
/// <summary>A level the design has to meet from one station to another: Side 0 = exactly, 1 = at least, -1 = at most.</summary>
public sealed record LevelRule(double From, double To, double Z, int Side);
/// <summary>Limits of the search. Cut and Fill are depths on the centre line; a negative Cut keeps the road that much above the ground.</summary>
public sealed record GradeLimits(double Speed, double MaxGrade, double MinGrade, double Gap) { public double? Cut { get; init; } public double? Fill { get; init; } public LevelRule[] Rules { get; init; } = Array.Empty<LevelRule>(); }

public static class Economy
{
    public static EarthBill Bill(IReadOnlyList<VolRow> v, double factor, EarthPrices p)
    {
        int n = Math.Max(0, v.Count - 1); var d = new double[n]; var m = new double[n]; double M(VolRow r) => r.CumCut * p.Usable - r.CumFill * factor; for (int i = 0; i < n; i++) { d[i] = v[i + 1].S - v[i].S; m[i] = (M(v[i]) + M(v[i + 1])) / 2; }
        if (v.Count == 0) return new(0, 0, 0, 0, 0, p); double end = M(v[^1]), cut = v[^1].CumCut; var h = new HaulSolver(n); h.Run(d, m, end, p.Haul / 1000, p.Waste, p.Borrow); var (w, b, q) = h.Parts(d, m, end); return new(cut, v[^1].CumFill, b, w + cut * (1 - p.Usable), q / 1000, p);
    }
    /// <summary>"0+250 = 12.5; 1+100 > 14; 0+300 to 0+500 &lt; 11": stations are read by the caller.</summary>
    public static LevelRule[] Rules(string text, Func<string, double> station)
    {
        var r = new List<LevelRule>(); foreach (var one in text.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int i = one.IndexOfAny(new[] { '=', '>', '<' }); if (i <= 0 || !double.TryParse(one[(i + 1)..].TrimStart('=').Trim(), System.Globalization.NumberStyles.Float, Geo.Inv, out var z) || !double.IsFinite(z)) throw new InvalidDataException($"\"{one}\" is not a level. Write for example: 0+250 = 12.5; 1+100 > 14; 0+300 to 0+500 > 11");
            var st = one[..i].Split(" to ", StringSplitOptions.TrimEntries); if (st.Length > 2) throw new InvalidDataException($"\"{one}\" has too many stations."); double a = station(st[0]), b = st.Length > 1 ? station(st[1]) : a; r.Add(new(Math.Min(a, b), Math.Max(a, b), z, one[i] == '=' ? 0 : one[i] == '>' ? 1 : -1));
        }
        return r.ToArray();
    }

    /// <summary>Areas of cut and fill at every station for many heights of the design above the ground, taken from real cross-sections.</summary>
    public sealed class Areas
    {
        public double[] S = null!, G = null!, D = null!; float[][] fine = null!; const double Fine = .05; internal double[][] C0 = null!, F0 = null!, C1 = null!, F1 = null!; internal bool[] Next = null!; public int Bare, Holes;
        public static Areas Make(Road road, Surface eg, IReadOnlyList<Opening>? open, Func<string, Surface?>? named, GradeLimits lim, double s0, double s1)
        {
            var al = Alignment.Of(road); double step = Math.Max(road.Interval, Math.Ceiling((s1 - s0) / 1500 / 5) * 5); var q = road with { Samples = null, Interval = step, CurveInterval = road.CurveInterval > 0 ? Math.Max(road.CurveInterval, step) : 0 };
            var gl = Export.GroundProfile(al, eg).Where(p => !double.IsNaN(p.Z)).ToList(); if (gl.Count < 2) throw new InvalidDataException("The alignment does not cross the ground surface.");
            int at = 0; double Ground(double s) { while (at < gl.Count - 2 && gl[at + 1].S < s) at++; while (at > 0 && gl[at].S > s) at--; var (a, b) = (gl[at], gl[at + 1]); return s <= a.S || b.S - a.S < 1e-9 ? a.Z : s >= b.S ? b.Z : a.Z + (b.Z - a.Z) * (s - a.S) / (b.S - a.S); }
            Corridor Try(Pvi[] v) => Corridor.Build(q with { Pvis = v }, eg, open, named); double g0 = Ground(s0), g1 = Ground(s1); var st = Try(new Pvi[] { new(s0, g0), new(s1, g1) }).Sections.Select(x => x.S).Append(s0).Append(s1).Distinct().OrderBy(x => x).ToList(); for (int i = st.Count - 2; i > 0; i--) if (st[i + 1] - st[i] < 1e-5) st.RemoveAt(i);
            var o = new Areas { S = st.ToArray(), G = st.Select(Ground).ToArray() }; var up = new[] { (.1, 1.0), (.25, 3), (.5, 6), (1, 12), (2, 20), (5, 40) }; var side = new List<double>(); double x = 0; foreach (var (k, to) in up) while (x < to - 1e-9) side.Add(x += k);
            List<double> Side(double? most) { var l = side; if (most is { } m) { int k = side.FindIndex(y => y >= m); if (k >= 0) l = side.Take(k + 1).ToList(); } return l; } o.D = Side(lim.Cut is { } c ? Math.Max(c, .25) : null).Select(y => -y).Reverse().Append(0).Concat(Side(lim.Fill is { } f ? Math.Max(f, .25) : null)).ToArray();
            int n = st.Count, w = o.D.Length; double[][] Grid() => Enumerable.Range(0, n).Select(_ => new double[w]).ToArray(); o.C0 = Grid(); o.F0 = Grid(); o.C1 = Grid(); o.F1 = Grid(); o.Next = new bool[n]; var index = new Dictionary<double, int>(); for (int i = 0; i < n; i++) index[st[i]] = i; var none = new bool[n]; var ok = new int[n];
            Parallel.For(0, w, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, j =>
            {
                var sec = Try(st.Select((s, i) => new Pvi(s, o.G[i] + o.D[j])).ToArray()).Sections; var a = new XSection?[n]; var b = new XSection?[n]; foreach (var y in sec) if (index.TryGetValue(y.S, out var i)) { a[i] ??= y; b[i] = y; }
                for (int i = 0; i < n; i++)
                {
                    if (a[i] is not { } p || b[i] is not { } r) { if (j == 0) none[i] = true; continue; } bool good = p.Ok && r.Ok; if (good) Interlocked.Increment(ref ok[i]); (o.C0[i][j], o.F0[i][j], o.C1[i][j], o.F1[i][j]) = good ? (p.Cut, p.Fill, r.Cut, r.Fill) : (double.NaN, 0, double.NaN, 0);
                    if (j == 0 && i + 1 < n) o.Next[i] = a[i + 1] is { } e && e.Run == r.Run;
                }
            });
            for (int i = 0; i < n; i++) if (none[i]) o.Holes++; else if (ok[i] == 0) { o.Bare++; Array.Clear(o.C0[i]); Array.Clear(o.C1[i]); Array.Clear(o.F0[i]); Array.Clear(o.F1[i]); }
            if (o.Bare == n) throw new InvalidDataException("No cross-section reaches the ground surface."); o.Even(); return o;
        }
        /// <summary>The same on even steps, for a quick look: cut and fill before and after the station.</summary>
        void Even()
        {
            int n = (int)Math.Round((D[^1] - D[0]) / Fine) + 1; fine = new float[S.Length][]; Parallel.For(0, S.Length, i => { var t = fine[i] = new float[n * 4]; int a = 0; for (int j = 0; j < n; j++) { double d = D[0] + j * Fine; while (a < D.Length - 2 && D[a + 1] <= d) a++; double q = Math.Clamp((d - D[a]) / (D[a + 1] - D[a]), 0, 1); void P(int k, double[] v) => t[j * 4 + k] = (float)(v[a] + (v[a + 1] - v[a]) * q); P(0, C0[i]); P(1, F0[i]); P(2, C1[i]); P(3, F1[i]); } });
        }
        internal bool At(int i, double z, out double c0, out double f0, out double c1, out double f1)
        {
            var t = fine[i]; double d = z - G[i], x = (d - D[0]) / Fine; int n = t.Length / 4; if (x >= -.02 && x <= n - .98) { int j = Math.Clamp((int)x, 0, n - 2); float q = (float)Math.Clamp(x - j, 0, 1); j *= 4; c0 = t[j] + (t[j + 4] - t[j]) * q; if (!double.IsNaN(c0)) { f0 = t[j + 1] + (t[j + 5] - t[j + 1]) * q; c1 = t[j + 2] + (t[j + 6] - t[j + 2]) * q; f1 = t[j + 3] + (t[j + 7] - t[j + 3]) * q; return true; } }
            double s = d * d * 2; c0 = c1 = d < 0 ? s : 0; f0 = f1 = d > 0 ? s : 0; return false;
        }
    }

    public sealed record Found(Pvi[] V, double Broken, double Cost, int Tried);
    /// <summary>One set of PVIs under trial. Kept ones neither move nor go. X = curve lengths wanted where the shortest allowed is less.</summary>
    sealed class Trial { public double[] S = null!, Z = null!, X = null!; public bool[] Hold = null!, Ends = null!; public Trial Copy() => new() { S = (double[])S.Clone(), Z = (double[])Z.Clone(), X = (double[])X.Clone(), Hold = (bool[])Hold.Clone(), Ends = Ends }; }

    sealed class Judge
    {
        readonly Areas a; readonly EarthPrices p; readonly GradeLimits lim; readonly double factor; readonly HaulSolver haul; readonly double[] d, m, z, c0, f0, c1, f1, w0, w1; readonly bool[] ok; readonly List<LevelRule>?[] at; readonly List<(double S, LevelRule R)> between = new(); public double[] L = Array.Empty<double>(); public int Count;
        public Judge(Areas a, EarthPrices p, GradeLimits lim, double factor)
        {
            (this.a, this.p, this.lim, this.factor) = (a, p, lim, factor); int n = a.S.Length; haul = new(n); d = new double[n - 1]; m = new double[n - 1]; z = new double[n]; Array.Fill(z, double.NaN); c0 = new double[n]; f0 = new double[n]; c1 = new double[n]; f1 = new double[n]; w0 = new double[n]; w1 = new double[n]; ok = new bool[n]; at = new List<LevelRule>?[n]; for (int i = 0; i + 1 < n; i++) { d[i] = a.S[i + 1] - a.S[i]; if (a.Next[i]) { w1[i] = d[i] / 2; w0[i + 1] = d[i] / 2; } }
            foreach (var r in lim.Rules) { between.Add((r.From, r)); if (r.To > r.From) between.Add((r.To, r)); for (int i = 0; i < n; i++) if (a.S[i] > r.From && a.S[i] < r.To) (at[i] ??= new()).Add(r); }
        }
        static double Room(double a, double b) => Math.Floor(Math.Min(a, b) / 10) * 10;
        static double Miss(LevelRule r, double z) => r.Side == 0 ? Math.Abs(z - r.Z) : Math.Max(0, (r.Z - z) * r.Side);
        public static double Curve(double g1, double g2, double speed) { double A = Math.Abs(g2 - g1) * 100; return A < 1e-3 ? 0 : Math.Ceiling(Math.Max(DesignCheck.MinK(speed, g2 < g1) * A, .6 * speed) / 10 - 1e-9) * 10; }
        double Z(Trial t, double s) { int n = t.S.Length, i = 0; while (i < n - 2 && s > t.S[i + 1]) i++; return Z(t, i, s); }
        double Z(Trial t, int i, double s)
        {
            double g = (t.Z[i + 1] - t.Z[i]) / (t.S[i + 1] - t.S[i]), z = t.Z[i] + g * (s - t.S[i]), x = L[i] / 2 - (s - t.S[i]); if (x > 0 && L[i] > 0) z += (g - (t.Z[i] - t.Z[i - 1]) / (t.S[i] - t.S[i - 1])) * x * x / (2 * L[i]);
            x = L[i + 1] / 2 - (t.S[i + 1] - s); if (x > 0 && L[i + 1] > 0) z += ((t.Z[i + 2] - t.Z[i + 1]) / (t.S[i + 2] - t.S[i + 1]) - g) * x * x / (2 * L[i + 1]); return z;
        }
        public (double Broken, double Cost) Of(Trial t)
        {
            Count++; int n = t.S.Length; double bad = 0; if (L.Length != n) L = new double[n]; double G(int i) => (t.Z[i + 1] - t.Z[i]) / (t.S[i + 1] - t.S[i]); for (int i = 1; i < n; i++) if (t.S[i] - t.S[i - 1] < 1) return (1e9, 1e30);
            L[0] = L[n - 1] = 0; for (int i = 1; i < n - 1; i++) L[i] = Curve(G(i - 1), G(i), lim.Speed) is > 0 and var need ? Math.Max(need, Math.Min(t.X[i], t.Hold[i] ? t.X[i] : Room(t.S[i] - t.S[i - 1], t.S[i + 1] - t.S[i]))) : 0;
            for (int i = 0; i + 1 < n; i++) { double gap = t.S[i + 1] - t.S[i]; bad += Math.Max(0, (L[i] + L[i + 1]) / 2 - gap) / 10; if (t.Hold[i] && t.Hold[i + 1] && !(t.Ends[0] && i == 0) && !(t.Ends[1] && i == n - 2)) continue; if (n > 2) bad += Math.Max(0, lim.Gap - gap) / 10; double g = Math.Abs(G(i)) * 100; bad += Math.Max(0, g - lim.MaxGrade - 1e-9) + Math.Max(0, lim.MinGrade - g - 1e-9); }
            double cut = 0, fill = 0, c = 0, f = 0; int k = 0; for (int i = 0; i < z.Length; i++)
            {
                double s = a.S[i]; while (k < n - 2 && s > t.S[k + 1]) k++; double y = Z(t, k, s); if (y != z[i]) { z[i] = y; ok[i] = a.At(i, y, out c0[i], out f0[i], out c1[i], out f1[i]); } if (!ok[i]) bad += 1;
                double h = y - a.G[i]; if (lim.Cut is { } lc) bad += Math.Max(0, -h - lc - 1e-6); if (lim.Fill is { } lf) bad += Math.Max(0, h - lf - 1e-6);
                double q = cut * p.Usable - fill * factor; cut += c0[i] * w0[i]; fill += f0[i] * w0[i]; if (i > 0) { m[i - 1] = (q0 + cut * p.Usable - fill * factor) / 2; } q0 = cut * p.Usable - fill * factor; cut += c1[i] * w1[i]; fill += f1[i] * w1[i]; c = cut; f = fill;
            }
            for (int i = 0; i < at.Length; i++) if (at[i] is { } l) foreach (var r in l) bad += 10 * Miss(r, z[i]); foreach (var (s, r) in between) bad += 10 * Math.Max(0, Miss(r, Z(t, s)) - .005 * (r.Side == 0 ? 1 : 0));
            return (bad, c * p.Cut + f * p.Fill + c * (1 - p.Usable) * p.Waste + haul.Run(d, m, c * p.Usable - f * factor, p.Haul / 1000, p.Waste, p.Borrow));
        }
        double q0;

        /// <summary>Cheapest smooth line whose grade changes no faster than the curves allow, from levels and grades on a fine grid. It shows where the PVIs belong.</summary>
        (double[] S, double[] Z) Line(double from, double to, double[] worth, double? zs, double? ze)
        {
            double len = to - from, kc = DesignCheck.MinK(lim.Speed, true), ks = DesignCheck.MinK(lim.Speed, false), kk = Math.Max(kc, ks); int n = Math.Max(2, (int)Math.Round(len / Math.Max(kk > 40 ? 50 : 25, len / 400))); double h = len / n, dg = Math.Min(.4, h / kk / 3); int gm = Math.Max(1, (int)Math.Floor(lim.MaxGrade / dg)), gn = 2 * gm + 1; double dz = dg / 100 * h / 2, fine = 1e3 * (p.Cut + p.Fill + p.Borrow + p.Waste + 1); int up = Math.Max(1, (int)(h / ks / dg)), down = Math.Max(1, (int)(h / kc / dg));
            var st = Enumerable.Range(0, n + 1).Select(i => from + h * i).ToArray(); double Mid(double s, double r) { double t = 0; int c = 0; for (int i = 0; i < a.S.Length; i++) if (Math.Abs(a.S[i] - s) <= r) { t += a.G[i]; c++; } return c > 0 ? t / c : a.G[Array.FindIndex(a.S, x => x >= s) is >= 0 and var q ? q : ^1]; }
            var mid = st.Select(s => Mid(s, 400)).ToArray(); double reach = 2; for (int i = 0; i < a.S.Length; i++) if (a.S[i] >= from && a.S[i] <= to) reach = Math.Max(reach, Math.Abs(a.G[i] - mid[Math.Clamp((int)Math.Round((a.S[i] - from) / h), 0, n)]) + 2); if (lim.Cut is < 0 and var lc) reach -= lc; foreach (var (s, q) in between) if (s >= from && s <= to) reach = Math.Max(reach, Math.Abs(q.Z - mid[(int)Math.Round((s - from) / h)]) + 1); int half = (int)Math.Clamp(reach / dz, 20, 450), zn = 2 * half + 1; double z0 = zs ?? mid[0]; var off = mid.Select(m => (int)Math.Round((m - z0) / dz) - half).ToArray();
            // costs of every section on the fine levels, so that the search only looks them up
            var own = new List<(double Ds, float[] C, int O)>[n + 1]; for (int k = 0; k <= n; k++) own[k] = new(); void Put(int k, double ds, Func<double, double> f) { int pad = (int)Math.Ceiling(Math.Abs(ds) * lim.MaxGrade / 100 / dz) + 1; var t = new float[zn + 2 * pad]; for (int j = 0; j < t.Length; j++) t[j] = (float)f(z0 + (off[k] + j - pad) * dz); own[k].Add((ds, t, pad)); }
            for (int i = 0; i < a.S.Length; i++) if (a.S[i] >= from - 1e-6 && a.S[i] <= to + 1e-6) { int k = Math.Clamp((int)Math.Round((a.S[i] - from) / h), 0, n), q = i; Put(k, a.S[i] - st[k], y => Section(q, y, worth[q], fine)); } foreach (var (s, q) in between) if (s >= from && s <= to) { int k = (int)Math.Round((s - from) / h); Put(k, s - st[k], y => 10 * fine * Miss(q, y)); } if (ze is { } e) Put(n, 0, y => 10 * fine * Math.Max(0, Math.Abs(y - e) - dz));
            var was = new float[zn * gn]; var now = new float[zn * gn]; var via = new sbyte[n + 1][]; void Add(int k, float[] v) { foreach (var (ds, t, pad) in own[k]) for (int g = 0; g < gn; g++) { int sh = (int)Math.Round((g - gm) * dg / 100 * ds / dz) + pad; for (int j = 0; j < zn; j++) v[j * gn + g] += t[j + sh]; } }
            if (zs != null) { Array.Fill(was, float.PositiveInfinity); int j = -off[0]; for (int g = 0; g < gn; g++) was[j * gn + g] = 0; } Add(0, was);
            for (int k = 1; k <= n; k++)
            {
                var v = via[k] = new sbyte[zn * gn]; Array.Fill(now, float.PositiveInfinity); int sh = off[k - 1] - off[k]; for (int j = 0; j < zn; j++) for (int g = 0; g < gn; g++) { float c = was[j * gn + g]; if (float.IsPositiveInfinity(c)) continue; for (int q = Math.Max(0, g - down); q <= Math.Min(gn - 1, g + up); q++) { int to_ = j + sh + (g - gm) + (q - gm); if (to_ < 0 || to_ >= zn) continue; int x = to_ * gn + q; if (c < now[x]) { now[x] = c; v[x] = (sbyte)(q - g); } } }
                Add(k, now); (was, now) = (now, was);
            }
            int at = Array.IndexOf(was, was.Min()); var res = new double[n + 1]; for (int k = n; k >= 0; k--) { int j = at / gn, g = at % gn; res[k] = z0 + (off[k] + j) * dz; if (k == 0) break; int g1 = g - via[k][at], j1 = j - (off[k - 1] - off[k]) - (g1 - gm) - (g - gm); at = j1 * gn + g1; } return (st, res);
        }
        /// <summary>True cost of a smooth line, haul included.</summary>
        double LineCost(double[] s, double[] y) { double cut = 0, fill = 0, bad = 0; for (int i = 0; i < z.Length; i++) { int k = Math.Clamp(Array.FindLastIndex(s, x => x <= a.S[i] + 1e-9), 0, s.Length - 2); double v = y[k] + (y[k + 1] - y[k]) * (a.S[i] - s[k]) / (s[k + 1] - s[k]); if (!a.At(i, v, out var x0, out var y0, out var x1, out var y1)) bad++; (c0[i], f0[i], c1[i], f1[i], z[i]) = (x0, y0, x1, y1, double.NaN); double p0 = cut * p.Usable - fill * factor; cut += x0 * w0[i]; fill += y0 * w0[i]; double q = cut * p.Usable - fill * factor; if (i > 0) m[i - 1] = (q0 + q) / 2; q0 = q; cut += x1 * w1[i]; fill += y1 * w1[i]; } q0 = cut * p.Usable - fill * factor; return cut * p.Cut + fill * p.Fill + bad * 1e6 + haul.Run(d, m, q0, p.Haul / 1000, p.Waste, p.Borrow); }
        double Section(int i, double y, double worth, double fine) { bool good = a.At(i, y, out var x0, out var y0, out var x1, out var y1); double cu = x0 * w0[i] + x1 * w1[i], fi = y0 * w0[i] + y1 * w1[i], h = y - a.G[i], bad = good ? 0 : 1; if (lim.Cut is { } lc) bad += Math.Max(0, -h - lc); if (lim.Fill is { } lf) bad += Math.Max(0, h - lf); if (at[i] is { } l) foreach (var r in l) bad += 10 * Miss(r, y); return cu * (p.Cut + (1 - p.Usable) * p.Waste - p.Usable * worth) + fi * (p.Fill + factor * worth) + bad * fine; }
        /// <summary>PVIs where the smooth line bends most, no closer than asked.</summary>
        static Trial FromLine(Trial frame, int first, int last, double[] s, double[] z, double gap, double? zs, double? ze)
        {
            var b = new List<(double S, double A, double B, double E)>(); int n = s.Length; for (int i = 1; i < n - 1; i++) { double A = (z[i + 1] - z[i]) / (s[i + 1] - s[i]) - (z[i] - z[i - 1]) / (s[i] - s[i - 1]); if (Math.Abs(A) < 1e-9) continue; if (b.Count > 0 && Math.Sign(b[^1].A) == Math.Sign(A) && s[i] - b[^1].E < (s[1] - s[0]) * 1.5) { var q = b[^1]; b[^1] = ((q.S * q.A + s[i] * A) / (q.A + A), q.A + A, q.B, s[i]); } else b.Add((s[i], A, s[i], s[i])); }
            while (b.Count > 0)
            {
                int w = -1; double small = double.MaxValue; for (int i = 0; i <= b.Count; i++) { double g = (i < b.Count ? b[i].S : s[^1]) - (i > 0 ? b[i - 1].S : s[0]); if (g < gap && g < small) (w, small) = (i, g); } if (w < 0) break; if (w == 0) { b.RemoveAt(0); continue; } if (w == b.Count) { b.RemoveAt(w - 1); continue; }
                var (x, y) = (b[w - 1], b[w]); double t = Math.Abs(x.A) + Math.Abs(y.A); b[w - 1] = ((x.S * Math.Abs(x.A) + y.S * Math.Abs(y.A)) / t, x.A + y.A, x.B, y.E); b.RemoveAt(w); if (Math.Abs(b[w - 1].A) < 1e-4) b.RemoveAt(w - 1);
            }
            var at = b.Select(q => Math.Round(q.S)).Prepend(s[0]).Append(s[^1]).ToArray(); var v = Grade.Fit(s.Zip(z).ToList(), at, false); int m = v.Length; var S = frame.S.Take(first).Concat(at).Concat(frame.S.Skip(last + 1)).ToArray(); var Z = frame.Z.Take(first).Concat(v.Select((q, i) => i == 0 && zs != null ? zs.Value : i == m - 1 && ze != null ? ze.Value : Math.Round(q.Z, 2))).Concat(frame.Z.Skip(last + 1)).ToArray();
            var X = frame.X.Take(first + 1).Concat(b.Select(q => Math.Floor((q.E - q.B) / 10) * 10)).Concat(frame.X.Skip(last)).ToArray(); for (int i = first + 1; i < first + m - 1; i++) X[i] = Math.Max(0, Math.Min(X[i], Math.Floor(Math.Min(S[i] - S[i - 1], S[i + 1] - S[i]) / 10) * 10)); return new() { S = S, Z = Z, X = X, Hold = frame.Hold.Take(first + 1).Concat(b.Select(_ => false)).Concat(frame.Hold.Skip(last)).ToArray(), Ends = frame.Ends };
        }
        /// <summary>Moves the price of good material towards what the last line judged asks for: up where it is short, down where it is left over; never steeper than the price of haul.</summary>
        void Settle(double[] w, double rate)
        {
            int n = w.Length; double h = p.Haul / 1000, range = p.Borrow + p.Waste, sum = 0; var need = new double[n]; for (int i = 0; i < n; i++) { double c = c0[i] * w0[i] + c1[i] * w1[i], f = f0[i] * w0[i] + f1[i] * w1[i]; need[i] = f * factor - c * p.Usable; sum += c + f; } if (sum <= 0) return; double len = a.S[^1] - a.S[0], win = h > 0 ? Math.Clamp(range / h / 4, 100, len) : 100, mean = sum / len;
            var cum = new double[n + 1]; for (int i = 0; i < n; i++) cum[i + 1] = cum[i] + need[i]; int lo = 0, hi = 0; for (int i = 0; i < n; i++) { while (a.S[lo] < a.S[i] - win) lo++; while (hi < n && a.S[hi] <= a.S[i] + win) hi++; w[i] += rate * range * Math.Clamp((cum[hi] - cum[lo]) / Math.Max(1, Math.Min(len, a.S[hi - 1] - a.S[lo])) / mean, -1, 1); }
            var up = (double[])w.Clone(); var dn = (double[])w.Clone(); for (int i = 1; i < n; i++) { up[i] = Math.Min(up[i], up[i - 1] + h * d[i - 1]); dn[i] = Math.Max(dn[i], dn[i - 1] - h * d[i - 1]); } for (int i = n - 2; i >= 0; i--) { up[i] = Math.Min(up[i], up[i + 1] + h * d[i]); dn[i] = Math.Max(dn[i], dn[i + 1] - h * d[i]); } for (int i = 0; i < n; i++) w[i] = Math.Clamp((up[i] + dn[i]) / 2, -p.Waste, p.Borrow);
        }
        /// <summary>Smooth lines made in turn while the price of the material settles; the best three, with their prices.</summary>
        public List<(double[] S, double[] Z, double[] Worth, double Cost)> Lines(double from, double to, double? zs, double? ze, CancellationToken stop)
        {
            var w = new double[z.Length]; Array.Fill(w, Math.Clamp((p.Cut - p.Fill) / 2, -p.Waste, p.Borrow)); var o = new List<(double[], double[], double[], double Cost)>(); for (int k = 0; k < 14 && !stop.IsCancellationRequested; k++) { var (s, y) = Line(from, to, w, zs, ze); double c = LineCost(s, y); o.Add((s, y, (double[])w.Clone(), c)); Settle(w, .4 / (1 + k * .35)); }
            return o.OrderBy(x => x.Cost).Take(3).ToList();
        }
        public Trial Pvis(Trial frame, int first, int last, (double[] S, double[] Z, double[] Worth, double Cost) line, double close, double? zs, double? ze, CancellationToken stop) => Polish(FromLine(frame, first, last, line.S, line.Z, Math.Max(lim.Gap, 1) * close, zs, ze), (double[])line.Worth.Clone(), stop);
        /// <summary>One more PVI in the middle after the i-th, dz above the grade.</summary>
        static Trial With(Trial t, int i, double dz)
        { double s = Math.Round((t.S[i] + t.S[i + 1]) / 2), y = Math.Round(t.Z[i] + (t.Z[i + 1] - t.Z[i]) * (s - t.S[i]) / (t.S[i + 1] - t.S[i]) + dz, 3); var S = t.S.ToList(); S.Insert(i + 1, s); var Z = t.Z.ToList(); Z.Insert(i + 1, y); var X = t.X.ToList(); X.Insert(i + 1, 0); var H = t.Hold.ToList(); H.Insert(i + 1, false); return new() { S = S.ToArray(), Z = Z.ToArray(), X = X.ToArray(), Hold = H.ToArray(), Ends = t.Ends };
        }
        /// <summary>All PVIs moved together with their curves, on finer and finer steps, while the price of the material keeps settling.</summary>
        public Trial Polish(Trial t, double[] w, CancellationToken stop, bool again = false)
        {
            var best = t; var top = Of(t); var plan = new[] { (4.0, 60.0), (3, 50), (2, 40), (1.5, 30), (1, 30), (1, 20), (.7, 20), (.5, 15), (.4, 10), (.3, 10), (.2, 5), (.15, 5), (.1, 3), (.05, 2) }; for (int k = again ? 6 : 0; k < plan.Length && !stop.IsCancellationRequested; k++)
            {
                if (k is 1 or 5) for (int i = t.S.Length - 2; i >= 0; i--) if (!(t.Hold[i] && t.Hold[i + 1]) && t.S[i + 1] - t.S[i] >= 2 * lim.Gap) t = With(t, i, 0);
                t = Joint(t, w, 13, plan[k].Item1, 1, 0); t = Joint(t, w, 5, plan[k].Item1 / 2, 5, plan[k].Item2); var v = Of(t); if (v.Broken < top.Broken - 1e-9 || v.Broken <= top.Broken + 1e-9 && v.Cost < top.Cost) (best, top) = (t, v); Settle(w, .05 / (1 + k * .4));
            }
            return best;
        }
        /// <summary>The best choice for every PVI among a few places around it, all at once: each cost depends on a PVI and its two neighbours only.</summary>
        Trial Joint(Trial t, double[] w, int nz, double span, int ns, double slide)
        {
            int n = t.S.Length; if (n < 3) ns = 1; double fine = 1e5 * (p.Cut + p.Fill + p.Borrow + p.Waste + 1); var c = new (double S, double Z)[n][]; for (int k = 0; k < n; k++)
            { if (t.Hold[k]) { c[k] = new[] { (t.S[k], t.Z[k]) }; continue; } var l = new List<(double, double)>(); int m = k == 0 || k == n - 1 ? 1 : ns; for (int i = 0; i < m; i++) for (int j = 0; j < nz; j++) { double s = m == 1 ? t.S[k] : Math.Round(t.S[k] + slide * (i - m / 2) / (m / 2)); l.Add((s, Math.Round(t.Z[k] + span * (j - nz / 2) / (nz / 2), 3))); } c[k] = l.ToArray(); }
            int First(double s) { int lo = 0, hi = a.S.Length; while (lo < hi) { int m = (lo + hi) / 2; if (a.S[m] < s) lo = m + 1; else hi = m; } return lo; }
            var was = new double[c[0].Length, c[1].Length]; var via = new int[n][,]; double Part(double from, double to, (double S, double Z) q, double g1, double g2, double L) // cost of what lies between two stations around PVI q
            {
                double x = 0; for (int i = First(from); i < a.S.Length && a.S[i] < to; i++) { double s = a.S[i], ds = s - q.S, y = q.Z + (ds < 0 ? g1 : g2) * ds, b = L / 2 - Math.Abs(ds); if (b > 0) y += (g2 - g1) * b * b / (2 * L); x += Section(i, y, w[i], fine); }
                foreach (var (s, r) in between) if (s >= from && s < to) { double ds = s - q.S, y = q.Z + (ds < 0 ? g1 : g2) * ds, b = L / 2 - Math.Abs(ds); if (b > 0) y += (g2 - g1) * b * b / (2 * L); x += 10 * fine * Miss(r, y); } return x;
            }
            double Leg(int k, (double S, double Z) u, (double S, double Z) v, out double g) { double gap = v.S - u.S; g = 0; if (gap < 1) return 1e17; g = (v.Z - u.Z) / gap; if (t.Hold[k] && t.Hold[k + 1] && !(t.Ends[0] && k == 0) && !(t.Ends[1] && k == n - 2)) return 0; double q = Math.Abs(g) * 100; return fine * ((n > 2 ? Math.Max(0, lim.Gap - gap) / 10 : 0) + Math.Max(0, q - lim.MaxGrade) + Math.Max(0, lim.MinGrade - q)); }
            for (int i = 0; i < c[0].Length; i++) for (int j = 0; j < c[1].Length; j++) { var (u, v) = (c[0][i], c[1][j]); was[i, j] = Leg(0, u, v, out var g); if (was[i, j] < 1e17) was[i, j] += Part(double.MinValue, n == 2 ? double.MaxValue : (u.S + v.S) / 2, u, g, g, 0); }
            for (int k = 1; k < n - 1; k++)
            {
                int A = c[k - 1].Length, B = c[k].Length, C = c[k + 1].Length; var now = new double[B, C]; var back = via[k] = new int[B, C]; var prev = was; for (int i = 0; i < B; i++) for (int j = 0; j < C; j++) { var (q, v) = (c[k][i], c[k + 1][j]); double leg = Leg(k, q, v, out var g2), top = double.MaxValue; if (leg >= 1e17) { now[i, j] = 1e18; continue; } if (k == n - 2) leg += Part((q.S + v.S) / 2, double.MaxValue, v, g2, g2, 0);
                    for (int h = 0; h < A; h++) { if (prev[h, i] >= 1e17) continue; var u = c[k - 1][h]; double gap = q.S - u.S; if (gap < 1) continue; double g1 = (q.Z - u.Z) / gap, L = Curve(g1, g2, lim.Speed); if (L > 0) L = Math.Max(L, t.Hold[k] ? t.X[k] : Math.Min(t.X[k], Room(gap, v.S - q.S))); double x = prev[h, i] + leg + fine * Math.Max(0, L - Math.Min(gap, v.S - q.S)) / 10; x += Part((u.S + q.S) / 2, (q.S + v.S) / 2, q, g1, g2, L); if (x < top) { top = x; back[i, j] = h; } } now[i, j] = top == double.MaxValue ? 1e18 : top; } was = now;
            }
            int bi = 0, bj = 0; for (int i = 0; i < was.GetLength(0); i++) for (int j = 0; j < was.GetLength(1); j++) if (was[i, j] < was[bi, bj]) (bi, bj) = (i, j); var o = t.Copy(); var pick = new int[n]; pick[n - 1] = bj; pick[n - 2] = bi; for (int k = n - 2; k > 0; k--) pick[k - 1] = via[k][pick[k], pick[k + 1]]; for (int k = 0; k < n; k++) (o.S[k], o.Z[k]) = c[k][pick[k]]; return o;
        }
        /// <summary>Cheapest chain of grades on a grid of levels, with a price of good material at every station.</summary>
        public Trial Chain(Trial frame, int first, int last, int parts, double[] worth, double? zs, double? ze)
        {
            int n = parts + 1; var st = Enumerable.Range(0, n).Select(i => i == 0 ? frame.S[first] : i == parts ? frame.S[last] : Math.Round(frame.S[first] + (frame.S[last] - frame.S[first]) * i / parts)).ToArray(); double D = (st[^1] - st[0]) / parts, fine = 1e4 * (p.Cut + p.Fill + p.Borrow + p.Waste + 1); const int J = 41;
            var lev = new double[n][]; for (int k = 0; k < n; k++) { if (k == 0 && zs is { } u) { lev[k] = new[] { u }; continue; } if (k == parts && ze is { } v) { lev[k] = new[] { v }; continue; } double lo = double.MaxValue, hi = double.MinValue; for (int i = 0; i < a.S.Length; i++) if (Math.Abs(a.S[i] - st[k]) <= D * 1.5 + 1) { lo = Math.Min(lo, a.G[i]); hi = Math.Max(hi, a.G[i]); } if (lim.Cut is { } lc && lc < 0) { lo -= lc; hi -= lc; } foreach (var r in lim.Rules) if (r.To >= st[k] - D && r.From <= st[k] + D) { lo = Math.Min(lo, r.Z); hi = Math.Max(hi, r.Z); } lo -= 1.5; hi += 1.5; lev[k] = Enumerable.Range(0, J).Select(j => Math.Round(lo + (hi - lo) * j / (J - 1), 2)).ToArray(); }
            double Sec(int i, double y) => Section(i, y, worth[i], fine);
            var from = new List<int[,]>(); double[,]? was = null; for (int k = 0; k + 1 < n; k++)
            {
                double len = st[k + 1] - st[k]; int A = lev[k].Length, B = lev[k + 1].Length; var own = new double[A, B]; var idx = Enumerable.Range(0, a.S.Length).Where(i => a.S[i] >= st[k] - (k == 0 ? 1e-6 : -1e-6) && a.S[i] <= st[k + 1] + 1e-6).ToArray(); var rs = between.Where(b => b.S >= st[k] && b.S <= st[k + 1]).ToArray();
                for (int i = 0; i < A; i++) for (int j = 0; j < B; j++) { double g = (lev[k + 1][j] - lev[k][i]) / len, x = (Math.Max(0, Math.Abs(g) * 100 - lim.MaxGrade) + Math.Max(0, lim.MinGrade - Math.Abs(g) * 100)) * fine; if (x > fine * 3) { own[i, j] = x * 100; continue; } foreach (var q in idx) x += Sec(q, lev[k][i] + g * (a.S[q] - st[k])); foreach (var (s, r) in rs) x += 10 * fine * Miss(r, lev[k][i] + g * (s - st[k])); own[i, j] = x; }
                var best = new double[A, B]; var via = new int[A, B]; for (int i = 0; i < A; i++) for (int j = 0; j < B; j++)
                { if (was == null) { best[i, j] = own[i, j]; continue; } double g = (lev[k + 1][j] - lev[k][i]) / len, top = double.MaxValue; double back = st[k] - st[k - 1]; for (int h = 0; h < lev[k - 1].Length; h++) { double c = was[h, i]; if (c >= top) continue; double g1 = (lev[k][i] - lev[k - 1][h]) / back, need = DesignCheck.MinK(lim.Speed, g < g1) * Math.Abs(g - g1) * 100, room = Math.Min(back, len); if (need > room) c += (need - room) / 10 * fine; if (c < top) { top = c; via[i, j] = h; } } best[i, j] = top + own[i, j]; }
                from.Add(via); was = best;
            }
            int bi = 0, bj = 0; for (int i = 0; i < was!.GetLength(0); i++) for (int j = 0; j < was.GetLength(1); j++) if (was[i, j] < was[bi, bj]) (bi, bj) = (i, j); var pick = new int[n]; pick[^1] = bj; pick[^2] = bi; for (int k = n - 2; k > 0; k--) pick[k - 1] = from[k][pick[k], pick[k + 1]];
            var S = new List<double>(); var Zs = new List<double>(); var H = new List<bool>(); for (int i = 0; i < first; i++) { S.Add(frame.S[i]); Zs.Add(frame.Z[i]); H.Add(true); } for (int k = 0; k < n; k++) { S.Add(st[k]); Zs.Add(lev[k][pick[k]]); H.Add(k == 0 ? frame.Hold[first] : k == parts && frame.Hold[last]); } for (int i = last + 1; i < frame.S.Length; i++) { S.Add(frame.S[i]); Zs.Add(frame.Z[i]); H.Add(true); }
            return new() { S = S.ToArray(), Z = Zs.ToArray(), X = new double[S.Count], Hold = H.ToArray(), Ends = frame.Ends };
        }
        /// <summary>Small moves of levels and stations, PVIs added and taken away, as long as something gets better.</summary>
        public (Trial T, double Broken, double Cost) Improve(Trial t, int budget, Random rnd, CancellationToken stop)
        {
            var (b, c) = Of(t); int end = Count + budget; bool Try(Trial q) { if (Count >= end) return false; var (x, y) = Of(q); if (x < b - 1e-9 || x <= b + 1e-9 && y < c - Math.Max(1e-6, Math.Abs(c) * 1e-7)) { (t, b, c) = (q, x, y); return true; } return false; }
            bool Lift(int i, int j, double dz) { bool any = false; while (true) { var q = t.Copy(); bool moved = false; for (int k = i; k <= j; k++) if (!q.Hold[k]) { q.Z[k] = Math.Round(q.Z[k] + dz, 3); moved = true; } if (!moved || !Try(q)) return any; any = true; } }
            bool Slide(int i, double ds) { bool any = false; while (true) { if (i == 0 || i == t.S.Length - 1 || t.Hold[i]) return any; var q = t.Copy(); double to = Math.Round(q.S[i] + ds); if (to <= q.S[i - 1] + 1 || to >= q.S[i + 1] - 1) return any; q.Z[i] = Math.Round(q.Z[i] + (ds > 0 ? (q.Z[i + 1] - q.Z[i]) / (q.S[i + 1] - q.S[i]) : (q.Z[i] - q.Z[i - 1]) / (q.S[i] - q.S[i - 1])) * (to - q.S[i]), 3); q.S[i] = to; if (!Try(q)) return any; any = true; } }
            bool Bend(int i, double dl) { bool any = false; while (true) { if (i == 0 || i == t.S.Length - 1 || t.Hold[i]) return any; Of(t); double l = L[i]; var q = t.Copy(); q.X[i] = Math.Max(0, l + dl); if (dl < 0 && t.X[i] < l || !Try(q)) return any; any = true; } }
            Trial Without(int i) => new() { S = t.S.Where((_, k) => k != i).ToArray(), Z = t.Z.Where((_, k) => k != i).ToArray(), X = t.X.Where((_, k) => k != i).ToArray(), Hold = t.Hold.Where((_, k) => k != i).ToArray(), Ends = t.Ends };
            Trial With(int i, double dz) => Judge.With(t, i, dz);
            var steps = new[] { (2.0, 80.0), (1, 40), (.5, 20), (.2, 10), (.1, 5), (.05, 5), (.02, 2), (.01, 1) }; void Down(int from, double lo, double hi)
            {
                for (int q = from; q < steps.Length; q++) for (int turn = 0; turn < 12; turn++)
                {
                    if (stop.IsCancellationRequested || Count >= end) return; var (dz, ds) = steps[q]; bool any = false; double before = c, was = b;
                    for (int i = 0; i < t.S.Length; i++) { if (t.S[i] < lo || t.S[i] > hi) continue; any |= Lift(i, i, dz) || Lift(i, i, -dz); if (i + 1 < t.S.Length) any |= Lift(i, i + 1, dz) || Lift(i, i + 1, -dz); any |= Slide(i, ds) || Slide(i, -ds); if (q < 7) any |= Bend(i, Math.Max(10, Math.Round(ds / 10) * 10)) || Bend(i, -Math.Max(10, Math.Round(ds / 10) * 10)); }
                    if (lo == double.MinValue) any |= Lift(0, t.S.Length - 1, dz) || Lift(0, t.S.Length - 1, -dz);
                    if (q < 6) for (int i = 1; i < t.S.Length - 1; i++) if (!t.Hold[i] && t.S[i] >= lo && t.S[i] <= hi && Try(Without(i))) { any = true; i--; }
                    if (q is > 0 and < 5) for (int i = 0; i + 1 < t.S.Length; i++) if (t.S[i] >= lo && t.S[i] <= hi && !(t.Hold[i] && t.Hold[i + 1]) && t.S[i + 1] - t.S[i] >= 2 * lim.Gap && (Try(With(i, dz)) || Try(With(i, -dz)))) any = true;
                    if (!any || b >= was - 1e-9 && before - c < Math.Abs(before) * 1e-5) break;
                }
            }
            Down(0, double.MinValue, double.MaxValue); while (Count < end && !stop.IsCancellationRequested) // shake it and see whether it settles lower
            {
                var (t0, b0, c0_) = (t, b, c); var q = t.Copy(); var free = Enumerable.Range(0, q.S.Length).Where(i => !q.Hold[i]).ToArray(); if (free.Length == 0) break; int at = rnd.Next(free.Length), m = 1 + rnd.Next(3); for (int k = at; k < Math.Min(free.Length, at + m); k++) { int i = free[k]; q.Z[i] = Math.Round(q.Z[i] + (rnd.NextDouble() - .5) * 4, 2); if (i > 0 && i < q.S.Length - 1) q.S[i] = Math.Round(Math.Clamp(q.S[i] + (rnd.NextDouble() - .5) * lim.Gap, q.S[i - 1] + 2, q.S[i + 1] - 2)); }
                (t, (b, c)) = (q, Of(q)); double mid = t.S[free[at]]; Down(1, mid - 3 * lim.Gap, mid + (2 + m) * lim.Gap); if (b > b0 + 1e-9 || b >= b0 - 1e-9 && c >= c0_) (t, b, c) = (t0, b0, c0_);
            }
            return (t, b, c);
        }
    }

    /// <summary>Searches for the cheapest profile. PVIs of the present design outside from-to stay; a level of null at an end is free.</summary>
    public static Found Search(Areas a, EarthPrices p, GradeLimits lim, double factor, IReadOnlyList<Pvi> present, double from, double to, double? startZ, double? endZ, CancellationToken stop = default, double effort = 1)
    {
        double s0 = a.S[0], s1 = a.S[^1]; var pv = present.OrderBy(v => v.S).ToList(); var left = pv.Where(v => v.S < from - 1e-6).ToList(); var right = pv.Where(v => v.S > to + 1e-6).ToList(); double Near(double s) => a.G[Array.FindIndex(a.S, x => x >= s - 1e-6)];
        bool own0 = left.Count == 0, own1 = right.Count == 0; if (own0) left.Add(new(s0, startZ ?? Near(s0))); if (own1) right.Insert(0, new(s1, endZ ?? a.G[^1])); int f = left.Count - 1, l = left.Count; var all = left.Concat(right).ToArray();
        var hold = all.Select((_, i) => i == f && own0 ? startZ != null : i == l && own1 ? endZ != null : true).ToArray(); var frame = new Trial { S = all.Select(v => v.S).ToArray(), Z = all.Select(v => v.Z).ToArray(), X = all.Select(v => v.L).ToArray(), Hold = hold, Ends = new[] { own0, own1 } }; double len = frame.S[l] - frame.S[f]; if (len < 10) throw new InvalidDataException("The part is too short.");
        double? zs = hold[f] ? frame.Z[f] : null, ze = hold[l] ? frame.Z[l] : null; var jobs = new List<Func<Judge, Trial>>(); int most = Math.Max(1, (int)Math.Floor(len / Math.Max(lim.Gap, 1))); var lines = new Judge(a, p, lim, factor).Lines(frame.S[f], frame.S[l], zs, ze, stop); foreach (var ln in lines.Take(len > 4000 ? 1 : 2)) foreach (var close in new[] { 1, 1.4, 2 }) { var (q, k) = (ln, close); jobs.Add(j => j.Pvis(frame, f, l, q, k, zs, ze, stop)); }
        foreach (var parts in new[] { most, Math.Max(1, most / 2) }.Distinct()) { int n = parts; jobs.Add(j => j.Polish(j.Chain(frame, f, l, n, lines[0].Worth, zs, ze), (double[])lines[0].Worth.Clone(), stop)); }
        var inner = pv.Where(v => v.S > frame.S[f] + 1 && v.S < frame.S[l] - 1).ToList(); if (inner.Count > 0) { var v = left.Concat(inner).Concat(right).ToArray(); var h = hold.Take(l).Concat(inner.Select(_ => false)).Concat(hold.Skip(l)).ToArray(); jobs.Add(_ => new() { S = v.Select(x => x.S).ToArray(), Z = v.Select(x => x.Z).ToArray(), X = v.Select(x => x.L).ToArray(), Hold = h, Ends = frame.Ends }); }
        int budget = Math.Clamp((int)(1e7 / a.S.Length), 4000, 60000); budget = Math.Max(500, (int)(budget * effort)); var got = new (Trial T, double B, double C, double[] L, int N)[jobs.Count];
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i => { var j = new Judge(a, p, lim, factor); var (t, b, c) = j.Improve(jobs[i](j), budget, new Random(1000 + i), stop); j.Of(t); got[i] = (t, b, c, (double[])j.L.Clone(), j.Count); });
        // the best few once more, all PVIs together and then one by one
        var second = got.OrderBy(g => g.B > 1e-6 ? g.B * 1e15 : g.C).GroupBy(g => Math.Round(g.C, 2)).Select(g => g.First()).Take(4).ToArray(); var fin = new (Trial T, double B, double C, double[] L, int N)[second.Length];
        Parallel.For(0, second.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i => { var j = new Judge(a, p, lim, factor); var t = j.Polish(second[i].T, (double[])lines[0].Worth.Clone(), stop, true); var (x, b, c) = j.Improve(t, budget, new Random(2000 + i), stop); j.Of(x); fin[i] = (x, b, c, (double[])j.L.Clone(), j.Count); });
        got = got.Concat(fin).ToArray();
        double least = got.Min(g => g.B); var win = got.Where(g => g.B <= least + 1e-6).MinBy(g => g.C); return new(win.T.S.Select((s, i) => new Pvi(s, win.T.Z[i], win.L[i])).ToArray(), win.B, win.C, got.Sum(g => g.N));
    }

    /// <summary>Which limits a profile breaks, in words.</summary>
    public static List<string> Broken(IReadOnlyList<Pvi> v, GradeLimits lim, Areas a, Func<double, string> sta)
    {
        var o = new List<string>(); var pr = new Profile(v); string F(double x) => x.ToString("0.00", Geo.Inv); foreach (var e in pr.Errors) o.Add(e); for (int i = 1; i < pr.V.Length; i++) { double g = (pr.V[i].Z - pr.V[i - 1].Z) / (pr.V[i].S - pr.V[i - 1].S) * 100; string w = $"{sta(pr.V[i - 1].S)} to {sta(pr.V[i].S)}: grade {F(g)}%"; if (Math.Abs(g) > lim.MaxGrade + .005) o.Add($"{w} is above {F(lim.MaxGrade)}%."); if (Math.Abs(g) < lim.MinGrade - .005) o.Add($"{w} is below {F(lim.MinGrade)}%."); if (pr.V.Length > 2 && pr.V[i].S - pr.V[i - 1].S < lim.Gap - .5) o.Add($"{sta(pr.V[i - 1].S)} to {sta(pr.V[i].S)}: the PVIs are closer than {F(lim.Gap)} m."); }
        foreach (var c in pr.Curves) if (c.K < DesignCheck.MinK(lim.Speed, c.Crest) - .01) o.Add($"{sta(pr.V[c.Index].S)}: K {F(c.K)} is below {F(DesignCheck.MinK(lim.Speed, c.Crest))}.");
        var h = a.S.Select((s, i) => (S: s, H: pr.ZAt(s) - a.G[i])).Where(x => x.H != null).Select(x => (x.S, H: x.H!.Value)).ToList(); if (h.Count > 0) { var (lo, hi) = (h.MinBy(x => x.H), h.MaxBy(x => x.H)); if (lim.Cut is { } c && -lo.H > c + .01) o.Add($"{sta(lo.S)}: {(lo.H < 0 ? $"cut {F(-lo.H)}" : $"only {F(lo.H)}")} m{(c < 0 ? $" above the ground; at least {F(-c)} m is asked" : $"; the most is {F(c)} m")}."); if (lim.Fill is { } f && hi.H > f + .01) o.Add($"{sta(hi.S)}: fill {F(hi.H)} m; the most is {F(f)} m."); }
        foreach (var r in lim.Rules) { double worst = 0, at = r.From; foreach (var s in a.S.Where(s => s > r.From && s < r.To).Append(r.From).Append(r.To)) if (pr.ZAt(s) is { } z) { double m = r.Side == 0 ? Math.Abs(z - r.Z) : (r.Z - z) * r.Side; if (m > worst) (worst, at) = (m, s); } if (worst > .011) o.Add($"{sta(at)}: level {F(pr.ZAt(at)!.Value)}, {F(worst)} m from {(r.Side == 0 ? "the" : r.Side > 0 ? "the least" : "the highest")} {F(r.Z)}."); } return o;
    }
}
