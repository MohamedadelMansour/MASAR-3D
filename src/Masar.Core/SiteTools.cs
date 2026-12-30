using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>Design point against measured point. All differences are design - actual.</summary>
public sealed record Pair(string ThNo, Pt Th, double? ThZ, string AbNo, Pt Ab, double? AbZ, string Remark = "")
{
    public double DE => Th.X - Ab.X; public double DN => Th.Y - Ab.Y; public double? DZ => ThZ - AbZ; public double Dist => Th.Dist(Ab);
}

/// <summary>Site survey tools: points from drawing objects, as-built checks, level checks and tables. Metres throughout.</summary>
public static class SiteTools
{
    public const string Red = "#FF3B3B", Green = "#3DDC6B", Magenta = "#FF55FF", ProjLayer = "PROJ-PTS", TheoLayer = "SURV-THEO", BuiltLayer = "SURV-ASBUILT";
    static readonly string[] ResultLayers = { "COL-CMP", "COL-OFFSET", "MATCH-LABELS", "LVL-CHECK", "SIAC-LVLCMP", "SIAC-AREA-HATCH" };
    public static string Sgn(double v) { var s = Math.Abs(v).ToString("0.000", Geo.Inv); return (v < 0 && s != "0.000" ? "-" : "+") + s; }
    public static string F3(double v) => (Math.Abs(v) < 0.0005 ? 0 : v).ToString("0.000", Geo.Inv);
    public static double R3(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero) + 0.0;

    // ---- project helpers ----
    public static void Layer(Project p, string name, string color) { if (p.Layers.All(l => l.Name != name)) p.Layers.Add(new(name, color)); }
    static void Replace(Project p, string layer, string color, IEnumerable<Entity> made) { Layer(p, layer, color); p.Entities.RemoveAll(e => e.Layer == layer); p.Entities.AddRange(made.Select(e => e with { Layer = layer })); }
    static long Num(string id) => long.TryParse(id, out var n) ? n : long.MaxValue;
    /// <summary>Numbers first in numeric order, then other names.</summary>
    public static readonly Comparer<string> ById = Comparer<string>.Create((a, b) => { int c = Num(a).CompareTo(Num(b)); return c != 0 ? c : string.CompareOrdinal(a, b); });
    public static List<SurveyPoint> AddPoints(Project p, IEnumerable<Vtx> at, string layer, string color, string desc)
    {
        Layer(p, layer, color); long n = p.Points.Select(q => Num(q.Id)).Where(x => x != long.MaxValue).DefaultIfEmpty(0).Max();
        var r = at.Select(v => new SurveyPoint((++n).ToString(), v.Y, v.X, v.Z ?? 0, desc) { On = layer, NoZ = v.Z == null, NotGround = true }).ToList(); p.Points.AddRange(r); return r;
    }
    static Entity T(Pt at, string s, double h, string color, bool centre = false) => new TextEnt(Vtx.Of(centre ? at - new Pt(Labels.Width(s) * h / 2, h / 2) : at), h, 0, s) { Color = color };
    static Entity Ln(Pt a, Pt b, string color) => new LineEnt(Vtx.Of(a), Vtx.Of(b)) { Color = color };

    // ---- numbering and groups ----
    /// <summary>Consecutive numbers from start in the current order; numbers used by other points are skipped. Groups follow.</summary>
    public static (int Count, string First, string Last, bool Skipped) Renumber(Project p, IReadOnlyCollection<SurveyPoint> sel, long start)
    {
        var pick = sel.ToHashSet(); var at = Enumerable.Range(0, p.Points.Count).Where(i => pick.Contains(p.Points[i])).OrderBy(i => p.Points[i].Id, ById).ToList(); if (at.Count == 0) return (0, "", "", false);
        var used = p.Points.Where(q => !pick.Contains(q)).Select(q => q.Id).ToHashSet(); var map = new Dictionary<string, List<string>>(); long n = start; bool skip = false; string first = "", last = "";
        foreach (var i in at) { while (used.Contains(n.ToString())) { n++; skip = true; } var old = p.Points[i].Id; last = (n++).ToString(); if (first == "") first = last; if (!map.TryGetValue(old, out var l)) map[old] = l = new(); l.Add(last); p.Points[i] = p.Points[i] with { Id = last }; }
        for (int g = 0; g < p.Groups.Count; g++) p.Groups[g] = p.Groups[g] with { Ids = p.Groups[g].Ids.SelectMany(id => map.TryGetValue(id, out var l) ? used.Contains(id) ? l.Append(id) : l : new[] { id }.AsEnumerable()).Distinct().ToArray() };
        return (at.Count, first, last, skip);
    }
    public static int PutInGroup(Project p, string name, IEnumerable<string> ids, bool replace)
    {
        int i = p.Groups.FindIndex(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); var n = (i < 0 || replace ? ids : p.Groups[i].Ids.Concat(ids)).Distinct().OrderBy(x => x, ById).ToArray(); var made = i < 0 ? new PointGroup(name, n) : p.Groups[i] with { Ids = n, Rule = replace ? null : p.Groups[i].Rule }; if (i < 0) p.Groups.Insert(0, made); else p.Groups[i] = made; return n.Length;
    }

