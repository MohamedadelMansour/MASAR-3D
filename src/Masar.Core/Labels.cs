namespace Masar.Core;

public enum LabelMode { Align, Keep, Line, Angle, Reset }

/// <summary>Arranges survey point labels so that they overlap neither each other nor a point marker.</summary>
public static class Labels
{
    public readonly record struct OBox(Pt O, double Angle, double W, double H)
    {
        public Pt[] Corners() { Pt u = Pt.Polar(Angle), v = new(-u.Y, u.X); return new[] { O, O + u * W, O + u * W + v * H, O + v * H }; }
        public bool Hits(OBox b)
        {
            Pt[] p = Corners(), q = b.Corners(); var o = O;
            foreach (var a in new[] { Angle, Angle + Math.PI / 2, b.Angle, b.Angle + Math.PI / 2 })
            { var d = Pt.Polar(a); double p0 = p.Min(x => (x - o).Dot(d)), p1 = p.Max(x => (x - o).Dot(d)), q0 = q.Min(x => (x - o).Dot(d)), q1 = q.Max(x => (x - o).Dot(d)); if (p1 <= q0 + 1e-9 || q1 <= p0 + 1e-9) return false; }
            return true;
        }
    }
    /// <summary>Estimated text width for digits and capitals, as a multiple of the height.</summary>
    public static double Width(string s) => s.Length * 0.85;
    static LabelPos Default(double h) => new(0.6 * h, 0.6 * h, 0);
    public static OBox Box(SurveyPoint p, double h, Func<string, double> width) { var l = p.Label ?? Default(h); return new(p.P() + new Pt(l.Dx, l.Dy), l.Angle, width(p.LabelText()) * h, h); }
    /// <summary>End of the leader line from a point to its label, or null when the label is right beside it.</summary>
    public static Pt? Leader(Pt p, OBox b, double h)
    {
        var c = b.Corners(); var f = Enumerable.Range(0, 4).Select(i => Geo.Closest(p, c[i], c[(i + 1) % 4])).MinBy(q => q.Dist(p)); return f.Dist(p) > 1.3 * h ? f : null;
    }
    /// <summary>Angle turned so that text reads left to right.</summary>
    public static double Upright(double a) { a = Geo.Wrap(a); return a > Math.PI / 2 + 1e-6 ? a - Math.PI : a <= -Math.PI / 2 + 1e-6 ? a + Math.PI : a; }

    sealed class Index
    {
        readonly double cell; readonly Dictionary<(long, long), List<(int Id, OBox B)>> g = new(); public Index(double c) => cell = c;
        IEnumerable<(long, long)> Cells(OBox b) { var x = Core.Box.Of(b.Corners()); for (var i = (long)Math.Floor(x.X0 / cell); i <= (long)Math.Floor(x.X1 / cell); i++) for (var j = (long)Math.Floor(x.Y0 / cell); j <= (long)Math.Floor(x.Y1 / cell); j++) yield return (i, j); }
        public void Add(int id, OBox b) { foreach (var c in Cells(b)) { if (!g.TryGetValue(c, out var l)) g[c] = l = new(); l.Add((id, b)); } }
        public bool Clear(OBox b, int self) { foreach (var c in Cells(b)) if (g.TryGetValue(c, out var l)) foreach (var (id, o) in l) if (id != self && o.Hits(b)) return false; return true; }
    }

