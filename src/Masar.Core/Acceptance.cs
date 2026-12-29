using System.Globalization;
namespace Masar.Core;

/// <summary>A measured point of an inspection with what the design was there when it was checked. On = the item below that the thickness was measured from.</summary>
public readonly record struct CheckPt(string Id, double E, double N, double Z, double S, double Off, double? Design)
{
    public double? Thick { get; init; }
    public double? DesignThick { get; init; }
    public double? Dev() => Z - Design;
}
/// <summary>Levels of one layer of a road measured on site and judged. Side: 0 = both, 1 = right, -1 = left. Tolerances in metres, all positive; Thin = 0: thickness is not judged.</summary>
public sealed record Inspection(string Name, string Road, string Item, string Date, double From, double To, int Side)
{
    public double Up { get; init; } = .01;
    public double Down { get; init; } = .01;
    public double Thin { get; init; }
    /// <summary>Percent of the points that must be good.</summary>
    public double Share { get; init; } = 100;
    public CheckPt[] Points { get; init; } = Array.Empty<CheckPt>();
    /// <summary>Item below that the thickness was measured from.</summary>
    public string? On { get; init; }
    /// <summary>"" = by the tolerances, "Accepted" or "Rejected" = decided by a person.</summary>
    public string Decision { get; init; } = "";
    public string Note { get; init; } = "";

    public bool Covers(CheckPt p) => p.Design != null && p.S >= From - .01 && p.S <= To + .01 && (Side == 0 || p.Off * Side > -.1);
    public bool Good(CheckPt p) => p.Dev() is { } d && d <= Up + 1e-9 && d >= -Down - 1e-9 && !(Thin > 0 && p.Thick - p.DesignThick < -Thin - 1e-9);
    public List<CheckPt> Judged() => Points.Where(Covers).ToList();
    public bool ByRule() { var j = Judged(); return j.Count > 0 && j.Count(Good) * 100.0 / j.Count >= Share - 1e-9; }
    public bool Accepted() => Decision == "" ? ByRule() : Decision == "Accepted";
    /// <summary>Longest stretch along the road without a judged point.</summary>
    public double Gap() { var s = Judged().Select(p => p.S).Append(From).Append(To).OrderBy(x => x).ToList(); double g = 0; for (int i = 1; i < s.Count; i++) g = Math.Max(g, s[i] - s[i - 1]); return g; }
    public string? Error() => Name is null || Road is null || Item is null || Date is null || Points is null || Decision is null || Note is null ? "The inspection is damaged." : !(To > From) ? "The end station must lie after the start station." : !(Up >= 0 && Down >= 0 && Thin >= 0) ? "Tolerances cannot be negative." : !(Share > 0 && Share <= 100) ? "The share of good points must be from 1 to 100%." : !Acceptance.IsDate(Date) ? "Write the date as year-month-day, such as 2026-03-15." : null;
}

/// <summary>How an item is paid: "m3", "m2" or "t" with a density in t/m3.</summary>
public sealed record PayItem(string Item, string Unit = "m3", double Density = 0, double Rate = 0);
public sealed record CertLine(string Road, string Item, string Unit, double Design, double Previous, double ToDate, double Rate, double PreviousAmount) { public double This() => ToDate - Previous; public double Amount() => This() * Rate; public double AmountToDate() => PreviousAmount + Amount(); }
public sealed record CertRange(string Road, string Item, double From, double To, int Side);
/// <summary>A payment certificate. Its numbers are kept as they were when it was made.</summary>
public sealed record Certificate(int No, string Date, string Earth, CertLine[] Lines, CertRange[] Ranges) { public string Note { get; init; } = ""; }

