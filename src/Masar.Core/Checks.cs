namespace Masar.Core;

/// <summary>Distances asked for between the pipes of two networks, between outer faces. V = upright where they cross, H = sideways where they run beside each other. Top = the network that must lie above, "" = either.</summary>
public sealed record Clearance(string A, string B, double V, double H, string Top = "")
{
    public bool Of(string a, string b) => A == a && B == b || A == b && B == a;
    public string? Error() => string.IsNullOrWhiteSpace(A) || string.IsNullOrWhiteSpace(B) || Top is null ? "A rule needs the names of two networks." : !(V >= 0 && H >= 0 && double.IsFinite(V + H)) ? $"{A} and {B}: distances cannot be negative." : Top != "" && Top != A && Top != B ? $"{A} and {B}: \"{Top}\" is neither of them." : Top != "" && A == B ? $"{A}: a network cannot lie above itself." : null;
}

/// <summary>Where the pipes of different utilities cross or run beside each other, and whether they keep the distance asked for.</summary>
public static class Utilities
{
    public sealed record PipeAt(string Net, NetPipe Pipe, double Invert) { public double Low => Invert - Pipe.Wall; public double High => Invert + Pipe.D + Pipe.Wall; public string Name => $"{Net}: {Pipe.Name}"; }
    /// <summary>Two pipes that cross in plan. Gap = upright distance between outer faces, minus = they run into each other.</summary>
    public sealed record Crossing(PipeAt Up, PipeAt Low, Pt At, double Angle, double Gap, double Need, string Top)
    {
        public bool Wrong => Top != "" && Up.Net != Top && Gap >= 0; public bool Good => Gap >= Need - 5e-4 && !Wrong;
        public string Result => Gap < 0 ? "CLASH" : (Gap < Need - 5e-4 ? "too near" : "") + (Wrong ? (Gap < Need - 5e-4 ? ", " : "") + $"{Top} must be above" : "") is { Length: > 0 } s ? s : "good";
    }
    /// <summary>Two pipes side by side that come nearer than asked for. Length = how far they do so.</summary>
    public sealed record Beside(string A, string B, double Gap, double Need, double Length, Pt At);
    public sealed record Report(List<Crossing> Cross, List<Beside> Side, List<Drainage.Clash> Other) { public int Bad => Cross.Count(c => !c.Good) + Side.Count + Other.Count; }

