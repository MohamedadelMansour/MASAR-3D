namespace Masar.Core;

public static class Export
{
    /// <summary>Full plan DXF: drawing, points, triangles, contours and road geometry.</summary>
    public static string Plan(Project p, Surface? s, IEnumerable<(Road R, Corridor? C)> roads, bool faces, IEnumerable<(string Layer, IReadOnlyList<Pt3> V)>? more = null)
    {
        var w = new DxfWriter(); foreach (var l in p.Layers) w.Layer(l.Name, l.Color); Plan(w, p, s, roads, faces, more); return w.Finish();
    }
    /// <summary>Outline around a label, closed.</summary>
    public static Pt[] Framed(Labels.OBox b, double h) { double g = .4 * h; Pt u = Pt.Polar(b.Angle), v = new(-u.Y, u.X); var c = new Labels.OBox(b.O - (u + v) * g, b.Angle, b.W + 2 * g, b.H + 2 * g).Corners(); return c.Append(c[0]).ToArray(); }
    /// <summary>Texts along a road, in mm on paper: the same on the screen, on sheets and in DWG.</summary>
    public const double StationMm = 2.5, CurveMm = 2, LeaderMm = 7, TickMm = 1.5;
    /// <summary>Metres between station labels: 100, or more where they would be closer than 20 mm on paper.</summary>
    public static double StationStep(double scale) { double st = 100; if (!double.IsFinite(scale)) return st; while (st * 1000 < 20 * scale && st < 1e12) st = Wider(st); return st; }
    public static double Wider(double st) => st * (st.ToString(Geo.Inv)[0] == '2' ? 2.5 : 2);
    /// <summary>The same plan into any writer; the drawing's own layers are up to the caller.</summary>
    public static void Plan(IPlanWriter w, Project p, Surface? s, IEnumerable<(Road R, Corridor? C)> roads, bool faces, IEnumerable<(string Layer, IReadOnlyList<Pt3> V)>? more = null, double cross = 0)
    {
        w.Layer("C-POINTS", "#00FF00"); w.Layer("C-POINT-LABELS", "#808080"); w.Layer("C-POINT-SIGNS", "#00FF00"); w.Layer("C-TIN", "#808080"); w.Layer("C-CONTOUR-MINOR", "#C0C0C0"); w.Layer("C-CONTOUR-MAJOR", "#FFFF00"); w.Layer("C-ALIGNMENT", "#FF0000"); w.Layer("C-ALIGNMENT-OFFSET", "#FFB454"); w.Layer("C-ALIGNMENT-POINTS", "#FFFFFF"); w.Layer("C-STATIONS", "#FFFFFF"); w.Layer("C-CORRIDOR", "#00FFFF"); w.Layer("C-SAMPLE", "#C58BFF");
        foreach (var e in p.Entities) w.Add(e); void Say(string kind, string layer, Pt at, double h, double ang, string t) { if (TextLooks.Of(p, kind).Font is { } f) w.Add(new TextEnt(Vtx.Of(at), h, ang, t) { Layer = layer, Font = f }); else w.Text(layer, at, h, ang, t); }
        // a text that is turned round to be read ends at its place instead of beginning there, so that it does not run back over the line
        void Away(string kind, string layer, Pt at, double h, double dir, string t) { double a = Upright(dir); if (Math.Cos(a - dir) < 0) at -= Pt.Polar(a) * (TextEnt.Wide(t, TextLooks.Of(p, kind).Font) * h); Say(kind, layer, at, h, a, t); }
        PointLabelStyle? sSta = LabelKinds.Of(p, LabelKinds.Station), sCur = LabelKinds.Of(p, LabelKinds.Curve), sPi = LabelKinds.Of(p, LabelKinds.Pi), sSam = LabelKinds.Of(p, LabelKinds.Sample), sRoad = LabelKinds.Of(p, LabelKinds.Road), sCon = LabelKinds.Of(p, LabelKinds.Contour);
        void Styled(PointLabelStyle st, string layer, Pt at, double dir, Func<string, object?> get) { if (LabelKinds.Put(st, at, dir, p.Mm(1), get) is { } l) foreach (var e in l.Items()) w.Add(e with { Layer = layer }); }
        var own = PointLook.Owners(p); double mm = p.Mm(1); foreach (var q in p.Points)
        {
            own.TryGetValue(q.Id, out var g); w.Survey(q.On ?? "C-POINTS", q); w.LabelOf(q.Id); var st = PointLook.Point(p, g); double size = st.By == SizeBy.Model ? st.Size : st.By == SizeBy.Screen ? st.Size * .3 * mm : st.Size * mm; var by = g?.Color ?? (q.On == null ? null : p.Layers.FirstOrDefault(l => l.Name == q.On)?.Color); void Draw(string layer, string? ink, IReadOnlyList<Pt> v) { if (v.Count == 2) w.Add(new LineEnt(Vtx.Of(v[0]), Vtx.Of(v[1])) { Layer = layer, Color = ink }); else if (v.Count > 2) { bool shut = v.Count > 3 && v[0].Dist(v[^1]) < 1e-9; w.Add(new PolyEnt((shut ? v.SkipLast(1) : v).Select(q => Vtx.Of(q)).ToArray(), shut) { Layer = layer, Color = ink }); } }
            // one object for a sign: with many points the number of objects decides how long saving takes
            var shape = PointLook.Shape(st); if (shape.Count > 1 && shape[0] is { Closed: false, P: { Length: 2 } a0 } && shape[1] is { Closed: false, P: { Length: 2 } b0 }) { shape.RemoveAt(0); shape[0] = (new[] { a0[0], a0[1], (a0[0] + a0[1]) * .5, b0[0], b0[1] }, false, false); }
            foreach (var (v, shut, _) in shape) { var l = v.Select(a => q.P() + a * (size / 2)).ToList(); if (shut) l.Add(l[0]); Draw("C-POINT-SIGNS", st.Color ?? by, l); } if (PointLook.Symbol(p, st, q.P(), size) is { } b) foreach (var e in new Entity[] { b }.Flat()) if (e is not (TextEnt or HatchEnt or ImageEnt)) Draw("C-POINT-SIGNS", st.Color ?? by, e.Path(size / 100));
            var ls = PointLook.Label(p, g); if (PointLook.Label(ls, q, mm, PointLook.Size(st, mm)) is { } lb) { var at = PointLook.Box(q, lb); var ink = ls.Color ?? by; foreach (var (t, own_) in PointLook.Texts(lb, at, ls.Font)) w.Add(t with { Layer = "C-POINT-LABELS", Color = own_ ?? ink }); foreach (var (r0, r1, cl) in PointLook.Rules(lb, at)) Draw("C-POINT-LABELS", cl ?? ink, new[] { r0, r1 }); if (ls.Leader && q.Label != null && Labels.Leader(q.P(), at, lb.Base) is { } f) Draw("C-POINT-LABELS", ink, new[] { q.P(), f }); if (ls.Frame) Draw("C-POINT-LABELS", ink, Framed(at, lb.Base)); } w.LabelOf(null);
        }
        if (s != null)
        {
            if (faces) for (int i = 0; i < s.T.Length; i += 3) w.Face("C-TIN", s.V[s.T[i]], s.V[s.T[i + 1]], s.V[s.T[i + 2]]);
            foreach (var c in s.Contours(p.Minor))
            {
                bool mj = IsMajor(c.Z, p.Major); var l = mj ? "C-CONTOUR-MAJOR" : "C-CONTOUR-MINOR"; var path = c.Closed && c.Path.Count > 1 && c.Path[0].Dist(c.Path[^1]) < 1e-6 ? c.Path.SkipLast(1) : c.Path;
                w.Poly(l, path.Select(q => new Pt3(q.X, q.Y, c.Z)), c.Closed, false);
                if (mj && c.Path.Count > 3 && p.ContourMm > 0) { int m = c.Path.Count / 2; if (sCon != null) Styled(sCon, l, c.Path[m], Upright((c.Path[m] - c.Path[m - 1]).Angle()), LabelKinds.OfSpot(c.Path[m], c.Z)); else Say(TextLooks.Contours, l, c.Path[m], p.Mm(p.ContourMm), Upright((c.Path[m] - c.Path[m - 1]).Angle()), c.Z.ToString("0.##", Geo.Inv)); }
            }
        }
        if (p.Networks.Count > 0) { var nets = TextLooks.Of(p, TextLooks.Networks); foreach (var (n, h) in Drainage.Layers) w.Layer(n, h); foreach (var n in p.Networks) foreach (var e in TextLooks.Wear(nets.Font, () => Drainage.Draw(n, nets.Mm is { } h ? p.Mm(h) : 1.5, true, x => LabelKinds.Of(p, x), mm))) w.Add(e); }
        if (more != null) { w.Layer("C-INTERSECTION", "#5CE1E6"); foreach (var (l, v) in more) if (v.Count > 1) w.Poly(l, v, false, true); }
        foreach (var (r, c) in roads)
        {
            var a = Alignment.Of(r); if (a.Elems.Count == 0) continue; var pr = new Profile(r.Pvis);
            foreach (var e in a.Elems)
                if (e.Kind == ElemKind.Line) w.Add(new LineEnt(Vtx.Of(e.At(0)), Vtx.Of(e.At(e.L))) { Layer = "C-ALIGNMENT" });
                else if (e.Kind == ElemKind.Arc) { var o = e.P0 + Pt.Polar(e.H0 + Math.PI / 2, 1 / e.K0); var from = e.K0 > 0 ? e.At(0) : e.At(e.L); w.Add(new ArcEnt(Vtx.Of(o), 1 / Math.Abs(e.K0), (from - o).Angle(), e.L * Math.Abs(e.K0)) { Layer = "C-ALIGNMENT" }); }
                else w.Poly("C-ALIGNMENT", Enumerable.Range(0, 33).Select(i => e.At(e.L * i / 32)).Select(q => new Pt3(q.X, q.Y, 0)), false, false);
            foreach (var st in a.Ticks(StationStep(p.Scale), a.Start - 1e-6, a.End + 1e-6)) { var (q, h, _) = a.At(st); w.Line("C-STATIONS", T3(a.At(st, -TickMm * mm)), T3(a.At(st, TickMm * mm))); if (sSta != null) Styled(sSta, "C-STATIONS", a.At(st, (TickMm + 1.5) * mm), h - Math.PI / 2, LabelKinds.OfStation(r, a, st, "", s == null ? null : x => s.ElevationAt(x), pr.ZAt)); else Away(TextLooks.Stations, "C-STATIONS", a.At(st, (TickMm + 1) * mm), TextLooks.Mm(p, TextLooks.Stations) * mm, h - Math.PI / 2, a.Sta(st)); }
            foreach (var l in r.Offsets) if (Route.OffsetPath(a, l) is { Count: > 1 } op) w.Poly("C-ALIGNMENT-OFFSET", op.Select(q => new Pt3(q.X, q.Y, 0)), false, false);
            foreach (var (gs, code) in Route.Points(a)) { var (_, h, _) = a.At(gs); w.Line("C-ALIGNMENT-POINTS", T3(a.At(gs, 0)), T3(a.At(gs, -LeaderMm * mm))); if (sCur != null) Styled(sCur, "C-ALIGNMENT-POINTS", a.At(gs, -(LeaderMm + 1) * mm), h + Math.PI / 2, LabelKinds.OfStation(r, a, gs, code)); else Away(TextLooks.Curves, "C-ALIGNMENT-POINTS", a.At(gs, -(LeaderMm + 1) * mm), TextLooks.Mm(p, TextLooks.Curves) * mm, h + Math.PI / 2, $"{code} {a.Sta(gs)}"); }
            if (sPi != null) foreach (var b in a.Bends) { var (q, d) = LabelKinds.AtBend(a, b, mm); Styled(sPi, "C-ALIGNMENT-POINTS", q, d, LabelKinds.OfBend(r, b)); } if (sRoad != null) Styled(sRoad, "C-ALIGNMENT", a.At(a.Start).P, 0, LabelKinds.OfRoad(r, a));
            if (c == null) continue;
            if (r.Samples is { } sl) foreach (var x in c.Sections.Where(x => x.Sample)) { w.Line("C-SAMPLE", T3(a.At(x.S, -sl.Left)), T3(a.At(x.S, sl.Right))); if (sSam != null) Styled(sSam, "C-SAMPLE", a.At(x.S, sl.Right + 2 * mm), a.At(x.S).H - Math.PI / 2, f => f == "name" ? x.Label : LabelKinds.OfStation(r, a, x.S)(f)); else Away(TextLooks.Samples, "C-SAMPLE", a.At(x.S, sl.Right + 2 * mm), TextLooks.Mm(p, TextLooks.Samples) * mm, a.At(x.S).H - Math.PI / 2, x.Label); }
            foreach (var x in Crossing(c, cross)) w.Poly("C-CORRIDOR", x.TopWorld, false, true);
            foreach (var l in FeatureLines(c)) w.Poly("C-CORRIDOR", cross > 0 ? Straightened(l, 1e-4) : l, false, true);
        }
    }
    static Pt3 T3(Pt p) => new(p.X, p.Y, 0);
    static double Upright(double a) { a = Geo.Wrap(a); return a > Math.PI / 2 + 0.01 || a <= -Math.PI / 2 + 0.01 ? a + Math.PI : a; }
    public static bool IsMajor(double z, double major) => major > 0 && Math.Abs(z / major - Math.Round(z / major)) < 1e-6;

