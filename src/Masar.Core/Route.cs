namespace Masar.Core;

/// <summary>Extra width of an offset line between two stations, away from the alignment; In and Out are the taper lengths before and after.</summary>
public sealed record Widening(double S0, double S1, double W, double In = 0, double Out = 0)
{
    public double At(double s) => s >= S0 && s <= S1 ? W : s < S0 && s > S0 - In ? W * (s - S0 + In) / In : s > S1 && s < S1 + Out ? W * (S1 + Out - s) / Out : 0;
}
/// <summary>Line that follows an alignment at an offset (+ = right); empty limits mean the whole alignment.</summary>
public sealed record OffsetLine(string Name, double Off)
{
    public double? From { get; init; }
    public double? To { get; init; }
    public Widening[] Widths { get; init; } = Array.Empty<Widening>();
    /// <summary>Offset at a station. Where widenings overlap the larger one counts.</summary>
    public double At(double s) { double w = 0; foreach (var x in Widths) w = Math.Max(w, x.At(s)); return Off + Math.Sign(Off) * w; }
}
public sealed record NamedProfile(string Name, Pvi[] Pvis);
/// <summary>A further ground line in the profile: another surface and / or an offset (+ = right). Surface null = the current one.</summary>
public sealed record GroundRef(string? Surface, double Off = 0);
/// <summary>Object shown in the profile: a station and level taken when it was added.</summary>
public sealed record ProfMark(string Name, double S, double Z, double Off = 0);