/// <summary>Levels of the layers of a corridor at any place. Between sections the shape is interpolated; the design profile itself is exact.</summary>
public sealed class LayerLevels
{
    public const string Finished = "Finished level", Formation = "Formation level";
    readonly Corridor c; readonly Profile pr;
    /// <summary>From the top down: the finished level, the layers, the formation.</summary>
    public List<string> Items { get; }
    readonly Dictionary<(XSection, string), List<Seg>> segs = new();
    public LayerLevels(Corridor c, Profile pr)
    {
        this.c = c; this.pr = pr; var d = new Dictionary<string, (double Sum, int N)>(); foreach (var x in c.Sections) foreach (var (n, l) in Lifts(x)) { var q = d.GetValueOrDefault(n); double z = (l.Z0 + l.Z1) / 2 - Top(x, (l.X0 + l.X1) / 2); d[n] = (q.Sum + z, q.N + 1); }
        Items = d.OrderByDescending(k => k.Value.Sum / k.Value.N).Select(k => k.Key).Prepend(Finished).Append(Formation).ToList();
    }
    static double Top(XSection x, double at) { for (int i = 0; i + 1 < x.Top.Length; i++) { var (a, b) = (x.Top[i], x.Top[i + 1]); if (at >= a.X && at <= b.X && b.X - a.X > 1e-9) return a.Z + (b.Z - a.Z) * (at - a.X) / (b.X - a.X); } return x.Cl; }
    /// <summary>Layers of a section by name; the same material again below itself is a lift of its own: "Base 2".</summary>
    public static IEnumerable<(string Name, LayerSeg L)> Lifts(XSection x)
    {
        foreach (var g in x.Layers.GroupBy(l => (l.X0, l.X1))) { var seen = new Dictionary<string, int>(); foreach (var l in g.OrderByDescending(l => l.Z0 + l.Z1)) { var n = seen[l.Material] = seen.GetValueOrDefault(l.Material) + 1; yield return (n == 1 ? l.Material : $"{l.Material} {n}", l); } }
    }
    static (double A, double B) Extent(XSection x) { double a = 0, b = 0; for (int i = 0; i < x.Top.Length; i++) if (Math.Abs(x.TopF[i]) <= .5 + 1e-9) { a = Math.Min(a, x.Top[i].X); b = Math.Max(b, x.Top[i].X); } return (a, b); }
    List<Seg> Of(XSection x, string item)
    {
        if (segs.TryGetValue((x, item), out var r)) return r; r = new(); if (item == Finished) { for (int i = 0; i + 1 < x.Top.Length; i++) if (Math.Abs(x.TopF[i]) <= .5 + 1e-9 && Math.Abs(x.TopF[i + 1]) <= .5 + 1e-9 && x.Top[i + 1].X - x.Top[i].X > 1e-9) r.Add(new(x.Top[i].X, x.Top[i].Z, x.Top[i + 1].X, x.Top[i + 1].Z)); }
        else if (item == Formation) { var (a, b) = Extent(x); r.AddRange(x.Datum.Where(q => (q.X0 + q.X1) / 2 > a && (q.X0 + q.X1) / 2 < b)); } else r.AddRange(Lifts(x).Where(l => l.Name == item && l.L.X1 - l.L.X0 > 1e-9).Select(l => new Seg(l.L.X0, l.L.Z0, l.L.X1, l.L.Z1)));
        r.Sort((p, q) => p.X0.CompareTo(q.X0)); return segs[(x, item)] = r;
    }
    /// <summary>Level above the centre line and how far the place lies outside the item (minus = inside). Where two strips meet at a step, the level nearer to z counts.</summary>
    static (double Z, double Out)? One(List<Seg> l, double x, double cl, double z)
    {
        if (l.Count == 0) return null; double best = double.MaxValue, lev = 0; foreach (var q in l) { double d = Math.Max(0, Math.Max(q.X0 - x, x - q.X1)), v = q.Z0 + (q.Z1 - q.Z0) * (x - q.X0) / (q.X1 - q.X0) - cl; if (d < best - 1e-6 || d < best + 1e-6 && Math.Abs(v - z) < Math.Abs(lev - z)) { best = Math.Min(d, best); lev = v; } }
        if (best > 1e-9) return (lev, best); double a = 0, b = 0; for (int i = 0; i < l.Count;) { int j = i; double e = l[i].X1; while (j + 1 < l.Count && l[j + 1].X0 <= e + 1e-6) e = Math.Max(e, l[++j].X1); if (x >= l[i].X0 - 1e-9 && x <= e + 1e-9) { a = l[i].X0; b = e; break; } i = j + 1; } return (lev, -Math.Min(x - a, b - x));
    }
    int from;
    /// <summary>Design level of an item; null where it does not exist. edge = how far beyond its edge a point still counts.</summary>
    public double? At(string item, double s, double x, double near = double.NaN, double edge = .1)
    {
        if (pr.ZAt(s) is not { } cl) return null; var v = c.Sections; if (v.Count < 2) return null; if (from >= v.Count - 1 || v[from].S > s) from = 0; double? none = null;
        // sections are in order; at a sudden change there are two at one station
        int lo = from, hi = v.Count - 1; while (lo < hi) { int m = (lo + hi) / 2; if (v[m].S < s - 1e-4) lo = m + 1; else hi = m; } for (int i = Math.Max(0, lo - 1); i + 1 < v.Count && v[i].S <= s + 1e-4; i++)
        {
            var (p, q) = (v[i], v[i + 1]); if (p.Run != q.Run || q.S - p.S < 1e-3 || q.S < s - 1e-4) continue; double w = double.IsNaN(near) ? 0 : near - cl; if (One(Of(p, item), x, p.Cl, w) is not { } a || One(Of(q, item), x, q.Cl, w) is not { } b) continue; double k = Math.Clamp((s - p.S) / (q.S - p.S), 0, 1);
            if (a.Out + k * (b.Out - a.Out) > edge) continue; from = i; double z = cl + a.Z + k * (b.Z - a.Z); if (none == null || !double.IsNaN(near) && Math.Abs(z - near) < Math.Abs(none.Value - near)) none = z;
        }
        return none;
    }
}