    /// <summary>Checks all networks against each other and in themselves. Pairs without a rule take v and h; inside a network only clashes and crossings count, unless it has a rule with itself.</summary>
    public static Report Run(IReadOnlyList<PipeNetwork> nets, IReadOnlyList<Clearance> rules, double v, double h)
    {
        if (!(v >= 0 && h >= 0)) throw new InvalidDataException("Distances cannot be negative."); Clearance Rule(string a, string b) => rules.FirstOrDefault(r => r.Of(a, b)) ?? new(a, b, v, a == b ? 0 : h);
        var all = nets.SelectMany(n => n.P.Select(p => { var x = Drainage.Axis(n, p); return (N: n, P: p, A: x.A.P(), B: x.B.P(), L: x.A.P().Dist(x.B.P())); })).Where(x => x.L > 1e-6).ToList(); double far = rules.Select(r => Math.Max(r.V, r.H)).Append(v).Append(h).Max() + 2 * all.Select(x => x.P.D / 2 + x.P.Wall).DefaultIfEmpty(0).Max(); var o = new Report(new(), new(), new()); var seen = new HashSet<(string, string)>();
        var order = all.Select(x => (X: x, X0: Math.Min(x.A.X, x.B.X) - far, X1: Math.Max(x.A.X, x.B.X), Y0: Math.Min(x.A.Y, x.B.Y) - far, Y1: Math.Max(x.A.Y, x.B.Y))).OrderBy(x => x.X0).ToList();
        for (int i = 0; i < order.Count; i++) for (int j = i + 1; j < order.Count && order[j].X0 <= order[i].X1; j++)
            {
                var (a, b) = (order[i], order[j]); if (a.Y0 > b.Y1 || b.Y0 > a.Y1) continue; var (p, q) = (a.X, b.X); bool own = ReferenceEquals(p.N, q.N); if (own && (p.P.From == q.P.From || p.P.From == q.P.To || p.P.To == q.P.From || p.P.To == q.P.To)) continue; var rule = Rule(p.N.Name, q.N.Name);
                double cos = Math.Abs((p.B - p.A).Dot(q.B - q.A)) / p.L / q.L, angle = Math.Acos(Math.Min(1, cos)) * 180 / Math.PI;
                if (angle > .01 && Geo.Intersect(p.A, p.B, q.A, q.B) is { } c)
                {
                    PipeAt At((PipeNetwork N, NetPipe P, Pt A, Pt B, double L) x) => new(x.N.Name, x.P, x.P.Z0 + (x.P.Z1 - x.P.Z0) * x.A.Dist(c) / x.L); PipeAt u = At(p), w = At(q); if (u.Invert + u.Pipe.D / 2 < w.Invert + w.Pipe.D / 2) (u, w) = (w, u); o.Cross.Add(new(u, w, c, angle, u.Low - w.High, rule.V, rule.Top)); seen.Add((u.Name, w.Name)); seen.Add((w.Name, u.Name)); continue;
                }
                if (rule.H <= 0 || angle > 30) continue; double r = p.P.D / 2 + p.P.Wall + q.P.D / 2 + q.P.Wall, near = rule.H + r; double D(double t) => Seg(p.A + (p.B - p.A) * t, q.A, q.B);
                // the distance to a straight piece falls and then rises along the other one
                double lo = 0, hi = 1; for (int k = 0; k < 60; k++) { double m = lo + (hi - lo) / 3, n = hi - (hi - lo) / 3; if (D(m) <= D(n)) hi = n; else lo = m; } double t0 = (lo + hi) / 2, best = D(t0); if (best >= near - 5e-4) continue; double End(double z) { if (D(z) <= near) return z; double x = t0, y = z; for (int k = 0; k < 50; k++) { var m = (x + y) / 2; if (D(m) <= near) x = m; else y = m; } return x; }
                double e0 = End(0), e1 = End(1), len = (e1 - e0) * p.L; if (len < .01) continue; var mid = p.A + (p.B - p.A) * ((e0 + e1) / 2); o.Side.Add(new($"{p.N.Name}: {p.P.Name}", $"{q.N.Name}: {q.P.Name}", best - r, rule.H, len, mid));
            }
        // structures, and pipes that meet end to end or lie one in the other
        string T(PipeNetwork n, string s) => $"{n.Name}: {s}"; for (int i = 0; i < nets.Count; i++) for (int j = i; j < nets.Count; j++) { double need = Rule(nets[i].Name, nets[j].Name).V; var pair = i == j ? new[] { nets[i] } : new[] { nets[i], nets[j] }; foreach (var c in Drainage.Clashes(pair, need)) { var (x, y) = i == j ? (T(nets[i], c.A), T(nets[i], c.B)) : (c.A, c.B); if (i != j && x[..x.IndexOf(": ")] == y[..y.IndexOf(": ")] && nets[i].Name != nets[j].Name) continue; if (!seen.Contains((x, y))) o.Other.Add(c with { A = x, B = y }); } }
        return new(o.Cross.OrderBy(c => c.Good).ThenBy(c => c.Gap - c.Need).ToList(), o.Side.OrderBy(s => s.Gap - s.Need).ToList(), o.Other.OrderBy(c => c.Gap).ToList());
    }
    static double Seg(Pt p, Pt a, Pt b) { var d = b - a; var t = Math.Clamp((p - a).Dot(d) / d.Dot(d), 0, 1); return p.Dist(a + d * t); }