/// <summary>Making and changing alignments.</summary>
public static class Route
{
    /// <summary>Station typed as 1250.5 or 1+250.5; null when it is neither.</summary>
    public static double? Station(string? s)
    {
        s = s?.Trim() ?? ""; bool neg = s.StartsWith('-'); if (neg) s = s[1..]; int i = s.IndexOf('+'); double km = 0; bool N(string t, out double v) => double.TryParse(t, System.Globalization.NumberStyles.AllowDecimalPoint, Geo.Inv, out v);
        if (i > 0) { if (!N(s[..i], out km) || km != Math.Floor(km)) return null; s = s[(i + 1)..]; } if (!N(s, out var m)) return null; return (neg ? -1 : 1) * (km * 1000 + m);
    }
    static Elem Line(Pt a, Pt b) => new(ElemKind.Line, 0, a.Dist(b), a, (b - a).Angle(), 0, 0);
    /// <summary>The same element run backwards.</summary>
    static Elem Back(Elem e) => new(e.Kind, 0, e.L, e.At(e.L), e.Heading(e.L) + Math.PI, -e.K1, -e.K0);
    static List<Elem> Legs(Entity e)
    {
        var r = new List<Elem>();
        switch (e)
        {
            case LineEnt l: r.Add(Line(l.A.P(), l.B.P())); break;
            case ArcEnt a: r.Add(new(ElemKind.Arc, 0, a.R * a.Sweep, a.P0(), a.Start + Math.PI / 2, 1 / a.R, 1 / a.R)); break;
            case PolyEnt p:
                {
                    var v = DwgSave.Arcs(p.V.Select(q => new Pt3(q.X, q.Y, 0)).ToList(), p.Soft, p.Closed).ToList(); int n = v.Count;
                    for (int i = 0; i < n - (p.Closed ? 0 : 1); i++)
                    {
                        Pt a = v[i].P.P(), b = v[(i + 1) % n].P.P(); double t = 4 * Math.Atan(v[i].Bulge), c = a.Dist(b); if (c < 1e-9) continue; if (t == 0) { r.Add(Line(a, b)); continue; }
                        double R = c / (2 * Math.Sin(t / 2)); r.Add(new(ElemKind.Arc, 0, R * t, a, (b - a).Angle() - t / 2, 1 / R, 1 / R));
                    }
                    break;
                }
            default: throw new InvalidDataException("An alignment is made from lines, arcs and polylines only.");
        }
        return r.Where(x => x.L > 1e-9).ToList();
    }
    /// <summary>Lines, arcs and polylines that meet end to end, in the direction of the first one.</summary>
    public static (Pi[] Pis, List<string> Notes) FromObjects(IReadOnlyList<Entity> ents, double tol = 0.01)
    {
        var left = ents.Select(Legs).Where(l => l.Count > 0).ToList(); if (left.Count == 0) throw new InvalidDataException("Nothing with a length was selected."); var run = left[0]; left.RemoveAt(0); Pt A(List<Elem> l) => l[0].P0; Pt B(List<Elem> l) => l[^1].At(l[^1].L); List<Elem> Rev(List<Elem> l) => Enumerable.Reverse(l).Select(Back).ToList();
        List<Elem>? Next(Pt at) { var c = left.Where(l => A(l).Dist(at) <= tol || B(l).Dist(at) <= tol).ToList(); if (c.Count > 1) throw new InvalidDataException(string.Create(Geo.Inv, $"More than two objects meet at E {at.X:0.000}, N {at.Y:0.000}. Select one path only.")); if (c.Count == 1) left.Remove(c[0]); return c.FirstOrDefault(); }
        while (left.Count > 0 && Next(B(run)) is { } n) run = run.Concat(A(n).Dist(B(run)) <= tol ? n : Rev(n)).ToList();
        while (left.Count > 0 && Next(A(run)) is { } n) run = (B(n).Dist(A(run)) <= tol ? n : Rev(n)).Concat(run).ToList();
        if (left.Count > 0) throw new InvalidDataException($"{left.Count} object(s) do not touch the others (tolerance {tol * 1000:0} mm). Join them or leave them out."); return FromElems(run);
    }
    /// <summary>PIs that give the same geometry. Arcs that are not tangent to their neighbours get an angle point.</summary>
    public static (Pi[] Pis, List<string> Notes) FromElems(IReadOnlyList<Elem> g)
    {
        const double slack = 1e-4; var r = new List<Pi>(); var notes = new List<string>(); int kinks = 0; r.Add(new(g[0].P0.X, g[0].P0.Y)); Pt End(Elem e) => e.At(e.L);
        void Kink(Pt p) { if (r[^1].P().Dist(p) > 1e-6) { r.Add(new(p.X, p.Y)); kinks++; } }
        for (int i = 0; i < g.Count;)
        {
            var e = g[i]; if (e.Kind == ElemKind.Line) { if (i > 0 && g[i - 1].Kind == ElemKind.Line && Math.Abs(Geo.Wrap(g[i - 1].H0 - e.H0)) > 1e-7) r.Add(new(e.P0.X, e.P0.Y)); i++; continue; }
            // one curve: spiral in, arc, spiral out, each optional
            int j = i; double l1 = 0, l2 = 0, k = 0; if (g[j].Kind == ElemKind.Spiral) { if (Math.Abs(g[j].K0) > 1e-9 && Math.Abs(g[j].K1) > 1e-9) throw new InvalidDataException("A spiral between two curves is not supported yet."); if (Math.Abs(g[j].K0) <= 1e-9) { l1 = g[j].L; k = g[j].K1; j++; } }
            if (j < g.Count && g[j].Kind == ElemKind.Arc && (l1 == 0 || Same(g[j].K0, k))) { k = g[j].K0; j++; }
            if (j < g.Count && g[j].Kind == ElemKind.Spiral && Math.Abs(g[j].K1) <= 1e-9 && k != 0 && Same(g[j].K0, k)) { l2 = g[j].L; j++; }
            if (j == i || k == 0) throw new InvalidDataException("This order of curves and spirals is not supported.");
            bool Same(double a, double b) => Math.Abs(a - b) <= 1e-3 * Math.Abs(b); var o = g.Skip(i).Take(j - i).ToList(); double turn = o.Sum(x => (x.K0 + x.K1) / 2 * x.L);
            double h0 = e.H0, h1 = o[^1].Heading(o[^1].L); if (i > 0) { var was = g[i - 1].Heading(g[i - 1].L); if (Math.Abs(Geo.Wrap(was - h0)) > slack) Kink(e.P0); else if (g[i - 1].Kind == ElemKind.Line) h0 = was; } bool after = j < g.Count && Math.Abs(Geo.Wrap(g[j].H0 - h1)) > slack; if (j < g.Count && !after && g[j].Kind == ElemKind.Line) h1 = g[j].H0;
            if (l1 + l2 > 0 && Math.Abs(turn) > 2.8) throw new InvalidDataException("A curve with spirals that turns more than 160° cannot be kept as one PI.");
            int parts = l1 + l2 > 0 ? 1 : (int)Math.Ceiling(Math.Abs(turn) / 1.8); for (int q = 0; q < parts; q++)
            {
                double L = parts == 1 ? 0 : e.L / parts; Pt a = parts == 1 ? e.P0 : e.At(L * q), b = parts == 1 ? End(o[^1]) : e.At(L * (q + 1)); double u = q == 0 ? h0 : e.Heading(L * q), w = q == parts - 1 ? h1 : e.Heading(L * (q + 1)); if (Math.Abs(turn) < 1e-7) continue;
                if (Geo.Intersect(a, a + Pt.Polar(u), b, b + Pt.Polar(w), false) is not { } p) continue; r.Add(new(p.X, p.Y, 1 / Math.Abs(k), l1) { LsOut = Math.Abs(l1 - l2) < 1e-9 ? null : l2 });
            }
            if (after && j < g.Count) Kink(End(o[^1])); i = j;
        }
        var z = End(g[^1]); r.Add(new(z.X, z.Y)); if (kinks > 0) notes.Add($"{kinks} place(s) where a curve is not tangent to its neighbour became angle points."); var al = new Alignment(r, 0); notes.AddRange(al.Errors); if (al.Elems.Count == 0) throw new InvalidDataException(string.Join(" ", notes));
        double off = 0; foreach (var x in g) foreach (var t in new[] { 0, .5, 1 }) { var p = x.At(x.L * t); off = Math.Max(off, p.Dist(al.At(al.Project(p).S).P)); } if (off > 0.005) notes.Add(string.Create(Geo.Inv, $"The alignment differs from the original geometry by up to {off:0.000} m.")); return (r.ToArray(), notes);
    }