    /// <summary>The sections drawn as lines across the corridor: all of them for 0, otherwise one every so many metres, with those of sample lines and both ends of each unbroken stretch.</summary>
    public static IEnumerable<XSection> Crossing(Corridor c, double every)
    {
        if (every <= 0) return c.Sections; var l = c.Sections; var r = new List<XSection>(); double last = double.MinValue;
        for (int i = 0; i < l.Count; i++) if (i == 0 || i == l.Count - 1 || l[i - 1].Run != l[i].Run || l[i + 1].Run != l[i].Run || l[i].Sample || l[i].S - last >= every - .01) { r.Add(l[i]); last = l[i].S; } return r;
    }
    /// <summary>The line without the points that lie on the straight between their neighbours, within the tolerance in plan and level.</summary>
    public static List<Pt3> Straightened(List<Pt3> l, double tol)
    {
        if (l.Count < 3) return l; var r = new List<Pt3> { l[0] }; int a = 0;
        bool Fits(int b)
        {
            Pt3 p = l[a], q = l[b]; double x = q.X - p.X, y = q.Y - p.Y, z = q.Z - p.Z, n = x * x + y * y + z * z; if (n < 1e-12) return false; double was = 0;
            for (int i = a + 1; i < b; i++) { double u = l[i].X - p.X, v = l[i].Y - p.Y, h = l[i].Z - p.Z, t = (u * x + v * y + h * z) / n, d = u - t * x, e = v - t * y, f = h - t * z; if (t < was || t > 1 || d * d + e * e + f * f > tol * tol) return false; was = t; } return true;
        }
        for (int b = 2; b < l.Count; b++) if (b - a > 200 || !Fits(b)) { a = b - 1; r.Add(l[a]); } r.Add(l[^1]); return r;
    }
    /// <summary>All lines along the corridor, broken where sections are incomplete.</summary>
    public static IEnumerable<List<Pt3>> FeatureLines(Corridor c) => c.Lines().Select(l => l.P.Select(q => q.P).ToList());