    static string F(double v, string f = "0.000") => (Math.Abs(v) < 5e-4 ? 0 : v).ToString(f, Geo.Inv);
    public static List<(string Name, string[] Head, List<string[]> Rows)> Tables(Report r) => new()
    {
        ("Pipes that cross", new[] { "No", "Upper pipe", "mm", "Its underside", "Lower pipe", "mm", "Its top", "Distance m", "Needed m", "Result", "Angle", "Easting", "Northing" }, r.Cross.Select((c, i) => new[] { $"{i + 1}", c.Up.Name, F(c.Up.Pipe.D * 1000, "0"), F(c.Up.Low), c.Low.Name, F(c.Low.Pipe.D * 1000, "0"), F(c.Low.High), F(c.Gap), F(c.Need), c.Result, F(c.Angle, "0"), F(c.At.X), F(c.At.Y) }).ToList()),
        ("Pipes side by side, too near", new[] { "Pipe", "Pipe", "Distance m", "Needed m", "Over a length m", "Easting", "Northing" }, r.Side.Select(s => new[] { s.A, s.B, F(s.Gap), F(s.Need), F(s.Length, "0.0"), F(s.At.X), F(s.At.Y) }).ToList()),
        ("Other parts too near", new[] { "Part", "Part", "Distance m", "Result", "Easting", "Northing", "Level" }, r.Other.Select(c => new[] { c.A, c.B, F(c.Gap), c.Gap < 0 ? "CLASH" : "too near", F(c.At.X), F(c.At.Y), F(c.At.Z) }).ToList())
    };
    public static readonly (string Name, string Color)[] Layers = { ("C-PIPE-CLASH", "#FF4D4D"), ("C-PIPE-CROSS", "#4CC38A") };
    /// <summary>A ring at every place, with the number and the distance of the crossings.</summary>
    public static List<Entity> Draw(Report r, double h)
    {
        var o = new List<Entity>(); void Ring(Pt p, string t, bool good) { var y = good ? "C-PIPE-CROSS" : "C-PIPE-CLASH"; o.Add(new CircleEnt(Vtx.Of(p), h) { Layer = y }); o.Add(new TextEnt(Vtx.Of(p + new Pt(1.4 * h, -h / 2)), h, 0, t) { Layer = y }); }
        for (int i = 0; i < r.Cross.Count; i++) Ring(r.Cross[i].At, $"{i + 1}: {F(r.Cross[i].Gap, "0.00")}", r.Cross[i].Good); foreach (var s in r.Side) Ring(s.At, $"side {F(s.Gap, "0.00")}", false); foreach (var c in r.Other) Ring(c.At.P(), F(c.Gap, "0.00"), false); return o;
    }

    /// <summary>Least cover of a pipe under a road. Top = below the finished surface, Bed = below the underside of the pavement; minus = the pipe sticks out of it.</summary>
    public sealed record Cover(string Pipe, double D, double S, double Off, double Top, double Bed, double Length, Pt At);
    /// <summary>Pipes under the finished surface of a corridor, slopes included.</summary>
    public static List<Cover> Under(IEnumerable<PipeNetwork> nets, Surface top, Surface low, Alignment al, double step = 1)
    {
        var r = new List<Cover>(); foreach (var n in nets) foreach (var p in n.P)
            {
                var (a, b) = Drainage.Axis(n, p); var x = Box.Empty.Add(a.P()).Add(b.P()); if (!x.Hits(top.Bounds)) continue; double L = a.P().Dist(b.P()); int k = Math.Clamp((int)Math.Ceiling(L / step), 1, 5000), hit = 0; double t = double.MaxValue, d = double.MaxValue; Pt at = default;
                for (int i = 0; i <= k; i++) { double f = i / (double)k, crown = a.Z + (b.Z - a.Z) * f + p.D / 2 + p.Wall; var q = a.P() + (b.P() - a.P()) * f; if (top.ElevationAt(q) is not { } z) continue; hit++; if (low.ElevationAt(q) is { } e) d = Math.Min(d, e - crown); if (z - crown < t) (t, at) = (z - crown, q); }
                if (hit == 0) continue; var (s, o) = al.Project(at); r.Add(new($"{n.Name}: {p.Name}", p.D, s, o, t, d == double.MaxValue ? t : d, Math.Min(L, hit * L / k), at));
            }
        return r.OrderBy(c => c.Top).ToList();
    }
}