/// <summary>Inspection of layers, quantities of accepted stretches, payment certificates.</summary>
public static class Acceptance
{
    public const string Cut = "Cut", Fill = "Fill";
    public static bool IsDate(string? d) => DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    static string F(double v, string f = "0.00") => (Math.Abs(v) < 1e-7 ? 0 : v).ToString(f, Geo.Inv);

    /// <summary>Finds station, offset and design level of measured points, and the thickness over the newest inspection below.</summary>
    public static (CheckPt[] P, string? On) Measure(IEnumerable<SurveyPoint> pts, string item, Alignment al, LayerLevels lev, IEnumerable<Inspection> before)
    {
        var p = pts.Where(q => !q.NoZ).Select(q => { var (s, o) = al.Project(new(q.E, q.N)); bool beside = Math.Abs(new Pt(q.E, q.N).Dist(al.At(s, o))) < .01; return new CheckPt(q.Id, q.E, q.N, q.Z, s, o, beside ? lev.At(item, s, o, q.Z) : null); }).ToArray(); int at = lev.Items.IndexOf(item); if (at < 0) return (p, null);
        // the nearest item below that was measured under these points
        for (int k = at + 1; k < lev.Items.Count; k++)
        {
            var n = lev.Items[k]; int hit = 0; var r = (CheckPt[])p.Clone(); foreach (var i in before.Where(b => b.Item == n).Reverse().OrderByDescending(b => b.Date, StringComparer.Ordinal))
            {
                var j = i.Judged(); if (j.Count < 3) continue; Surface t; try { t = Surface.Build(j.Select(q => new Pt3(q.E, q.N, q.Z)).ToList(), new List<IReadOnlyList<Pt3>>(), null, 60); } catch (InvalidDataException) { continue; }
                for (int q = 0; q < r.Length; q++) if (r[q].Thick == null && r[q].Design is { } d && t.ElevationAt(new(r[q].E, r[q].N)) is { } z && lev.At(n, r[q].S, r[q].Off) is { } dz) { r[q] = r[q] with { Thick = r[q].Z - z, DesignThick = d - dz }; hit++; }
            }
            if (hit > 0) return (r, n);
        }
        return (p, null);
    }
    /// <summary>Largest change of the design under the points since they were checked; null = some of it is gone.</summary>
    public static double? Changed(Inspection i, LayerLevels lev) { double m = 0; foreach (var p in i.Judged()) if (lev.At(i.Item, p.S, p.Off, p.Z) is { } z) m = Math.Max(m, Math.Abs(z - p.Design!.Value)); else return null; return m; }

    /// <summary>Accepted stretches of an item, for the right (1) or left (-1) half. A later inspection replaces what was found before in its stretch.</summary>
    public static List<(double A, double B)> Ranges(IEnumerable<Inspection> all, string road, string item, int side, string? until = null)
    {
        var r = new List<(double A, double B)>(); foreach (var i in all.Where(i => i.Road == road && i.Item == item && (i.Side == 0 || i.Side == side) && (until == null || string.CompareOrdinal(i.Date, until) <= 0)).OrderBy(i => i.Date, StringComparer.Ordinal))
        {
            r = r.SelectMany(x => new[] { (x.A, B: Math.Min(x.B, i.From)), (A: Math.Max(x.A, i.To), x.B) }).Where(x => x.Item2 - x.Item1 > 1e-6).ToList(); if (i.Accepted()) r.Add((i.From, i.To));
        }
        r.Sort(); var o = new List<(double A, double B)>(); foreach (var x in r) if (o.Count > 0 && x.A <= o[^1].B + .01) o[^1] = (o[^1].A, Math.Max(o[^1].B, x.B)); else o.Add(x); return o;
    }

