namespace Masar.Core;

/// <summary>Window on the drawing, placed on a sheet. X, Y, W, H in paper millimetres from the lower left corner; Scale is 1 : Scale; Center in drawing coordinates; Twist as in the plan view.</summary>
public sealed record SheetView(double X, double Y, double W, double H, Pt Center, double Scale)
{
    public double Twist { get; init; }
    /// <summary>Number by which dimensions know the window; 0 = none needs it.</summary>
    public int Id { get; init; }
    /// <summary>Layers not shown in this window only.</summary>
    public string[] Frozen { get; init; } = Array.Empty<string>();
    public bool Border { get; init; } = true;
    public bool North { get; init; }
    public bool Bar { get; init; }
    public bool Locked { get; init; }
    public bool Points { get; init; } = true;
    public bool Contours { get; init; } = true;
    public bool Tin { get; init; }
    public MatchLine[] Matches { get; init; } = Array.Empty<MatchLine>();
    /// <summary>Shape of a window that is not a rectangle, as fractions of its width and height; empty = rectangle.</summary>
    public Pt[] Clip { get; init; } = Array.Empty<Pt>();
    /// <summary>Metres between the lines of the coordinate grid; 0 = none.</summary>
    public double Grid { get; init; }
    /// <summary>Border of the window in paper millimetres.</summary>
    public Pt[] Outline() => Clip.Length > 2 ? Clip.Select(p => new Pt(X + p.X * W, Y + p.Y * H)).ToArray() : new Pt[] { new(X, Y), new(X + W, Y), new(X + W, Y + H), new(X, Y + H) };
    /// <summary>Paper millimetres to drawing metres and back.</summary>
    public Pt ToWorld(Pt mm) { Pt d = (mm - new Pt(X + W / 2, Y + H / 2)) * (Scale / 1000); double c = Math.Cos(Twist), s = Math.Sin(Twist); return Center + new Pt(d.X * c + d.Y * s, d.Y * c - d.X * s); }
    public Pt ToPaper(Pt w) { var d = (w - Center) * (1000 / Scale); double c = Math.Cos(Twist), s = Math.Sin(Twist); return new Pt(X + W / 2, Y + H / 2) + new Pt(d.X * c - d.Y * s, d.X * s + d.Y * c); }
    public bool Has(Pt mm) => mm.X >= X && mm.X <= X + W && mm.Y >= Y && mm.Y <= Y + H && (Clip.Length < 3 || Geo.Inside(mm, Outline()));
}
public sealed record TitleBlock(string Company = "", string Project = "", string Drawing = "", string Number = "", string Drawn = "", string Checked = "", string Date = "", string Rev = "0") { public bool On { get; init; } = true; /// <summary>Picture beside the company name, and its width divided by its height.</summary>
    public string? Logo { get; init; } public double LogoRatio { get; init; } = 1; }
/// <summary>A sheet of paper: windows on the drawing, notes in millimetres and a title block.</summary>
public sealed record Layout(string Name, double W, double H, SheetView[] Views, Entity[] Notes, TitleBlock Title) 
{
    public double Margin { get; init; } = 10;
    public SheetChart[] Charts { get; init; } = Array.Empty<SheetChart>();
    /// <summary>The <see cref="SheetSet"/> that made this sheet, and the drawing title it gave.</summary>
    public string? Set { get; init; }
    public string? Auto { get; init; }
}

