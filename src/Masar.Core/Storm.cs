using System.Globalization;
using System.Text;
namespace Masar.Core;

/// <summary>Rain of one return period; T (minutes) and I (mm/h) are the values it was fitted to.</summary>
public sealed record Storm(string Name, Rain Rain)
{
    public double[] T { get; init; } = Array.Empty<double>();
    public double[] I { get; init; } = Array.Empty<double>();
    /// <summary>Largest difference between the curve and the given values, as a part of the value.</summary>
    public double Off() => T.Length == 0 ? 0 : T.Zip(I).Max(x => Math.Abs(Rain.At(x.First) / x.Second - 1));
}
public static class Idf
{
    /// <summary>i = A / (t + B)^C closest to the values by least squares of the logarithms.</summary>
    public static Rain Fit(IReadOnlyList<double> t, IReadOnlyList<double> i)
    {
        if (t.Count != i.Count || t.Count < 3 || t.Any(x => !(x > 0) || x > 1e5) || i.Any(x => !(x > 0) || x > 5000)) throw new InvalidDataException("At least three durations with positive intensities are needed."); if (t.Distinct().Count() < t.Count) throw new InvalidDataException("The same duration is given twice."); int n = t.Count; var y = i.Select(v => Math.Log(v)).ToArray(); double my = y.Average();
        (double E, double A, double C) At(double b) { var x = t.Select(v => Math.Log(v + b)).ToArray(); double mx = x.Average(), sxx = 0, sxy = 0; for (int k = 0; k < n; k++) { sxx += (x[k] - mx) * (x[k] - mx); sxy += (x[k] - mx) * (y[k] - my); } double c = -sxy / sxx, a = my + c * mx, e = 0; for (int k = 0; k < n; k++) e += Math.Pow(y[k] - a + c * x[k], 2); return (e, Math.Exp(a), c); }
        double lim = 2 * t.Max(), step = lim / 400, best = 0; for (int k = 0; k <= 400; k++) if (At(k * step).E < At(best).E) best = k * step; double lo = Math.Max(0, best - step), hi = best + step; for (int k = 0; k < 80; k++) { double p = lo + (hi - lo) / 3, q = hi - (hi - lo) / 3; if (At(p).E <= At(q).E) hi = q; else lo = p; }
        double B = (lo + hi) / 2; if (At(0).E <= At(B).E) B = 0; var r = At(B); if (!(r.C > 0)) throw new InvalidDataException("The intensity must fall as the duration grows."); return new(r.A, B, r.C);
    }
    /// <summary>A table with the return periods in the first line and one duration on each other line. Spaces, tabs, commas or semicolons between the values.</summary>
    public static List<Storm> Read(string text)
    {
        var rows = text.Replace("\r", "").Split('\n').Select(l => l.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length > 1 && !l[0].StartsWith('#')).ToList(); if (rows.Count < 4) throw new InvalidDataException("Give a line with the return periods and at least three lines with a duration and its intensities."); double V(string s) => double.TryParse(s, NumberStyles.Float, Geo.Inv, out var v) && v > 0 ? v : throw new InvalidDataException($"\"{s}\" is not a positive number.");
        var head = rows[0].SkipWhile(s => !double.TryParse(s, NumberStyles.Float, Geo.Inv, out _)).Select(V).ToArray(); if (head.Length > 1 && rows.Skip(1).All(r => r.Length == head.Length)) head = head[1..]; int n = head.Length; foreach (var r in rows.Skip(1)) if (r.Length != n + 1) throw new InvalidDataException($"The line \"{string.Join(" ", r)}\" needs a duration and {n} intensit{(n == 1 ? "y" : "ies")}."); if (head.Distinct().Count() < n) throw new InvalidDataException("The same return period is given twice.");
        var t = rows.Skip(1).Select(r => V(r[0])).ToArray(); return head.Select((y, k) => { var i = rows.Skip(1).Select(r => V(r[k + 1])).ToArray(); try { return new Storm(FormattableString.Invariant($"{y:0.##} years"), Fit(t, i)) { T = t, I = i }; } catch (InvalidDataException e) { throw new InvalidDataException(FormattableString.Invariant($"{y:0.##} years: ") + e.Message); } }).ToList();
    }
    public static string Text(IReadOnlyList<Storm> s) { var g = s.Where(x => x.T.Length > 0 && x.T.SequenceEqual(s[0].T)).ToList(); if (g.Count == 0) return "years 2 5 10 25\n"; var b = new StringBuilder("years " + string.Join(" ", g.Select(x => x.Name.Split(' ')[0])) + "\n"); for (int k = 0; k < g[0].T.Length; k++) b.Append(g[0].T[k].ToString("0.###", Geo.Inv)).Append(' ').AppendJoin(' ', g.Select(x => x.I[k].ToString("0.###", Geo.Inv))).Append('\n'); return b.ToString(); }
}

