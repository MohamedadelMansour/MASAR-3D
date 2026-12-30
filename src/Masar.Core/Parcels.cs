namespace Masar.Core;

/// <summary>One side of a parcel; B is the bulge: tangent of a quarter of the arc angle, positive when the arc turns left, 0 = straight.</summary>
public readonly record struct Side(Pt A, Pt B, double Bulge)
{
    public double Theta() => 4 * Math.Atan(Bulge);
    public double Radius() => Bulge == 0 ? 0 : Math.Abs(A.Dist(B) / (2 * Math.Sin(Theta() / 2)));
    public double Len() => Bulge == 0 ? A.Dist(B) : Radius() * Math.Abs(Theta());
    public Pt Center() { var d = B - A; var h = 1 / Math.Tan(Theta() / 2) / 2; return (A + B) * .5 + new Pt(-d.Y, d.X) * h; }
    /// <summary>Area between the arc and its chord, positive on a left turn.</summary>
    public double Segment() { if (Bulge == 0) return 0; double t = Theta(), r = Radius(); return r * r / 2 * (t - Math.Sin(t)); }
    public Pt At(double f) { if (Bulge == 0) return A + (B - A) * f; var c = Center(); return c + Pt.Polar((A - c).Angle() + Theta() * f, Radius()); }
    /// <summary>Direction of travel at a fraction of the side.</summary>
    public double Dir(double f) { if (Bulge == 0) return (B - A).Angle(); return (At(f) - Center()).Angle() + (Bulge > 0 ? Math.PI / 2 : -Math.PI / 2); }
    public Side Flip() => new(B, A, -Bulge);
    public Curves.Piece Piece() { if (Bulge == 0) return new(A, B, default, 0, 0, 0, null, null); var c = Center(); var t = Theta(); return t > 0 ? new(A, B, c, Radius(), Geo.Norm((A - c).Angle()), t, null, null) : new(B, A, c, Radius(), Geo.Norm((B - c).Angle()), -t, null, null); }
    public static Side Of(Curves.Piece p) => new(p.A, p.B, p.R == 0 ? 0 : Math.Tan(p.W / 4));
}

