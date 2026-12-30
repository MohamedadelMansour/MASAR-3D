using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>What a size is measured in: mm on paper times the drawing scale, metres of the model, or pixels of the screen.</summary>
public enum SizeBy { Paper, Model, Screen }
/// <summary>How survey points are drawn. Marker is one of <see cref="PointLook.Markers"/>; Block, when given, is drawn instead.</summary>
public sealed record PointStyle(string Name)
{
    public string Marker { get; init; } = "Plus";
    public string? Block { get; init; }
    /// <summary>"None", "Circle" or "Square" around the sign.</summary>
    public string Around { get; init; } = "None";
    public double Size { get; init; } = 2;
    public SizeBy By { get; init; }
    public double Angle { get; init; }
    /// <summary>#RRGGBB; null = colour of the layer.</summary>
    public string? Color { get; init; }
}
/// <summary>One component of a label: words and fields such as &lt;Elevation:2&gt;, height in mm on paper, own colour. It stands in the stack of the label, or is anchored to the point or to another component.</summary>
public sealed record LabelLine(string Text, double Height = 2, string? Color = null)
{
    public string? Name { get; init; }
    /// <summary>Null = the font of the style.</summary>
    public string? Font { get; init; }
    public bool Underline { get; init; }
    public bool Hidden { get; init; }
    /// <summary>Null = stacked with the other lines; "" = the point; otherwise the name of a component.</summary>
    public string? Anchor { get; init; }
    /// <summary>The spot of the anchor, and the spot of this text that is put on it: one of <see cref="PointLook.Spots"/>.</summary>
    public string? AnchorAt { get; init; }
    public string? Attach { get; init; }
    /// <summary>Shift from the anchor, mm on paper.</summary>
    public double Dx { get; init; }
    public double Dy { get; init; }
    /// <summary>Turn within the label, radians.</summary>
    public double Angle { get; init; }
    /// <summary>Left, Center or Right for texts of several rows; null = as the text is attached.</summary>
    public string? Align { get; init; }
}
/// <summary>What the label of a survey point says and where it stands.</summary>
public sealed record PointLabelStyle(string Name, LabelLine[] Lines)
{
    /// <summary>One of <see cref="PointLook.Places"/>.</summary>
    public string Place { get; init; } = "Right above";
    /// <summary>Distance from the point, mm on paper.</summary>
    public double Gap { get; init; } = 1;
    public double Angle { get; init; }
    public string? Color { get; init; }
    public string? Font { get; init; }
    /// <summary>Stays horizontal instead of turning with its object; not for survey points.</summary>
    public bool Level { get; init; }
    public bool Frame { get; init; }
    /// <summary>Hides what lies under the label.</summary>
    public bool Mask { get; init; }
    /// <summary>A line to the point when the label was moved away from it.</summary>
    public bool Leader { get; init; } = true;
}
/// <summary>A label with its size in metres; lines are placed from its lower left corner.</summary>
public sealed record PointLabel(double W, double H, double Base, LabelPos Usual, (string S, double H, double X, double Y, string? Color, double Angle, string? Font)[] Lines)
{
    /// <summary>Lines under the texts, from the lower left corner too.</summary>
    public (Pt A, Pt B, string? Color)[] Rules { get; init; } = Array.Empty<(Pt, Pt, string?)>();
}