/// <summary>How water leaves a pavement: places without enough slope, and the depth of the film that rain leaves.</summary>
public sealed class Runoff
{
    /// <summary>Flat = slope in percent below which a place is told; Rain in mm/h; Texture and Film in mm.</summary>
    public sealed record Setup(double Flat = .5, double Rain = 50, double Texture = .5, double Film = 2.5) { public string? Error() => !(Flat >= 0 && Flat < 10) ? "The least slope must lie between 0 and 10%." : !(Rain > 0) ? "The rain must be positive." : !(Texture > 0) ? "The texture depth must be positive." : !(Film > 0) ? "The film depth must be positive." : null; }
    /// <summary>Stretch without enough slope; the least slope and its place, and the area.</summary>
    public sealed record Flat(double From, double To, double X0, double X1, double Least, double S, double X, double Area);
    /// <summary>Stretch where the film is deeper than allowed; the deepest place, the length and slope of the way the water took to it.</summary>
    public sealed record Wet(double From, double To, double Depth, double S, double X, double Way, double Slope);
    /// <summary>Depth of the water above the texture in mm (Gallaway, metric form): way in m, slope in percent, rain in mm/h, texture in mm.</summary>
    public static double Depth(double way, double slope, double rain, double texture) => way <= 0 ? 0 : Math.Max(0, .103 * Math.Pow(texture, .11) * Math.Pow(way, .43) * Math.Pow(rain, .59) / Math.Pow(Math.Max(slope, .01), .42) - texture);

    readonly record struct Piece(double X0, double Z0, double X1, double Z1) { public double G => (Z1 - Z0) / (X1 - X0); public double At(double x) => Z0 + G * (x - X0); }
    readonly List<XSection> v; readonly Piece[][] p; readonly Profile pr;
    /// <summary>Area of pavement that the checks see, in m². Paved = strips with layers; a section without any layer counts whole, up to where the slopes start, and Bare tells that there are such sections.</summary>
    public double Area { get; } public bool Bare { get; }
    public Runoff(Corridor c, Profile pr)
    {
        this.pr = pr; v = c.Sections; Bare = v.Any(x => x.Ok && x.Layers.Count == 0); p = v.Select(x => { var l = new List<Piece>(); for (int i = 0; i + 1 < x.Top.Length; i++) { var (a, b) = (x.Top[i], x.Top[i + 1]); if (b.X - a.X < 1e-6) continue; double m = (a.X + b.X) / 2; if (x.Layers.Count == 0 ? Math.Abs(x.TopF[i]) <= .5 + 1e-9 && Math.Abs(x.TopF[i + 1]) <= .5 + 1e-9 : x.Layers.Any(q => q.X0 <= m && q.X1 >= m)) l.Add(new(a.X, a.Z - x.Cl, b.X, b.Z - x.Cl)); } return l.ToArray(); }).ToArray();
        for (int i = 0; i + 1 < v.Count; i++) if (v[i].Run == v[i + 1].Run && v[i].Ok && v[i + 1].Ok) Area += (v[i + 1].S - v[i].S) * (p[i].Sum(q => q.X1 - q.X0) + p[i + 1].Sum(q => q.X1 - q.X0)) / 2;
    }
    static int Find(Piece[] l, double x) { for (int i = 0; i < l.Length; i++) if (x >= l[i].X0 - 1e-9 && x <= l[i].X1 + 1e-9) return i; return -1; }
    /// <summary>Interval between two sections that holds a station; -1 = none.</summary>
    int At(double s, int near = 0) { int lo = 0, hi = v.Count; if (near >= 0 && near + 1 < v.Count && v[near].S <= s && s <= v[near + 1].S && v[near + 1].S - v[near].S > 1e-3) lo = near + 1; else { while (lo < hi) { int m = (lo + hi) / 2; if (v[m].S <= s) lo = m + 1; else hi = m; } if (lo == v.Count) { while (lo > 1 && v[lo - 1].S - v[lo - 2].S < 1e-3) lo--; lo--; } } return lo < 1 || lo >= v.Count || v[lo].Run != v[lo - 1].Run || s > v[lo].S + 1e-9 || v[lo].S - v[lo - 1].S < 1e-3 ? -1 : lo - 1; }
    /// <summary>Level and slopes (along, across to the right) of the pavement; null off it. Changes of level from strip to strip belong to no place.</summary>
    (double Z, double Gs, double Gx, int A, int B)? Place(int i, double s, double x)
    {
        if (i < 0) return null; int a = Find(p[i], x), b = Find(p[i + 1], x); if (a < 0 || b < 0) return null; double L = v[i + 1].S - v[i].S, k = (s - v[i].S) / L; if (pr.ZAt(s) is not { } cl) return null; double za = p[i][a].At(x), zb = p[i + 1][b].At(x); return (cl + za + k * (zb - za), (pr.GradeAt(s) ?? 0) + (zb - za) / L, p[i][a].G + k * (p[i + 1][b].G - p[i][a].G), a, b);
    }