/// <summary>A piece of land: closed outline of lines and true arcs, counter-clockwise, with its number, name and label.</summary>
public sealed record ParcelEnt(Vtx[] V, double[] Bulge) : Compound
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string Note { get; init; } = "";
    /// <summary>Label height; 0 = no label. LabelAt null = the widest place inside.</summary>
    public double H { get; init; } = 1;
    public Vtx? LabelAt { get; init; }
    public string? Font { get; init; }
    /// <summary>Label style of the project; given by <see cref="Project.FaceParcels"/>, not stored with the parcel.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public PointLabelStyle? Face { get; init; }
    public string Title() => Name == "" ? $"Parcel {Number}" : Name;
    public List<Side> Sides() => Enumerable.Range(0, V.Length).Select(i => new Side(V[i].P(), V[(i + 1) % V.Length].P(), Bulge[i])).ToList();
    public double Area() => Parcels.Area(Sides());
    public double Perimeter() => Sides().Sum(s => s.Len());
    public static ParcelEnt Of(IReadOnlyList<Side> s) { if (Parcels.Area(s) < 0) s = s.Reverse().Select(x => x.Flip()).ToList(); return new(s.Select(x => Vtx.Of(x.A)).ToArray(), s.Select(x => x.Bulge).ToArray()); }
    protected override IReadOnlyList<Entity> Make()
    {
        var r = new List<Entity>(); foreach (var s in Sides()) { var p = s.Piece(); r.Add(p.R == 0 ? new LineEnt(Vtx.Of(p.A), Vtx.Of(p.B)) : new ArcEnt(Vtx.Of(p.C), p.R, p.S, p.W)); }
        if (H > 0 && Face is { } f) { double k = Paper is { } mm && mm > 0 ? H / mm : H / Math.Max(1e-6, f.Lines.Select(l => l.Height).FirstOrDefault(h => h > 0, 2)); if (LabelKinds.Put(f.Font == null ? f with { Font = Font } : f, LabelAt?.P() ?? Parcels.Inner(Sides()), 0, k, LabelKinds.OfParcel(this)) is { } lb) return r.Select(e => e with { Layer = Layer, Color = Color }).Concat(lb.Items().Select(e => e with { Layer = Layer, Color = e.Color ?? Color })).ToList(); }
        else if (H > 0) { var c = LabelAt?.P() ?? Parcels.Inner(Sides()); int i = 0; foreach (var t in new[] { Title(), $"{Area().ToString("#,0.00", Geo.Inv)} m²" }) r.Add(new TextEnt(Vtx.Of(c + new Pt(-TextEnt.Wide(t, Font) * H / 2, H * (.3 - 1.7 * i++))), H, 0, t) { Font = Font }); }
        return r.Select(e => e with { Layer = Layer, Color = Color }).ToList();
    }
    public override IReadOnlyList<Pt> Path(double tol) { var l = Parcels.Outline(Sides(), tol); l.Add(l[0]); return l; }
    public override Entity Apply(Xf m)
    {
        var v = V.Select(m.Do).ToArray(); var b = Bulge; var h = H * m.Scale(); if (m.Mirrored()) { v = v.Reverse().ToArray(); b = Enumerable.Range(0, v.Length).Select(i => Bulge[(2 * v.Length - 2 - i) % v.Length]).ToArray(); } return this with { V = v, Bulge = b, H = h, Paper = Paper * m.Scale(), LabelAt = LabelAt is { } l ? m.Do(l) : null };
    }
    public override IReadOnlyList<Vtx> Grips() => V.Append(Vtx.Of(LabelAt?.P() ?? Parcels.Inner(Sides()))).ToArray();
    public override Entity MoveGrip(int i, Vtx to) { if (i == V.Length) return this with { LabelAt = to }; var v = (Vtx[])V.Clone(); v[i] = Vtx.Of(to.P()); var n = this with { V = v }; return Parcels.Area(n.Sides()) > 0 ? n : this; }
}

public static class Parcels
{
    public static double Area(IReadOnlyList<Side> s) { if (s.Count == 0) return 0; var o = s[0].A; return s.Sum(x => (x.A - o).Cross(x.B - o) / 2 + x.Segment()); }
    public static List<Pt> Outline(IEnumerable<Side> s, double tol)
    {
        var r = new List<Pt>(); foreach (var x in s) { r.Add(x.A); if (x.Bulge == 0) continue; double q = x.Radius(); int n = Math.Clamp((int)Math.Ceiling(Math.Abs(x.Theta()) / (2 * Math.Acos(Math.Clamp(1 - tol / Math.Max(q, 1e-9), .5, 1 - 1e-12)))), 2, 2000); for (int i = 1; i < n; i++) r.Add(x.At((double)i / n)); } return r;
    }
    /// <summary>A place inside, about as far from the sides as possible.</summary>
    public static Pt Inner(IReadOnlyList<Side> s)
    {
        var l = Outline(s, .05); var b = Box.Of(l); double w = Math.Max(b.X1 - b.X0, b.Y1 - b.Y0); double D(Pt p) { double d = double.MaxValue; for (int i = 0; i < l.Count; i++) d = Math.Min(d, Geo.SegDist(p, l[i], l[(i + 1) % l.Count])); return Geo.Inside(p, l) ? d : -d; }
        var best = new Pt((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); double bd = D(best); const int n = 14; for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++) { var p = new Pt(b.X0 + (b.X1 - b.X0) * (i + .5) / (n + 1), b.Y0 + (b.Y1 - b.Y0) * (j + .5) / (n + 1)); var d = D(p); if (d > bd * 1.02 + 1e-9) { bd = d; best = p; } }
        for (double h = w / n; h > w / 4000; h /= 2) foreach (var (x, y) in new[] { (h, 0.0), (-h, 0), (0, h), (0, -h) }) { var p = best + new Pt(x, y); var d = D(p); if (d > bd) { bd = d; best = p; } } return best;
    }

    // ---- outlines from any lines ----
    sealed record Edge(int A, int B, double Bulge) { public int Times = 1; }
    static (List<Pt> P, List<Edge> E) Net(IEnumerable<Curves.Piece> src, double tol)
    {
        var ps = src.Where(p => p.Len() > tol).SelectMany(p => p.R > 0 && p.W > Math.PI ? new[] { p with { B = p.C + Pt.Polar(p.S + p.W / 2, p.R), W = p.W / 2 }, p with { A = p.C + Pt.Polar(p.S + p.W / 2, p.R), S = p.S + p.W / 2, W = p.W / 2 } } : new[] { p }).OrderBy(p => p.Box().X0).ToList(); var cut = ps.Select(p => new List<double> { 0, p.Len() }).ToArray();
        double Along(Curves.Piece p, Pt q) => p.R == 0 ? Math.Clamp((q - p.A).Dot(p.B - p.A) / p.Len(), 0, p.Len()) : Geo.Norm((q - p.C).Angle() - p.S) is var a && a > p.W ? (a - p.W < 2 * Math.PI - a ? p.Len() : 0) : a * p.R; var bx = ps.Select(p => p.Box().Grow(tol)).ToArray(); var open = new List<int>();
        for (int i = 0; i < ps.Count; i++)
        {
            open.RemoveAll(k => bx[k].X1 < bx[i].X0); foreach (var k in open)
            {
                if (!bx[k].Hits(bx[i])) continue; foreach (var x in Curves.Cross(ps[i], ps[k])) { cut[i].Add(Along(ps[i], x.P())); cut[k].Add(Along(ps[k], x.P())); }
                foreach (var (a, b) in new[] { (i, k), (k, i) }) foreach (var e in new[] { ps[a].A, ps[a].B }) if (ps[b].On(e, tol)) cut[b].Add(Along(ps[b], e));
            }
            open.Add(i);
        }
        var grid = new Dictionary<(long, long), List<int>>(); var pt = new List<Pt>(); Pt o = ps.Count > 0 ? ps[0].A : default; int Id(Pt p) { long i = (long)Math.Floor((p.X - o.X) / tol), j = (long)Math.Floor((p.Y - o.Y) / tol); int best = -1; double bd = tol; for (long a = i - 1; a <= i + 1; a++) for (long b = j - 1; b <= j + 1; b++) if (grid.TryGetValue((a, b), out var l)) foreach (var k in l) if (pt[k].Dist(p) <= bd) { bd = pt[k].Dist(p); best = k; } if (best >= 0) return best; if (!grid.TryGetValue((i, j), out var c)) grid[(i, j)] = c = new(); c.Add(pt.Count); pt.Add(p); return pt.Count - 1; }
        var es = new Dictionary<(int, int), List<Edge>>(); for (int i = 0; i < ps.Count; i++)
        {
            var p = ps[i]; var c = cut[i].OrderBy(x => x).ToList(); for (int k = 0; k + 1 < c.Count; k++)
            {
                if (c[k + 1] - c[k] < 1e-9) continue; int a = Id(p.At(c[k]).P()), b = Id(p.At(c[k + 1]).P()); if (a == b) continue; var g = p.R == 0 ? 0 : Math.Tan((c[k + 1] - c[k]) / p.R / 4); if (a > b) (a, b, g) = (b, a, -g); if (!es.TryGetValue((a, b), out var l)) es[(a, b)] = l = new(); double half = pt[a].Dist(pt[b]) / 2;
                if (l.Find(x => Math.Abs(x.Bulge - g) * half <= 2 * tol) is { } same) same.Times++; else l.Add(new(a, b, g));
            }
        }
        return (pt, es.Values.SelectMany(x => x).ToList());
    }
    /// <summary>Every enclosed area of the network, smallest pieces only, without its loose ends.</summary>
    static List<List<Side>> Faces(List<Pt> p, List<Edge> es)
    {
        while (true)
        {
            var deg = new int[p.Count]; foreach (var e in es) { deg[e.A]++; deg[e.B]++; } var left = es.Where(e => deg[e.A] > 1 && deg[e.B] > 1).ToList(); if (left.Count < es.Count) { es = left; continue; } if (es.Count == 0) return new();
            // half edge 2i goes from A to B, 2i + 1 back; around a point they are sorted by where they lead, a curve by its bend
            Side S(int h) { var e = es[h / 2]; var s = new Side(p[e.A], p[e.B], e.Bulge); return h % 2 == 0 ? s : s.Flip(); } var sides = Enumerable.Range(0, 2 * es.Count).Select(S).ToArray(); int From(int h) => h % 2 == 0 ? es[h / 2].A : es[h / 2].B; var next = new int[sides.Length];
            foreach (var g in Enumerable.Range(0, sides.Length).GroupBy(From)) { double Curv(int h) => sides[h].Bulge == 0 ? 0 : Math.Sign(sides[h].Bulge) / sides[h].Radius(); var l = g.Select(h => (h, a: Math.Round(Geo.Norm(sides[h].Dir(0)), 7) % 6.2831853, c: Curv(h))).OrderBy(x => x.a).ThenBy(x => x.c).Select(x => x.h).ToList(); for (int i = 0; i < l.Count; i++) next[l[i] ^ 1] = l[(i - 1 + l.Count) % l.Count]; }
            var face = new int[sides.Length]; Array.Fill(face, -1); var r = new List<List<Side>>(); for (int h = 0; h < face.Length; h++) { if (face[h] >= 0) continue; var l = new List<Side>(); for (int k = h; face[k] < 0; k = next[k]) { face[k] = r.Count; l.Add(sides[k]); } r.Add(l); }
            var keep = Enumerable.Range(0, es.Count).Where(i => face[2 * i] != face[2 * i + 1]).Select(i => es[i]).ToList(); if (keep.Count < es.Count) { es = keep; continue; } return r.Where(l => Area(l) > 0).ToList();
        }
    }
    /// <summary>Joins sides that go on straight, or on the same arc.</summary>
    static List<Side> Tidy(List<Side> s, Func<Pt, bool>? keep = null)
    {
        var r = s.ToList(); for (int i = 0; i < r.Count && r.Count > 2; i++)
        {
            int j = (i + 1) % r.Count; Side a = r[i], b = r[j]; if (keep?.Invoke(a.B) == true || Math.Sign(a.Bulge) != Math.Sign(b.Bulge) || Math.Abs(Geo.Wrap(a.Dir(1) - b.Dir(0))) > 1e-6) continue; if (a.Bulge != 0 && (Math.Abs(a.Radius() - b.Radius()) > 1e-4 * a.Radius() || Math.Abs(a.Theta() + b.Theta()) > 6)) continue; r[i] = new(a.A, b.B, a.Bulge == 0 ? 0 : Math.Tan((a.Theta() + b.Theta()) / 4)); r.RemoveAt(j); if (j < i) i--; i--;
        }
        return r;
    }
    public static List<List<Side>> Loops(IEnumerable<Curves.Piece> src, double tol = .001) { var (p, e) = Net(src, tol); return Faces(p, e); }
    public static IEnumerable<Curves.Piece> Pieces(IEnumerable<Side> s) => s.Select(x => x.Piece());

    /// <summary>Parts of a parcel after cutting it along other lines.</summary>
    public static List<List<Side>> Cut(IReadOnlyList<Side> parcel, IEnumerable<Curves.Piece> by, double tol = 1e-4) { var o = Outline(parcel, .001); return Loops(Pieces(parcel).Concat(by), tol).Where(f => Geo.Inside(Inner(f), o)).ToList(); }
    /// <summary>One parcel from neighbours.</summary>
    public static List<Side> Merge(IEnumerable<IReadOnlyList<Side>> parcels, double tol = .001)
    {
        var (p, e) = Net(parcels.SelectMany(Pieces), tol); var f = Faces(p, e.Where(x => x.Times == 1).ToList()); if (f.Count != 1) throw new InvalidDataException(f.Count == 0 ? "Those parcels cover the same land." : "Those parcels do not share one boundary, or they enclose a gap."); return Tidy(f[0]);
    }

    /// <summary>Area on the left of the directed line through o. Exact, arcs included.</summary>
    public static double LeftOf(IReadOnlyList<Side> s, Pt o, double dir)
    {
        Pt u = Pt.Polar(dir), n = new(-u.Y, u.X); double sum = 0; foreach (var x in s)
        {
            var t = new List<double> { 0, 1 }; double a = (x.A - o).Dot(n), b = (x.B - o).Dot(n); if (x.Bulge == 0) { if (a * b < 0) t.Insert(1, a / (a - b)); }
            else { var c = x.Center(); double r = x.Radius(), d = -(c - o).Dot(n) / r, w = Math.Abs(x.Theta()); if (Math.Abs(d) < 1) { double m = n.Angle(), h = Math.Acos(d), s0 = (x.A - c).Angle(); foreach (var q in new[] { m + h, m - h }) { var f = Geo.Norm(x.Bulge > 0 ? q - s0 : s0 - q) / w; if (f > 1e-12 && f < 1 - 1e-12) t.Add(f); } t.Sort(); } }
            for (int i = 0; i + 1 < t.Count; i++) { if ((x.At((t[i] + t[i + 1]) / 2) - o).Dot(n) < 0) continue; Pt p = x.At(t[i]) - o, q = x.At(t[i + 1]) - o; sum += p.Cross(q) / 2; if (x.Bulge != 0) { double w = x.Theta() * (t[i + 1] - t[i]), r = x.Radius(); sum += r * r / 2 * (w - Math.Sin(w)); } }
        }
        return sum;
    }
    static Curves.Piece Chord(IReadOnlyList<Side> s, Pt o, double dir) { var b = Box.Of(Outline(s, .1)); var L = b.X1 - b.X0 + b.Y1 - b.Y0 + 10; var c = new Pt((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); var u = Pt.Polar(dir); var m = o + u * (c - o).Dot(u); return new(m - u * L, m + u * L, default, 0, 0, 0, null, null); }
    /// <summary>Splits so that the first part, on the left of the line, has the given area. The line keeps its direction and slides (pivot null), or turns about a point.</summary>
    public static (List<Side> Part, List<Side> Other) Take(IReadOnlyList<Side> s, double area, double dir, Pt? pivot = null)
    {
        double all = Area(s); if (!(area > 0 && area < all - 1e-6)) throw new InvalidDataException($"The area must be more than 0 and less than {all.ToString("0.00", Geo.Inv)} m²."); Pt o; if (pivot == null)
        {
            var u = Pt.Polar(dir); var n = new Pt(-u.Y, u.X); var w = Outline(s, .01).Select(p => p.Dot(n)).ToList(); var b = s[0].A; var at = b.Dot(n); double lo = w.Min() - 1, hi = w.Max() + 1; for (int i = 0; i < 80; i++) { var m = (lo + hi) / 2; if (LeftOf(s, b + n * (m - at), dir) > area) lo = m; else hi = m; } o = b + n * ((lo + hi) / 2 - at);
        }
        else
        {
            o = pivot.Value; double F(double a) => LeftOf(s, o, a) - area; const int n = 180; double a0 = dir, f0 = F(a0); bool ok = false; for (int i = 1; i <= n && !ok; i++) { double a1 = dir + 2 * Math.PI * i / n, f1 = F(a1); if (f0 == 0 || f0 * f1 < 0) { double lo = a0, hi = a1; for (int k = 0; k < 60; k++) { var m = (lo + hi) / 2; if (F(m) * f0 > 0) lo = m; else hi = m; } dir = (lo + hi) / 2; ok = true; } a0 = a1; f0 = f1; } if (!ok) throw new InvalidDataException("No line through that point gives this area.");
        }
        var f = Cut(s, new[] { Chord(s, o, dir) }); if (f.Count != 2) throw new InvalidDataException($"That line cuts the parcel into {f.Count} parts. Choose another direction."); var left = Pt.Polar(dir + Math.PI / 2); var i0 = (Inner(f[0]) - o).Dot(left) >= 0 ? 0 : 1; return (f[i0], f[1 - i0]);
    }
    /// <summary>Right-of-way of an alignment: the parts of a parcel inside the strip and outside it.</summary>
    public static (List<List<Side>> Road, List<List<Side>> Other) RightOfWay(IReadOnlyList<Side> parcel, Alignment al, double left, double right)
    {
        var by = new List<Curves.Piece>(); foreach (var off in new[] { -left, right }) by.AddRange(Beside(al, off)); foreach (var s in new[] { al.Start, al.End }) by.Add(new(al.At(s, -left), al.At(s, right), default, 0, 0, 0, null, null)); var road = new List<List<Side>>(); var rest = new List<List<Side>>();
        foreach (var f in Cut(parcel, by)) { var p = Inner(f); var (st, o) = al.Project(p); (st > al.Start && st < al.End && o > -left && o < right ? road : rest).Add(f); } return (road, rest);
    }
    /// <summary>Alignment at an offset (right positive): true lines and arcs, spirals in chords within about 1 mm.</summary>
    static IEnumerable<Curves.Piece> Beside(Alignment al, double off)
    {
        foreach (var e in al.Elems)
        {
            Pt P(double d) => e.At(d) + Pt.Polar(e.Heading(d) - Math.PI / 2, off); if (e.Kind == ElemKind.Line) { yield return new(P(0), P(e.L), default, 0, 0, 0, null, null); continue; }
            if (e.Kind == ElemKind.Arc) { var k = e.K0; var c = e.At(0) + Pt.Polar(e.H0 + Math.PI / 2, 1 / k); double r = Math.Abs(1 / k) + (k > 0 ? off : -off), w = e.L * Math.Abs(k); if (r <= 1e-6) throw new InvalidDataException("The strip is wider than a curve radius."); var (a, b) = k > 0 ? (P(0), P(e.L)) : (P(e.L), P(0)); yield return new(a, b, c, r, Geo.Norm((a - c).Angle()), w, null, null); continue; }
            double km = Math.Max(Math.Abs(e.K0), Math.Abs(e.K1)); int n = Math.Clamp((int)Math.Ceiling(e.L / Math.Sqrt(8 * .001 / Math.Max(km, 1e-9))), 2, 2000); for (int i = 0; i < n; i++) yield return new(P(e.L * i / n), P(e.L * (i + 1) / n), default, 0, 0, 0, null, null);
        }
    }

    // ---- reports ----
    static string F(double v, string f = "0.000") => v.ToString(f, Geo.Inv);
    public static string Angle(double a) { var s = (long)Math.Round(Math.Abs(a) * 180 / Math.PI * 3600); return $"{s / 3600}°{s / 60 % 60:00}'{s % 60:00}\""; }
    public static readonly string[] ListHead = { "Number", "Name", "Area m2", "Perimeter m", "Sides", "Note" };
    public static List<string[]> List(IEnumerable<ParcelEnt> p) => p.OrderBy(x => x.Number).Select(x => new[] { x.Number.ToString(Geo.Inv), x.Title(), F(x.Area(), "0.00"), F(x.Perimeter()), x.V.Length.ToString(Geo.Inv), x.Note }).ToList();
    public static readonly string[] InverseHead = { "Side", "Type", "Azimuth", "Length", "Radius", "Delta", "Chord", "End E", "End N" };
    public static List<string[]> Inverse(ParcelEnt p) => p.Sides().Select((s, i) => new[] { (i + 1).ToString(Geo.Inv), s.Bulge == 0 ? "Line" : s.Bulge > 0 ? "Curve left" : "Curve right", Geo.Azimuth((s.B - s.A).Angle()), F(s.Len()), s.Bulge == 0 ? "" : F(s.Radius()), s.Bulge == 0 ? "" : Angle(s.Theta()), s.Bulge == 0 ? "" : F(s.A.Dist(s.B)), F(s.B.X), F(s.B.Y) }).ToList();
    /// <summary>Goes round with the printed values only (directions to the second, lengths to dec places) and measures how far from the start it ends.</summary>
    public static (Pt Error, double Ratio, double Area) MapCheck(ParcelEnt p, int dec = 3)
    {
        double R(double v) => Math.Round(v, dec); double Sec(double a) => Math.Round(a * 180 / Math.PI * 3600) / 3600 * Math.PI / 180; var at = new Pt(0, 0); var l = new List<Side>(); double per = 0; foreach (var s in p.Sides()) { double az = Sec((s.B - s.A).Angle()), c = s.A.Dist(s.B); if (s.Bulge != 0) c = 2 * R(s.Radius()) * Math.Sin(Math.Abs(Sec(s.Theta())) / 2); else c = R(c); var q = at + Pt.Polar(az, c); l.Add(new(at, q, s.Bulge)); at = q; per += R(s.Len()); }
        return (at, at.Len() < 1e-9 ? double.PositiveInfinity : per / at.Len(), Area(l) + at.Cross(new Pt(0, 0)) / 2);
    }
    /// <summary>Every side once, also when two parcels share it.</summary>
    public static List<Side> Unique(IEnumerable<ParcelEnt> p, double tol = .001) { var (pt, e) = Net(p.SelectMany(x => Pieces(x.Sides())), tol); return e.Select(x => new Side(pt[x.A], pt[x.B], x.Bulge)).Select(s => s.Bulge < 0 ? s.Flip() : s).ToList(); }
}