public static class PointLook
{
    public const string Standard = "Standard", Full = "Number, elevation, description", Short = "Number and elevation";
    public static readonly string[] Markers = { "Plus", "Cross", "Circle", "Square", "Triangle", "Dot", "None" }, Rings = { "None", "Circle", "Square" }, Places = { "Right above", "Above", "Left above", "Right", "Centre", "Left", "Right below", "Below", "Left below" };
    public static readonly string[] Fields = { "<Number>", "<Elevation:2>", "<Elevation:3>", "<Description>", "<Easting:3>", "<Northing:3>", "<Layer>" };
    public static List<PointStyle> Points() => new() { new(Standard), new("Cross") { Marker = "Cross" }, new("Circle") { Marker = "Circle" }, new("Square") { Marker = "Square" }, new("Triangle") { Marker = "Triangle" }, new("Dot") { Marker = "Dot", Size = 1 }, new("Control point") { Marker = "Dot", Around = "Circle", Size = 3 }, new("Not shown") { Marker = "None" } };
    static readonly (string Name, string? Code)[] Old = { (Short, null), ("Number", "N"), ("Elevation", "Z"), ("Description", "D"), ("Number and description", "ND"), ("Elevation and description", "ZD"), ("Number, elevation, description, one line", "NZD"), ("No label", "") };
    static string Field(char c) => c switch { 'N' => "<Number>", 'Z' => "<Elevation:2>", 'D' => "<Description>", _ => "<Layer>" };
    static PointLabelStyle OneLine(string name, string code) => new(name, code == "" ? Array.Empty<LabelLine>() : new[] { new LabelLine(string.Join("  ", code.Select(Field))) });
    public static List<PointLabelStyle> Labels() => Old.Select(o => OneLine(o.Name, o.Code ?? "NZ")).Prepend(new(Full, new LabelLine[] { new("<Number>"), new("<Elevation:2>"), new("<Description>") })).Append(new("Coordinates", new LabelLine[] { new("<Number>"), new("E <Easting:3>"), new("N <Northing:3>"), new("Z <Elevation:3>") })).ToList();

