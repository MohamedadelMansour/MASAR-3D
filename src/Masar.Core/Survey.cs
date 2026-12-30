using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>Coordinate geometry for points. Directions are mathematical angles in radians unless said otherwise.</summary>
public static class Survey
{
    /// <summary>Azimuth from north ("45.5", "45-30-15", 45°30'15") or bearing (N45-30-15E) to a mathematical angle; null when it cannot be read.</summary>
    public static double? Direction(string s)
    {
        s = Geo.Digits(s.Trim()).ToUpperInvariant(); var m = Regex.Match(s, @"^([NS]?)\s*(\d+(?:\.\d+)?)(?:\s*[-°D:\s]\s*(\d+(?:\.\d+)?)(?:\s*[-'M:\s]\s*(\d+(?:\.\d+)?))?)?\s*[""'S]?\s*([EW]?)$"); if (!m.Success || m.Groups[1].Length != m.Groups[5].Length) return null; double N(int i) => m.Groups[i].Success ? double.Parse(m.Groups[i].Value, Geo.Inv) : 0; if (N(3) >= 60 || N(4) >= 60) return null;
        var a = N(2) + N(3) / 60 + N(4) / 3600; if (m.Groups[1].Length > 0) { if (a > 90) return null; a = (m.Groups[1].Value, m.Groups[5].Value) switch { ("N", "E") => a, ("S", "E") => 180 - a, ("S", "W") => 180 + a, _ => 360 - a }; } else if (a > 360) return null; return Geo.Wrap(Math.PI / 2 - a * Math.PI / 180);
    }
    static double Az(Pt d) => Math.Atan2(d.X, d.Y);
    /// <summary>Station from horizontal circle readings (clockwise, radians) to three or more known points; least squares. Misfit = largest angle error.</summary>
    public static (Pt P, double Misfit) Resect(IReadOnlyList<(Pt P, double Reading)> k)
    {
        if (k.Count < 3) throw new InvalidDataException("At least three known points are needed."); var o = k[0].P; var q = k.Select(x => x.P - o).ToArray(); var b = Box.Of(q); double size = Math.Max(b.X1 - b.X0, b.Y1 - b.Y0); if (size < 1e-6) throw new InvalidDataException("The known points are the same."); (Pt P, double E, double Firm)? best = null; bool twice = false; double Off(Pt p) => Enumerable.Range(1, q.Length - 1).Max(i => Math.Abs(Geo.Wrap(k[i].Reading - k[0].Reading - (Az(q[i] - p) - Az(q[0] - p)))));
        for (int gx = -6; gx <= 12; gx++) for (int gy = -6; gy <= 12; gy++)
        {
            var p = new Pt(b.X0 + gx * size / 6 + size / 13, b.Y0 + gy * size / 6 + size / 17); bool ok = false; double firm = 0;
            for (int it = 0; it < 40; it++)
            {
                double a = 0, c = 0, d = 0, u = 0, v = 0; double r0 = Az(q[0] - p); Pt g0 = Grad(q[0] - p); for (int i = 1; i < q.Length; i++) { var w = Geo.Wrap(k[i].Reading - k[0].Reading - (Az(q[i] - p) - r0)); var g = Grad(q[i] - p) - g0; a += g.X * g.X; c += g.X * g.Y; d += g.Y * g.Y; u += g.X * w; v += g.Y * w; }
                var det = a * d - c * c; firm = det / ((a + d) * (a + d)); if (!(firm > 1e-14)) { if (Off(p) < 1e-7) twice = true; break; } var s = new Pt((d * u - c * v) / det, (a * v - c * u) / det); if (s.Len() > size) s *= size / s.Len(); p += s; if (!double.IsFinite(p.X + p.Y) || p.Len() > 1e4 * size) break; if (s.Len() < 1e-10 * size) { ok = true; break; }
            }
            if (!ok) continue; var e = Off(p); if (q.Any(x => x.Dist(p) < 1e-6 * size)) continue; if (best is { } t && e < 1e-7 && t.E < 1e-7 && t.P.Dist(p) > 1e-4 * size) twice = true; if (best == null || e < best.Value.E) best = (p, e, firm);
        }
        if (twice || best is { Firm: < 1e-6, E: < .02 }) throw new InvalidDataException("The known points and the station lie on one circle, so the position is not defined. Use another known point."); if (best is not { } z || z.E > .02) throw new InvalidDataException("These readings do not meet at one point."); return (z.P + o, z.E);
        static Pt Grad(Pt d) { var l = d.Dot(d); return new(-d.Y / l, d.X / l); }
    }
    /// <summary>Where two circles meet: none, one or two points.</summary>
    public static List<Pt> DistDist(Pt a, double ra, Pt b, double rb)
    {
        var d = b - a; var l = d.Len(); if (l < 1e-9 || ra + rb < l - 1e-9 || Math.Abs(ra - rb) > l + 1e-9) return new(); double x = (ra * ra - rb * rb + l * l) / (2 * l), h = Math.Sqrt(Math.Max(0, ra * ra - x * x)); Pt u = d * (1 / l), m = a + u * x, n = new Pt(-u.Y, u.X) * h; return h < 1e-6 ? new() { m } : new() { m + n, m - n };
    }
    /// <summary>Points on the line from a to b at the given distances from a; the elevation goes evenly.</summary>
    public static IEnumerable<Vtx> On(Vtx a, Vtx b, IEnumerable<double> at, double offset = 0) { var d = b.P() - a.P(); var l = d.Len(); if (l < 1e-9) throw new InvalidDataException("The two points are the same."); var u = d * (1 / l); foreach (var s in at) yield return Vtx.Of(a.P() + u * s + new Pt(u.Y, -u.X) * offset, a.Z + (b.Z - a.Z) * (s / l)); }
    /// <summary>Elevations on the line between a and b at every multiple of step.</summary>
    public static IEnumerable<Vtx> ByLevel(Vtx a, Vtx b, double step) { if (a.Z is not { } p || b.Z is not { } q || p == q) throw new InvalidDataException("The two points need different elevations."); double lo = Math.Min(p, q), hi = Math.Max(p, q); if ((hi - lo) / step > 10000) throw new InvalidDataException("That step is too small."); for (var k = (long)Math.Ceiling(lo / step - 1e-9); k * step <= hi + 1e-9; k++) yield return new(a.X + (b.X - a.X) * (k * step - p) / (q - p), a.Y + (b.Y - a.Y) * (k * step - p) / (q - p), k * step); }
    /// <summary>High or low point between a and b, where a grade going out from each meets (percent, + up).</summary>
    public static Vtx HighLow(Vtx a, double ga, Vtx b, double gb)
    {
        if (a.Z is not { } p || b.Z is not { } q) throw new InvalidDataException("Both points need elevations."); double l = a.P().Dist(b.P()), k = (ga + gb) / 100; if (l < 1e-9) throw new InvalidDataException("The two points are the same."); if (Math.Abs(k) < 1e-12) throw new InvalidDataException("The two grades never meet."); var s = (q - p + gb / 100 * l) / k; if (s < -1e-9 || s > l + 1e-9) throw new InvalidDataException("The grades meet outside the two points."); return On(a, b, new[] { s }).First() with { Z = p + ga / 100 * s };
    }
    /// <summary>Layers from the description keys: the first key that matches the code (first word) or the whole description wins.</summary>
    public static int ApplyKeys(Project p, Func<SurveyPoint, bool> which)
    {
        if (p.DescKeys.Count == 0) return 0; var keys = p.DescKeys.Select(k => (k, f: GroupRule.ByText(k.Pattern))).ToList(); int n = 0;
        for (int i = 0; i < p.Points.Count; i++) { var q = p.Points[i]; if (!which(q) || q.Desc == "") continue; var code = q.Desc.Split(' ')[0]; if (keys.FirstOrDefault(x => x.f(code) || x.f(q.Desc)).k is not { } k || q.Layer() == k.Layer) continue; SiteTools.Layer(p, k.Layer, k.Color); p.Points[i] = q with { On = k.Layer == "0" ? null : k.Layer }; n++; } return n;
    }
    /// <summary>Plain table of lines and texts with its top left corner at the given point.</summary>
    public static List<Entity> Table(Pt at, double h, string title, string[] head, IReadOnlyList<string[]> rows, string layer, double angle = 0, IReadOnlyList<string?>? colors = null)
    {
        var r = new List<Entity>(); double row = 2 * h, y = 0; var w = head.Select((t, i) => Math.Max(TextEnt.Wide(t, null), rows.Select(x => TextEnt.Wide(x[i], null)).DefaultIfEmpty(0).Max()) * h + 2 * h).ToArray(); var W = w.Sum(); var need = TextEnt.Wide(title, null) * h * 1.3 + 2 * h; if (need > W) { w[^1] += need - W; W = need; }
        void L(double x0, double y0, double x1, double y1) => r.Add(new LineEnt(new(x0, y0), new(x1, y1))); void T(string s, double x, double width, double base_, double size) { if (s != "") r.Add(new TextEnt(new(x + (width - TextEnt.Wide(s, null) * size) / 2, base_), size, 0, s)); }
        L(0, 0, W, 0); T(title, 0, W, -row * 1.3 + h * .6, h * 1.3); y = -row * 1.3; var top = y; int row0 = -1; foreach (var line in rows.Prepend(head)) { L(0, y, W, y); double x = 0; for (int i = 0; i < w.Length; i++) { T(line[i], x, w[i], y - row + h / 2, h); if (i == 0 && line[i] != "" && row0 >= 0 && colors?[row0] is { } col) r[^1] = r[^1] with { Color = col }; x += w[i]; } y -= row; row0++; } L(0, y, W, y); L(0, 0, 0, y); double c = 0; for (int i = 0; i < w.Length; i++) { c += w[i]; L(c, i == w.Length - 1 ? 0 : top, c, y); }
        var m = Xf.Rotate(new(0, 0), angle); return r.Select(e => e.Apply(m).Apply(Xf.Move(at)) with { Layer = layer }).ToList();
    }
    /// <summary>Replaces points by their place in the list; new numbers must be free, and groups follow them.</summary>
    public static void Change(Project p, IReadOnlyList<(int At, SurveyPoint New)> c)
    {
        var at = c.Select(x => x.At).ToHashSet(); var names = c.Select(x => x.New.Id).ToList(); if (names.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("A point needs a number."); var before = c.ToDictionary(x => x.At, x => p.Points[x.At].Id); var moved = c.Where(x => before[x.At] != x.New.Id).ToList();
        if (moved.Count > 0) { var used = p.Points.Where((_, i) => !at.Contains(i)).Select(q => q.Id).Concat(names).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()); if (moved.FirstOrDefault(x => used[x.New.Id] > 1).New.Id is { } twice) throw new InvalidDataException($"Point number {twice} is already used."); }
        foreach (var (i, n) in c) p.Points[i] = n; if (moved.Count == 0) return; var map = moved.GroupBy(x => before[x.At]).ToDictionary(g => g.Key, g => g.Select(x => x.New.Id).ToArray()); var left = p.Points.Select(q => q.Id).ToHashSet();
        for (int g = 0; g < p.Groups.Count; g++) p.Groups[g] = p.Groups[g] with { Ids = p.Groups[g].Ids.SelectMany(id => map.TryGetValue(id, out var n) ? n : new[] { id }).Where(left.Contains).Distinct().ToArray() };
    }
    /// <summary>Rows of station, offset (right +), elevation and description.</summary>
    public static (List<(double S, double Off, double? Z, string Desc)> Rows, List<string> Bad) StationFile(string text)
    {
        var r = new List<(double, double, double?, string)>(); var bad = new List<string>(); int n = 0; foreach (var raw in text.Split('\n')) { n++; var l = raw.Trim().TrimStart('\uFEFF'); if (l == "" || l[0] == '#') continue; var f = l.Contains(',') ? l.Split(',') : l.Split(new[] { ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries); double? N(int i) => i < f.Length && double.TryParse(f[i].Trim().Replace("+", i == 0 && f[i].Trim().IndexOf('+') > 0 ? "" : "+"), System.Globalization.NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : null; if (Route.Station(f[0]) is { } s && N(1) is { } o) r.Add((s, o, N(2), string.Join(" ", f.Skip(N(2) == null && !(f.Length > 2 && f[2].Trim() == "") ? 2 : 3)).Trim())); else if (!(r.Count == 0 && bad.Count == 0 && Geo.Header(l))) bad.Add($"line {n}: {(l.Length > 60 ? l[..60] : l)}"); } return (r, bad);
    }
}

/// <summary>Something with stations: a drawn object (0 at its start) or an alignment. Offsets are + to the right.</summary>
public sealed class Track
{
    readonly List<(double S, Curves.Piece P)> parts = new(); readonly Alignment? al; public double Start { get; } public double End { get; } public double Length => End - Start; public bool Closed { get; }
    public Track(Alignment a) { al = a; if (a.Elems.Count == 0) throw new InvalidDataException("The alignment is not valid."); Start = a.Start; End = a.End; }
    public Track(Entity e) { foreach (var p in Curves.Of(e)) { var l = p.Len(); if (l < 1e-9) continue; parts.Add((End, p)); End += l; } if (parts.Count == 0) throw new InvalidDataException("That object has no length."); Closed = e is CircleEnt || e is PolyEnt { Closed: true }; }
    public string Sta(double s) => al?.Sta(s) ?? Geo.Sta(s);
    /// <summary>Running station of a number written in a file.</summary>
    public double? Running(double v) { try { return al == null ? v : al.Running(v); } catch (InvalidDataException) { return null; } }
    public double? Read(string s) => al == null ? Route.Station(s) : al.Read(s);
    public Vtx At(double s, double off = 0)
    {
        if (s < Start - 1e-6 || s > End + 1e-6) throw new InvalidDataException($"Station {Geo.Sta(s)} is not on the line ({Sta(Start)} to {Sta(End)})."); s = Math.Clamp(s, Start, End); if (al != null) return Vtx.Of(al.At(s, off));
        var (s0, p) = parts.Last(x => x.S <= s + 1e-9); var v = p.At(Math.Min(s - s0, p.Len())); if (off == 0) return v; var d = p.R == 0 ? (p.B - p.A).Angle() : (v.P() - p.C).Angle() + Math.PI / 2; return Vtx.Of(v.P() + Pt.Polar(d - Math.PI / 2, off), v.Z);
    }
    /// <summary>Stations of n equal parts, ends included (once when closed).</summary>
    public IEnumerable<double> Divide(int n) => Enumerable.Range(0, Closed ? n : n + 1).Select(i => Start + Length * i / n);
    /// <summary>Stations at every step from a to b; with whole, at multiples of the step. The end is always added.</summary>
    public IEnumerable<double> Measure(double a, double b, double step, bool whole)
    {
        if (a > b) (a, b) = (b, a); a = Math.Max(a, Start); b = Math.Min(b, End); if (!(step > 0) || (b - a) / step > 100000) throw new InvalidDataException("The interval is too small."); if (b < a) throw new InvalidDataException("Those stations are not on the line."); if (!whole) { for (long k = 0; a + k * step < b - 1e-6; k++) yield return a + k * step; } else { yield return a; for (var k = (long)Math.Floor(a / step + 1e-9) + 1; k * step < b - 1e-6; k++) yield return k * step; } if (!(Closed && b == End && a == Start)) yield return b;
    }
}