    /// <summary>Average end areas between two stations; an area in between is taken from a straight line.</summary>
    internal static double Between(IReadOnlyList<XSection> v, double[] f, bool earth, double a, double b)
    {
        int lo = 0, hi = v.Count; while (lo < hi) { int m = (lo + hi) / 2; if (v[m].S < a) lo = m + 1; else hi = m; } double t = 0; for (int i = Math.Max(1, lo); i < v.Count && v[i - 1].S < b; i++)
        {
            var (p, q) = (v[i - 1], v[i]); if (p.Run != q.Run || earth && !(p.Ok && q.Ok)) continue; double L = q.S - p.S, x = Math.Max(a, p.S), y = Math.Min(b, q.S); if (L < 1e-9 || y <= x) continue; double At(double s) => f[i - 1] + (f[i] - f[i - 1]) * (s - p.S) / L; t += (At(x) + At(y)) / 2 * (y - x);
        }
        return t;
    }
    static double Side(XSection x, bool cut, int side)
    {
        double all = cut ? x.Cut : x.Fill; if (side == 0 || all == 0) return all; double Half(int s) { var d = x.Datum.Select(q => s > 0 ? (A: Math.Max(0, q.X0), B: q.X1, Q: q) : (A: q.X0, B: Math.Min(0, q.X1), Q: q)).Where(q => q.B - q.A > 1e-9).Select(q => new Seg(q.A, q.Q.At(q.A), q.B, q.Q.At(q.B))).ToList(); var (c, f) = Corridor.Areas(x.Ground, d, x.K); return Math.Max(0, cut ? c : f); }
        double r = Half(1), l = Half(-1); return r + l < 1e-12 ? all / 2 : all * (side > 0 ? r : l) / (r + l);
    }
    /// <summary>Quantity of a pay item for one half of the road over some stretches. unit "m2" gives the area seen from above.</summary>
    public static double Quantity(Corridor c, string item, string unit, int side, IEnumerable<(double A, double B)> ranges) { var f = Areas(c, item, unit, side); return ranges.Sum(r => Between(c.Counted(), f, item is Cut or Fill, r.A, r.B)); }
    internal static double[] Areas(Corridor c, string item, string unit, int side)
    {
        bool earth = item is Cut or Fill; return c.Counted().Select(x => earth ? Side(x, item == Cut, side) : LayerLevels.Lifts(x).Where(l => l.Name == item && (side == 0 || (l.L.X0 + l.L.X1) * side > 0)).Sum(l => (unit == "m2" ? l.L.X1 - l.L.X0 : l.L.Area) * Math.Max(0, 1 + x.K * (l.L.X0 + l.L.X1) / 2))).ToArray();
    }