    // ---- matching ----
    /// <summary>Nearest pairs first, each point used once.</summary>
    public static List<(int A, int B)> PairUp(IReadOnlyList<Pt> a, IReadOnlyList<Pt> b, double max)
    {
        if (max <= 0) return new(); var cell = new Dictionary<(long, long), List<int>>(); (long, long) K(Pt p) => ((long)Math.Floor(p.X / max), (long)Math.Floor(p.Y / max)); for (int j = 0; j < b.Count; j++) { if (!cell.TryGetValue(K(b[j]), out var l)) cell[K(b[j])] = l = new(); l.Add(j); }
        var c = new List<(double D, int A, int B)>(); for (int i = 0; i < a.Count; i++) { var (x, y) = K(a[i]); for (long u = x - 1; u <= x + 1; u++) for (long v = y - 1; v <= y + 1; v++) if (cell.TryGetValue((u, v), out var l)) foreach (var j in l) if (a[i].Dist(b[j]) is var d && d <= max) c.Add((d, i, j)); }
        var ua = new HashSet<int>(); var ub = new HashSet<int>(); var r = new List<(int, int)>(); foreach (var (_, i, j) in c.OrderBy(x => x.D).ThenBy(x => x.A).ThenBy(x => x.B)) if (!ua.Contains(i) && !ub.Contains(j)) { ua.Add(i); ub.Add(j); r.Add((i, j)); }
        return r;
    }

    // ---- columns ----
    /// <summary>Column outline: corners, or a circle when R is above 0.</summary>
    public sealed record Outline(Pt[] V, Pt C, double R, double? Z)
    {
        public Pt Centre() => R > 0 ? C : new(V.Average(p => p.X), V.Average(p => p.Y));
        public bool Inside(Pt p) => R > 0 ? p.Dist(C) < R : Geo.Inside(p, V);
        /// <summary>Four quarter points stand for a circle.</summary>
        public Pt[] Corners(double turn) => R > 0 ? Enumerable.Range(0, 4).Select(i => C + Pt.Polar(turn + i * Math.PI / 2, R)).ToArray() : V;
    }
    public static bool IsOutline(Entity e) => OutlineOf(e) != null;
    public static Outline? OutlineOf(Entity e)
    {
        if (e is CircleEnt c) return new(Array.Empty<Pt>(), c.C.P(), c.R, c.C.Z); if (e is not PolyEnt p) return null; var v = p.Corners().Select(x => x.P()).ToList(); if (v.Count > 2 && v[0].Dist(v[^1]) < 1e-6) v.RemoveAt(v.Count - 1);
        return v.Count < 3 ? null : new(v.ToArray(), default, 0, p.V[0].Z);
    }
    sealed record Grid(Pt A, Pt B, string Label) { public double Dist(Pt p) => Math.Abs((B - A).Cross(p - A)) / A.Dist(B); public double Angle => (B - A).Angle(); }
    /// <summary>Column names: nearest grid crossing ("C33/CI"), else a text in or near the column.</summary>
    sealed class Names
    {
        readonly List<Grid> grids = new(); readonly List<(Pt P, string S)> texts = new();
        public Names(Project p)
        {
            bool G(Entity e) => e.Layer.Contains("GRID", StringComparison.OrdinalIgnoreCase); var all = p.Entities.OfType<TextEnt>().Where(t => !ResultLayers.Contains(t.Layer)).Select(t => (t, S: t.Text.Trim())).Where(x => x.S.Length > 0).ToList();
            var lab = all.Where(x => G(x.t) && x.S.Length <= 8).Select(x => (P: x.t.P.P(), x.S)).ToList();
            if (lab.Count > 0) foreach (var l in p.Entities.OfType<LineEnt>().Where(l => G(l) && !l.Layer.Contains("IDEN", StringComparison.OrdinalIgnoreCase)))
                { Pt a = l.A.P(), b = l.B.P(); if (a.Dist(b) <= 1) continue; var n = lab.Select(x => (D: Math.Min(a.Dist(x.P), b.Dist(x.P)), x.S)).MinBy(x => x.D); if (n.D < 5) grids.Add(new(a, b, n.S)); }
            if (grids.Count == 0) texts = all.Where(x => x.S.Length <= 15).Select(x => (x.t.P.P(), x.S)).ToList();
        }
        static string? Axis(Pt c, List<Grid> l)
        {
            if (l.Count == 0) return null; if (l[0].Dist(c) < 3 || l.Count == 1) return l[0].Label; var g = l[0]; Pt n = Pt.Polar(g.Angle + Math.PI / 2);
            if (n.Dot(g.A - c) * n.Dot(l[1].A - c) >= 0) return g.Label; var s = new[] { g.Label, l[1].Label }.OrderBy(x => x, StringComparer.Ordinal).ToArray(); return $"({s[0]}-{s[1]})";
        }
        string? Grid(Pt c)
        {
            var s = grids.OrderBy(g => g.Dist(c)).ToList(); if (s.Count == 0 || s[0].Dist(c) >= 3) return null; bool Par(Grid g) => Math.Abs(Math.Sin(g.Angle - s[0].Angle)) < .5;
            string? a = Axis(c, s.Where(Par).ToList()), b = Axis(c, s.Where(g => !Par(g)).ToList()); if (b == null) return a; return b.Any(char.IsDigit) && !a!.Any(char.IsDigit) ? $"{b}/{a}" : $"{a}/{b}";
        }
        public string Of(Pt c, Outline? o, double near, int k) => Grid(c) ?? (o != null ? texts.Where(t => o.Inside(t.P)) : texts.Where(t => t.P.Dist(c) < near).OrderBy(t => t.P.Dist(c))).Select(t => t.S).FirstOrDefault() ?? $"COL {k}";
    }