    /// <summary>New label positions for the selected points (indexes into all). Touching = labels with no clear place left.</summary>
    public static (Dictionary<int, LabelPos?> Pos, int Moved, int Touching) Arrange(IReadOnlyList<SurveyPoint> all, IReadOnlyList<int> sel, double h, LabelMode mode, double angle = 0, Entity? line = null, Func<string, double>? width = null) { width ??= Width; return Arrange(all, sel, h, i => new(width(all[i].LabelText()) * h, h, h, Default(h), Array.Empty<(string, double, double, double, string?, double, string?)>()), mode, angle, line); }
    /// <summary>The same for labels that each have their own size; one without a label is not placed. h = usual height of a line.</summary>
    public static (Dictionary<int, LabelPos?> Pos, int Moved, int Touching) Arrange(IReadOnlyList<SurveyPoint> all, IReadOnlyList<int> sel, double h, Func<int, PointLabel?> face, LabelMode mode, double angle = 0, Entity? line = null)
    {
        var pos = new Dictionary<int, LabelPos?>(); if (mode == LabelMode.Reset) { foreach (var i in sel) pos[i] = null; return (pos, sel.Count(i => all[i].Label != null), 0); }
        var faces = Enumerable.Range(0, all.Count).Select(face).ToArray(); sel = sel.Where(i => faces[i] != null).ToList(); double W(int i) => faces[i]!.W; double Hh(int i) => faces[i]!.H; LabelPos Def(int i) => faces[i]!.Usual; var pick = sel.ToHashSet(); var cell = Math.Max(h, sel.Select(W).DefaultIfEmpty(h).Max());
        Index marks = new(cell), others = new(cell), now = new(cell), done = new(cell);
        for (int i = 0; i < all.Count; i++) { marks.Add(-1, new(all[i].P() - new Pt(.35 * h, .35 * h), 0, .7 * h, .7 * h)); if (!pick.Contains(i) && faces[i] is { } fc) others.Add(i, PointLook.Box(all[i], fc)); }
        var want = new Dictionary<int, LabelPos>(); var segs = line == null ? new() : Curves.Of(line);
        foreach (var i in sel)
        {
            double a = mode switch { LabelMode.Angle => Upright(angle), LabelMode.Line => Upright(Direction(line!, all[i].P(), angle)), _ => all[i].Label?.Angle ?? 0 };
            want[i] = mode == LabelMode.Keep ? all[i].Label ?? Def(i) : At(a, .6 * h, .6 * h);
        }
        if (mode == LabelMode.Align) foreach (var g in Groups(all, sel, 1.2 * cell)) Neat(all, g, h, W, Hh, Def, want);
        OBox B(int i, LabelPos l) => new(all[i].P() + new Pt(l.Dx, l.Dy), l.Angle, W(i), Hh(i));
        foreach (var i in sel) now.Add(i, B(i, want[i]));
        bool Free(int i, OBox b) => marks.Clear(b, -2) && others.Clear(b, i) && done.Clear(b, i);
        var rest = new List<int>(); int touching = 0;
        foreach (var i in sel) { var b = B(i, want[i]); if (Free(i, b) && now.Clear(b, i)) { pos[i] = want[i]; done.Add(i, b); } else rest.Add(i); }
        foreach (var i in rest)
        {
            var l = want[i]; if (!Free(i, B(i, l))) { if (Around(l.Angle, W(i), h, Hh(i)).FirstOrDefault(c => Free(i, B(i, c))) is { } c) l = c; else touching++; }
            pos[i] = l; done.Add(i, B(i, l));
        }
        bool Same(int i, LabelPos b) { var a = all[i].Label ?? Def(i); return Math.Abs(a.Dx - b.Dx) + Math.Abs(a.Dy - b.Dy) < 1e-6 && Math.Abs(a.Angle - b.Angle) < 1e-9; }
        return (pos, sel.Count(i => !Same(i, pos[i]!)), touching);
    }
    static LabelPos At(double a, double along, double up) { Pt u = Pt.Polar(a), o = u * along + new Pt(-u.Y, u.X) * up; return new(o.X, o.Y, a); }
    static IEnumerable<LabelPos> Around(double a, double w, double h, double t)
    {
        for (int k = 0; k < 25; k++)
        {
            double g = .6 * h + k * .8 * h;
            foreach (var (x, y) in new[] { (g, g), (-w / 2, g), (-w - g, g), (g, -t / 2), (-w - g, -t / 2), (g, -g - t), (-w / 2, -g - t), (-w - g, -g - t), (0, g), (-w, g), (0, -g - t), (-w, -g - t) }) yield return At(a, x, y);
        }
    }
    static double Direction(Entity e, Pt p, double def)
    {
        double bd = double.MaxValue, a = def; foreach (var q in Curves.Of(e)) { double d = q.R == 0 ? Geo.SegDist(p, q.A, q.B) : Math.Abs(p.Dist(q.C) - q.R); if (d < bd) { bd = d; a = q.R == 0 ? (q.B - q.A).Angle() : (p - q.C).Angle() + Math.PI / 2; } }
        return a;
    }