/// <summary>Land that drains to a structure: its outline and the longest way of the water.</summary>
public sealed record Basin(Pt[] Ring, Pt3[] Path);
public sealed record Catchment(string Name, double Area, Basin Basin, double L, double Drop) { public double Slope => L > 0 ? Drop / L : 0; }
/// <summary>Areas in m2. Edge leaves over the edge of the surface, Held stays in hollows deeper than allowed.</summary>
public sealed record Catches(List<Catchment> At, double Cell, double Edge, double Held);
public static class Basins
{
    /// <summary>Follows a drop from the middle of every cell down the triangles until a point catches it. Hollows up to the given depth fill and spill over.</summary>
    public static Catches Find(Surface s, IReadOnlyList<(string Name, Pt P, double R)> to, double cell, double hollow, IReadOnlyList<Pt>? limit = null)
    {
        if (to.Count == 0) throw new InvalidDataException("There is no point for the water to run to."); foreach (var q in to) if (s.Find(q.P) < 0) throw new InvalidDataException($"{q.Name} is outside the surface."); var b = limit == null ? s.Bounds : Box.Of(limit); if (!(cell > 0) || (b.X1 - b.X0) / cell * ((b.Y1 - b.Y0) / cell) > 1.5e6) throw new InvalidDataException("The cells are too small for this surface.");
        int nx = Math.Max(1, (int)Math.Ceiling((b.X1 - b.X0) / cell)), ny = Math.Max(1, (int)Math.Ceiling((b.Y1 - b.Y0) / cell)), n = nx * ny; Pt C(int i) => new(b.X0 + (i % nx + .5) * cell, b.Y0 + (i / nx + .5) * cell); int Of(Pt p) => Math.Clamp((int)((p.X - b.X0) / cell), 0, nx - 1) + nx * Math.Clamp((int)((p.Y - b.Y0) / cell), 0, ny - 1);
        var z = new double[n]; Parallel.For(0, n, i => { var p = C(i); z[i] = (limit == null || Geo.Inside(p, limit) ? s.ElevationAt(p) : null) ?? double.NaN; });
        // water that stands spills over the lowest way out: filled levels and the way from cell to cell
        var seed = new Dictionary<int, int>(); for (int k = 0; k < to.Count; k++) { int c = Of(to[k].P); if (double.IsNaN(z[c])) z[c] = s.ElevationAt(to[k].P)!.Value; else z[c] = Math.Min(z[c], s.ElevationAt(to[k].P)!.Value); seed.TryAdd(c, k); }
        var full = new double[n]; var next = new int[n]; Array.Fill(next, -1); var done = new bool[n]; var heap = new PriorityQueue<int, double>(); IEnumerable<int> Round(int i) { int x = i % nx, y = i / nx; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dy != 0) && x + dx >= 0 && x + dx < nx && y + dy >= 0 && y + dy < ny) yield return i + dx + dy * nx; }
        for (int i = 0; i < n; i++) if (!double.IsNaN(z[i]) && (seed.ContainsKey(i) || i % nx == 0 || i % nx == nx - 1 || i / nx == 0 || i / nx == ny - 1 || Round(i).Any(j => double.IsNaN(z[j])))) { full[i] = z[i]; done[i] = true; heap.Enqueue(i, z[i]); }
        while (heap.TryDequeue(out var i, out var h)) foreach (var j in Round(i)) if (!done[j] && !double.IsNaN(z[j])) { done[j] = true; next[j] = i; full[j] = Math.Max(h, z[j]); heap.Enqueue(j, full[j]); }
        var fall = Terrain.Falls(s); const int Out = -1, Stay = -2, No = -3; var lab = new int[n]; var len = new double[n]; Array.Fill(lab, No);
        (int L, double Len, List<Pt3> P) Run(Pt from)
        {
            var way = new List<Pt3>(); double sum = 0; for (int turn = 0; turn < 60; turn++)
            {
                List<Pt3> p; string end; try { (p, end) = fall(from); } catch (InvalidDataException) { return (Out, sum, way); }
                for (int i = 0; i < p.Count; i++)
                {
                    Pt a = p[Math.Max(0, i - 1)].P(), c = p[i].P(); double x0 = Math.Min(a.X, c.X), x1 = Math.Max(a.X, c.X), y0 = Math.Min(a.Y, c.Y), y1 = Math.Max(a.Y, c.Y); int hit = -1; double first = double.MaxValue; for (int k = 0; k < to.Count; k++) { var (q, r) = (to[k].P, to[k].R); if (q.X < x0 - r || q.X > x1 + r || q.Y < y0 - r || q.Y > y1 + r) continue; var on = Geo.Closest(q, a, c); if (on.Dist(q) <= r && on.Dist(a) < first) { first = on.Dist(a); hit = k; } }
                    if (hit >= 0) { var q = Geo.Closest(to[hit].P, a, c); way.Add(new(q.X, q.Y, s.ElevationAt(q) ?? p[i].Z)); return (hit, sum + first, way); } if (limit != null && i > 0 && !Geo.Inside(c, limit)) return (Out, sum, way); way.Add(p[i]); sum += a.Dist(c);
                }
                if (end == "edge of the surface") return (Out, sum, way); int at = Of(p[^1].P()); if (double.IsNaN(z[at])) return (Out, sum, way); double level = full[at]; if (level - Math.Min(p[^1].Z, z[at]) > hollow) return (Stay, sum, way);
                // over the rim of the hollow, or across the flat, until the ground falls away again
                bool go = false; for (int guard = 0; guard < n; guard++) { if (seed.TryGetValue(at, out var k)) { way.Add(new(to[k].P.X, to[k].P.Y, z[at])); return (k, sum, way); } int to2 = next[at]; if (to2 < 0) return (Out, sum, way); var q = C(to2); sum += C(at).Dist(q); way.Add(new(q.X, q.Y, full[to2])); at = to2; if (z[at] < level - 1e-6 && full[at] < level - 1e-6) { go = true; break; } } if (!go) return (Stay, sum, way); from = C(at);
            }
            return (Stay, sum, way);
        }
        Parallel.For(0, n, i => { if (double.IsNaN(z[i])) return; var p = C(i); if (s.Find(p) < 0) return; var (l, m, _) = Run(p); lab[i] = l; len[i] = m; }); double one = cell * cell; var r = new List<Catchment>();
        for (int k = 0; k < to.Count; k++)
        {
            int cnt = 0, far = -1; for (int i = 0; i < n; i++) if (lab[i] == k) { cnt++; if (far < 0 || len[i] > len[far]) far = i; } if (cnt == 0) { r.Add(new(to[k].Name, 0, new(Array.Empty<Pt>(), Array.Empty<Pt3>()), 0, 0)); continue; } var w = Run(C(far)).P; double L = 0; for (int i = 1; i < w.Count; i++) L += w[i].P().Dist(w[i - 1].P());
            r.Add(new(to[k].Name, cnt * one, new(Ring(lab, k, nx, ny, b, cell), Thin(w, cell * .3)), L, Math.Max(0, w[0].Z - w[^1].Z)));
        }
        return new(r, cell, lab.Count(l => l == Out) * one, lab.Count(l => l == Stay) * one);
    }
    static Pt3[] Thin(List<Pt3> w, double tol) { var k = Keep(w.Select(p => p.P()).ToList(), tol); return k.Select(i => w[i]).ToArray(); }
    static List<int> Keep(IReadOnlyList<Pt> p, double tol)
    {
        var on = new bool[p.Count]; on[0] = on[^1] = true; var st = new Stack<(int, int)>(); st.Push((0, p.Count - 1)); while (st.TryPop(out var x)) { var (a, b) = x; double m = tol; int at = -1; for (int i = a + 1; i < b; i++) { var d = Geo.SegDist(p[i], p[a], p[b]); if (d > m) { m = d; at = i; } } if (at > 0) { on[at] = true; st.Push((a, at)); st.Push((at, b)); } } return Enumerable.Range(0, p.Count).Where(i => on[i]).ToList();
    }
    /// <summary>Largest outline around the cells of one label.</summary>
    static Pt[] Ring(int[] lab, int k, int nx, int ny, Box b, double cell)
    {
        var go = new Dictionary<(int X, int Y), List<(int X, int Y)>>(); bool In(int x, int y) => x >= 0 && y >= 0 && x < nx && y < ny && lab[x + y * nx] == k; void E(int x0, int y0, int x1, int y1) { if (!go.TryGetValue((x0, y0), out var l)) go[(x0, y0)] = l = new(1); l.Add((x1, y1)); }
        for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++) if (In(x, y)) { if (!In(x, y - 1)) E(x, y, x + 1, y); if (!In(x + 1, y)) E(x + 1, y, x + 1, y + 1); if (!In(x, y + 1)) E(x + 1, y + 1, x, y + 1); if (!In(x - 1, y)) E(x, y + 1, x, y); }
        var best = new List<Pt>(); double big = 0; while (go.Count > 0)
        {
            var from = go.Keys.First(); var at = from; (int X, int Y) d = default; var l = new List<Pt>(); do { var o = go[at]; int w = 0; if (o.Count > 1) { w = o.FindIndex(q => d.X * (q.Y - at.Y) - d.Y * (q.X - at.X) > 0); if (w < 0) w = 0; } var q = o[w]; o.RemoveAt(w); if (o.Count == 0) go.Remove(at); d = (q.X - at.X, q.Y - at.Y); l.Add(new(b.X0 + at.X * cell, b.Y0 + at.Y * cell)); at = q; } while (at != from); var A = Math.Abs(Geo.Area(l)); if (A > big) { big = A; best = l; }
        }
        if (best.Count < 5) return best.ToArray(); int half = 0; for (int i = 1; i < best.Count; i++) if (best[i].Dist(best[0]) > best[half].Dist(best[0])) half = i; var one = best.Take(half + 1).ToList(); var two = best.Skip(half).Append(best[0]).ToList(); return Keep(one, cell * .8).Select(i => one[i]).SkipLast(1).Concat(Keep(two, cell * .8).Select(i => two[i]).SkipLast(1)).ToArray();
    }
    /// <summary>A place inside an outline for its text.</summary>
    public static Pt Inside(IReadOnlyList<Pt> r)
    {
        var b = Box.Of(r); var best = r[0]; double far = -1; for (int i = 1; i < 12; i++) for (int j = 1; j < 12; j++) { var p = new Pt(b.X0 + (b.X1 - b.X0) * i / 12, b.Y0 + (b.Y1 - b.Y0) * j / 12); if (!Geo.Inside(p, r)) continue; double d = double.MaxValue; for (int k = 0; k < r.Count; k++) d = Math.Min(d, Geo.SegDist(p, r[k], r[(k + 1) % r.Count])); if (d > far) { far = d; best = p; } } return best;
    }
    /// <summary>Time of concentration in minutes. L = longest way of the water in m, slope as a ratio.</summary>
    public static double Kirpich(double L, double slope) => L <= 0 ? 0 : .0195 * Math.Pow(L, .77) * Math.Pow(Math.Max(slope, 1e-4), -.385);
    public static double Faa(double L, double slope, double c) => L <= 0 ? 0 : 3.26 * (1.1 - Math.Min(c, 1)) * Math.Sqrt(L) / Math.Cbrt(Math.Max(slope, 1e-4) * 100);
}