    /// <summary>PIs of a parallel alignment; exact, therefore only without spirals.</summary>
    public static Pi[] Parallel(IReadOnlyList<Pi> raw, double off)
    {
        var p = new List<Pi>(); foreach (var q in raw) if (p.Count == 0 || p[^1].P().Dist(q.P()) > 1e-6) p.Add(q); if (p.Count < 2) throw new InvalidDataException("An alignment needs at least two PIs."); if (p.Any(q => q.R > 0 && (q.Ls > 0 || q.Out() > 0))) throw new InvalidDataException("A line parallel to a spiral is not a spiral, so this cannot be an alignment of its own. OFFSETALIGN follows the alignment exactly.");
        double H(int i) => (p[i + 1].P() - p[i].P()).Angle(); Pt N(double h) => Pt.Polar(h - Math.PI / 2, off); int n = p.Count; var r = new Pi[n];
        for (int i = 0; i < n; i++)
        {
            Pt q; double R = p[i].R; if (i == 0) q = p[0].P() + N(H(0)); else if (i == n - 1) q = p[i].P() + N(H(i - 1));
            else { double a = Geo.Wrap(H(i) - H(i - 1)); if (Math.Abs(a) > Math.PI - .01) throw new InvalidDataException($"PI {i + 1}: the alignment turns back on itself."); q = p[i].P() + Pt.Polar(H(i - 1) + a / 2 - Math.PI / 2, off / Math.Cos(a / 2)); if (R > 0) { R += Math.Sign(a) * off; if (R <= 0) throw new InvalidDataException($"PI {i + 1}: the offset is larger than the radius."); } }
            r[i] = new(q.X, q.Y, R);
        }
        return r;
    }
    public static Road Reverse(Road r)
    {
        var a = new Alignment(r.Pis, r.Start); double sum = a.Start + a.End; Pvi[] V(Pvi[] v) => v.Select(p => p with { S = sum - p.S }).Reverse().ToArray();
        return r with
        {
            Equations = Array.Empty<StaEq>(),
            Section = r.Section.Mirror(), Assemblies = r.Assemblies.Select(x => x with { Section = x.Section.Mirror() }).ToArray(), Regions = r.Regions.Select(x => x with { From = sum - x.To, To = sum - x.From }).Reverse().ToArray(), Super = r.Super.Select(x => new SuperPoint(sum - x.S, x.R, x.L)).Reverse().ToArray(),
            Samples = r.Samples is { } sl ? sl with { Left = sl.Right, Right = sl.Left, Extra = sl.Extra.Select(x => sum - x).Reverse().ToArray() } : null, Pis = r.Pis.Reverse().Select(p => p.LsOut is { } o ? p with { Ls = o, LsOut = p.Ls } : p).ToArray(), Pvis = V(r.Pvis), Others = r.Others.Select(x => x with { Pvis = V(x.Pvis) }).ToArray(), Grounds = r.Grounds.Select(g => g with { Off = -g.Off }).ToArray(), Marks = r.Marks.Select(m => m with { S = sum - m.S, Off = -m.Off }).ToArray(),
            Offsets = r.Offsets.Select(o => o with { Off = -o.Off, From = o.To is { } t ? sum - t : null, To = o.From is { } f ? sum - f : null, Widths = o.Widths.Select(w => new Widening(sum - w.S1, sum - w.S0, w.W, w.Out, w.In)).ToArray() }).ToArray()
        };
    }