    public sealed record Column(string Name, Outline Shape, List<Pair> Corners, int Used, double DE, double DN, double Rot, double Max) { public bool Found => Used > 0; public Pt Centre => Shape.Centre(); }
    /// <summary>Least-squares circle centre; coordinates are taken relative to their mean so large E / N stay accurate.</summary>
    public static Pt? FitCircle(IReadOnlyList<Pt> p)
    {
        if (p.Count < 3) return null; var m = new Pt(p.Average(q => q.X), p.Average(q => q.Y)); double uu = 0, vv = 0, uv = 0, a = 0, b = 0;
        foreach (var q in p) { var d = q - m; var w = d.Dot(d); uu += d.X * d.X; vv += d.Y * d.Y; uv += d.X * d.Y; a += d.X * w / 2; b += d.Y * w / 2; }
        var det = uu * vv - uv * uv; return Math.Abs(det) <= 1e-12 * (uu * uu + vv * vv) ? null : m + new Pt((a * vv - b * uv) / det, (b * uu - a * uv) / det);
    }
    static (double DE, double DN, double Rot, double Max) Fit(List<(Pt D, Pt A)> m)
    {
        Pt d = new(m.Average(q => q.D.X), m.Average(q => q.D.Y)), a = new(m.Average(q => q.A.X), m.Average(q => q.A.Y)); double s = 0, c = 0; foreach (var q in m) { s += (q.D - d).Cross(q.A - a); c += (q.D - d).Dot(q.A - a); }
        return (d.X - a.X, d.Y - a.Y, m.Count > 1 && (s != 0 || c != 0) ? Math.Atan2(s, c) : 0, m.Max(q => q.D.Dist(q.A)));
    }
    public static string Rot(double r) { var s = (long)Math.Round(Math.Abs(r) * 180 / Math.PI * 3600); return $"{(r < 0 && s > 0 ? "-" : "+")}{s / 3600}°{s / 60 % 60:00}'{s % 60:00}\""; }

    /// <summary>As-built points: the picked points first, then every corner of the picked outlines.</summary>
    public static List<(string No, Pt P, double? Z)> AsBuilt(IEnumerable<SurveyPoint> pts, IEnumerable<Entity> ents)
    {
        var r = pts.Select(p => (p.Id, p.P(), p.Level())).ToList(); int k = 0; foreach (var e in ents.OfType<PointEnt>()) r.Add(($"P{++k}", e.P.P(), e.P.Z)); var pre = r.Count > 0 ? "V" : ""; int n = 0;
        foreach (var o in ents.Select(OutlineOf).OfType<Outline>()) foreach (var c in o.Corners(0)) r.Add(($"{pre}{++n}", c, o.Z)); return r;
    }
    public static List<Column> ColumnOffset(Project p, IEnumerable<Entity> theo, List<(string No, Pt P, double? Z)> ab, double max, double tol, double h)
    {
        var names = new Names(p); var outs = theo.Select(OutlineOf).OfType<Outline>().ToList(); var cr = outs.SelectMany((o, i) => o.V.Select(v => (v, i))).ToList(); var pairs = PairUp(cr.Select(c => c.v).ToList(), ab.Select(a => a.P).ToList(), max); var used = pairs.Select(q => q.B).ToHashSet(); var res = new List<Column>();
        for (int i = 0; i < outs.Count; i++)
        {
            var o = outs[i]; var name = names.Of(o.Centre(), o, 0, i + 1); List<Pair> cs; List<(Pt, Pt)> m;
            if (o.R > 0)
            {
                var near = Enumerable.Range(0, ab.Count).Where(j => !used.Contains(j) && ab[j].P.Dist(o.C) > 1e-9 && Math.Abs(ab[j].P.Dist(o.C) - o.R) <= max).ToList(); used.UnionWith(near); var fc = FitCircle(near.Select(j => ab[j].P).ToList());
                m = near.Select(j => (o.C, fc ?? ab[j].P - (ab[j].P - o.C) * (o.R / ab[j].P.Dist(o.C)))).ToList();
                cs = near.Select(j => new Pair(ab[j].No, o.C + (ab[j].P - o.C) * (o.R / ab[j].P.Dist(o.C)), null, ab[j].No, ab[j].P, ab[j].Z, name)).ToList();
            }
            else { cs = pairs.Where(q => cr[q.A].i == i).Select(q => new Pair(ab[q.B].No, cr[q.A].v, null, ab[q.B].No, ab[q.B].P, ab[q.B].Z, name)).ToList(); m = cs.Select(q => (q.Th, q.Ab)).ToList(); }
            cs = cs.OrderBy(q => q.AbNo, Tag).ToList(); var f = m.Count > 0 ? Fit(m) : default; res.Add(new(name, o, cs, m.Count, f.DE, f.DN, f.Rot, f.Max));
        }
        var made = new List<Entity>();
        foreach (var x in res)
        {
            var col = x.Found && x.Max > tol ? Red : Green; var c = x.Centre; foreach (var q in x.Corners) made.Add(Ln(q.Th, q.Ab, q.Dist > tol ? Red : Green));
            foreach (var v in x.Shape.V) if (x.Corners.All(q => q.Th.Dist(v) > 1e-6)) made.Add(new CircleEnt(Vtx.Of(v), h / 2) { Color = Magenta });
            made.Add(T(c + new Pt(0, 1.6 * h), x.Name, h, col, true)); if (!x.Found) { made.Add(T(c, "no points", .8 * h, Magenta, true)); continue; }
            made.Add(T(c, $"dE={Sgn(x.DE)} dN={Sgn(x.DN)}", .8 * h, col, true)); made.Add(T(c - new Pt(0, 1.4 * h), $"R={Rot(x.Rot)} max={F3(x.Max)}", .8 * h, col, true));
        }
        Replace(p, "COL-OFFSET", Green, made); return res.OrderBy(x => x.Found ? 0 : 1).ThenBy(x => x.Corners.Count > 0 ? x.Corners[0].AbNo : "", Tag).ToList();
    }
    /// <summary>V2 before V10, and plain numbers in numeric order.</summary>
    static readonly Comparer<string> Tag = Comparer<string>.Create((a, b) => { static (string, long, string) K(string s) { var m = Regex.Match(Geo.Digits(s), @"^(\D*)([0-9]{1,18})$"); return m.Success ? (m.Groups[1].Value, long.Parse(m.Groups[2].Value), s) : ("~", 0, s); } return K(a).CompareTo(K(b)); });