public enum InletKind { Grate, Curb }
/// <summary>Gutter and inlet after HEC-22. Sx = cross slope as a ratio, L and W in metres, Clog = part of the length that is blocked.</summary>
public sealed record Gutter(double Sx, double N, InletKind Kind, double L, double W, double Clog)
{
    double Le => L * (1 - Clog);
    public string? Error() => !(Sx > 0 && Sx < .2) ? "The cross slope must lie between 0 and 20%." : !(N > 0) ? "Manning n must be positive." : !(L > 0) || Kind == InletKind.Grate && !(W > 0) ? "The inlet needs a length and a width." : !(Clog >= 0 && Clog < 1) ? "The blocked part must be from 0 to below 100%." : null;
    /// <summary>Width of the water in m for a flow in m3/s.</summary>
    public double Spread(double q, double sl) => q <= 0 ? 0 : Math.Pow(q * N / (.376 * Math.Pow(Sx, 5 / 3.0) * Math.Sqrt(sl)), 3 / 8.0);
    /// <summary>Flow that a width of water carries.</summary>
    public double Carry(double t, double sl) => .376 / N * Math.Pow(Sx, 5 / 3.0) * Math.Sqrt(sl) * Math.Pow(t, 8 / 3.0);
    /// <summary>Part of the flow that the inlet takes on a slope.</summary>
    public double Takes(double q, double sl)
    {
        if (q <= 0) return 1; if (Kind == InletKind.Curb) { var lt = .817 * Math.Pow(q, .42) * Math.Pow(sl, .3) * Math.Pow(1 / (N * Sx), .6); return Le >= lt ? 1 : 1 - Math.Pow(1 - Le / lt, 1.8); }
        double t = Spread(q, sl), v = q / (.5 * t * t * Sx), e0 = W >= t ? 1 : 1 - Math.Pow(1 - W / t, 8 / 3.0), f = Le / .3048, v0 = .3048 * (2.22 + 4.03 * f - .65 * f * f + .06 * f * f * f), rf = v <= v0 ? 1 : Math.Max(0, 1 - .295 * (v - v0)), rs = 1 / (1 + .0828 * Math.Pow(v, 1.8) / (Sx * Math.Pow(Le, 2.3))); return rf * e0 + rs * (1 - e0);
    }
    /// <summary>Depth at the curb over an inlet at a low point.</summary>
    public double Ponds(double q) { if (q <= 0) return 0; if (Kind == InletKind.Curb) return Math.Pow(q / (1.6 * Le), 2 / 3.0); double weir = Math.Pow(q / (1.66 * (2 * W + Le)), 2 / 3.0), hole = Math.Pow(q / (.67 * W * Le), 2) / (2 * 9.80665); return Math.Max(weir, hole); }
}
/// <summary>Q arrives at the inlet, Got goes in, the rest runs on. Own = area that drains to it directly, ha.</summary>
public sealed record InletAt(double S, double Own, double Q, double Got, double Spread, double Depth, double Slope, bool Sag, int Next);
public static class Inlets
{
    /// <summary>Inlets along a profile so that the water is never wider than allowed. Flow comes evenly from a strip of the given width. Ends = stations where water leaves without an inlet.</summary>
    public static (List<InletAt> At, List<(double S, double Q)> Ends, List<string> Notes) Place(Profile pr, double from, double to, double width, double c, double mmh, Gutter g, double most, double ds = 1)
    {
        if (g.Error() is { } bad) throw new InvalidDataException(bad); if (!pr.Valid || !(to > from) || from < pr.Start - 1e-6 || to > pr.End + 1e-6) throw new InvalidDataException("The stations must lie on the design profile."); if (!(width > 0) || !(c > 0 && c <= 1) || !(mmh > 0) || !(most > 0)) throw new InvalidDataException("Width, coefficient, intensity and allowed width of water must be positive.");
        var st = new SortedSet<double> { from, to }; for (var i = Math.Ceiling(from / ds); i * ds < to; i++) st.Add(i * ds); foreach (var v in pr.V) if (v.S > from && v.S < to) st.Add(v.S); foreach (var v in pr.Curves) if (v.ExtremeS is { } x && x > from && x < to) st.Add(x); var s = st.ToArray(); var z = s.Select(x => pr.ZAt(x)!.Value).ToArray(); double per = c * mmh * width / 3.6e6; var at = new List<InletAt>(); var ends = new List<(double, double)>(); var notes = new List<string>();
        // low and high places; a level piece goes with what lies before it
        var turn = new List<int> { 0 }; int dir = 0; for (int i = 1; i < s.Length; i++) { int d = z[i] - z[i - 1] is var h && h > 1e-7 ? 1 : h < -1e-7 ? -1 : 0; if (d == 0) continue; if (dir != 0 && d != dir) turn.Add(i - 1); dir = d; } turn.Add(s.Length - 1); if (dir == 0) throw new InvalidDataException("The profile is level there: the water does not run.");
        var low = new Dictionary<int, (double Q, double Own, List<int> By)>(); double lo = 0;
        for (int k = 0; k + 1 < turn.Count; k++)
        {
            bool down = z[turn[k + 1]] < z[turn[k]]; int i = down ? turn[k] : turn[k + 1], end = down ? turn[k + 1] : turn[k], step = down ? 1 : -1; double q = 0, own = 0; int last = -1; double lastS = double.NaN;
            for (; i != end; i += step)
            {
                double dx = Math.Abs(s[i + step] - s[i]), sl = Math.Max(.003, Math.Abs(z[i + step] - z[i]) / dx), add = per * dx; if (Math.Abs(z[i + step] - z[i]) / dx < .003) lo += dx;
                if (g.Spread(q + add, sl) > most && q > 0 && (double.IsNaN(lastS) || Math.Abs(s[i] - lastS) >= 5 - 1e-9))
                {
                    var got = q * g.Takes(q, sl); at.Add(new(s[i], own, q, got, g.Spread(q, sl), g.Spread(q, sl) * g.Sx, sl, false, -1)); if (last >= 0) at[last] = at[last] with { Next = at.Count - 1 }; last = at.Count - 1; lastS = s[i]; q -= got; own = 0; if (at.Count > 2000) throw new InvalidDataException("More than 2000 inlets are needed: the inlet takes too little.");
                }
                q += add; own += width * dx / 1e4;
            }
            if (end == 0 || end == s.Length - 1) { ends.Add((s[end], q)); continue; } low.TryGetValue(end, out var w); var by = w.By ?? new(); if (last >= 0) by.Add(last); low[end] = (w.Q + q, w.Own + own, by);
        }
        foreach (var (i, w) in low.OrderBy(x => x.Key)) { double d = g.Ponds(w.Q), t = d / g.Sx; at.Add(new(s[i], w.Own, w.Q, w.Q, t, d, 0, true, -1)); foreach (var b in w.By) at[b] = at[b] with { Next = at.Count - 1 }; if (t > most) notes.Add($"Low point {Geo.Sta(s[i])}: the water is {t:0.00} m wide. A larger inlet, or one more on each side, is needed."); }
        if (at.Any(a => !a.Sag && a.Spread > most * 1.001)) notes.Add("Inlets 5 m apart are still not enough in places: the inlet takes too little."); if (lo > 0) notes.Add($"{lo:0} m of the road is flatter than 0.3%; the gutter is worked out with 0.3% there.");
        var order = at.Select((a, i) => (a, i)).OrderBy(x => x.a.S).ToList(); var map = order.Select((x, i) => (x.i, i)).ToDictionary(x => x.Item1, x => x.Item2); return (order.Select(x => x.a with { Next = x.a.Next < 0 ? -1 : map[x.a.Next] }).ToList(), ends, notes);
    }
}