    /// <summary>Plan line of an offset; empty when its limits miss the alignment.</summary>
    public static List<Pt> OffsetPath(Alignment a, OffsetLine o, double tol = 0.01)
    {
        double from = Math.Max(a.Start, o.From ?? a.Start), to = Math.Min(a.End, o.To ?? a.End); var r = new List<Pt>(); if (a.Elems.Count == 0 || to - from < 1e-6) return r;
        var at = new SortedSet<double> { from, to }; void B(double s) { if (s > from && s < to) at.Add(s); } foreach (var e in a.Elems) B(e.S0); foreach (var w in o.Widths) { B(w.S0 - w.In); B(w.S0); B(w.S1); B(w.S1 + w.Out); } var st = at.ToList();
        for (int i = 0; i + 1 < st.Count; i++) // where one of two overlapping widenings overtakes the other
        {
            double p = st[i], q = st[i + 1], e = (q - p) * 1e-7; for (int x = 0; x < o.Widths.Length; x++) for (int y = 0; y < x; y++) { double d0 = o.Widths[x].At(p + e) - o.Widths[y].At(p + e), d1 = o.Widths[x].At(q - e) - o.Widths[y].At(q - e); if (d0 * d1 < 0) at.Add(p + (q - p) * d0 / (d0 - d1)); }
        }
        st = at.ToList();
        for (int i = 0; i + 1 < st.Count; i++)
        {
            double s0 = st[i], L = st[i + 1] - s0; if (L < 1e-9) continue; double k0 = a.At(s0 + L * 1e-6).K, k1 = a.At(s0 + L * (1 - 1e-6)).K, k = Math.Max(Math.Abs(k0), Math.Abs(k1)), o0 = o.At(s0 + L * 1e-7), o1 = o.At(s0 + L * (1 - 1e-7)), f = Math.Max(Math.Abs(1 + k0 * o0), Math.Abs(1 + k1 * o1)); int n = k == 0 ? 1 : Math.Clamp((int)Math.Ceiling(L / Math.Sqrt(8 * tol / (k * Math.Max(f, .05)))), 2, 1000);
            for (int j = 0; j <= n; j++) { var q = a.At(s0 + L * j / n, o0 + (o1 - o0) * j / n); if (r.Count == 0 || r[^1].Dist(q) > 1e-5) r.Add(q); } // a widening without taper is a square step
        }
        return r;
    }
    /// <summary>True where the offset lies beyond the centre of a curve, so that the line folds over itself.</summary>
    public static bool Folds(Alignment a, OffsetLine o) => a.Elems.Any(e => e.K0 != 0 || e.K1 != 0 ? new[] { (e.S0, e.K0), (e.S1, e.K1) }.Any(x => x.Item1 >= (o.From ?? a.Start) - 1e-6 && x.Item1 <= (o.To ?? a.End) + 1e-6 && 1 + x.Item2 * o.At(x.Item1) <= 0) : false);
    /// <summary>Extra carriageway width on a curve (IRC 38): n L²/2R for the vehicles' own tracks plus V/(9.5 √R) for steering.</summary>
    public static double ExtraWidth(double r, int lanes, double wheelbase, double speed) => lanes * wheelbase * wheelbase / (2 * r) + speed / (9.5 * Math.Sqrt(r));
    /// <summary>Widening of every arc with a radius up to maxR, over the full arc with tapers on the spirals, or of the given length without them.</summary>
    public static List<(bool Right, double R, Widening W)> OnCurves(Alignment a, Func<double, double> width, double maxR, double taper)
    {
        var r = new List<(bool, double, Widening)>(); for (int i = 0; i < a.Elems.Count; i++) { var e = a.Elems[i]; if (e.Kind != ElemKind.Arc || 1 / Math.Abs(e.K0) is var R && R > maxR + 1e-6) continue; double T(int j) => j >= 0 && j < a.Elems.Count && a.Elems[j].Kind == ElemKind.Spiral ? a.Elems[j].L : taper; var w = Math.Round(width(1 / Math.Abs(e.K0)), 3); if (w > 0) r.Add((e.K0 < 0, 1 / Math.Abs(e.K0), new(e.S0, e.S1, w, T(i - 1), T(i + 1)))); } return r;
    }

    /// <summary>Beginning, end and every change of geometry with its usual letters.</summary>
    public static List<(double S, string Code)> Points(Alignment a)
    {
        var r = new List<(double, string)>(); if (a.Elems.Count == 0) return r; r.Add((a.Start, "BP")); var e = a.Elems;
        for (int i = 1; i < e.Count; i++)
        {
            var (p, q) = (e[i - 1], e[i]); r.Add((q.S0, (p.Kind, q.Kind) switch { (ElemKind.Line, ElemKind.Line) => "PI", (ElemKind.Line, ElemKind.Arc) => "PC", (ElemKind.Arc, ElemKind.Line) => "PT", (ElemKind.Line, ElemKind.Spiral) => "TS", (ElemKind.Spiral, ElemKind.Line) => "ST", (ElemKind.Spiral, ElemKind.Arc) => "SC", (ElemKind.Arc, ElemKind.Spiral) => "CS", (ElemKind.Spiral, ElemKind.Spiral) => "SS", _ => p.K0 * q.K0 < 0 ? "PRC" : "PCC" }));
        }
        r.Add((a.End, "EP")); return r;
    }
    static string F(double v, string f = "0.000") => v.ToString(f, Geo.Inv);
    public static readonly string[] ElemHead = { "No", "Type", "Start", "End", "Length", "Radius", "A", "Azimuth", "Easting", "Northing" }, CurveHead = { "PI", "Easting", "Northing", "Deflection", "Radius", "Spiral in", "Spiral out", "Tangent in", "Tangent out", "Curve length", "External", "Start", "End" };
    public static List<string[]> ElemTable(Alignment a) => a.Elems.Select((e, i) => { double k = Math.Max(Math.Abs(e.K0), Math.Abs(e.K1)); return new[] { $"{i + 1}", e.Kind == ElemKind.Line ? "Line" : e.Kind == ElemKind.Arc ? k == e.K0 ? "Arc left" : "Arc right" : e.K0 == 0 ? "Spiral in" : "Spiral out", a.Sta(e.S0), a.Sta(e.S1), F(e.L), k == 0 ? "" : F(1 / k), e.Kind == ElemKind.Spiral ? F(Math.Sqrt(e.L / k)) : "", Geo.Azimuth(e.H0), F(e.P0.X), F(e.P0.Y) }; }).ToList();
    public static List<string[]> CurveTable(Alignment a) => a.Bends.Select(b => new[] { $"{b.Pi + 1}", F(b.At.X), F(b.At.Y), Geo.Azimuth(Math.PI / 2 - Math.Abs(b.Defl)) + (b.Defl > 0 ? " L" : " R"), F(b.R), F(b.L1), F(b.L2), F(b.T1), F(b.T2), F(b.S1 - b.S0), F(b.E), a.Sta(b.S0), a.Sta(b.S1) }).ToList();