    static string Status(double d, double tol) => d > tol ? "OUT" : "OK";
    public static XSheet[] ColumnSheets(List<Column> res, double tol, bool summary)
    {
        var rows = new List<object?[]>();
        foreach (var x in res)
        {
            object?[] Row(int k, Pair q) => new object?[] { x.Name, $"C{k}", q.Th.X, q.Th.Y, No(q.AbNo), q.Ab.X, q.Ab.Y, q.DE, q.DN, q.Dist, Status(q.Dist, tol) };
            if (x.Shape.R > 0) rows.AddRange(x.Corners.Select((q, i) => Row(i + 1, q)));
            else rows.AddRange(x.Shape.V.Select((v, i) => x.Corners.FirstOrDefault(c => c.Th.Dist(v) < 1e-6) is { } q ? Row(i + 1, q) : new object?[] { x.Name, $"C{i + 1}", v.X, v.Y, null, null, null, null, null, null, "NO AS BUILT" }));
        }
        var a = XSheet.Table("Corners", new[] { "Column", "Corner", "THEORETICAL E", "THEORETICAL N", "AS BUILT No", "AS BUILT E", "AS BUILT N", "dE", "dN", "Deviation", $"Status (OUT > {F3(tol)})" }, rows, i => rows[i][9] is double d && d > tol); if (!summary) return new[] { a };
        var s = res.Select(x => x.Found ? new object?[] { x.Name, x.Used, x.Centre.X, x.Centre.Y, x.Centre.X - x.DE, x.Centre.Y - x.DN, x.DE, x.DN, new Pt(x.DE, x.DN).Len(), Rot(x.Rot), x.Max } : new object?[] { x.Name, 0, x.Centre.X, x.Centre.Y, null, null, null, null, null, null, "no as-built" }).ToList();
        return new[] { a, XSheet.Table("Column offset", new[] { "Column", "Corners", "Design E", "Design N", "Actual E", "Actual N", "dE", "dN", "Shift", "Rotation", $"Max corner dev (red > {F3(tol)})" }, s, i => s[i][10] is double d && d > tol) };
    }
    static object No(string s) => long.TryParse(s, out var n) && n.ToString() == s ? n : s;