/// <summary>Flow at equal steps of time: Dt in minutes, Q in m3/s, the first value at time 0.</summary>
public sealed record Hydro(double Dt, double[] Q) { public double Peak => Q.Max(); public double PeakAt => Array.IndexOf(Q, Q.Max()) * Dt; public double Volume { get { double v = 0; for (int i = 1; i < Q.Length; i++) v += (Q[i] + Q[i - 1]) * Dt * 30; return v; } } }
public static class Hydrology
{
    /// <summary>Rain in mm for each step, the heaviest in the middle, so that every shorter time inside has the intensity of the curve.</summary>
    public static double[] Blocks(Rain r, double minutes, double dt)
    {
        int n = (int)Math.Round(minutes / dt); if (!(dt > 0) || n < 1 || n > 20000) throw new InvalidDataException("The duration must hold a whole number of steps."); double P(double t) => t <= 0 ? 0 : r.At(t) * t / 60; var add = Enumerable.Range(1, n).Select(i => Math.Max(0, P(i * dt) - P((i - 1) * dt))).OrderByDescending(x => x).ToArray(); var o = new double[n]; int mid = (n - 1) / 2; for (int i = 0; i < n; i++) { int at = i % 2 == 1 ? mid + (i + 1) / 2 : mid - i / 2; o[at] = add[i]; } return o;
    }
    static readonly double[] Ut = { 0, .1, .2, .3, .4, .5, .6, .7, .8, .9, 1, 1.1, 1.2, 1.3, 1.4, 1.5, 1.6, 1.7, 1.8, 1.9, 2, 2.2, 2.4, 2.6, 2.8, 3, 3.2, 3.4, 3.6, 3.8, 4, 4.5, 5 }, Uq = { 0, .03, .1, .19, .31, .47, .66, .82, .93, .99, 1, .99, .93, .86, .78, .68, .56, .46, .39, .33, .28, .207, .147, .107, .077, .055, .04, .029, .021, .015, .011, .005, 0 };
    /// <summary>Runoff depth in mm of a rain depth, by curve number.</summary>
    public static double Runoff(double p, double cn) { double s = 25.4 * (1000 / cn - 10), a = .2 * s; return p <= a ? 0 : (p - a) * (p - a) / (p - a + s); }
    /// <summary>SCS unit hydrograph; area in ha, tc and dt in minutes, rain in mm per step.</summary>
    public static Hydro Scs(double ha, double cn, double tc, double[] rain, double dt)
    {
        if (!(ha > 0) || !(cn >= 30 && cn <= 100) || !(tc > 0) || !(dt > 0)) throw new InvalidDataException("The catchment needs an area, a time and a curve number from 30 to 100."); if (dt > tc * .25) throw new InvalidDataException($"The step must not be longer than a quarter of the time of concentration ({tc / 4:0.0} min).");
        double tp = dt / 2 + .6 * tc; int m = (int)Math.Ceiling(5 * tp / dt) + 1; var u = Enumerable.Range(0, m).Select(i => { double t = i * dt / tp; int k = Array.FindIndex(Ut, x => x >= t); return k < 0 ? 0 : k == 0 ? 0 : Uq[k - 1] + (Uq[k] - Uq[k - 1]) * (t - Ut[k - 1]) / (Ut[k] - Ut[k - 1]); }).ToArray(); double unit = ha * 10 / (u.Sum() * dt * 60); // m3 of 1 mm over the area, spread by the shape
        var q = new double[rain.Length + m]; double sum = 0, was = 0; for (int i = 0; i < rain.Length; i++) { sum += rain[i]; double e = Runoff(sum, cn), d = e - was; was = e; if (d > 0) for (int j = 0; j < m; j++) q[i + j] += d * u[j] * unit; } return new(dt, q);
    }
    /// <summary>Modified rational method: rises for tc, stays until the end of the rain, falls for tc.</summary>
    public static Hydro Rational(double ha, double c, double tc, Rain r, double minutes, double dt)
    {
        if (!(ha > 0) || !(c > 0 && c <= 1) || !(tc > 0) || !(dt > 0) || !(minutes > 0)) throw new InvalidDataException("The catchment needs an area, a coefficient and a time."); double top = c * r.At(minutes) * ha / 360 * Math.Min(1, minutes / tc), up = Math.Min(tc, minutes), end = minutes + tc, flat = Math.Max(tc, minutes); int n = (int)Math.Ceiling(end / dt) + 1; return new(dt, Enumerable.Range(0, n + 1).Select(i => { double t = i * dt; return t <= up ? top * t / up : t <= flat ? top : t < end ? top * (end - t) / (end - flat) : 0; }).ToArray());
    }
}
/// <summary>Storage of a pond: level, water area and volume below the level.</summary>
public sealed record Stage(double Z, double Area, double V);
/// <summary>Ways out of a pond. The hole is round, its centre D/2 above Z. The weir has a sharp or broad edge by Cw.</summary>
public sealed record Outlet(double? HoleZ, double HoleD, double HoleC, double? WeirZ, double WeirL, double WeirC)
{
    public double At(double z)
    {
        double q = 0; if (HoleZ is { } a && z > a) { double h = z - a, full = HoleC * Math.PI * HoleD * HoleD / 4 * Math.Sqrt(2 * 9.80665 * Math.Max(h - HoleD / 2, 0)); if (h >= HoleD) q += full; else { double y = h / HoleD, t = 2 * Math.Acos(1 - 2 * y), part = (t - Math.Sin(t)) / (2 * Math.PI); q += HoleC * Math.PI * HoleD * HoleD / 4 * part * Math.Sqrt(2 * 9.80665 * h / 2); } } if (WeirZ is { } b && z > b) q += WeirC * WeirL * Math.Pow(z - b, 1.5); return q;
    }
}
public sealed record Routed(double Dt, double[] In, double[] Out, double[] Z, double[] V, bool Over) { public double Top => Z.Max(); public double Held => V.Max(); public double Peak => Out.Max(); }
public static class Pond
{
    /// <summary>Exact storage of a surface below equal steps of level, inside an outline if there is one, up to the lowest place of the edge, where the water runs over.</summary>
    public static List<Stage> Stages(Surface s, IReadOnlyList<Pt>? inside, double step)
    {
        if (!(step > 0)) throw new InvalidDataException("The step must be positive."); if (inside != null) { var c = Terrain.Crop(s, inside, true); s = new(c.V, c.T); } double lo = double.MaxValue, hi = double.MinValue; foreach (var i in s.T) { lo = Math.Min(lo, s.V[i].Z); hi = Math.Max(hi, s.V[i].Z); } var edge = new Dictionary<(int, int), int>(); for (int i = 0; i < s.T.Length; i++) { int a = s.T[i], b = s.T[i % 3 == 2 ? i - 2 : i + 1]; var k = a < b ? (a, b) : (b, a); edge[k] = edge.GetValueOrDefault(k) + 1; } foreach (var ((a, b), n) in edge) if (n == 1) hi = Math.Min(hi, Math.Min(s.V[a].Z, s.V[b].Z)); if (hi - lo < 1e-6) throw new InvalidDataException("Water does not stand there: the lowest place is on the edge. Draw the outline around the hollow, along the top of its banks."); if ((hi - lo) / step > 2000) throw new InvalidDataException("That step is too small."); var z = new List<double> { lo }; for (var k = Math.Floor(lo / step + 1e-9) + 1; k * step < hi - 1e-9; k++) z.Add(k * step); z.Add(hi);
        return z.Select(l => { double v = 0, a = 0, no = 0; for (int i = 0; i < s.T.Length; i += 3) { Pt3 p = s.V[s.T[i]], q = s.V[s.T[i + 1]], r = s.V[s.T[i + 2]]; double A = Math.Abs((q.P() - p.P()).Cross(r.P() - p.P())) / 2; Surface.Prism(A, l - p.Z, l - q.Z, l - r.Z, ref v, ref no); a += A * Wet(l - p.Z, l - q.Z, l - r.Z); } return new Stage(l, a, v); }).ToList();
    }
    /// <summary>Part of a triangle's area where the depth is positive.</summary>
    static double Wet(double a, double b, double c) { var d = new[] { a, b, c }; Array.Sort(d); if (d[0] >= 0) return d[2] > 0 ? 1 : 0; if (d[2] <= 0) return 0; return d[1] >= 0 ? 1 - d[0] / (d[0] - d[1]) * (d[0] / (d[0] - d[2])) : d[2] / (d[2] - d[1]) * (d[2] / (d[2] - d[0])); }
    /// <summary>Volume at a level; between two steps the area changes evenly. Above the top the sides are upright.</summary>
    public static double Volume(IReadOnlyList<Stage> t, double z)
    {
        if (z <= t[0].Z) return 0; if (z >= t[^1].Z) return t[^1].V + (z - t[^1].Z) * t[^1].Area; int i = 1; while (t[i].Z < z) i++; Stage a = t[i - 1], b = t[i]; double h = b.Z - a.Z, x = (z - a.Z) / h, even = a.Area * x * h + (b.Area - a.Area) * x * x * h / 2, whole = (a.Area + b.Area) * h / 2; return a.V + (whole > 0 ? even * (b.V - a.V) / whole : x * (b.V - a.V));
    }
    /// <summary>Level pool routing: what comes in less what goes out is kept, solved for the level at the end of every step.</summary>
    public static Routed Route(IReadOnlyList<Stage> t, Outlet o, Hydro h, double? start = null)
    {
        double z = Math.Max(start ?? t[0].Z, t[0].Z), dt = h.Dt * 60, top = t[^1].Z; var In = h.Q.ToList(); var Out = new List<double> { o.At(z) }; var Z = new List<double> { z }; var V = new List<double> { Volume(t, z) }; double peak = h.Peak; for (int i = 1; i < 20000; i++)
        {
            if (i >= In.Count) { if (Out[^1] < peak * .01 || i > h.Q.Length * 6) break; In.Add(0); } double want = V[^1] + (In[i - 1] + In[i] - Out[^1]) * dt / 2, a = t[0].Z, b = top + 1000; for (int k = 0; k < 100 && b - a > 1e-9; k++) { double m = (a + b) / 2; if (Volume(t, m) + o.At(m) * dt / 2 < want) a = m; else b = m; } z = (a + b) / 2; Z.Add(z); Out.Add(o.At(z)); V.Add(Volume(t, z));
        }
        return new(h.Dt, In.Take(Z.Count).ToArray(), Out.ToArray(), Z.ToArray(), V.ToArray(), Z.Max() > top + 1e-6);
    }
}