    /// <summary>Profile sheet plus cross-section grid, true horizontal scale, exaggerated vertical on the profile.</summary>
    public static string Sheets(Road r, Surface? eg, Corridor? c, double ve = 10)
    {
        var w = new DxfWriter(); w.Layer("P-GRID", "#808080"); w.Layer("P-GROUND", "#00FF00"); w.Layer("P-DESIGN", "#FF0000"); w.Layer("P-TEXT", "#FFFFFF"); foreach (var (n, k) in SectionSheet.Layers) w.Layer(n, k);
        var a = Alignment.Of(r); var pr = new Profile(r.Pvis); var ge = eg == null ? new() : GroundProfile(a, eg);
        foreach (var e in ProfileSheet.Draw(r.Name, a, pr, eg == null ? Array.Empty<ProfileSheet.Line>() : new[] { new ProfileSheet.Line("Ground", null, ge) }, r.Marks, new(0, 0), new(ve))) w.Add(e);
        if (c != null)
        {
            var u = new SectionSheet.Setup(); var x = c.Counted(); double hi = 0; var e = SectionSheet.Many(x, new(0, 0), u, 6); foreach (var q in e) hi = Math.Max(hi, q.Bounds().Y1); e = SectionSheet.Many(x, new(0, -120 - hi), u, 6); foreach (var q in e) w.Add(q);
        }
        return w.Finish();
    }
    /// <summary>Ground levels along the alignment; NaN marks places outside the surface.</summary>
    public static List<(double S, double Z)> GroundProfile(Alignment a, Surface eg)
    {
        var r = new List<(double, double)>();
        foreach (var e in a.Elems)
        {
            // chords on curves are short enough (2 m) to stay within a centimetre of the arc on road radii
            int n = e.Kind == ElemKind.Line ? 1 : Math.Max(1, (int)Math.Ceiling(e.L / 2));
            for (int i = 0; i < n; i++)
            {
                double d0 = e.L * i / n, d1 = e.L * (i + 1) / n, end = double.NaN; Pt p = e.At(d0), q = e.At(d1); double k = (d1 - d0) / p.Dist(q);
                var sec = eg.Section(p, q); if (sec.Count == 0) { r.Add((e.S0 + d0, double.NaN)); continue; }
                if (sec[0].X0 > 1e-3) r.Add((e.S0 + d0, double.NaN));
                foreach (var g in sec) { if (g.X0 > end + 1e-3) r.Add((e.S0 + d0 + end * k, double.NaN)); r.Add((e.S0 + d0 + g.X0 * k, g.Z0)); r.Add((e.S0 + d0 + g.X1 * k, g.Z1)); end = g.X1; }
                if (p.Dist(q) - end > 1e-3) r.Add((e.S0 + d0 + end * k, double.NaN));
            }
        }
        return r.Where((g, i) => i == 0 || !(g.Item1 - r[i - 1].Item1 < 1e-6 && g.Item2 == r[i - 1].Item2)).ToList();
    }
    public static IEnumerable<List<(double S, double Z)>> Runs(List<(double S, double Z)> g)
    {
        var l = new List<(double, double)>();
        foreach (var p in g) if (double.IsNaN(p.Z)) { if (l.Count > 1) yield return l; l = new(); } else l.Add(p);
        if (l.Count > 1) yield return l;
    }
    public static List<(double S, double Z)> DesignLine(Profile p)
    {
        var s = new SortedSet<double>(p.V.Where(v => p.Curves.All(c => p.V[c.Index].S != v.S)).Select(v => v.S));
        foreach (var c in p.Curves) for (int i = 0; i <= 24; i++) s.Add(c.Bvc + (c.Evc - c.Bvc) * i / 24);
        return s.Where(x => p.ZAt(x) != null).Select(x => (x, p.ZAt(x)!.Value)).ToList();
    }

    /// <summary>First-guess grade line following the ground; meant to be edited by the designer.</summary>
    public static Pvi[] SuggestProfile(Alignment a, Surface eg, double spacing, double speed)
    {
        var g = GroundProfile(a, eg).Where(p => !double.IsNaN(p.Z)).ToList(); if (g.Count < 2) throw new InvalidDataException("The alignment does not cross the ground surface.");
        double s0 = g[0].S, s1 = g[^1].S; int n = Math.Max(1, (int)Math.Round((s1 - s0) / spacing)); var r = new Pvi[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double s = s0 + (s1 - s0) * i / n, w = i == 0 || i == n ? 5 : spacing / 4; var near = g.Where(p => Math.Abs(p.S - s) <= w).ToList(); if (near.Count == 0) near.Add(g.MinBy(p => Math.Abs(p.S - s)));
            r[i] = new(i == 0 ? s0 : i == n ? s1 : Math.Round(s), Math.Round(near.Average(p => p.Z), 2), i == 0 || i == n ? 0 : Math.Round((s1 - s0) / n * 0.4 / 10) * 10);
        }
        return Grade.MinCurves(r, speed).V;
    }
}