    // ---- corner comparison (COLCMP) ----
    public sealed record CmpColumn(string Name, Pt Centre, List<(SurveyPoint Th, SurveyPoint? Ab)> Rows);
    public static (List<CmpColumn> Res, int NewTh, int NewAb) Compare(Project p, (List<Entity> E, List<SurveyPoint> P) theo, (List<Entity> E, List<SurveyPoint> P) built, double max, double tol, double size, double h)
    {
        var names = new Names(p);
        (List<SurveyPoint>, int) Cogo(IEnumerable<Vtx> at, string layer, string color, string desc)
        {
            var have = new Dictionary<(long, long), List<SurveyPoint>>(); (long, long) K(double e, double n) => ((long)Math.Floor(e * 100), (long)Math.Floor(n * 100)); void Reg(SurveyPoint q) { if (!have.TryGetValue(K(q.E, q.N), out var l)) have[K(q.E, q.N)] = l = new(); l.Add(q); }
            foreach (var q in p.Points) if (q.Layer() == layer) Reg(q); var r = new List<SurveyPoint>(); int made = 0; Layer(p, layer, color);
            long next = p.Points.Select(q => Num(q.Id)).Where(x => x != long.MaxValue).DefaultIfEmpty(0).Max();
            foreach (var v in at)
            {
                var (i, j) = K(v.X, v.Y); SurveyPoint? hit = null; for (long a = i - 1; a <= i + 1 && hit == null; a++) for (long b = j - 1; b <= j + 1 && hit == null; b++) if (have.TryGetValue((a, b), out var l)) foreach (var q in l) if (q.P().Dist(v.P()) < 1e-3) { hit = q; break; }
                if (hit is { } f) { r.Add(f); continue; } var n = new SurveyPoint((++next).ToString(), v.Y, v.X, v.Z ?? 0, desc) { On = layer, NoZ = v.Z == null, NotGround = true }; p.Points.Add(n); Reg(n); r.Add(n); made++;
            }
            return (r, made);
        }
        IEnumerable<Vtx> Loose(List<Entity> e) => e.OfType<PointEnt>().Select(x => x.P); static IEnumerable<Vtx> Cor(Outline o) => o.Corners(1.25 * Math.PI).Select(c => Vtx.Of(c, o.Z));
        var (lt, n1) = Cogo(Loose(theo.E), TheoLayer, "#FFFF00", "TH"); int nt = n1; var loose = theo.P.Concat(lt).Distinct().ToList(); var cols = new List<(Outline? O, List<SurveyPoint> P)>();
        foreach (var o in theo.E.Select(OutlineOf).OfType<Outline>()) { var (q, n) = Cogo(Cor(o), TheoLayer, "#FFFF00", "TH"); nt += n; cols.Add((o, q)); }
        if (loose.Count > 0) foreach (var g in Labels.Groups(loose, Enumerable.Range(0, loose.Count).ToList(), Math.Max(size, 1e-6)))
            {
                var c = new Pt(g.Average(i => loose[i].E), g.Average(i => loose[i].N)); cols.Add((null, g.Select(i => loose[i]).OrderBy(q => Geo.Norm((q.P() - c).Angle() - 1.25 * Math.PI + 1e-9)).ToList())); // anticlockwise from the south-west
            }
        var skip = theo.E.ToHashSet<Entity>(ReferenceEqualityComparer.Instance); var be = built.E.Where(e => !skip.Contains(e)).ToList(); var (ab, na) = Cogo(Loose(be).Concat(be.Select(OutlineOf).OfType<Outline>().SelectMany(Cor)), BuiltLayer, "#00FFFF", "AB"); ab = built.P.Concat(ab).Distinct().Except(loose).ToList();
        if (cols.Count == 0) throw new InvalidDataException("No THEORETICAL points or outlines were selected."); if (ab.Count == 0) throw new InvalidDataException("No AS BUILT points or outlines were selected, or they are the same objects as the THEORETICAL.");
        var flat = cols.SelectMany((c, i) => c.P.Select((q, k) => (q, i, k))).ToList(); var match = PairUp(flat.Select(f => f.q.P()).ToList(), ab.Select(a => a.P()).ToList(), max).ToDictionary(m => (flat[m.A].i, flat[m.A].k), m => ab[m.B]);
        var res = cols.Select((c, i) => { var m = new Pt(c.P.Average(q => q.E), c.P.Average(q => q.N)); return new CmpColumn(names.Of(m, c.O, size, i + 1), m, c.P.Select((q, k) => (q, match.TryGetValue((i, k), out var a) ? a : (SurveyPoint?)null)).ToList()); }).ToList();
        var ents = new List<Entity>();
        foreach (var x in res)
        {
            bool Out((SurveyPoint Th, SurveyPoint? Ab) r) => r.Ab is { } a && a.P().Dist(r.Th.P()) > tol; ents.Add(T(x.Centre + new Pt(0, 1.6 * h), x.Name, h, x.Rows.Any(Out) ? Red : Green, true));
            foreach (var r in x.Rows) ents.Add(r.Ab is { } a ? Ln(r.Th.P(), a.P(), Out(r) ? Red : Green) : new CircleEnt(Vtx.Of(r.Th.P()), h / 2) { Color = Magenta });
        }
        Replace(p, "COL-CMP", Green, ents); string? Min(CmpColumn c) => c.Rows.Where(r => r.Ab != null).Select(r => r.Ab!.Value.Id).OrderBy(s => s, ById).FirstOrDefault(); return (res.OrderBy(c => Min(c) == null).ThenBy(c => Min(c) ?? "", ById).ToList(), nt, na);
    }
    /// <summary>A design level of exactly 0 (a drawing polyline without a level) counts as unknown.</summary>
    static double? Lv(SurveyPoint q) => q.Level() is { } z && Math.Abs(z) > 1e-9 ? z : null;
    public static List<Pair> PairsOf(List<CmpColumn> res) => res.SelectMany(c => c.Rows.Where(r => r.Ab != null).Select(r => new Pair(r.Th.Id, r.Th.P(), Lv(r.Th), r.Ab!.Value.Id, r.Ab.Value.P(), Lv(r.Ab.Value), c.Name))).ToList();
    public static XSheet CompareSheet(List<CmpColumn> res, double tol)
    {
        var rows = res.SelectMany(c => c.Rows.Select((r, i) =>
        {
            var t = r.Th; if (r.Ab is not { } a) return new object?[] { c.Name, $"C{i + 1}", No(t.Id), t.E, t.N, Lv(t), null, null, null, null, null, null, null, null, "NO AS BUILT" }; var d = t.P().Dist(a.P());
            return new object?[] { c.Name, $"C{i + 1}", No(t.Id), t.E, t.N, Lv(t), No(a.Id), a.E, a.N, Lv(a), t.E - a.E, t.N - a.N, Lv(t) - Lv(a), d, Status(d, tol) };
        })).ToList();
        return XSheet.Table("Comparison", new[] { "Column", "Corner", "TH No", "THEORETICAL E", "THEORETICAL N", "TH Level", "AB No", "AS BUILT E", "AS BUILT N", "AB Level", "dE", "dN", "dZ", "Deviation", $"Status (OUT > {F3(tol)})" }, rows, i => rows[i][13] is double d && d > tol);
    }