    /// <summary>Stations on a where it crosses b, with the station on b.</summary>
    public static List<(double S, double Other)> Crossings(Alignment a, Alignment b)
    {
        var r = new List<(double, double)>(); if (a.Elems.Count == 0 || b.Elems.Count == 0) return r; var p = a.Path(); var q = b.Path(); if (!Box.Of(p).Hits(Box.Of(q))) return r; var qb = q.Zip(q.Skip(1), (u, v) => Box.Of(new[] { u, v })).ToList();
        for (int i = 0; i + 1 < p.Count; i++)
        {
            var x = Box.Of(new[] { p[i], p[i + 1] }).Grow(1e-6); for (int j = 0; j + 1 < q.Count; j++)
            {
                if (!x.Hits(qb[j]) || Geo.Intersect(p[i], p[i + 1], q[j], q[j + 1]) is not { } c) continue; double s = a.Project(c).S, t = b.Project(c).S;
                for (int k = 0; k < 4; k++) { var (m, h, _) = a.At(s); var (n, g, _) = b.At(t); Pt u = Pt.Polar(h), v = Pt.Polar(g); var d = u.Cross(v); if (Math.Abs(d) < 1e-6) break; s = Math.Clamp(s + (n - m).Cross(v) / d, a.Start, a.End); t = Math.Clamp(t + (n - m).Cross(u) / d, b.Start, b.End); }
                if (Math.Abs(Pt.Polar(a.At(s).H).Cross(Pt.Polar(b.At(t).H))) < .005) continue; // lying on each other is not crossing
                if (r.All(y => Math.Abs(y.Item1 - s) > 1e-3)) r.Add((s, t));
            }
        }
        return r.OrderBy(x => x.Item1).ToList();
    }
}

