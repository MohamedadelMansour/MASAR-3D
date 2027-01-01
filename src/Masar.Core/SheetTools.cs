namespace Masar.Core;

/// <summary>Several pieces on a sheet that are picked, moved and erased together: a table, a leader with its text.</summary>
public record GroupEnt(Entity[] Items) : Compound
{
    protected override IReadOnlyList<Entity> Make() => Items.Select(e => e.Layer == "0" ? e with { Layer = Layer, Color = e.Color ?? Color } : e).ToList();
    public override Entity Apply(Xf m) => this with { Items = Items.Select(e => e.Apply(m)).ToArray() };
    public override IReadOnlyList<Vtx> Grips() { var b = Bounds(); return b.IsEmpty() ? Array.Empty<Vtx>() : new Vtx[] { new(b.X0, b.Y0) }; }
    public override Entity MoveGrip(int i, Vtx to) { var b = Bounds(); return b.IsEmpty() ? this : Apply(Xf.Move(to.P() - new Pt(b.X0, b.Y0))); }
}

/// <summary>Helpers for sheets: arrangements of windows, coordinate grid, lining up, fields in texts.</summary>
public static class SheetTools
{
    public static readonly string[] Splits = { "One", "Two side by side", "Two, one above the other", "Three, large at the left", "Three, large at the top", "Four" };
    /// <summary>Windows that fill the box, in the arrangement with that name.</summary>
    public static List<Box> Split(Box f, string kind, double gap)
    {
        double w = f.X1 - f.X0, h = f.Y1 - f.Y0, mx = f.X0 + (w - gap) / 2, my = f.Y0 + (h - gap) / 2, bx = f.X0 + (w - gap) * 2 / 3, by = f.Y1 - (h - gap) * 2 / 3; if (gap < 0 || w - gap < 30 || h - gap < 30) throw new InvalidDataException("There is no room for the windows with that gap.");
        return kind switch
        {
            "One" => new() { f }, "Two side by side" => new() { new(f.X0, f.Y0, mx, f.Y1), new(mx + gap, f.Y0, f.X1, f.Y1) }, "Two, one above the other" => new() { new(f.X0, my + gap, f.X1, f.Y1), new(f.X0, f.Y0, f.X1, my) },
            "Three, large at the left" => new() { new(f.X0, f.Y0, bx, f.Y1), new(bx + gap, my + gap, f.X1, f.Y1), new(bx + gap, f.Y0, f.X1, my) }, "Three, large at the top" => new() { new(f.X0, by, f.X1, f.Y1), new(f.X0, f.Y0, mx, by - gap), new(mx + gap, f.Y0, f.X1, by - gap) },
            "Four" => new() { new(f.X0, my + gap, mx, f.Y1), new(mx + gap, my + gap, f.X1, f.Y1), new(f.X0, f.Y0, mx, my), new(mx + gap, f.Y0, f.X1, my) }, _ => throw new InvalidDataException($"Unknown arrangement \"{kind}\".")
        };
    }
    /// <summary>Grid step that gives lines 50 to 125 mm apart on the paper.</summary>
    public static double AutoGrid(double scale) { double t = scale / 1000 * 50, p = Math.Pow(10, Math.Floor(Math.Log10(t))); foreach (var k in new[] { 1, 2, 5, 10 }) if (k * p >= t * .999) return k * p; return 10 * p; }
    /// <summary>Crosses at round coordinates, ticks at the border and their values, in paper millimetres.</summary>
    public static List<Entity> Grid(SheetView v)
    {
        var r = new List<Entity>(); if (!(v.Grid > 0)) return r; var o = v.Outline(); var w = Box.Of(o.Select(v.ToWorld)); double s = v.Grid; if ((w.X1 - w.X0) / s > 200 || (w.Y1 - w.Y0) / s > 200) return r; const double th = 1.8;
        void L(Pt a, Pt b) => r.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b)));
        for (int k = 0; k < 2; k++)
        {
            double a = k == 0 ? w.X0 : w.Y0, b = k == 0 ? w.X1 : w.Y1;
            for (var i = (long)Math.Ceiling(a / s - 1e-9); i * s <= b + 1e-9; i++)
            {
                Pt p = v.ToPaper(k == 0 ? new(i * s, w.Y0) : new(w.X0, i * s)), q = v.ToPaper(k == 0 ? new(i * s, w.Y1) : new(w.X1, i * s)); var len = p.Dist(q); if (len < 1e-6) continue; var u = (q - p) * (1 / len); if (u.X < -1e-9 || Math.Abs(u.X) <= 1e-9 && u.Y < 0) { (p, q) = (q, p); u *= -1; } var n = new Pt(-u.Y, u.X);
                var at = new List<double>(); for (int e = 0; e < o.Length; e++) { Pt c = o[e] - p, d = o[(e + 1) % o.Length] - p; double y0 = c.Dot(n), y1 = d.Dot(n); if (y0 > 0 != y1 > 0) at.Add(c.Dot(u) + (d.Dot(u) - c.Dot(u)) * y0 / (y0 - y1)); } at.Sort(); if (at.Count < 2) continue;
                for (int e = 0; e + 1 < at.Count; e += 2) { if (at[e + 1] - at[e] < 8) continue; L(p + u * at[e], p + u * (at[e] + 4)); L(p + u * (at[e + 1] - 4), p + u * at[e + 1]); }
                var t = (k == 0 ? "E " : "N ") + (i * s).ToString("0.###", Geo.Inv); if (at[1] - at[0] > TextEnt.Wide(t, null) * th + 8) r.Add(new TextEnt(Vtx.Of(p + u * (at[0] + 1) + n * .6), th, u.Angle(), t));
            }
        }
        double c1 = Math.Cos(v.Twist) * 2, s1 = Math.Sin(v.Twist) * 2;
        for (var i = (long)Math.Ceiling(w.X0 / s - 1e-9); i * s <= w.X1 + 1e-9; i++) for (var j = (long)Math.Ceiling(w.Y0 / s - 1e-9); j * s <= w.Y1 + 1e-9; j++)
        { var p = v.ToPaper(new(i * s, j * s)); if (p.X < v.X + 2 || p.X > v.X + v.W - 2 || p.Y < v.Y + 2 || p.Y > v.Y + v.H - 2 || !v.Has(p)) continue; L(p - new Pt(c1, s1), p + new Pt(c1, s1)); L(p - new Pt(-s1, c1), p + new Pt(-s1, c1)); }
        return r;
    }
    /// <summary>Moves the drawing inside a window until the same place of it lies at the same height (or the same distance from the left) as in the other window.</summary>
    public static SheetView LineUp(SheetView v, SheetView with, bool across) { var a = v.ToPaper(with.Center); var b = with.ToPaper(with.Center); var by = across ? new Pt(0, b.Y - a.Y) : new Pt(b.X - a.X, 0); var mid = new Pt(v.X + v.W / 2, v.Y + v.H / 2); return v with { Center = v.ToWorld(mid - by) }; }
    public static readonly string[] Fields = { "{sheet}", "{sheets}", "{name}", "{number}", "{title}", "{rev}", "{date}", "{scale}" };
    /// <summary>The notes with their fields filled in.</summary>
    public static IEnumerable<Entity> Written(Layout l, int number, int count)
    {
        string F(string s) => !s.Contains('{') ? s : s.Replace("{sheets}", count.ToString(Geo.Inv)).Replace("{sheet}", number.ToString(Geo.Inv)).Replace("{name}", l.Name).Replace("{number}", l.Title.Number).Replace("{title}", l.Title.Drawing == "" ? l.Name : l.Title.Drawing).Replace("{rev}", l.Title.Rev).Replace("{date}", l.Title.Date).Replace("{scale}", string.Join(", ", l.Views.Select(v => "1:" + v.Scale.ToString("0.###", Geo.Inv)).Distinct()));
        Entity W(Entity e) => e switch { MTextEnt m when m.Text.Contains('{') => m with { Text = F(m.Text) }, TextEnt t when t.Text.Contains('{') => t with { Text = F(t.Text) }, GroupEnt g when g.Items.Any(x => x is MTextEnt or TextEnt && W(x) != x) => g with { Items = g.Items.Select(W).ToArray() }, _ => e };
        return l.Notes.Select(W);
    }
    // ---- things on a sheet by number: windows 0.., notes 1000.., charts SheetTools.Chart.. ----
    /// <summary>First number of a profile or section on a sheet; windows count from 0 and notes from 1000, and a frame read from DWG can have thousands of them.</summary>
    public const int Chart = 1_000_000;
    public static bool Has(Layout l, int id) => id >= 0 && (id < 1000 ? id < l.Views.Length : id < SheetTools.Chart ? id - 1000 < l.Notes.Length : id - SheetTools.Chart < l.Charts.Length);
    public static Box BoxOf(Layout l, int id) => id >= SheetTools.Chart ? l.Charts[id - SheetTools.Chart] is var c ? new(c.X, c.Y, c.X + c.W, c.Y + c.H) : default : id >= 1000 ? l.Notes[id - 1000].Bounds() : l.Views[id] is var v ? new(v.X, v.Y, v.X + v.W, v.Y + v.H) : default;
    /// <summary>What a box takes, drawn from a to b: to the right what lies wholly in it, to the left what it touches. A window or profile around the box is not touched by it.</summary>
    public static IEnumerable<int> InBox(Layout l, Pt a, Pt b)
    {
        var q = Box.Of(new[] { a, b }); var c = Area.Rect(a, b); bool cross = b.X < a.X;
        foreach (var i in Ids(l)) { var o = BoxOf(l, i); if (q.Has(o) || cross && o.Hits(q) && !o.Has(q) && !(i is >= 1000 and < SheetTools.Chart)) yield return i; else if (cross && i is >= 1000 and < SheetTools.Chart && o.Hits(q) && Area.Touches(l.Notes[i - 1000], c)) yield return i; }
    }
    public static IEnumerable<int> Ids(Layout l) => Enumerable.Range(0, l.Views.Length).Concat(Enumerable.Range(1000, l.Notes.Length)).Concat(Enumerable.Range(SheetTools.Chart, l.Charts.Length));
    public static Layout Move(Layout l, IReadOnlyDictionary<int, Pt> by) => l with { Views = l.Views.Select((v, i) => by.TryGetValue(i, out var d) ? v with { X = v.X + d.X, Y = v.Y + d.Y } : v).ToArray(), Notes = l.Notes.Select((e, i) => by.TryGetValue(1000 + i, out var d) ? e.Apply(Xf.Move(d)) : e).ToArray(), Charts = l.Charts.Select((c, i) => by.TryGetValue(SheetTools.Chart + i, out var d) ? c with { X = c.X + d.X, Y = c.Y + d.Y } : c).ToArray() };
    public static Layout Remove(Layout l, ICollection<int> ids) => l with { Views = l.Views.Where((_, i) => !ids.Contains(i)).ToArray(), Notes = l.Notes.Where((_, i) => !ids.Contains(1000 + i)).ToArray(), Charts = l.Charts.Where((_, i) => !ids.Contains(SheetTools.Chart + i)).ToArray() };
    /// <summary>Adds copies of the chosen things of one sheet to another (or the same) and names their new numbers.</summary>
    public static (Layout Sheet, int[] New) Copy(Layout from, IEnumerable<int> ids, Layout to, Pt by)
    {
        var s = ids.Distinct().Order().ToList(); var m = Move(from, s.ToDictionary(i => i, _ => by)); var v = s.Where(i => i < 1000).Select(i => m.Views[i]).ToList(); var n = s.Where(i => i is >= 1000 and < SheetTools.Chart).Select(i => m.Notes[i - 1000]).ToList(); var c = s.Where(i => i >= SheetTools.Chart).Select(i => m.Charts[i - SheetTools.Chart]).ToList();
        return (to with { Views = to.Views.Concat(v).ToArray(), Notes = to.Notes.Concat(n).ToArray(), Charts = to.Charts.Concat(c).ToArray() }, v.Select((_, i) => to.Views.Length + i).Concat(n.Select((_, i) => 1000 + to.Notes.Length + i)).Concat(c.Select((_, i) => SheetTools.Chart + to.Charts.Length + i)).ToArray());
    }
    public static readonly string[] Lines_ = { "Left", "Centre", "Right", "Top", "Middle", "Bottom", "Equal gaps across", "Equal gaps down" };
    /// <summary>How far each chosen thing moves to stand in line; the last one chosen stays where it is.</summary>
    public static Dictionary<int, Pt> InLine(Layout l, IReadOnlyList<int> ids, string how)
    {
        var b = ids.ToDictionary(i => i, i => BoxOf(l, i)); if (how.StartsWith("Equal"))
        {
            bool x = how == Lines_[6]; double Lo(Box q) => x ? q.X0 : q.Y0; double Hi(Box q) => x ? q.X1 : q.Y1; var o = ids.OrderBy(i => Lo(b[i])).ToList(); var r = o.ToDictionary(i => i, _ => new Pt(0, 0)); if (o.Count < 3) return r; double gap = (b.Values.Max(Hi) - b.Values.Min(Lo) - b.Values.Sum(q => Hi(q) - Lo(q))) / (o.Count - 1), at = Lo(b[o[0]]);
            foreach (var i in o) { var d = at - Lo(b[i]); r[i] = x ? new(d, 0) : new(0, d); at += Hi(b[i]) - Lo(b[i]) + gap; } return r;
        }
        var k = b[ids[^1]]; return ids.ToDictionary(i => i, i => b[i] is var q ? how switch { "Left" => new Pt(k.X0 - q.X0, 0), "Right" => new(k.X1 - q.X1, 0), "Centre" => new((k.X0 + k.X1 - q.X0 - q.X1) / 2, 0), "Top" => new(0, k.Y1 - q.Y1), "Bottom" => new(0, k.Y0 - q.Y0), _ => new(0, (k.Y0 + k.Y1 - q.Y0 - q.Y1) / 2) } : default);
    }
    /// <summary>Where a content of w x h mm lands on a page, and the part of it that can be printed.</summary>
    public static (Box Content, Box Seen) Place(double w, double h, double pw, double ph, double margin, bool centre, double dx, double dy) { double x = centre ? (pw - w) / 2 : margin + dx, y = centre ? (ph - h) / 2 : margin + dy; return (new(x, y, x + w, y + h), new(Math.Max(x, margin), Math.Max(y, margin), Math.Min(x + w, pw - margin), Math.Min(y + h, ph - margin))); }
    /// <summary>Arrow, line and text; the first point is the arrow head, the text hangs at the last one.</summary>
    public static GroupEnt Leader(IReadOnlyList<Pt> p, double h, string text)
    {
        var r = new List<Entity>(); var d = p[1] - p[0]; d *= 1 / Math.Max(d.Len(), 1e-9); var n = new Pt(-d.Y, d.X); r.Add(new HatchEnt(new[] { new[] { p[0], p[0] + d * h + n * (h / 5), p[0] + d * h - n * (h / 5) } }, 0) { Full = true }); r.Add(new PolyEnt(p.Select(q => Vtx.Of(q)).ToArray()));
        bool left = p[^1].X < p[^2].X; var e = p[^1] + new Pt(left ? -h : h, 0); r.Add(new LineEnt(Vtx.Of(p[^1]), Vtx.Of(e))); var w = text.Split('\n').Max(x => TextEnt.Wide(x, null)) * h; r.Add(new MTextEnt(Vtx.Of(e + new Pt(left ? -w - h * .4 : h * .4, h / 2)), h, 0, text)); return new(r.ToArray());
    }
}