    // ---- levels ----
    public sealed record LevelResult(List<Pair> Pairs, int Over, double Largest, double Mean, int Outside, int NoLevel);
    public static LevelResult LevelCheck(Project p, IEnumerable<SurveyPoint> pts, Func<Pt, double?> design, double tol, double h)
    {
        var made = new List<Entity>(); var pairs = new List<Pair>(); int outside = 0, none = 0;
        foreach (var q in pts)
        {
            var at = q.P() + new Pt(.6 * h, .6 * h); if (q.Level() is not { } z) { none++; made.Add(T(at, "?", h, Magenta)); continue; } if (design(q.P()) is not { } dz) { outside++; made.Add(T(at, "?", h, Magenta)); continue; }
            var d = dz - z; pairs.Add(new(q.Id, q.P(), dz, q.Id, q.P(), z)); made.Add(T(at, Sgn(d), h, Math.Abs(d) > tol ? Red : Green));
        }
        Replace(p, "LVL-CHECK", "#FFFFFF", made); return new(pairs.OrderBy(q => q.AbNo, ById).ToList(), pairs.Count(q => Math.Abs(q.DZ!.Value) > tol), pairs.Select(q => Math.Abs(q.DZ!.Value)).DefaultIfEmpty(0).Max(), pairs.Count == 0 ? 0 : pairs.Average(q => q.DZ!.Value), outside, none);
    }
    /// <summary>Deviation labels at the as-built points. Mode: Total, Components, Level or All.</summary>
    public static int LabelPairs(Project p, IEnumerable<Pair> pairs, string mode, double tol, double h)
    {
        var made = new List<Entity>(); int over = 0;
        foreach (var q in pairs)
        {
            string en = $"ΔE={Sgn(q.DE)}  ΔN={Sgn(q.DN)}", z = q.DZ is { } dz ? $"ΔZ={Sgn(dz)}" : "ΔZ=?"; bool be = Math.Max(Math.Abs(q.DE), Math.Abs(q.DN)) > tol, bz = q.DZ is { } v && Math.Abs(v) > tol;
            var (l, bad) = mode switch { "Total" => (new[] { "Δ=" + F3(q.Dist) }, q.Dist > tol), "Components" => (new[] { en }, be), "Level" => (new[] { z }, bz), _ => (new[] { en, z }, be || bz) };
            if (bad) over++; for (int i = 0; i < l.Length; i++) made.Add(T(q.Ab + new Pt(.6 * h, .6 * h - i * 1.5 * h), l[i], h, bad ? Red : Green));
        }
        Replace(p, "MATCH-LABELS", "#FFFFFF", made); return over;
    }

    public sealed record LevelRow(string Id, double E, double N, double? Prev, double? Design, double? Actual);
    /// <summary>Levels comparison tables drawn as lines and texts; thickness = actual - previous. Returns the number of tables.</summary>
    public static int LevelTables(Project p, List<LevelRow> rows, string title, string sub, int perTable, double h, Pt at, double angle)
    {
        const string L = "SIAC-LVLCMP"; var col = new (string[] T, double W)[] { (new[] { "PO#" }, 7), (new[] { "E" }, 12), (new[] { "N" }, 13), (new[] { "PREVIOUS", "LEVEL" }, 10), (new[] { "DESIGN", "LEVEL" }, 10), (new[] { "ACTUAL", "LEVEL" }, 10), (new[] { "THICKNESS" }, 11), (new[] { "REMARK" }, 14) };
        var parts = perTable > 0 ? rows.Chunk(perTable).ToList() : new() { rows.ToArray() }; var made = new List<Entity>(); double x0 = at.X, w = col.Sum(c => c.W) * h; string V(double? v) => v is { } z ? F3(z) : "-";
        for (int k = 0; k < parts.Count; k++)
        {
            double y = at.Y; void Hl(double yy) => made.Add(new LineEnt(new(x0, yy), new(x0 + w, yy))); void C(double x, double yy, string s, double hh) { if (s.Length > 0) made.Add(new TextEnt(Vtx.Of(new Pt(x - Labels.Width(s) * hh * .46, yy - hh / 2)), hh, 0, s)); }
            Hl(y); C(x0 + w / 2, y - 1.5 * h, title + (parts.Count > 1 ? $" ({k + 1}/{parts.Count})" : ""), 1.4 * h); C(x0 + w / 2, y - 3.3 * h, sub, .75 * h); y -= 4.2 * h; double head = y; Hl(y); double x = x0;
            foreach (var (t, cw) in col) { for (int i = 0; i < t.Length; i++) C(x + cw * h / 2, y - 1.6 * h + (t.Length == 1 ? 0 : (.7 - 1.4 * i) * h), t[i], h); x += cw * h; } y -= 3.2 * h; Hl(y);
            foreach (var r in parts[k]) { var v = new[] { r.Id, F3(r.E), F3(r.N), V(r.Prev), V(r.Design), V(r.Actual), V(r.Actual - r.Prev) }; x = x0; for (int i = 0; i < v.Length; i++) { C(x + col[i].W * h / 2, y - .9 * h, v[i], h); x += col[i].W * h; } y -= 1.8 * h; Hl(y); }
            x = x0; for (int i = 0; i <= col.Length; i++) { made.Add(new LineEnt(new(x, i == 0 || i == col.Length ? at.Y : head), new(x, y))); if (i < col.Length) x += col[i].W * h; } x0 += w + 3 * h;
        }
        Layer(p, L, "#FFFFFF"); p.Entities.AddRange(made.Select(e => (angle == 0 ? e : e.Apply(Xf.Rotate(at, angle))) with { Layer = L })); return parts.Count;
    }