/// <summary>Input file of EPA SWMM 5.</summary>
public static class Swmm
{
    public static string Write(PipeNetwork n, bool steady, Rain rain, double minutes, double dt)
    {
        if (Drainage.Error(n) is { } bad) throw new InvalidDataException(bad); var flow = Drainage.Analyze(n with { Rain = rain }); var b = new StringBuilder(); string F(double v, string f = "0.####") => v.ToString(f, Geo.Inv); var id = new Dictionary<string, string>(); string Id(string kind, string s) { var k = kind + s; if (id.TryGetValue(k, out var v)) return v; var c = new string(s.Select(ch => ch < 128 && (char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.') ? ch : '_').ToArray()); if (c == "") c = "x"; var u = c; for (int i = 2; id.Any(x => x.Value.Equals(u, StringComparison.OrdinalIgnoreCase)); i++) u = $"{c}_{i}"; return id[k] = u; } string N(string s) => Id("n:", s); string P(string s) => Id("p:", s); void L(params string[] w) => b.AppendLine(string.Join("  ", w));
        var last = n.S.Where(s => n.P.All(p => p.From != s.Name)).Select(s => s.Name).ToHashSet(); if (last.Any(s => n.P.Count(p => p.To == s) != 1)) { var many = last.Where(s => n.P.Count(p => p.To == s) > 1).ToList(); if (many.Count > 0) throw new InvalidDataException($"SWMM lets one pipe only run into an outfall; {string.Join(", ", many)} has more. Add one pipe from there to an outfall."); }
        var used = n.S.Where(s => n.P.Any(p => p.From == s.Name || p.To == s.Name)).ToList(); double run = steady ? 6 * 60 : minutes + 180; string Hm(double m) { int k = (int)Math.Round(m); return $"{k / 60:00}:{k % 60:00}:00"; } var date = new DateTime(2000, 1, 1).AddMinutes(run);
        L("[TITLE]"); L("Pipe network from Masar"); L(); L("[OPTIONS]"); foreach (var (k, v) in new[] { ("FLOW_UNITS", "LPS"), ("INFILTRATION", "HORTON"), ("FLOW_ROUTING", "DYNWAVE"), ("LINK_OFFSETS", "ELEVATION"), ("FORCE_MAIN_EQUATION", "H-W"), ("START_DATE", "01/01/2000"), ("START_TIME", "00:00:00"), ("REPORT_START_DATE", "01/01/2000"), ("REPORT_START_TIME", "00:00:00"), ("END_DATE", date.ToString("MM/dd/yyyy", Geo.Inv)), ("END_TIME", date.ToString("HH:mm:ss", Geo.Inv)), ("REPORT_STEP", "00:01:00"), ("WET_STEP", "00:01:00"), ("DRY_STEP", "00:05:00"), ("ROUTING_STEP", "1"), ("ALLOW_PONDING", "NO"), ("INERTIAL_DAMPING", "PARTIAL"), ("VARIABLE_STEP", "0.75") }) L(k, v); L();
        if (!steady)
        {
            L("[RAINGAGES]"); L("Rain", "INTENSITY", Hm(dt)[..5], "1.0", "TIMESERIES", "Storm"); L(); var area = used.Where(s => s.Area > 0).ToList(); L("[SUBCATCHMENTS]"); foreach (var s in area) { double way = s.Basin is { Path.Length: > 1 } x ? Enumerable.Range(1, x.Path.Length - 1).Sum(i => x.Path[i].P().Dist(x.Path[i - 1].P())) : Math.Sqrt(s.Area * 1e4), drop = s.Basin is { Path.Length: > 1 } y ? Math.Max(.1, 100 * (y.Path[0].Z - y.Path[^1].Z) / Math.Max(way, 1)) : 1; L(Id("c:", "SC-" + s.Name), "Rain", N(s.Name), F(s.Area, "0.######"), F(s.C * 100), F(s.Area * 1e4 / Math.Max(way, 1)), F(drop), "0"); } L();
            L("[SUBAREAS]"); foreach (var s in area) L(Id("c:", "SC-" + s.Name), "0.013", "0.1", "0", "0", "0", "OUTLET"); L(); L("[INFILTRATION]"); foreach (var s in area) L(Id("c:", "SC-" + s.Name), "5000", "5000", "4", "7", "0"); L(); L("[TIMESERIES]"); var r = Hydrology.Blocks(rain, minutes, dt); for (int i = 0; i < r.Length; i++) L("Storm", Hm(i * dt)[..5], F(r[i] * 60 / dt)); L("Storm", Hm(r.Length * dt)[..5], "0"); L();
            if (area.Any(s => s.Basin?.Ring.Length > 2)) { L("[POLYGONS]"); foreach (var s in area) foreach (var q in s.Basin?.Ring ?? Array.Empty<Pt>()) L(Id("c:", "SC-" + s.Name), F(q.X, "0.000"), F(q.Y, "0.000")); L(); }
        }
        L("[JUNCTIONS]"); foreach (var s in used.Where(s => !last.Contains(s.Name))) { var z = Drainage.Bottom(n, s); L(N(s.Name), F(z), F(Math.Max(0, s.Rim - z)), "0", "0", "0"); } L(); L("[OUTFALLS]"); foreach (var s in used.Where(s => last.Contains(s.Name))) L(N(s.Name), F(Drainage.Bottom(n, s)), s.Water is { } w ? $"FIXED  {F(w)}" : "FREE", "NO"); L();
        L("[CONDUITS]"); foreach (var p in n.P) L(P(p.Name), N(p.From), N(p.To), F(Math.Max(.3, Drainage.Len(n, p))), F(p.N, "0.#####"), F(p.Z0), F(p.Z1), "0", "0"); L(); L("[XSECTIONS]"); foreach (var p in n.P) L(P(p.Name), "CIRCULAR", F(p.D), "0", "0", "0", "1"); L();
        // the peak of every pipe at the same time: what enters at a structure is the difference between the pipes there
        var into = new List<(string S, double Q)>(); if (steady) foreach (var f in flow.Pipes) { double q = f.Q - flow.Pipes.Where(x => x.P.To == f.P.From).Sum(x => x.Q); if (Math.Abs(q) > 1e-9) into.Add((f.P.From, q)); } else foreach (var s in used) if (s.Flow != 0) into.Add((s.Name, s.Flow)); if (into.Count > 0) { L("[INFLOWS]"); foreach (var (s, q) in into) L(N(s), "FLOW", "\"\"", "FLOW", "1.0", "1.0", F(q * 1000, "0.#####")); L(); }
        L("[REPORT]"); L("INPUT", "NO"); L("CONTROLS", "NO"); L("SUBCATCHMENTS", "ALL"); L("NODES", "ALL"); L("LINKS", "ALL"); L(); L("[COORDINATES]"); foreach (var s in used) L(N(s.Name), F(s.X, "0.000"), F(s.Y, "0.000")); return b.ToString();
    }
}

/// <summary>A plain graph as drawing objects.</summary>
public static class Graph
{
    public const string Lines = "C-GRAPH", Text = "C-GRAPH-TEXT";
    public static readonly string[] Hues = { "#4DA3FF", "#FF8A4D", "#9AE66E", "#C58BFF", "#FFD84D", "#4DDCF0", "#FF6B8A" };
    static double Step(double span) { double p = Math.Pow(10, Math.Floor(Math.Log10(span))), m = span / p; return m <= 1.5 ? p / 5 : m <= 3 ? p / 2 : m <= 7 ? p : 2 * p; }
    /// <summary>h = text height; the graph is 80 h wide and 45 h high, its lower left corner at the given place.</summary>
    public static List<Entity> Draw(string title, string xn, string yn, IReadOnlyList<(string Name, double[] X, double[] Y)> s, Pt at, double h)
    {
        var all = s.Where(q => q.X.Length > 1).ToList(); if (all.Count == 0) throw new InvalidDataException("There is nothing to draw."); double x1 = all.Max(q => q.X.Max()), y1 = all.Max(q => q.Y.Max()); if (!(x1 > 0) || !(y1 > 0)) throw new InvalidDataException("There is no water to draw."); double dx = Step(x1), dy = Step(y1), X = Math.Ceiling(x1 / dx - 1e-9) * dx, Y = Math.Ceiling(y1 / dy - 1e-9) * dy, W = 80 * h, H = 45 * h; var o = new List<Entity>(); Pt P(double x, double y) => at + new Pt(x / X * W, y / Y * H);
        void L(Pt a, Pt b, string? c = null) => o.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b)) { Layer = Lines, Color = c }); void T(Pt p, string t, double ang = 0, string? c = null, double side = 0) => o.Add(new TextEnt(Vtx.Of(p - Pt.Polar(ang) * (TextEnt.Wide(t, null) * h * side)), h, ang, t) { Layer = Text, Color = c }); string F(double v) => v.ToString("0.####", Geo.Inv);
        for (int i = 0; i * dx <= X * 1.0001; i++) { L(P(i * dx, 0), P(i * dx, Y), i == 0 ? null : "#4A5160"); T(P(i * dx, 0) - new Pt(0, 1.8 * h), F(i * dx), 0, null, .5); } for (int i = 0; i * dy <= Y * 1.0001; i++) { L(P(0, i * dy), P(X, i * dy), i == 0 ? null : "#4A5160"); T(P(0, i * dy) - new Pt(h, h / 2), F(i * dy), 0, null, 1); }
        T(at + new Pt(W / 2, -4 * h), xn, 0, null, .5); T(at + new Pt(-7 * h, H / 2), yn, Math.PI / 2, null, .5); T(at + new Pt(0, H + 2 * h), title); for (int k = 0; k < all.Count; k++) { var c = Hues[k % Hues.Length]; o.Add(new PolyEnt(all[k].X.Zip(all[k].Y).Select(q => Vtx.Of(P(q.First, q.Second))).ToArray()) { Layer = Lines, Color = c }); var y = H - (2 + 2 * k) * h; L(at + new Pt(W + 2 * h, y + h / 2), at + new Pt(W + 5 * h, y + h / 2), c); T(at + new Pt(W + 6 * h, y), all[k].Name); } return o;
    }
}