    /// <summary>Points linked by gaps of at most d.</summary>
    public static List<List<int>> Groups(IReadOnlyList<SurveyPoint> all, IReadOnlyList<int> sel, double d)
    {
        var cell = new Dictionary<(long, long), List<int>>(); (long, long) K(int i) => ((long)Math.Floor(all[i].E / d), (long)Math.Floor(all[i].N / d)); var r = new List<List<int>>(); var seen = new HashSet<int>();
        foreach (var i in sel) { if (!cell.TryGetValue(K(i), out var l)) cell[K(i)] = l = new(); l.Add(i); }
        foreach (var s in sel)
        {
            if (!seen.Add(s)) continue; var g = new List<int> { s };
            for (int q = 0; q < g.Count; q++) { var (x, y) = K(g[q]); for (long a = x - 1; a <= x + 1; a++) for (long b = y - 1; b <= y + 1; b++) if (cell.TryGetValue((a, b), out var l)) foreach (var j in l) if (all[j].P().Dist(all[g[q]].P()) <= d && seen.Add(j)) g.Add(j); }
            r.Add(g);
        }
        return r;
    }

    static void Neat(IReadOnlyList<SurveyPoint> all, List<int> g, double h, Func<int, double> W, Func<int, double> T, Func<int, LabelPos> def, Dictionary<int, LabelPos> want)
    {
        if (g.Count == 1) { want[g[0]] = def(g[0]); return; } Pt P(int i) => all[i].P();
        // walk from the end farthest from the middle, always to the nearest point left
        var mid = new Pt(g.Average(i => P(i).X), g.Average(i => P(i).Y)); var left = new List<int>(g); var chain = new List<int> { left.MaxBy(i => P(i).Dist(mid)) }; left.Remove(chain[0]);
        if (g.Count <= 3000) while (left.Count > 0) { var n = left.MinBy(i => P(i).Dist(P(chain[^1]))); left.Remove(n); chain.Add(n); }
        var cuts = new SortedSet<int> { 0, chain.Count - 1 };
        void Split(int a, int b) { double m = 0; int at = -1; for (int i = a + 1; i < b; i++) { var d = Geo.SegDist(P(chain[i]), P(chain[a]), P(chain[b])); if (d > m) { m = d; at = i; } } if (m > .75 * h) { cuts.Add(at); Split(a, at); Split(at, b); } }
        if (left.Count == 0) Split(0, chain.Count - 1); var c = cuts.ToList();
        if (left.Count == 0 && (g.Count >= 3 && g.Count >= 2.5 * (c.Count - 1) || g.Count == 2))
        {
            for (int k = 0; k + 1 < c.Count; k++)
            {
                Pt dir = P(chain[c[k + 1]]) - P(chain[c[k]]); double a = g.Count == 2 ? 0 : Upright(dir.Angle()); var u = Pt.Polar(a); var run = chain.GetRange(k == 0 ? 0 : c[k] + 1, c[k + 1] - (k == 0 ? -1 : c[k])).OrderBy(i => P(i).Dot(u)).ToList();
                bool dense = run.Zip(run.Skip(1)).Any(q => (P(q.Second) - P(q.First)).Dot(u) < W(q.First) + .3 * h); for (int i = 0; i < run.Count; i++) want[run[i]] = At(a, .3 * h, dense && i % 2 == 1 ? -.6 * h - T(run[i]) : .6 * h);
            }
            return;
        }
        double top = g.Max(i => P(i).Y), bot = g.Min(i => P(i).Y); var ys = g.OrderByDescending(i => P(i).Y).ToList(); int half = (g.Count + 1) / 2;
        void Row(List<int> r, double y) { r = r.OrderBy(i => P(i).X).ToList(); double w = r.Sum(W) + (r.Count - 1) * h, x = (g.Min(i => P(i).X) + g.Max(i => P(i).X) - w) / 2; foreach (var i in r) { want[i] = new(x - P(i).X, y - P(i).Y, 0); x += W(i) + h; } }
        if (g.Count <= 12) { Row(ys.Take(half).ToList(), top + .8 * h); Row(ys.Skip(half).ToList(), bot - .8 * h - g.Max(T)); } else foreach (var i in g) want[i] = def(i);
    }
}