/// <summary>Making and checking design profiles.</summary>
public static class Grade
{
    /// <summary>Lengthens curves to the minimum K for the speed as far as the neighbours allow; angle points get a curve too. Returns the PVIs and how many could not reach it.</summary>
    public static (Pvi[] V, int Short) MinCurves(IReadOnlyList<Pvi> src, double speed, bool replace = false)
    {
        var r = src.OrderBy(p => p.S).ToArray(); int bad = 0; double G(int i) => (r[i + 1].Z - r[i].Z) / (r[i + 1].S - r[i].S);
        for (int i = 1; i < r.Length - 1; i++)
        {
            double g1 = G(i - 1), g2 = G(i), A = Math.Abs(g2 - g1) * 100; if (A < 1e-7) { if (replace) r[i] = r[i] with { L = 0 }; continue; } double min = DesignCheck.MinK(speed, g2 < g1) * A, need = Math.Ceiling(min / 10) * 10, room = 2 * Math.Min(r[i].S - r[i - 1].S - (i > 1 ? r[i - 1].L / 2 : 0), r[i + 1].S - r[i].S - (i + 1 < r.Length - 1 && !replace ? r[i + 1].L / 2 : 0));
            if (replace && i + 1 < r.Length - 1) room = Math.Min(room, r[i + 1].S - r[i].S); var want = replace ? need : Math.Max(r[i].L, need); r[i] = r[i] with { L = Math.Max(0, Math.Min(want, Math.Floor(room))) }; if (r[i].L < min - 1e-6) bad++;
        }
        return (r, bad);
    }
    /// <summary>Levels at the given stations whose straight grades lie closest to the ground (least squares).</summary>
    public static Pvi[] Fit(IReadOnlyList<(double S, double Z)> ground, IReadOnlyList<double> at, bool holdEnds)
    {
        int n = at.Count; if (n < 2) throw new InvalidDataException("A profile needs at least two PVIs."); if (n > 400) throw new InvalidDataException("Too many PVIs (400 at most). Use a larger spacing."); for (int i = 1; i < n; i++) if (at[i] - at[i - 1] < .01) throw new InvalidDataException("PVI stations must increase.");
        var M = new double[n, n]; var b = new double[n]; double step = Math.Clamp((at[^1] - at[0]) / n / 40, .25, 5); int used = 0, last = 0;
        void Row(double s, double z, double w) { int i = 0; while (i < n - 2 && s > at[i + 1]) i++; double t = (s - at[i]) / (at[i + 1] - at[i]), u = 1 - t; M[i, i] += w * u * u; M[i, i + 1] += w * u * t; M[i + 1, i] += w * u * t; M[i + 1, i + 1] += w * t * t; b[i] += w * u * z; b[i + 1] += w * t * z; }
        double z0 = ground.First(g => !double.IsNaN(g.Z)).Z; double? Z(double s) { while (last > 0 && ground[last].S > s) last--; while (last < ground.Count - 2 && ground[last + 1].S < s) last++; var (p, q) = (ground[last], ground[last + 1]); if (double.IsNaN(p.Z) || double.IsNaN(q.Z) || s < p.S - 1e-6 || s > q.S + 1e-6) return null; return q.S - p.S < 1e-9 ? p.Z : p.Z + (q.Z - p.Z) * (s - p.S) / (q.S - p.S); }
        for (double s = at[0]; s <= at[^1] + 1e-9; s += step) if (Z(s) is { } z) { Row(s, z - z0, 1); used++; } if (used < n) throw new InvalidDataException("There is too little ground under this profile.");
        if (holdEnds) { foreach (var s in new[] { at[0], at[^1] }) if (Z(s) is { } z) Row(s, z - z0, 1e7); }
        for (int i = 1; i < n - 1; i++) foreach (var (p, x) in new[] { (i - 1, 1.0), (i, -2.0), (i + 1, 1.0) }) foreach (var (q, y) in new[] { (i - 1, 1.0), (i, -2.0), (i + 1, 1.0) }) M[p, q] += 1e-6 * x * y; // carries the grade across gaps in the ground
        for (int i = 0; i < n; i++) { int p = i; for (int k = i + 1; k < Math.Min(n, i + 3); k++) if (Math.Abs(M[k, i]) > Math.Abs(M[p, i])) p = k; if (p != i) { for (int k = i; k < n; k++) (M[i, k], M[p, k]) = (M[p, k], M[i, k]); (b[i], b[p]) = (b[p], b[i]); } if (Math.Abs(M[i, i]) < 1e-12) throw new InvalidDataException("The ground does not define this profile."); for (int k = i + 1; k < Math.Min(n, i + 5); k++) { var f = M[k, i] / M[i, i]; if (f == 0) continue; for (int c = i; c < Math.Min(n, i + 6); c++) M[k, c] -= f * M[i, c]; b[k] -= f * b[i]; } }
        for (int i = n - 1; i >= 0; i--) { for (int c = i + 1; c < Math.Min(n, i + 6); c++) b[i] -= M[i, c] * b[c]; b[i] /= M[i, i]; } return at.Select((s, i) => new Pvi(i == 0 || i == n - 1 ? s : Math.Round(s, 3), Math.Round(b[i] + z0, 3))).ToArray();
    }
    /// <summary>Rows of station, level and, if given, curve length.</summary>
    public static (Pvi[] V, List<string> Bad) File(string text)
    {
        var r = new List<Pvi>(); var bad = new List<string>(); int n = 0;
        foreach (var raw in text.Split('\n')) { n++; var l = raw.Trim().TrimStart('\uFEFF'); if (l == "" || l[0] == '#') continue; var f = l.Split(l.Contains(',') ? new[] { ',' } : new[] { ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray(); double? N(int i) => i < f.Length && double.TryParse(f[i], System.Globalization.NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : null; var c = f.Length > 2 && f[2] != "" ? N(2) : 0; if (Route.Station(f[0]) is { } s && N(1) is { } z && c is >= 0) r.Add(new(s, z, c.Value)); else if (!(r.Count == 0 && bad.Count == 0 && Geo.Header(l))) bad.Add($"line {n}: {(l.Length > 60 ? l[..60] : l)}"); }
        return (r.OrderBy(p => p.S).ToArray(), bad);
    }
    /// <summary>Ground levels beside an alignment, every metre and at each change of geometry; NaN where there is no surface.</summary>
    public static List<(double S, double Z)> Beside(Alignment a, Surface s, double off)
    {
        if (off == 0) return Export.GroundProfile(a, s); var r = new List<(double, double)>(); foreach (var e in a.Elems) { int n = Math.Max(1, (int)Math.Ceiling(e.L)); for (int i = r.Count == 0 ? 0 : 1; i <= n; i++) { var t = e.S0 + e.L * i / n; r.Add((t, s.ElevationAt(a.At(t, off)) ?? double.NaN)); } } return r;
    }
    /// <summary>Another alignment's design profile seen from this one, where it runs within the given distance; NaN breaks the line.</summary>
    public static List<(double S, double Z)> Onto(Alignment a, Alignment b, Profile p, double within)
    {
        var r = new List<(double, double)>(); if (!p.Valid || a.Elems.Count == 0 || b.Elems.Count == 0) return r; double s0 = Math.Max(b.Start, p.Start), s1 = Math.Min(b.End, p.End); if (s1 <= s0) return r; int n = (int)Math.Clamp(Math.Ceiling((s1 - s0) / 2), 1, 20000);
        for (int i = 0; i <= n; i++) { var t = s0 + (s1 - s0) * i / n; var q = b.At(t).P; var (s, o) = a.Project(q); var (f, h, _) = a.At(s); bool on = Math.Abs(o) <= within && Math.Abs((q - f).Dot(Pt.Polar(h))) < .01; if (on) r.Add((s, p.ZAt(t)!.Value)); else if (r.Count > 0 && !double.IsNaN(r[^1].Item2)) r.Add((s, double.NaN)); }
        return r;
    }
    public static readonly string[] Head = { "PVI", "Station", "Level", "Grade in %", "Grade out %", "Curve", "Length", "K", "Radius", "BVC", "BVC level", "EVC", "EVC level", "High / low", "Its level" };
    public static List<string[]> Table(Profile p, Alignment? a = null) => p.V.Select((v, i) =>
    {
        string F(double x, string f = "0.000") => x.ToString(f, Geo.Inv); string S(double x) => a == null ? Geo.Sta(x) : a.Sta(x); string G(int k) => k < 0 || k + 1 >= p.V.Length ? "" : F((p.V[k + 1].Z - p.V[k].Z) / (p.V[k + 1].S - p.V[k].S) * 100); var c = p.Curves.FirstOrDefault(x => x.Index == i); var r = new[] { $"{i + 1}", S(v.S), F(v.Z), G(i - 1), G(i) }; if (c == null) return r.Concat(Enumerable.Repeat("", 10)).ToArray();
        return r.Concat(new[] { c.Crest ? "Crest" : "Sag", F(c.Evc - c.Bvc), F(c.K, "0.00"), F(c.K * 100, "0"), S(c.Bvc), F(p.ZAt(c.Bvc)!.Value), S(c.Evc), F(p.ZAt(c.Evc)!.Value), c.ExtremeS is { } s ? S(s) : "", c.ExtremeZ is { } z ? F(z) : "" }).ToArray();
    }).ToList();
}

/// <summary>Profile view as drawing objects.</summary>
public static class ProfileSheet
{
    public sealed record Line(string Name, string? Color, List<(double S, double Z)> At);
    public sealed record Setup(double Ve = 10, double H = 2.5, double Every = 50, double Level = 5) { public double? From { get; init; } public double? To { get; init; } public double? Datum { get; init; } public bool Title { get; init; } = true; }
    public static readonly (string Name, string Color)[] Layers = { ("P-GRID", "#808080"), ("P-GROUND", "#00FF00"), ("P-DESIGN", "#FF0000"), ("P-TEXT", "#FFFFFF") };
    /// <summary>The first line is the ground used for the band; at is the lower left corner of the grid.</summary>
    public static List<Entity> Draw(string name, Alignment a, Profile pr, IReadOnlyList<Line> lines, IReadOnlyList<ProfMark> marks, Pt at, Setup u)
    {
        if (!(u.Ve > 0 && u.H > 0 && u.Every > 0 && u.Level > 0)) throw new InvalidDataException("Scale, text height and intervals must be positive."); double s0 = Math.Max(a.Start, u.From ?? a.Start), s1 = Math.Min(a.End, u.To ?? a.End); if (s1 - s0 < .01) throw new InvalidDataException("Those stations are not on the alignment."); if ((s1 - s0) / u.Every > 5000) throw new InvalidDataException("The station interval is too small.");
        bool ok = pr.V.Length > 1 && pr.Valid; List<List<(double S, double Z)>> Cut(List<(double S, double Z)> l) => Export.Runs(l).Select(r => Clip(r, s0, s1)).Where(r => r.Count > 1).ToList(); var des = ok ? Clip(Export.DesignLine(pr), s0, s1) : new(); var cut = lines.Select(l => (l, R: Cut(l.At))).ToList(); var mk = marks.Where(m => m.S >= s0 && m.S <= s1).ToList();
        var zs = cut.SelectMany(c => c.R).SelectMany(r => r).Concat(des).Select(p => p.Z).Concat(mk.Select(m => m.Z)).ToList(); if (zs.Count == 0) throw new InvalidDataException("There is no ground surface or design profile to draw there."); double z0 = u.Datum ?? Math.Floor(zs.Min() / u.Level) * u.Level - u.Level, z1 = Math.Ceiling(zs.Max() / u.Level) * u.Level + u.Level; if (z0 >= zs.Min()) throw new InvalidDataException("The datum must be below the lowest level."); if ((z1 - z0) / u.Level > 2000) throw new InvalidDataException("The level interval is too small.");
        var o = new List<Entity>(); double h = u.H, row = 9 * h; Pt O(double s, double z) => at + new Pt(s - s0, (z - z0) * u.Ve); void L(string y, Pt p, Pt q) => o.Add(new LineEnt(Vtx.Of(p), Vtx.Of(q)) { Layer = y }); void T(string y, Pt p, string t, double ang = 0, double k = 1) => o.Add(new TextEnt(Vtx.Of(p), h * k, ang, t) { Layer = y }); double Wd(string t) => TextEnt.Wide(t, null) * h; void P(string y, List<(double S, double Z)> l, string? c = null) => o.Add(new PolyEnt(l.Select(q => Vtx.Of(O(q.S, q.Z))).ToArray()) { Layer = y, Color = c });
        static List<(double S, double Z)> Clip(List<(double S, double Z)> l, double a, double b) { var r = new List<(double, double)>(); for (int i = 0; i + 1 < l.Count; i++) { var (p, q) = (l[i], l[i + 1]); if (q.S < a || p.S > b) continue; double At(double s) => q.S - p.S < 1e-12 ? p.Z : p.Z + (q.Z - p.Z) * (s - p.S) / (q.S - p.S); double x = Math.Max(p.S, a), y = Math.Min(q.S, b); if (r.Count == 0) r.Add((x, At(x))); r.Add((y, At(y))); } return r; }
        for (int i = 0; z0 + i * u.Level <= z1 + 1e-9; i++) { var z = z0 + i * u.Level; L("P-GRID", O(s0, z), O(s1, z)); var t = z.ToString("0.##", Geo.Inv); T("P-TEXT", O(s0, z) + new Pt(-Wd(t) - h, i == 0 ? h / 3 : -h / 2), t); } // the lowest stands above the top line of the band
        string F(double z) => z.ToString("0.00", Geo.Inv); double? Gz(double s) { if (lines.Count == 0) return null; foreach (var r in cut[0].R) { int i = r.FindIndex(p => p.S >= s - 1e-9); if (i < 0 || r[0].S > s + 1e-6) continue; if (i == 0) return r[0].Z; var (p, q) = (r[i - 1], r[i]); return q.S - p.S < 1e-12 ? q.Z : p.Z + (q.Z - p.Z) * (s - p.S) / (q.S - p.S); } return null; }
        var bands = new List<string> { "STATION" }; if (lines.Count > 0) bands.Add("GROUND"); if (ok) bands.Add("DESIGN"); if (ok && lines.Count > 0) bands.Add("DIFF"); double left = bands.Max(Wd) + 2 * h; for (int i = 0; i <= bands.Count; i++) L("P-GRID", at + new Pt(-left, -i * row), at + new Pt(s1 - s0, -i * row)); for (int i = 0; i < bands.Count; i++) T(bands[i] == "GROUND" ? "P-GROUND" : bands[i] == "DESIGN" ? "P-DESIGN" : "P-TEXT", at + new Pt(-left + h / 2, -(i + .5) * row - h / 2), bands[i]);
        void Col(double s) { L("P-GRID", O(s, z0), O(s, z1)); double x = s - s0 + h / 2; void B(string band, string layer, string t) { int i = bands.IndexOf(band); if (i >= 0) T(layer, at + new Pt(x, -(i + 1) * row + h / 2), t, Math.PI / 2); } B("STATION", "P-TEXT", a.Sta(s)); var g = Gz(s); var d = ok ? pr.ZAt(s) : null; if (g is { } a1) B("GROUND", "P-GROUND", F(a1)); if (d is { } a2) B("DESIGN", "P-DESIGN", F(a2)); if (g != null && d != null) B("DIFF", "P-TEXT", (d - g).Value.ToString("+0.00;-0.00;0.00", Geo.Inv)); }
        Col(s0); foreach (var k in a.Ticks(u.Every, s0, s1)) if (k - s0 > 1.6 * h && s1 - k > 1.6 * h) Col(k); Col(s1);
        for (int i = 0; i < cut.Count; i++) foreach (var r in cut[i].R) P("P-GROUND", r, i == 0 ? null : cut[i].l.Color); double ty = z1; if (u.Title) T("P-TEXT", O(s0, z1) + new Pt(0, 3 * h), $"PROFILE - {name}   {a.Sta(s0)} to {a.Sta(s1)}   (vertical exaggeration {u.Ve.ToString("0.##", Geo.Inv)})", 0, 2);
        if (lines.Count > 1) { double x = 0; foreach (var l in lines.Skip(1)) { o.Add(new TextEnt(Vtx.Of(O(s0, z1) + new Pt(x, h)), h, 0, l.Name) { Layer = "P-GROUND", Color = l.Color }); x += Wd(l.Name) + 3 * h; } }
        if (ok && des.Count > 1)
        {
            P("P-DESIGN", des); for (int i = 0; i + 1 < pr.V.Length; i++) { var (p, q) = (pr.V[i], pr.V[i + 1]); double x = Math.Max(p.S, s0), y = Math.Min(q.S, s1), g = (q.Z - p.Z) / (q.S - p.S), m = (x + y) / 2; var t = (g * 100).ToString("+0.00;-0.00;0.00", Geo.Inv) + "%"; if (y - x < Wd(t) + 2 * h) continue; var ang = Math.Atan(g * u.Ve); var n = Pt.Polar(ang + Math.PI / 2, h); T("P-TEXT", O(m, p.Z + g * (m - p.S)) + n - Pt.Polar(ang, Wd(t) / 2), t, ang); }
            foreach (var c in pr.Curves) { var v = pr.V[c.Index]; if (v.S < s0 || v.S > s1) continue; string[] t = { string.Create(Geo.Inv, $"PVI {a.Sta(v.S)}  EL {v.Z:0.00}"), string.Create(Geo.Inv, $"L={c.Evc - c.Bvc:0.##}  K={c.K:0.0}") }; double side = c.Crest ? 1 : -1; var b = O(v.S, v.Z); L("P-TEXT", b, b + new Pt(0, side * 3 * h)); for (int i = 0; i < 2; i++) T("P-TEXT", b + new Pt(-Wd(t[i]) / 2, side > 0 ? (3.5 + 1.5 * (1 - i)) * h : (-4.5 - 1.5 * i) * h), t[i]); foreach (var s in new[] { c.Bvc, c.Evc }) if (s >= s0 && s <= s1) o.Add(new CircleEnt(Vtx.Of(O(s, pr.ZAt(s)!.Value)), h / 3) { Layer = "P-DESIGN" }); }
        }
        foreach (var m in mk) { var p = O(m.S, m.Z); o.Add(new CircleEnt(Vtx.Of(p), h / 2) { Layer = "P-TEXT" }); L("P-TEXT", p, p + new Pt(0, 2 * h)); T("P-TEXT", p + new Pt(h / 2, 2.5 * h), string.Create(Geo.Inv, $"{m.Name}  {a.Sta(m.S)}  EL {m.Z:0.00}"), Math.PI / 2); } return o;
    }
}