public static class Sheets
{
    public static readonly double[] Scales = { 50, 100, 200, 250, 500, 1000, 1250, 2000, 2500, 5000, 10000, 20000, 25000, 50000 };
    /// <summary>Height of the title block along the lower edge.</summary>
    public const double Band = 24;
    public static Box Free(Layout l) { double m = l.Margin; return new(m, m + (l.Title.On ? Band : 0), l.W - m, l.H - m); }
    /// <summary>Smallest usual scale number at which the box fits in the window.</summary>
    public static double Fit(double bw, double bh, double w, double h) { var need = Math.Max(bw / w, bh / h) * 1000; return Scales.FirstOrDefault(s => s >= need * .9999, Math.Ceiling(need / 10000) * 10000); }
    public static Layout New(string name, double w, double h, Box draw, TitleBlock t)
    {
        var l = new Layout(name, w, h, Array.Empty<SheetView>(), Array.Empty<Entity>(), t); var f = Free(l); f = f.Grow(-3); if (draw.IsEmpty()) draw = new(0, 0, 100, 100); double vw = f.X1 - f.X0, vh = f.Y1 - f.Y0;
        return l with { Views = new[] { new SheetView(f.X0, f.Y0, vw, vh, new((draw.X0 + draw.X1) / 2, (draw.Y0 + draw.Y1) / 2), Fit(Math.Max(draw.X1 - draw.X0, 1e-3), Math.Max(draw.Y1 - draw.Y0, 1e-3), vw, vh)) { North = true, Bar = true } } };
    }
    /// <summary>As AutoCAD makes one: empty paper with one window on the drawing; no frame, title block, north arrow or scale bar.</summary>
    public static Layout Plain(string name, double w, double h, Box draw, TitleBlock? t = null) { var l = New(name, w, h, draw, (t ?? new()) with { On = false }); return l with { Margin = 0, Views = l.Views.Select(v => v with { North = false, Bar = false }).ToArray() }; }
    public static double BarStep(double scale) { double t = scale / 1000 * 15, p = Math.Pow(10, Math.Floor(Math.Log10(t))); foreach (var k in new[] { 1, 2, 5, 10 }) if (k * p >= t * .999) return k * p; return 10 * p; }
    /// <summary>Frame, title block, north arrows and scale bars in paper millimetres.</summary>
    public static List<Entity> Frame(Layout l, int number, int count, TextLook? look = null) => TextLooks.Wear(look?.Font, () => Frame(l, number, count, (look?.Mm ?? 2.5) / 2.5)).ToList();
    static List<Entity> Frame(Layout l, int number, int count, double size)
    {
        var r = new List<Entity>(); double m = l.Margin; void L(double a, double b, double c, double d) => r.Add(new LineEnt(new(a, b), new(c, d))); void Rect(double a, double b, double c, double d) => r.Add(new PolyEnt(Area.Rect(new(a, b), new(c, d)).Select(p => Vtx.Of(p)).ToArray(), true));
        void T(double x, double y, double h, string s, double room = 0) { if (s == "") return; h *= size; var w = TextEnt.Wide(s, null) * h; r.Add(new TextEnt(new(x, y), h, 0, s) { Wf = room > 0 && w > room ? Math.Max(.3, room / w) : 1 }); } void Solid(params Pt[] p) => r.Add(new HatchEnt(new[] { p }, 0) { Full = true });
        if (m > 0) Rect(m, m, l.W - m, l.H - m);
        if (l.Title.On)
        {
            var t = l.Title; double y = m, top = m + Band, w = l.W - 2 * m, x = m; L(m, top, l.W - m, top); var sc = l.Charts.Length > 0 && l.Views.All(v => l.Charts.Any(c => c.Scale == v.Scale)) ? l.Charts.Select(Charts.Ratio).Distinct().ToList() : l.Views.Select(v => "1:" + Num(v.Scale)).Concat(l.Charts.Select(Charts.Ratio)).Distinct().ToList(); var cells = new (double K, (string, string)[] F)[] { (.24, new[] { ("COMPANY", t.Company) }), (.24, new[] { ("PROJECT", t.Project) }), (.24, new[] { ("DRAWING", t.Drawing == "" ? l.Name : t.Drawing) }), (.14, new[] { ("DRAWN", t.Drawn), ("CHECKED", t.Checked), ("DATE", t.Date) }), (.14, new[] { ("SCALE", sc.Count switch { 0 => "", 1 => sc[0], _ => "AS SHOWN" }), ("DRAWING NO.", t.Number), ("SHEET / REV", $"{number} of {count}" + (t.Rev == "" ? "" : $" / {t.Rev}")) }) };
            foreach (var (k, f) in cells)
            {
                double cw = w * k; if (x > m) L(x, y, x, top); if (x == m && t.Logo is { } logo && t.LogoRatio > 0) { double room = t.Company == "" ? cw - 4 : cw * .45, lh = Math.Min(Band - 4, room / t.LogoRatio), lw = lh * t.LogoRatio; r.Add(new ImageEnt(logo, new(x + 2 + (t.Company == "" ? (room - lw) / 2 : 0), y + (Band - lh) / 2), new(lw, 0), new(0, lh))); if (t.Company != "") { double tx = x + lw + 4; T(tx, top - 4, 2, f[0].Item1); T(tx, y + 8, 4, f[0].Item2, cw - lw - 6); } }
                else if (f.Length == 1) { T(x + 2, top - 4, 2, f[0].Item1); T(x + 2, y + 8, 4, f[0].Item2, cw - 4); } else for (int i = 0; i < f.Length; i++) { double b = top - Band / f.Length * (i + 1); if (i > 0) L(x, b + Band / f.Length, x + cw, b + Band / f.Length); T(x + 1.5, b + 5 + Math.Max(0, size - 1) * 2.5, 1.6, f[i].Item1); T(x + 1.5, b + 1.5 - Math.Max(0, size - 1) * 2, 2.5, f[i].Item2, cw - 3); }
                x += cw;
            }
        }
        foreach (var v in l.Views)
        {
            r.AddRange(Planner.Matches(v)); if (v.Border) r.Add(new PolyEnt(v.Outline().Select(p => Vtx.Of(p)).ToArray(), true)); r.AddRange(SheetTools.Grid(v));
            if (v.North) { var c = new Pt(v.X + v.W - 12, v.Y + v.H - 14); Pt n = Pt.Polar(Math.PI / 2 + v.Twist), e = new(n.Y, -n.X); Solid(c + n * 9, c - n * 5 - e * 4, c - n * 2); r.Add(new PolyEnt(new[] { c + n * 9, c - n * 5 + e * 4, c - n * 2 }.Select(p => Vtx.Of(p)).ToArray(), true)); var q = c - n * 9; T(q.X - TextEnt.Wide("N", null) * 1.75, q.Y - 1.75, 3.5, "N"); }
            if (v.Bar) { double s = BarStep(v.Scale), w = s * 1000 / v.Scale, x = v.X + 6, y = v.Y + 5; for (int i = 0; i < 4; i++) { if (i % 2 == 0) Solid(new(x + i * w, y), new(x + (i + 1) * w, y), new(x + (i + 1) * w, y + 1.5), new(x + i * w, y + 1.5)); else Rect(x + i * w, y, x + (i + 1) * w, y + 1.5); } for (int i = 0; i <= 4; i += 2) { var t = Num(i * s) + (i == 4 ? " m" : ""); T(x + i * w - TextEnt.Wide(Num(i * s), null), y + 2.5, 2, t); } var last = Num(4 * s); var gap = size == 1 && TextEnt.Own == null ? 6 : Math.Max(6, TextEnt.Wide(last + " m", null) * 2 * size - TextEnt.Wide(last, null) + 1.5); T(x + 4 * w + gap, y, 2.5, "1:" + Num(v.Scale)); }
        }
        return r;
    }
    static string Num(double v) => v.ToString("0.###", Geo.Inv);
}