    public sealed record Earthwork(double Cut, double Fill, double OverCut, double OverFill, double Missing);
    /// <summary>Earthwork done so far, from a surface surveyed on site. Only what lies between the ground and the design counts; what goes beyond the design is told apart. Missing = length of road whose sections the survey does not cover.</summary>
    public static Earthwork Surveyed(Corridor c, Alignment al, Surface now)
    {
        var v = c.Counted(); var o = new double[5][]; for (int k = 0; k < 5; k++) o[k] = new double[v.Count]; Parallel.For(0, v.Count, i =>
        {
            var x = v[i]; if (!x.Ok || x.Datum.Count == 0) return; var (cut, fill) = Corridor.Areas(x.Ground, x.Datum, x.K); double R = Math.Max(-x.Datum[0].X0, x.Datum[^1].X1) + 1, dc = 0, df = 0, oc = 0, of = 0, wide = 0; var m = Corridor.Ground(now, al, x.S, R); int gi = 0, mi = 0; foreach (var d in x.Datum)
            {
                var cuts = new SortedSet<double> { d.X0, d.X1 }; foreach (var q in x.Ground.Concat(m)) foreach (var e in new[] { q.X0, q.X1 }) if (e > d.X0 && e < d.X1) cuts.Add(e); var p = cuts.ToList(); for (int k = 0; k + 1 < p.Count; k++)
                {
                    double a = p[k], b = p[k + 1]; if (b - a < 1e-9) continue; double mid = (a + b) / 2; Seg? In(List<Seg> l, ref int at) { while (at > 0 && l[at].X0 > mid) at--; while (at < l.Count && l[at].X1 < mid) at++; if (at >= l.Count) { at = Math.Max(0, l.Count - 1); return null; } return l[at].X0 <= mid ? l[at] : null; }
                    if (In(x.Ground, ref gi) is not { } g) continue; if (In(m, ref mi) is not { } w) { wide += b - a; continue; }
                    // straight lines: they cross each other at most once in here
                    var t = new List<double> { 0, 1 }; void Cross(double u0, double u1) { if (u0 * u1 < 0) t.Add(u0 / (u0 - u1)); } double g0 = g.At(a), g1 = g.At(b), d0 = d.At(a), d1 = d.At(b), w0 = w.At(a), w1 = w.At(b); Cross(g0 - d0, g1 - d1); Cross(g0 - w0, g1 - w1); Cross(w0 - d0, w1 - d1); t.Sort();
                    for (int n = 0; n + 1 < t.Count; n++)
                    {
                        double L = (t[n + 1] - t[n]) * (b - a); if (L < 1e-12) continue; void Add(ref double sum, Func<double, double> h) { double H(double u) => h(u) * Math.Max(0, 1 + x.K * (a + u * (b - a))); double u0 = t[n], u1 = t[n + 1]; sum += L / 6 * (H(u0) + 4 * H((u0 + u1) / 2) + H(u1)); } double G(double u) => g0 + u * (g1 - g0); double D(double u) => d0 + u * (d1 - d0); double W(double u) => w0 + u * (w1 - w0); double um = (t[n] + t[n + 1]) / 2;
                        if (G(um) >= D(um)) { Add(ref dc, u => Math.Clamp(G(u) - W(u), 0, Math.Max(0, G(u) - D(u)))); Add(ref oc, u => Math.Max(0, D(u) - W(u))); } else { Add(ref df, u => Math.Clamp(W(u) - G(u), 0, Math.Max(0, D(u) - G(u)))); Add(ref of, u => Math.Max(0, W(u) - D(u))); }
                    }
                }
            }
            // sections cut short on a tight bend keep the area that the design quantities have
            o[0][i] = cut > 1e-12 ? x.Cut * dc / cut : 0; o[1][i] = fill > 1e-12 ? x.Fill * df / fill : 0; o[2][i] = oc; o[3][i] = of; o[4][i] = wide > .05 ? 1 : 0;
        }); double T(int k) => Between(v, o[k], true, double.MinValue, double.MaxValue); return new(T(0), T(1), T(2), T(3), T(4));
    }