    // ---- areas ----
    public sealed record AreaResult(double Area, int Used, int Inside, bool Crossing, HatchEnt Hatch);
    public static bool IsClosed(Entity e) => e is CircleEnt || e is PolyEnt p && p.V.Length > 2 && (p.Closed || p.V[0].P().Dist(p.V[^1].P()) < 1e-6);
    /// <summary>Net area of closed shapes: one inside another is a hole, inside a hole is filled again.</summary>
    public static AreaResult NetArea(IEnumerable<Entity> ents, double gap, bool cross)
    {
        var s = ents.Where(IsClosed).Select(e => { var p = e.Path(5e-4).ToList(); if (p[0].Dist(p[^1]) < 1e-6) p.RemoveAt(p.Count - 1); return (E: e, P: p.ToArray(), A: e is CircleEnt c ? Math.PI * c.R * c.R : Geo.Area(p)); }).Where(x => x.A > 0).OrderByDescending(x => x.A).ToList();
        if (s.Count == 0) throw new InvalidDataException("No closed polylines or circles were selected."); double sum = 0; int nin = 0;
        for (int i = 0; i < s.Count; i++) { var t = s[i].P; var q = t[0] + (t[1] - t[0]) * .37; int d = 0; for (int j = 0; j < i; j++) if (s[j].A > s[i].A && Geo.Inside(q, s[j].P)) d++; if (d > 0) nin++; sum += d % 2 == 0 ? s[i].A : -s[i].A; }
        return new(sum, s.Count, nin, Curves.Intersections(s.Select(x => x.E)).Count > 0, new(s.Select(x => x.P).ToArray(), gap, Math.PI / 4, cross));
    }

    // ---- multiple offset ----
    /// <summary>Offsets one object. Side: Pick (towards the point), Both, Out or In (closed objects only). Empty = not possible.</summary>
    public static List<Entity> Offset(Entity e, double d, string side, Pt pick)
    {
        if (e is PolyEnt q) { if (q.V.Select(v => v.Z).Distinct().Count() > 1) return new(); if (!q.Closed && q.V.Length > 3 && q.V[0].P().Dist(q.V[^1].P()) < 1e-6) e = q with { Closed = true, V = q.V[..^1] }; }
        if (e is not (LineEnt or PolyEnt or CircleEnt or ArcEnt)) return new(); bool closed = IsClosed(e); if (side is "Out" or "In" && !closed) return new();
        if (side == "Pick") { if (e.DistTo(pick) < 1e-9) return new(); return e.Offset(d, pick) is { } n ? new() { n } : new(); }
        // two trial points just beside the longest piece, one on each side
        var c = Curves.Of(e).MaxBy(x => x.Len()); if (c.Len() == 0) return new(); var m = c.At(c.Len() / 2).P(); var t = c.R == 0 ? c.B - c.A : m - c.C; var nrm = (c.R == 0 ? new Pt(-t.Y, t.X) : t) * (1 / t.Len()); var eps = Math.Min(c.Len() * 1e-3, 1e-3);
        var r = new[] { m + nrm * eps, m - nrm * eps }; var path = closed ? e.Path(1e-4) : null; if (side == "Out") r = r.Where(p => !Geo.Inside(p, path!)).ToArray(); else if (side == "In") r = r.Where(p => Geo.Inside(p, path!)).ToArray();
        return r.Select(p => e.Offset(d, p)).OfType<Entity>().ToList();
    }