    /// <summary>Stretches of pavement whose slope, along and across together, is below the limit.</summary>
    public List<Flat> Flats(double limit, double ds = 1, double dx = .5)
    {
        var r = new List<Flat>(); if (limit <= 0) return r; Flat? open = null; double lost = 0; void Close() { if (open is { } o && o.Area > .5) r.Add(o); open = null; }
        for (int i = 0; i + 1 < v.Count; i++)
        {
            double L = v[i + 1].S - v[i].S; if (L < 1e-3 || v[i].Run != v[i + 1].Run || p[i].Length == 0) continue; int n = Math.Max(1, (int)Math.Ceiling(L / ds)); double x0 = p[i].Min(q => q.X0), x1 = p[i].Max(q => q.X1); int m = Math.Max(1, (int)Math.Ceiling((x1 - x0) / dx));
            for (int k = 0; k < n; k++)
            {
                double s = v[i].S + (k + .5) * L / n, half = L / n / 2, least = double.MaxValue, at = 0, area = 0, a = double.MaxValue, b = double.MinValue; for (int j = 0; j < m; j++) { double w = (x1 - x0) / m, x = x0 + (j + .5) * w; if (Place(i, s, x) is not { } q) continue; double g = Math.Sqrt(q.Gs * q.Gs + q.Gx * q.Gx) * 100; if (g >= limit - 1e-9) continue; area += w * 2 * half; a = Math.Min(a, x - w / 2); b = Math.Max(b, x + w / 2); if (g < least) (least, at) = (g, x); }
                if (area == 0) { if (open != null && s - lost > 5) Close(); continue; } lost = s; if (open is not { } o) open = new(s - half, s + half, a, b, least, s, at, area); else open = o with { To = s + half, X0 = Math.Min(o.X0, a), X1 = Math.Max(o.X1, b), Area = o.Area + area, Least = Math.Min(o.Least, least), S = least < o.Least ? s : o.S, X = least < o.Least ? at : o.X };
            }
        }
        Close(); return r;
    }
    /// <summary>Follows the water from the ridges and the high edges down to the edge of the pavement.</summary>
    public List<Wet> Films(Setup u, double every = 5, double step = .5)
    {
        if (u.Error() is { } bad) throw new InvalidDataException(bad); var hit = new List<Wet>(); for (int i = 0; i + 1 < v.Count; i++)
        {
            double L = v[i + 1].S - v[i].S; if (L < 1e-3 || v[i].Run != v[i + 1].Run) continue; int n = Math.Max(1, (int)Math.Ceiling(L / every)); for (int k = 0; k < n; k++) { double s = v[i].S + (k + .5) * L / n; foreach (var e in p[i].SelectMany(q => new[] { q.X0 + .02, q.X1 - .02 })) if (Walk(i, s, e, u, step) is { } w) hit.Add(w); }
        }
        var r = new List<Wet>(); foreach (var w in hit.OrderBy(w => w.S)) if (r.Count > 0 && w.S - r[^1].To <= 2 * every) { var o = r[^1]; r[^1] = (w.Depth > o.Depth ? w : o) with { From = Math.Min(o.From, w.From), To = Math.Max(o.To, w.To) }; } else r.Add(w); return r;
    }
    Wet? Walk(int i, double s, double x, Setup u, double step)
    {
        double way = 0; Wet? best = null; if (Place(i, s, x) is not { } q) return null; double z0 = q.Z, from = double.MaxValue, to = 0; int turn = 0;
        while (way < 500)
        {
            double g = Math.Sqrt(q.Gs * q.Gs + q.Gx * q.Gx); if (g < 1e-6) break; double t = s - q.Gs / g * step, y = x - q.Gx / g * step; int j = At(t, i); if (Place(j, t, y) is not { } w) break; if (Math.Abs(w.Z - q.Z + g * step) > .02 + .5 * g * step) break; // a kerb, or the water gathers in a low line
            if (w.Gx * q.Gx < 0 && ++turn > 3) break; way += step; (i, s, x, q) = (j, t, y, w); double fall = Math.Max(0, (z0 - q.Z) / way * 100), d = Depth(way, fall, u.Rain, u.Texture); if (d <= u.Film) continue; from = Math.Min(from, s); to = Math.Max(to, s); if (best == null || d > best.Depth) best = new(s, s, d, s, x, way, fall);
        }
        return best is { } o ? o with { From = from, To = to } : null;
    }