    /// <summary>One road as the certificate needs it; null corridor = why not.</summary>
    public sealed record RoadWork(string Name, Corridor C, Alignment Al, LayerLevels Levels);
    static double Factor(PayItem u) => u.Unit == "t" ? u.Density : 1;
    /// <summary>Works out the next certificate from the accepted inspections up to its date. survey = surface for the earthwork; without it, earthwork counts where the formation is accepted.</summary>
    public static (Certificate C, List<string> Notes) Certify(IReadOnlyList<RoadWork> roads, IReadOnlyList<Inspection> checks, IReadOnlyList<PayItem> rates, IReadOnlyList<Certificate> before, string date, Surface? survey, string surveyName)
    {
        if (!IsDate(date)) throw new InvalidDataException("Write the date as year-month-day, such as 2026-03-15."); var last = before.LastOrDefault(); if (last != null && string.CompareOrdinal(date, last.Date) < 0) throw new InvalidDataException($"Certificate {last.No} is dated {last.Date}; the next one cannot be older."); var notes = new List<string>(); var lines = new List<CertLine>(); var ranges = new List<CertRange>(); var old = (last?.Lines ?? Array.Empty<CertLine>()).ToDictionary(l => (l.Road, l.Item)); var all = new[] { (double.MinValue, double.MaxValue) };
        foreach (var r in roads)
        {
            var e = survey == null ? null : Surveyed(r.C, r.Al, survey); if (e != null) { if (e.Missing > .01) notes.Add($"{r.Name}: the survey \"{surveyName}\" does not cover the whole width along about {F(e.Missing, "0")} m; nothing is counted where it is missing."); if (e.OverCut > .5) notes.Add($"{r.Name}: {F(e.OverCut)} m3 were dug deeper than the design; they are not counted."); if (e.OverFill > .5) notes.Add($"{r.Name}: {F(e.OverFill)} m3 were filled higher than the design; they are not counted."); }
            foreach (var item in new[] { Cut, Fill }.Concat(r.Levels.Items.Where(i => i is not (LayerLevels.Finished or LayerLevels.Formation))))
            {
                bool earth = item is Cut or Fill; var u = rates.FirstOrDefault(x => x.Item == item) ?? new(item); if (earth && u.Unit == "m2") throw new InvalidDataException($"{item} cannot be paid by m2."); if (u.Unit == "t" && !(u.Density > 0)) throw new InvalidDataException($"{item} is paid by weight: give its density (PAYITEMS)."); double k = Factor(u), full = Quantity(r.C, item, u.Unit, 0, all) * k, now = 0;
                if (earth && e != null) now = (item == Cut ? e.Cut : e.Fill) * k; else foreach (var side in new[] { -1, 1 }) { var g = Ranges(checks, r.Name, earth ? LayerLevels.Formation : item, side, date); now += Quantity(r.C, item, u.Unit, side, g) * k; if (item != Fill) ranges.AddRange(g.Select(x => new CertRange(r.Name, earth ? LayerLevels.Formation : item, x.A, x.B, side))); }
                old.Remove((r.Name, item), out var o); if (o != null && o.Unit != u.Unit) throw new InvalidDataException($"{r.Name}, {item}: certificate {last!.No} has it in {o.Unit}, and now it is paid by {u.Unit}. Change it back in PAYITEMS."); if (o == null && full < 1e-6 && now < 1e-6) continue; if (o != null && now < o.ToDate - .005) notes.Add($"{r.Name}, {item}: {F(o.ToDate - now)} {u.Unit} less than in certificate {last!.No}. An acceptance was taken back, or the design changed.");
                if (o != null && o.Rate != u.Rate) notes.Add($"{item}: the rate changed from {F(o.Rate)} to {F(u.Rate)}. What was certified before keeps its amount."); lines.Add(new(r.Name, item, u.Unit, full, o?.ToDate ?? 0, now, u.Rate, o?.AmountToDate() ?? 0));
            }
        }
        foreach (var o in old.Values) { notes.Add($"{o.Road}, {o.Item}: it is not in the design now; the quantity of certificate {last!.No} is kept."); lines.Add(o with { Previous = o.ToDate, PreviousAmount = o.AmountToDate() }); }
        if (lines.Count == 0) throw new InvalidDataException("There is nothing to certify."); return (new((last?.No ?? 0) + 1, date, survey == null ? "" : surveyName, lines.ToArray(), ranges.ToArray()), notes.Distinct().ToList());
    }

    // ---- check of quantities ----
    public sealed record QtyRow(double From, double To, string Item, double Used, double Dense);
    public sealed record QtyCheck(List<QtyRow> Rows, List<(string Item, double Used, double Dense)> Total, (double Cut, double Fill)? Tin, List<(double A, double B)> Lost, double Step);
    /// <summary>Works the quantities out again with sections four times as close, and the earthwork a third time as the volume between two triangle surfaces. Lost = stretches whose earthwork is not in the totals.</summary>
    public static QtyCheck Check(Road road, Corridor c, Surface ground, Func<Road, Corridor> build, double chunk = 100)
    {
        double step = Math.Max(1, Math.Min(road.Interval, road.Samples?.Every ?? road.Interval) / 4); var d = build(road with { Interval = step, CurveInterval = road.CurveInterval > 0 ? Math.Max(1, road.CurveInterval / 4) : 0, Samples = null }); var items = c.Counted().SelectMany(LayerLevels.Lifts).Select(l => l.Name).Distinct().ToList(); double a = c.Sections[0].S, b = c.Sections[^1].S;
        var rows = new List<QtyRow>(); var total = new List<(string, double, double)>(); foreach (var item in new[] { Cut, Fill }.Concat(items)) { double[] fc = Areas(c, item, "m3", 0), fd = Areas(d, item, "m3", 0); var (vc, vd) = (c.Counted(), d.Counted()); bool earth = item is Cut or Fill; double x = 0, y = 0; for (double s = a; s < b - 1e-6; s = (Math.Floor(s / chunk + 1e-9) + 1) * chunk) { double e = Math.Min(b, (Math.Floor(s / chunk + 1e-9) + 1) * chunk); var q = new QtyRow(s, e, item, Between(vc, fc, earth, s, e), Between(vd, fd, earth, s, e)); rows.Add(q); x += q.Used; y += q.Dense; } total.Add((item, x, y)); }
        (double, double)? tin = null; try { var m = d.Terrain(true); if (m.T.Length > 0) { var v = Terrain.Between(ground, new Surface(m.V, m.T)); tin = (v.Cut, v.Fill); } } catch (InvalidDataException) { }
        var vs = c.Counted(); var lost = new List<(double A, double B)>(); for (int i = 1; i < vs.Count; i++) if (vs[i].S - vs[i - 1].S > 1e-3 && vs[i].Run == vs[i - 1].Run && !(vs[i].Ok && vs[i - 1].Ok)) if (lost.Count > 0 && Math.Abs(lost[^1].B - vs[i - 1].S) < 1e-6) lost[^1] = (lost[^1].A, vs[i].S); else lost.Add((vs[i - 1].S, vs[i].S)); return new(rows, total, tin, lost, step);
    }