    // ---- projected points ----
    /// <summary>For every object, the nearest points (at most each, each used once) projected at right angles onto it.</summary>
    public static List<SurveyPoint> ProjectOnto(Project p, IReadOnlyList<Entity> ents, IReadOnlyList<SurveyPoint> pts, int each, double max)
    {
        var c = new List<(double D, int E, int P, Vtx F, double O)>(); for (int i = 0; i < ents.Count; i++) for (int j = 0; j < pts.Count; j++) if (Curves.Project(ents[i], pts[j].P()) is { } f && Math.Abs(f.Offset) <= max) c.Add((Math.Abs(f.Offset), i, j, f.Foot, f.Offset));
        var count = new int[ents.Count]; var used = new HashSet<int>(); var ok = new List<(int E, int P, Vtx F, double O)>(); foreach (var x in c.OrderBy(x => x.D)) if (count[x.E] < each && used.Add(x.P)) { count[x.E]++; ok.Add((x.E, x.P, x.F, x.O)); }
        ok = ok.OrderBy(x => x.E).ThenBy(x => pts[x.P].Id, ById).ToList(); int at = p.Points.Count; var made = AddPoints(p, ok.Select(x => x.F.Z == null ? x.F with { Z = pts[x.P].Level() } : x.F), ProjLayer, "#FF9A4D", "PROJ");
        for (int i = 0; i < made.Count; i++) { var s = pts[ok[i].P]; p.Points[at + i] = made[i] = made[i] with { Src = new(s.Id, s.E, s.N, s.Level(), ok[i].O) }; } return made;
    }
    /// <summary>Original against projected points; without a stored link the nearest other point is used and the side is "?".</summary>
    public static (XSheet Sheet, int Over, int Guessed) ProjectionSheet(Project p, IEnumerable<SurveyPoint> sel, double limit)
    {
        var src = p.Points.Where(q => q.Layer() != ProjLayer).ToList(); int guess = 0; var rows = sel.OrderBy(q => q.Id, ById).Select(q =>
        {
            var s = q.Src; var side = s == null ? "?" : s.Offset < 0 ? "R" : "L"; if (s == null && src.Where(x => x != q).Select(x => (SurveyPoint?)x).MinBy(x => x!.Value.P().Dist(q.P())) is { } n) { s = new(n.Id, n.E, n.N, n.Level(), 0); guess++; }
            object? R(double? v) => v is { } d ? R3(d) : null; return s == null ? new object?[] { No(q.Id), q.Desc, R(q.E), R(q.N), R(q.Level()), null, null, null, null, null, null, null, null, "no original" }
                : new object?[] { No(q.Id), q.Desc, R(q.E), R(q.N), R(q.Level()), No(s.Id), R(s.E), R(s.N), R(s.Z), R(s.E - q.E), R(s.N - q.N), R(s.Z - q.Level()), R(q.P().Dist(new(s.E, s.N))), side };
        }).ToList();
        bool Bad(int i) => rows[i][12] is double d && d > limit; return (XSheet.Table("PPROJ differences", new[] { "Point No", "Description", "COGO E", "COGO N", "COGO Z", "Original No", "Original E", "Original N", "Original Z", "dE", "dN", "dZ", $"Offset (plan) - red > {F3(limit)}", "Side" }, rows, Bad), Enumerable.Range(0, rows.Count).Count(Bad), guess);
    }

    // ---- point export ----
    public static readonly string[] TextFormats = { "PENZD", "PNEZD", "PENZ", "ENZ" };
    public static string PointText(IEnumerable<SurveyPoint> pts, string format, string sep, int dec = 3)
    {
        string D(double x) => x.ToString("F" + dec, Geo.Inv);
        string Q(string s) => sep == "," && s.IndexOfAny(new[] { ',', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s.Replace("\t", " ").Replace("\n", " ");
        return string.Concat(pts.OrderBy(p => p.Id, ById).Select(p => string.Join(sep, format.Select(c => c switch { 'P' => Q(p.Id), 'E' => D(p.E), 'N' => D(p.N), 'Z' => p.Level() is { } z ? D(z) : sep == " " ? D(0) : "", _ => Q(p.Desc) })).TrimEnd(' ', '\t') + "\r\n"));
    }
    /// <summary>A4 survey report: information block, table and signature block.</summary>
    public static XSheet Report(IReadOnlyList<SurveyPoint> pts, string project, string drawing, string coordSys, string date)
    {
        var s = new XSheet("Survey Report") { HeaderRow = 6 }; XStyle lab = new(true, Border: true), val = new(Border: true, Align: "left"), head = new(true, 10, 1, "center", true, false, true), mid = new(Align: "center", Border: true), num = new(Align: "center", Border: true, Num: true);
        s.Merge(1, 1, 1, 6, "SURVEY REPORT", new(true, 16, 0, "center")); s.Heights[1] = 28; var info = new (string, object, string, object)[] { ("Project:", project, "Date:", date), ("Drawing:", drawing, "No. of points:", pts.Count), ("Coord. Sys.:", coordSys, "Units:", "m") };
        for (int i = 0; i < 3; i++) { s.Set(i + 2, 1, info[i].Item1, lab); s.Merge(i + 2, 2, i + 2, 4, info[i].Item2, val); s.Set(i + 2, 5, info[i].Item3, lab); s.Set(i + 2, 6, info[i].Item4, val); }
        var h = new[] { "S.N", "Point No", "Easting (E)", "Northing (N)", "Elevation (Z)", "Description" }; for (int c = 0; c < 6; c++) s.Set(6, c + 1, h[c], head); int r = 7, n = 1;
        foreach (var p in pts.OrderBy(q => q.Id, ById)) { s.Set(r, 1, n++, mid); s.Set(r, 2, No(p.Id), mid); s.Set(r, 3, R3(p.E), num); s.Set(r, 4, R3(p.N), num); s.Set(r, 5, p.Level() is { } z ? R3(z) : null, num); s.Set(r++, 6, p.Desc, val); }
        r += 2; for (int k = 0; k < 3; k++) { s.Merge(r, 2 * k + 1, r, 2 * k + 2, new[] { "Prepared by", "Checked by", "Approved by" }[k], new(true, 10, 1, "left", true)); for (int i = 1; i < 4; i++) { s.Merge(r + i, 2 * k + 1, r + i, 2 * k + 2, new[] { "Name:", "Signature:", "Date:" }[i - 1], new(Align: "left", Border: true, Top: true)); s.Heights[r + i] = 22; } }
        foreach (var (c, w) in new[] { (1, 12.0), (2, 12), (3, 15), (4, 15), (5, 14), (6, 28) }) s.Widths[c] = w; return s;
    }
}