    static readonly Regex Token = new(@"<\s*(number|elevation|description|easting|northing|layer)\s*(?::\s*(\d))?\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>Null when every field of the line is empty for this point.</summary>
    public static string? Say(string text, SurveyPoint p)
    {
        bool any = false, some = false; var s = Token.Replace(text, m => { any = true; string N(double v, int d) => v.ToString("F" + (m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : d), Geo.Inv); var v = m.Groups[1].Value.ToLowerInvariant() switch { "number" => p.Id, "elevation" => p.Level() is { } z ? N(z, 2) : "", "description" => p.Desc, "easting" => N(p.E, 3), "northing" => N(p.N, 3), _ => p.Layer() }; some |= v != ""; return v; }).Trim(); return any && !some || s == "" ? null : s;
    }
    /// <summary>What is wrong with a line; null when it is good.</summary>
    public static string? Error(string text) => Regex.Match(Token.Replace(text, ""), "<[^<>]*>") is { Success: true } m ? $"There is no field {m.Value}. The fields are {string.Join(", ", Fields)}." : null;
    public static readonly string[] Spots = { "Top left", "Top center", "Top right", "Middle left", "Middle center", "Middle right", "Bottom left", "Bottom center", "Bottom right" };
    static (double X, double Y) Spot(string? s, string usual) { s = s != null && Spots.Contains(s) ? s : usual; return (s.EndsWith("left") ? 0 : s.EndsWith("right") ? 1 : .5, s.StartsWith("Top") ? 1 : s.StartsWith("Bottom") ? 0 : .5); }
    public static string NameOf(PointLabelStyle s, int i) => s.Lines[i].Name ?? $"Line {i + 1}";
    /// <summary>The component that one is anchored to; -1 = the point or the stack.</summary>
    public static int AnchorOf(PointLabelStyle s, int i) { var a = s.Lines[i].Anchor; if (string.IsNullOrEmpty(a)) return -1; for (int j = 0; j < s.Lines.Length; j++) if (NameOf(s, j) == a) return j; return -1; }
    /// <summary>True when component i hangs on component j, directly or through others.</summary>
    public static bool Hangs(PointLabelStyle s, int i, int j) { for (int n = 0; i >= 0 && n <= s.Lines.Length; n++, i = AnchorOf(s, i)) if (i == j) return true; return false; }
    /// <summary>What is wrong with a style; null when it is good.</summary>
    public static string? Error(PointLabelStyle s, Func<string, string?>? text = null)
    {
        for (int i = 0; i < s.Lines.Length; i++)
        {
            if ((text ?? Error)(s.Lines[i].Text) is { } e) return e; var n = NameOf(s, i); if (n.Trim() == "") return "Give every component a name."; for (int j = 0; j < i; j++) if (NameOf(s, j).Equals(n, StringComparison.OrdinalIgnoreCase)) return $"Two components are named \"{n}\".";
            if (s.Lines[i].Anchor is { Length: > 0 } a && AnchorOf(s, i) < 0) return $"{n} is anchored to \"{a}\", which is not in the style."; if (AnchorOf(s, i) is >= 0 and var k && Hangs(s, k, i)) return $"{n} is anchored to itself through other components.";
        }
        return null;
    }
    /// <summary>Size of a sign in metres; 0 when nothing is drawn. A pixel counts as 0.3 mm, as in exported drawings.</summary>
    public static double Size(PointStyle s, double k) => s.Marker == "None" && s.Around == "None" && s.Block == null ? 0 : s.By switch { SizeBy.Model => s.Size, SizeBy.Screen => s.Size * .3 * k, _ => s.Size * k };
    /// <summary>The label of a point; k = metres of the model for one mm on paper; sign = size of the sign in metres, for texts anchored to its edge. Null when it says nothing.</summary>
    public static PointLabel? Label(PointLabelStyle s, SurveyPoint p, double k, double sign = 0) => Lay(s, t => Say(t, p), k, sign);
    /// <summary>The same for any object: say fills the fields of one row, null = the row is left out.</summary>
    public static PointLabel? Lay(PointLabelStyle s, Func<string, string?> say, double k, double sign = 0)
    {
        int n = s.Lines.Length; var row = new string[n][]; double[] w = new double[n], h = new double[n], x = new double[n], y = new double[n], fs = new double[n]; var stack = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var l = s.Lines[i]; fs[i] = l.Height * k; row[i] = fs[i] > 0 && !(l.Hidden && l.Anchor == null) ? l.Text.Split('\n').Select(say).OfType<string>().SelectMany(t => t.Split('\n')).ToArray() : Array.Empty<string>(); if (row[i].Length == 0) continue;
            w[i] = row[i].Max(t => TextEnt.Wide(t, l.Font ?? s.Font)) * fs[i]; h[i] = fs[i] * (1 + 1.6 * (row[i].Length - 1)); if (l.Anchor == null) stack.Add(i);
        }
        var shown = Enumerable.Range(0, n).Where(i => row[i].Length > 0 && !s.Lines[i].Hidden).ToList(); if (shown.Count == 0) return null;
        bool left = s.Place.StartsWith("Left"), right = s.Place.StartsWith("Right"), up = s.Place.EndsWith("bove"), down = s.Place.EndsWith("elow"); double g = s.Gap * k, sw = stack.Count == 0 ? 0 : stack.Max(i => w[i]), sh = stack.Sum(i => h[i]) + stack.Skip(1).Sum(i => .6 * fs[i]), side = right ? 0 : left ? 1 : .5, x0 = right ? g : left ? -sw - g : -sw / 2, y0 = up ? g : down ? -g - sh : -sh / 2, top = sh;
        for (int i = 0, q = 0; i < n; i++) { if (s.Lines[i].Anchor != null) continue; if (row[i].Length > 0) { if (q++ > 0) top -= .6 * fs[i]; top -= h[i]; } x[i] = x0 + (sw - w[i]) * side; y[i] = y0 + top; }
        // a component is placed after the one it hangs on; an anchor that is missing or runs in a circle counts as the point
        var done = new bool[n]; for (int i = 0; i < n; i++) done[i] = s.Lines[i].Anchor == null;
        void Put(int i, int deep)
        {
            if (done[i]) return; var l = s.Lines[i]; int a = deep > n ? -1 : AnchorOf(s, i); var (ax, ay) = Spot(l.AnchorAt, "Middle right"); Pt at;
            if (a < 0) at = new((ax - .5) * sign, (ay - .5) * sign); else { Put(a, deep + 1); var e = Pt.Polar(s.Lines[a].Angle); at = new Pt(x[a], y[a]) + e * (ax * w[a]) + new Pt(-e.Y, e.X) * (ay * h[a]); }
            if (done[i]) return; var (tx, ty) = Spot(l.Attach, "Middle left"); var u = Pt.Polar(l.Angle); at += new Pt(l.Dx * k, l.Dy * k) - u * (tx * w[i]) - new Pt(-u.Y, u.X) * (ty * h[i]); x[i] = at.X; y[i] = at.Y; done[i] = true;
        }
        for (int i = 0; i < n; i++) Put(i, 0); double bw = sw, bh = sh;
        if (stack.Count < shown.Count || shown.Any(i => s.Lines[i].Angle != 0))
        {
            var b = Core.Box.Empty; foreach (var i in shown) foreach (var c in new Core.Labels.OBox(new(x[i], y[i]), s.Lines[i].Angle, w[i], h[i]).Corners()) b = b.Add(c); (x0, y0, bw, bh) = (b.X0, b.Y0, b.X1 - b.X0, b.Y1 - b.Y0);
        }
        var o = new List<(string, double, double, double, string?, double, string?)>(); var under = new List<(Pt, Pt, string?)>();
        foreach (var i in shown)
        {
            var l = s.Lines[i]; var u = Pt.Polar(l.Angle); var v = new Pt(-u.Y, u.X); double al = l.Align switch { "Left" => 0, "Center" => .5, "Right" => 1, _ => l.Anchor == null ? side : Spot(l.Attach, "Middle left").X };
            for (int r = 0; r < row[i].Length; r++)
            {
                double tw = row[i].Length == 1 && !l.Underline ? w[i] : TextEnt.Wide(row[i][r], l.Font ?? s.Font) * fs[i], down_ = h[i] - fs[i] * (1 + 1.6 * r); var at = new Pt(x[i] - x0, y[i] - y0) + u * ((w[i] - tw) * al) + v * down_; o.Add((row[i][r], fs[i], at.X, at.Y, l.Color, l.Angle, l.Font));
                if (l.Underline) under.Add((at - v * (.2 * fs[i]), at + u * tw - v * (.2 * fs[i]), l.Color));
            }
        }
        double t = s.Angle; var f = Pt.Polar(t); var z = f * x0 + new Pt(-f.Y, f.X) * y0; return new(bw, bh, fs[shown[^1]], new(z.X, z.Y, t), o.ToArray()) { Rules = under.ToArray() };
    }
    public static Core.Labels.OBox Box(SurveyPoint p, PointLabel l) { var at = p.Label ?? l.Usual; return new(p.P() + new Pt(at.Dx, at.Dy), at.Angle, l.W, l.H); }
    public static IEnumerable<(TextEnt T, string? Color)> Texts(PointLabel l, Core.Labels.OBox b, string? font) { var u = Pt.Polar(b.Angle); var v = new Pt(-u.Y, u.X); return l.Lines.Select(x => (new TextEnt(Vtx.Of(b.O + u * x.X + v * x.Y), x.H, b.Angle + x.Angle, x.S) { Font = x.Font ?? font }, x.Color)); }
    /// <summary>The lines under the texts of a label.</summary>
    public static IEnumerable<(Pt A, Pt B, string? Color)> Rules(PointLabel l, Core.Labels.OBox b) { var u = Pt.Polar(b.Angle); var v = new Pt(-u.Y, u.X); return l.Rules.Select(x => (b.O + u * x.A.X + v * x.A.Y, b.O + u * x.B.X + v * x.B.Y, x.Color)); }
    /// <summary>True when a style has something that programs before components cannot show.</summary>
    public static bool Rich(Project p) => p.LabelStyles.Any(s => s.Lines.Any(l => l.Font != null || l.Underline || l.Hidden || l.Anchor != null || l.Angle != 0 || l.Align != null || l.Text.Contains('\n')));