    static string N(double v, string f = "0.00") => (Math.Abs(v) < 5e-4 ? 0 : v).ToString(f, Geo.Inv); static string Side(double x) => Math.Abs(x) < .01 ? "0.00" : $"{N(Math.Abs(x))} {(x > 0 ? "R" : "L")}";
    public static readonly string[] FlatHead = { "From", "To", "Between", "And", "Least slope %", "At", "Offset", "Area m2" }, WetHead = { "From", "To", "Deepest mm", "At", "Offset", "Way of the water m", "Its slope %" }, CoverHead = { "Pipe", "mm", "Station", "Offset", "Below the surface m", "Below the pavement m", "Length m", "Result" };
    public static List<string[]> Table(IEnumerable<Flat> l, Func<double, string> sta) => l.Select(f => new[] { sta(f.From), sta(f.To), Side(f.X0), Side(f.X1), N(f.Least), sta(f.S), Side(f.X), N(f.Area, "0") }).ToList();
    public static List<string[]> Table(IEnumerable<Wet> l, Func<double, string> sta) => l.Select(w => new[] { sta(w.From), sta(w.To), N(w.Depth, "0.0"), sta(w.S), Side(w.X), N(w.Way, "0.0"), N(w.Slope) }).ToList();
    public static bool Good(Utilities.Cover c, double top, double bed) => c.Top >= top - 5e-4 && c.Bed >= bed - 5e-4;
    public static List<string[]> Table(IEnumerable<Utilities.Cover> l, Func<double, string> sta, double top, double bed) => l.Select(c => new[] { c.Pipe, N(c.D * 1000, "0"), sta(c.S), Side(c.Off), N(c.Top), N(c.Bed), N(c.Length, "0.0"), c.Top < 0 ? "STICKS OUT" : c.Bed < 0 ? "IN THE PAVEMENT" : Good(c, top, bed) ? "good" : "too shallow" }).ToList();
    public static readonly (string Name, string Color)[] Layers = { ("C-CHECK-FLAT", "#FFB020"), ("C-CHECK-WATER", "#4DA3FF"), ("C-CHECK-PIPE", "#FF4D4D") };
    /// <summary>Outlines of flat places and wet stretches beside the pavement, and rings at pipes without enough cover.</summary>
    public static List<Entity> Draw(IEnumerable<Flat> flat, IEnumerable<Wet> wet, IEnumerable<Utilities.Cover> bad, Alignment al, double h)
    {
        var o = new List<Entity>(); void Band(double a, double b, double x0, double x1, string layer, string text) { int n = Math.Clamp((int)Math.Ceiling((b - a) / 5), 1, 5000); var st = Enumerable.Range(0, n + 1).Select(i => a + (b - a) * i / n).ToList(); o.Add(new PolyEnt(st.Select(s => Vtx.Of(al.At(s, x0))).Concat(st.AsEnumerable().Reverse().Select(s => Vtx.Of(al.At(s, x1)))).ToArray(), true) { Layer = layer }); o.Add(new TextEnt(Vtx.Of(al.At(b, x1) + new Pt(h, h)), h, 0, text) { Layer = layer }); }
        foreach (var f in flat) Band(f.From, f.To, f.X0, f.X1, "C-CHECK-FLAT", $"{N(f.Least)}%"); foreach (var w in wet) { Band(w.From, Math.Max(w.To, w.From + .5), w.X - h / 2, w.X + h / 2, "C-CHECK-WATER", $"{N(w.Depth, "0.0")} mm"); }
        foreach (var c in bad) { o.Add(new CircleEnt(Vtx.Of(c.At), h) { Layer = "C-CHECK-PIPE" }); o.Add(new TextEnt(Vtx.Of(c.At + new Pt(1.4 * h, -h / 2)), h, 0, $"{c.Pipe} {N(c.Top)} m") { Layer = "C-CHECK-PIPE" }); } return o;
    }
}