    // ---- tables and drawings ----
    public static string SideName(int s) => s == 0 ? "Both" : s > 0 ? "Right" : "Left";
    static string Mm(double? v) => v is { } d ? (d >= 0 ? "+" : "") + F(d * 1000, "0") : "-";
    public static readonly string[] PointHead = { "Point", "Station", "Offset", "Easting", "Northing", "Measured", "Design", "Difference mm", "Thickness mm", "Design mm", "Result" };
    public static List<string[]> PointTable(Inspection i, Func<double, string> sta) => i.Points.OrderBy(p => p.S).ThenBy(p => p.Off).Select(p => new[] { p.Id, sta(p.S), F(p.Off), F(p.E, "0.000"), F(p.N, "0.000"), F(p.Z, "0.000"), p.Design is { } d ? F(d, "0.000") : "-", Mm(p.Dev()), p.Thick is { } t ? F(t * 1000, "0") : "-", p.DesignThick is { } q ? F(q * 1000, "0") : "-", !i.Covers(p) ? "not judged" : i.Good(p) ? "good" : "out" }).ToList();
    public static List<string[]> Summary(Inspection i, Func<double, string> sta)
    {
        var j = i.Judged(); var d = j.Select(p => p.Dev()!.Value).ToList(); var t = j.Where(p => p.Thick != null).Select(p => p.Thick!.Value - p.DesignThick!.Value).ToList(); string M(IEnumerable<double> v, Func<IEnumerable<double>, double> f) => v.Any() ? Mm(f(v)) : "-"; var r = new List<string[]> { new[] { "Road", i.Road }, new[] { "Item", i.Item }, new[] { "Date", i.Date }, new[] { "Stretch", $"{sta(i.From)} to {sta(i.To)}, {SideName(i.Side).ToLowerInvariant()}" + (i.Side == 0 ? " sides" : " side") }, new[] { "Tolerance mm", $"+{F(i.Up * 1000, "0.#")} / -{F(i.Down * 1000, "0.#")}" + (i.Thin > 0 ? $", thinner by at most {F(i.Thin * 1000, "0.#")}" : "") }, new[] { "Points judged", $"{j.Count} of {i.Points.Length}" }, new[] { "Good points", j.Count == 0 ? "-" : $"{j.Count(i.Good)} = {F(j.Count(i.Good) * 100.0 / j.Count, "0.0")}% (needed {F(i.Share, "0.#")}%)" }, new[] { "Highest / lowest mm", $"{M(d, v => v.Max())} / {M(d, v => v.Min())}" }, new[] { "Mean mm", M(d, v => v.Average()) }, new[] { "Longest stretch without a point m", F(i.Gap(), "0.0") } };
        if (t.Count > 0) r.Add(new[] { $"Thickness over {i.On}, mean / least against design mm", $"{M(t, v => v.Average())} / {M(t, v => v.Min())}" }); r.Add(new[] { "Result", (i.Accepted() ? "ACCEPTED" : "REJECTED") + (i.Decision != "" ? $" by decision; by the tolerances: {(i.ByRule() ? "accepted" : "rejected")}" : "") }); if (i.Note != "") r.Add(new[] { "Note", i.Note }); return r;
    }
    public static readonly string[] CertHead = { "Item", "Unit", "Design", "Previous", "This certificate", "To date", "Done %", "Rate", "Amount now", "Amount to date" };
    static string[] Row(string name, IReadOnlyList<CertLine> l) { double full = l.Sum(x => x.Design), now = l.Sum(x => x.ToDate); return new[] { name, l[0].Unit, F(full), F(l.Sum(x => x.Previous)), F(l.Sum(x => x.This())), F(now), full > 1e-9 ? F(now / full * 100, "0.0") : "-", F(l[^1].Rate), F(l.Sum(x => x.Amount())), F(l.Sum(x => x.AmountToDate())) }; }
    public static List<string[]> CertTable(Certificate c) { var r = c.Lines.GroupBy(l => (l.Item, l.Unit)).Select(g => Row(g.Key.Item, g.ToList())).ToList(); r.Add(new[] { "Total", "", "", "", "", "", "", "", F(c.Lines.Sum(l => l.Amount())), F(c.Lines.Sum(l => l.AmountToDate())) }); return r; }
    public static List<string[]> CertRoads(Certificate c) => c.Lines.Select(l => Row(l.Item, new[] { l }).Prepend(l.Road).ToArray()).ToList();

    public static readonly (string Name, string Color)[] Layers = { ("QC-GOOD", "#4CC38A"), ("QC-OUT", "#FF5C5C"), ("QC-GRID", "#808080"), ("QC-TEXT", "#FFFFFF") };
    /// <summary>Differences in mm at the measured points, green or red.</summary>
    public static List<Entity> Marks(Inspection i, double h) => i.Judged().SelectMany(p => { var y = i.Good(p) ? "QC-GOOD" : "QC-OUT"; var c = new Pt(p.E, p.N); return new Entity[] { new CircleEnt(Vtx.Of(c), h * .3) { Layer = y }, new TextEnt(Vtx.Of(c + new Pt(h * .6, -h / 2)), h, 0, Mm(p.Dev())) { Layer = y } }; }).ToList();
    /// <summary>Strip of every item along the stations: green = accepted, red = rejected, empty = not inspected. The upper half of a row is the left side.</summary>
    public static List<Entity> Progress(string road, Alignment al, LayerLevels lev, double s0, double s1, IReadOnlyList<Inspection> checks, Pt at, double h, double every)
    {
        if (!(h > 0 && every > 0) || (s1 - s0) / every > 2000) throw new InvalidDataException("The text height or the station interval cannot be used."); var o = new List<Entity>(); double row = 3 * h; Pt Q(double s, double y) => at + new Pt(Math.Clamp(s, s0, s1) - s0, y); double W(string t) => TextEnt.Wide(t, null) * h; void T(Pt p, string t, double ang = 0, double z = 1) => o.Add(new TextEnt(Vtx.Of(p), h * z, ang, t) { Layer = "QC-TEXT" }); void L(Pt a, Pt b) => o.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b)) { Layer = "QC-GRID" });
        var items = lev.Items.AsEnumerable().Reverse().ToList(); void Box(double a, double b, double y, string layer) { a = Math.Max(a, s0); b = Math.Min(b, s1); if (b - a > 1e-6) o.Add(new HatchEnt(new[] { new[] { Q(a, y), Q(b, y), Q(b, y + row / 2), Q(a, y + row / 2) } }, 0, 0, false) { Layer = layer }); }
        for (int i = 0; i < items.Count; i++) { double y = i * row; double done = 0; foreach (var side in new[] { -1, 1 }) { double yy = side < 0 ? y + row / 2 : y; var good = Ranges(checks, road, items[i], side); var bad = Ranges(checks.Select(c => c with { Decision = c.Accepted() ? "Rejected" : "Accepted" }), road, items[i], side); foreach (var (a, b) in good) { Box(a, b, yy, "QC-GOOD"); done += Math.Max(0, Math.Min(b, s1) - Math.Max(a, s0)) / 2; } foreach (var (a, b) in bad) Box(a, b, yy, "QC-OUT"); } T(Q(s0, y) + new Pt(-W(items[i]) - h, h), items[i]); T(Q(s1, y) + new Pt(h, h), $"{F(done / (s1 - s0) * 100, "0.0")}%"); }
        double top = items.Count * row; for (int i = 0; i <= items.Count; i++) L(Q(s0, i * row), Q(s1, i * row)); void Col(double s) { L(Q(s, 0), Q(s, top)); var t = al.Sta(s); T(Q(s, 0) + new Pt(h / 2, -W(t) - h), t, Math.PI / 2); } Col(s0); foreach (var s in al.Ticks(every, s0, s1)) if (s - s0 > 1.6 * h && s1 - s > 1.6 * h) Col(s); Col(s1);
        T(Q(s0, top) + new Pt(0, 2.2 * h), $"PROGRESS - {road}", 0, 1.6); T(Q(s0, top) + new Pt(0, .7 * h), "Green: accepted.  Red: rejected.  Empty: not inspected.  Upper half of a row: left side."); return o;
    }
}