    /// <summary>The sign as outlines around 0,0 with a half size of 1, y upwards. Full = filled.</summary>
    public static List<(Pt[] P, bool Closed, bool Full)> Shape(PointStyle s)
    {
        var o = new List<(Pt[], bool, bool)>(); double q = s.Around == "None" ? 1 : .55; var u = Pt.Polar(s.Angle); Pt T(double x, double y) => u * x + new Pt(-u.Y, u.X) * y; void A(bool shut, bool full, params (double X, double Y)[] p) => o.Add((p.Select(z => T(z.X * q, z.Y * q)).ToArray(), shut, full)); static (double, double)[] Ring(double r) => Enumerable.Range(0, 16).Select(i => (r * Math.Cos(i * Math.PI / 8), r * Math.Sin(i * Math.PI / 8))).ToArray();
        if (s.Block == null) switch (s.Marker) { case "None": break; case "Cross": A(false, false, (-1, -1), (1, 1)); A(false, false, (-1, 1), (1, -1)); break; case "Square": A(true, false, (-1, -1), (1, -1), (1, 1), (-1, 1)); break; case "Triangle": A(true, false, (0, 1.1), (1, -.8), (-1, -.8)); break; case "Circle": A(true, false, Ring(1)); break; case "Dot": A(true, true, Ring(1)); break; default: A(false, false, (-1, 0), (1, 0)); A(false, false, (0, -1), (0, 1)); break; }
        q = 1; if (s.Around == "Circle") A(true, false, Ring(1)); else if (s.Around == "Square") A(true, false, (-1, -1), (1, -1), (1, 1), (-1, 1)); return o;
    }
    /// <summary>The block of a style placed on a point so that its larger side has the given length.</summary>
    public static InsertEnt? Symbol(Project p, PointStyle s, Pt at, double size)
    {
        if (s.Block == null || p.Block(s.Block) is not { } b || b.Items.Length == 0) return null; var x = b.Items.Aggregate(Core.Box.Empty, (a, e) => e.Bounds() is var y && y.IsEmpty() ? a : a.Add(y)); double w = x.IsEmpty() ? 0 : Math.Max(x.X1 - x.X0, x.Y1 - x.Y0); return w > 1e-9 ? new InsertEnt(b.Name, Vtx.Of(at), size / w * (s.Around == "None" ? 1 : .6), s.Angle) { Items = b.Items } : null;
    }

    public static PointStyle Point(Project p, PointGroup? g) => p.PointStyles.FirstOrDefault(s => s.Name == g?.Style) ?? p.PointStyles.FirstOrDefault(s => s.Name == p.PointStyle) ?? p.PointStyles.FirstOrDefault() ?? new(Standard);
    public static PointLabelStyle Label(Project p, PointGroup? g) => p.LabelStyles.FirstOrDefault(s => s.Name == g?.LabelStyle) ?? p.LabelStyles.FirstOrDefault(s => s.Name == p.LabelStyle) ?? p.LabelStyles.FirstOrDefault() ?? Labels()[0];
    /// <summary>The group that shows each point: the first in the list that holds it.</summary>
    public static Dictionary<string, PointGroup> Owners(Project p) { var r = new Dictionary<string, PointGroup>(); foreach (var g in p.Groups) try { foreach (var q in g.Members(p.Points)) r.TryAdd(q.Id, g); } catch (InvalidDataException) { } return r; }

    static string Js<T>(T v) => System.Text.Json.JsonSerializer.Serialize(v, Project.Compact);
    /// <summary>True when an older program would show the project differently.</summary>
    public static bool Used(Project p) => p.Scale != Project.FirstScale || p.ContourMm != Project.FirstContour || p.PointStyle != Standard || p.LabelStyle is not (Full or Short) || Js(p.PointStyles) != Js(Points()) || Js(p.LabelStyles) != Js(Labels()) || p.Groups.Any(g => g.Style != null || g.LabelStyle != null) || p.Links.Any(l => l.Paper != null) || p.Entities.Any(e => e.Paper != null);
    /// <summary>Gives a project from before styles the look it had: same signs and words, and labels of a fixed height keep it at the present scale.</summary>
    internal static void Upgrade(Project p)
    {
        var v = p.Layouts.SelectMany(l => l.Views).FirstOrDefault()?.Scale; p.PaperScale = v is > 1 and < 1e6 && double.IsFinite(v.Value) ? v.Value : Project.FirstScale; p.LabelStyle = Short; double k = p.Scale / 1000; if (p.LabelH > 0 && double.IsFinite(p.LabelH)) { double mm = Math.Round(p.LabelH / k, 4); p.LabelStyles = p.LabelStyles.Select(s => s with { Gap = Math.Round(.6 * mm, 4), Lines = s.Lines.Select(l => l with { Height = mm }).ToArray() }).ToList(); } p.LabelH = 0;
        for (int i = 0; i < p.Groups.Count; i++)
        {
            var g = p.Groups[i]; if (g?.Name == null) continue; string? st = null, lb = null;
            if (g.Marker != null || g.Size > 0) { var m = g.Marker is { } q && Markers.Contains(q) ? q : "Plus"; double mm = g.Size > 0 ? Math.Round(g.Size * .4, 2) : 0; var b = p.PointStyles.First(s => s.Marker == m && s.Around == "None"); if (mm > 0) { var n = $"{m} {mm.ToString("0.##", Geo.Inv)} mm"; if (p.PointStyles.All(s => s.Name != n)) p.PointStyles.Add(b with { Name = n, Size = mm }); st = n; } else st = b.Name; }
            if (g.Label is { } c) { if (Old.FirstOrDefault(o => o.Code == c).Name is { } n) lb = n; else { lb = "Label " + c; if (p.LabelStyles.All(s => s.Name != lb)) p.LabelStyles.Add(OneLine(lb, c)); } }
            p.Groups[i] = g with { Style = st ?? g.Style, LabelStyle = lb ?? g.LabelStyle, Marker = null, Size = 0, Label = null };
        }
    }
    /// <summary>What is wrong with the styles of a file.</summary>
    internal static bool Broken(Project p) => p.PointStyles.Any(s => s?.Name is null || s.Marker is null || s.Around is null || !(s.Size >= 0 && s.Size < 1e6)) || p.LabelStyles.Any(Broken);
    internal static bool Broken(PointLabelStyle? s) => s?.Name is null || s.Place is null || s.Lines is null || !(Math.Abs(s.Gap) < 1e6 && Math.Abs(s.Angle) < 1e6) || s.Lines.Any(l => l?.Text is null || !(l.Height >= 0 && l.Height < 1e6) || !(Math.Abs(l.Dx) < 1e6 && Math.Abs(l.Dy) < 1e6 && Math.Abs(l.Angle) < 1e6));
}

/// <summary>Objects whose size is given on paper and that grow and shrink with the drawing scale.</summary>
public static class Annotation
{
    /// <summary>Which argument of a link holds a text height, by kind; -1 = none.</summary>
    public static int HeightArg(string kind) => kind switch { "road-profileview" or "parcel-labels" => 1, "road-surface" or "road-lines" or "road-points" or "road-boundary" or "grading-surface" or "grading-lines" or "junction-surface" or "volume-surface" or "surface-contours" or "roundabout" => -1, _ => 0 };
    public static double? Height(Entity e) => e switch { TextEnt t => t.H, MTextEnt m => m.H, DimEnt d => d.H, ParcelEnt { H: > 0 } p => p.H, _ => null };
    internal static Entity Sized(Entity e, double h) => e switch { TextEnt t => t with { H = h }, MTextEnt m => m with { H = h, Width = m.Width * h / m.H }, DimEnt d => d with { H = h }, ParcelEnt p => p with { H = h }, _ => e };
    /// <summary>Makes the object follow the scale, keeping its size now, or lets it go.</summary>
    public static Entity Follow(Entity e, double scale, bool on) => Height(e) is { } h ? e with { Paper = on ? h * 1000 / scale : null } : e;
    public static Entity Fit(Entity e, double scale) => e.Paper is { } mm && mm > 0 && e.Link == null && Height(e) != null ? Sized(e, mm * scale / 1000) : e;
    public static Link Fit(Link l, double scale) { int i = HeightArg(l.Kind); if (l.Paper is not { } mm || i < 0 || i >= l.Args.Length) return l; var a = (string[])l.Args.Clone(); a[i] = (mm * scale / 1000).ToString("R", Geo.Inv); return l with { Args = a }; }
    /// <summary>Another scale: everything that is sized on paper gets its new size in metres. Results of links only get their new recipe; they must be made again.</summary>
    public static void Set(Project p, double scale)
    {
        if (!(scale >= 1 && scale <= 1e6)) throw new InvalidDataException("The scale must be from 1:1 to 1:1000000."); double k = scale / p.Scale; p.PaperScale = scale; for (int i = 0; i < p.Entities.Count; i++) if (p.Entities[i].Paper != null) p.Entities[i] = Fit(p.Entities[i], scale); for (int i = 0; i < p.Links.Count; i++) p.Links[i] = Fit(p.Links[i], scale);
        for (int i = 0; i < p.Points.Count; i++) if (p.Points[i].Label is { } l) p.Points[i] = p.Points[i] with { Label = new(l.Dx * k, l.Dy * k, l.Angle) };
    }
}
