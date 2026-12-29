using System.Text.Json;
namespace Masar.Core;

/// <summary>A profile or a cross-section on a sheet, drawn from the road as it is now. X, Y, W, H in paper millimetres; for a section From is its station.</summary>
public sealed record SheetChart(double X, double Y, double W, double H, string Road, double From, double To, double Scale, double VScale)
{
    public bool Section { get; init; }
    /// <summary>Text height in millimetres.</summary>
    public double Text { get; init; } = 2;
    /// <summary>Station interval of a profile, 0 = automatic.</summary>
    public double Every { get; init; }
    /// <summary>Drawn width on each side of a section, 0 = automatic.</summary>
    public double Half { get; init; }
    public bool Has(Pt mm) => mm.X >= X && mm.X <= X + W && mm.Y >= Y && mm.Y <= Y + H;
}
/// <summary>Line across the road where one sheet ends and the next begins; Angle is along the road, in the drawing.</summary>
public sealed record MatchLine(Pt At, double Angle, double S, string? See);

public enum SheetKind { PlanProfile, Plan, Profile, Sections }
/// <summary>Sheets made along one road; kept so that they can be made again after the road changed.</summary>
public sealed record SheetSet(string Name, string Road, SheetKind Kind, double From, double To, double Scale, double VScale, double W, double H)
{
    /// <summary>Turn the plan so that the road runs from left to right.</summary>
    public bool Along { get; init; } = true;
    /// <summary>Metres on each side of the road that the plan must show.</summary>
    public double Side { get; init; } = 20;
    /// <summary>Part of the sheet height taken by the plan.</summary>
    public double Share { get; init; } = .5;
    /// <summary>Match lines stand at multiples of this station, 0 = anywhere.</summary>
    public double Round { get; init; } = 10;
    /// <summary>Match lines given by the user; empty = automatic.</summary>
    public double[] Breaks { get; init; } = Array.Empty<double>();
    public double Text { get; init; } = 2;
    public double Every { get; init; }
    public double Half { get; init; }
    public double Margin { get; init; } = 10;
    /// <summary>What the road looked like when the sheets were made.</summary>
    public string Stamp { get; init; } = "";
}

public static class Charts
{
    /// <summary>1, 2, 5, 10... not below v.</summary>
    public static double Nice(double v) { var p = Math.Pow(10, Math.Floor(Math.Log10(v))); foreach (var k in new[] { 1, 2, 5, 10 }) if (k * p >= v * .999) return k * p; return 10 * p; }
    static ProfileSheet.Setup Prof(SheetChart c) => new(c.Scale / c.VScale, c.Text * c.Scale / 1000, c.Every > 0 ? c.Every : Nice(.02 * c.Scale), Nice(.01 * c.VScale)) { From = c.From, To = c.To, Title = false };
    static SectionSheet.Setup Sect(SheetChart c) => new(c.Text * c.Scale / 1000, c.Scale / c.VScale, c.Half) { Off = Nice(.01 * c.Scale), Level = Nice(.01 * c.VScale) };
    /// <summary>Width and height in millimetres that a section takes.</summary>
    public static (double W, double Up, double Down) Size(XSection x, SheetChart c) { var (w, u, d) = SectionSheet.Size(x, Sect(c)); var k = 1000 / c.Scale; return ((w + 4 * c.Text * c.Scale / 1000) * k, u * k, d * k); }
    static List<Entity> Paper(List<Entity> e, double scale, Pt at) { var x = new Xf(1000 / scale, 0, 0, 1000 / scale, at.X, at.Y); return e.Select(q => q.Apply(x)).ToList(); }
    static List<Entity> Note(SheetChart c, string s, string layer) => new() { new TextEnt(new(c.X + 3, c.Y + 3), 2.5, 0, s) { Layer = layer } };
    /// <summary>Paper height of a profile without a limit, and where its lowest grid line stands above the lower edge.</summary>
    public static (double H, double Down, double Left, double Len) Room(SheetChart c, Alignment al, Profile pr, IReadOnlyList<ProfileSheet.Line> lines, IReadOnlyList<ProfMark> marks)
    {
        var e = Paper(ProfileSheet.Draw("", al, pr, lines, marks, default, Prof(c)), c.Scale, default); var b = Box.Empty; foreach (var q in e) b = b.Add(q.Bounds()); return (b.Y1 - b.Y0, -b.Y0, -b.X0, b.X1);
    }
    public static List<Entity> Profile(SheetChart c, Alignment al, Profile pr, IReadOnlyList<ProfileSheet.Line> lines, IReadOnlyList<ProfMark> marks)
    {
        try
        {
            var (h, down, left, len) = Room(c, al, pr, lines, marks); double x = Math.Max(c.X + left, Math.Min(c.X + c.W / 2 - (Math.Min(c.To, al.End) - Math.Max(c.From, al.Start)) * 500 / c.Scale, c.X + c.W - len)); var r = Paper(ProfileSheet.Draw("", al, pr, lines, marks, default, Prof(c)), c.Scale, new(x, c.Y + down + 1));
            if (h > c.H - 1 || left + len > c.W + .5) r.Add(new TextEnt(new(c.X + 3, c.Y + c.H - 5), 3, 0, "THE PROFILE DOES NOT FIT: USE A SMALLER SCALE") { Layer = "P-TEXT", Color = "#FF0000" }); return r;
        }
        catch (InvalidDataException e) { return Note(c, e.Message, "P-TEXT"); }
    }
    public static List<Entity> Section(SheetChart c, Corridor? k, Func<XSection, XSection>? more = null)
    {
        var x = k?.Counted().Where(q => Math.Abs(q.S - c.From) < .01).MinBy(q => Math.Abs(q.S - c.From)); if (x == null) return Note(c, $"No section at {Geo.Sta(c.From)}", "X-TEXT"); if (more != null) x = more(x);
        try { var s = Size(x, c); var r = Paper(SectionSheet.Draw(x, default, Sect(c)), c.Scale, new(c.X + c.W / 2 + 2 * c.Text, c.Y + s.Down)); if (s.W > c.W + .5 || s.Up + s.Down > c.H + .5) r.Add(new TextEnt(new(c.X + 2, c.Y + c.H - 4), 2.5, 0, "DOES NOT FIT: UPDATE THE SHEETS") { Layer = "X-TEXT", Color = "#FF0000" }); return r; } catch (InvalidDataException e) { return Note(c, e.Message, "X-TEXT"); }
    }
    public static string Ratio(SheetChart c) => c.VScale == c.Scale ? "1:" + Num(c.Scale) : $"H 1:{Num(c.Scale)}  V 1:{Num(c.VScale)}";
    static string Num(double v) => v.ToString("0.###", Geo.Inv);
}

/// <summary>Divides a road into sheets.</summary>
public static class Planner
{
    /// <summary>What the sheets need of a road.</summary>
    public sealed record Source(Road Road, Alignment Al, Profile Pr, IReadOnlyList<ProfileSheet.Line> Lines, IReadOnlyList<ProfMark> Marks, IReadOnlyList<XSection> Sections);
    static readonly double[] VScales = { 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000 };
    const double Pad = 12;

    /// <summary>Changes when the line of the road, or the stations of its sections, change.</summary>
    public static string Stamp(SheetSet s, Source r)
    {
        var t = JsonSerializer.Serialize(r.Road.Pis) + "|" + r.Al.Start.ToString("R", Geo.Inv) + (s.Kind == SheetKind.Sections ? "|" + string.Join(",", r.Sections.Select(x => x.S.ToString("0.###", Geo.Inv))) : ""); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t)))[..16];
    }
    static double Turn(SheetSet s, Alignment al, double a, double b) => s.Along ? -(al.At(b).P - al.At(a).P).Angle() : 0;
    /// <summary>Box, in metres on the turned plan, that holds the road from a to b with its sides; and its centre in the drawing.</summary>
    static (double W, double H, Pt Mid) Extent(SheetSet s, Alignment al, double a, double b)
    {
        double t = Turn(s, al, a, b), c = Math.Cos(t), n = Math.Sin(t); int k = Math.Clamp((int)Math.Ceiling((b - a) / Math.Max(1, s.Scale / 200)), 2, 2000); var o = al.At(a).P; var box = Box.Of(Enumerable.Range(0, k + 1).SelectMany(i => new[] { -s.Side, s.Side }.Select(d => al.At(a + (b - a) * i / k, d) - o)).Select(d => new Pt(d.X * c - d.Y * n, d.X * n + d.Y * c))); var m = new Pt((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2); return (box.X1 - box.X0, box.Y1 - box.Y0, o + new Pt(m.X * c + m.Y * n, m.Y * c - m.X * n));
    }
    /// <summary>Stations where the sheets begin and end. w, h = room of the plan in metres (0 = no plan), most = longest stretch.</summary>
    public static List<double> Cut(SheetSet s, Alignment al, double from, double to, double w, double h, double most)
    {
        bool Fits(double a, double b) { if (b - a > most + 1e-6) return false; if (w <= 0) return true; var (x, y, _) = Extent(s, al, a, b); return x <= w + 1e-6 && y <= h + 1e-6; }
        var r = new List<double> { from }; double step = Math.Max(.5, most / 200);
        while (r[^1] < to - 1e-6)
        {
            double a = r[^1], b = Math.Min(to, a + step); if (!Fits(a, b)) throw new InvalidDataException($"At {Geo.Sta(a)} the road with {s.Side.ToString("0.#", Geo.Inv)} m on each side does not fit on the sheet at 1:{s.Scale.ToString("0.#", Geo.Inv)}. Use a smaller scale, a larger sheet or less width.");
            while (b < to && Fits(a, Math.Min(to, b + step))) b = Math.Min(to, b + step); if (b < to) { double lo = b, hi = Math.Min(to, b + step); for (int i = 0; i < 30; i++) { var m = (lo + hi) / 2; if (Fits(a, m)) lo = m; else hi = m; } b = lo; if (s.Round > 0) { var q = Math.Floor(b / s.Round + 1e-9) * s.Round; if (q > a + 1e-6 && Fits(a, q)) b = q; } }
            r.Add(b); if (r.Count > 501) throw new InvalidDataException("That makes more than 500 sheets.");
        }
        return r;
    }
    /// <summary>The sheets of a set. old = the ones made before, whose texts and title blocks are kept; free makes a sheet name unique.</summary>
    public static (List<Layout> Sheets, List<string> Notes) Build(SheetSet s, Source r, TitleBlock title, IReadOnlyList<Layout> old, Func<string, bool> taken)
    {
        if (!(s.Scale > 0 && s.VScale >= 0 && s.Side >= 0 && s.Text > 0 && s.Every >= 0 && s.Half >= 0 && s.Round >= 0 && s.Share is > .1 and < .9)) throw new InvalidDataException("Scale, widths and text height must be positive, and the plan between 10 and 90 % of the sheet.");
        double from = Math.Max(s.From, r.Al.Start), to = Math.Min(s.To, r.Al.End); if (to - from < .01) throw new InvalidDataException("Those stations are not on the alignment."); var notes = new List<string>(); var page = new Layout("", s.W, s.H, Array.Empty<SheetView>(), Array.Empty<Entity>(), title) { Margin = s.Margin, Set = s.Name }; var f = Sheets.Free(page).Grow(-3); double fw = f.X1 - f.X0, fh = f.Y1 - f.Y0; if (fw < 50 || fh < 50) throw new InvalidDataException("The sheet is too small."); var made = new List<Layout>();
        void Add(Layout l, string text) { int i = made.Count; var o = i < old.Count ? old[i] : null; var name = o?.Name; if (name == null) { int k = i + 1; do name = $"{s.Name}-{k++:00}"; while (taken(name) || made.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) || old.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))); } var t = o?.Title ?? title with { Drawing = "", Number = $"{s.Name}-{i + 1:00}" }; if (o == null || t.Drawing == o.Auto) t = t with { Drawing = text }; made.Add(l with { Name = name, Title = t, Auto = text, Notes = o?.Notes ?? Array.Empty<Entity>() }); }
        if (s.Kind == SheetKind.Sections)
        {
            var x = r.Sections.Where(q => q.S >= from - 1e-6 && q.S <= to + 1e-6).ToList(); if (x.Count == 0) throw new InvalidDataException("There is no section between those stations. The road needs a corridor."); var cur = new List<SheetChart>(); double left = f.X0, y = f.Y0, w = 0; double v = s.VScale > 0 ? s.VScale : s.Scale;
            void Page() { if (cur.Count == 0) return; Add(page with { Charts = cur.ToArray() }, $"CROSS-SECTIONS {Geo.Sta(cur[0].From)} TO {Geo.Sta(cur[^1].From)}"); cur = new(); left = f.X0; y = f.Y0; w = 0; if (made.Count > 500) throw new InvalidDataException("That makes more than 500 sheets."); }
            // columns from the lower left corner upwards, as sections are usually plotted
            foreach (var q in x) { var c = new SheetChart(0, 0, 0, 0, s.Road, q.S, q.S, s.Scale, v) { Section = true, Text = s.Text, Half = s.Half }; var z = Charts.Size(q, c); double h = z.Up + z.Down + 2 * s.Text; if (z.W > fw || h > fh) throw new InvalidDataException($"The section at {Geo.Sta(q.S)} needs {z.W:0} x {h:0} mm and the sheet has {fw:0} x {fh:0}. Use a smaller scale or a larger sheet."); if (y + h > f.Y1 + 1e-6) { left += w + 4; y = f.Y0; w = 0; } if (left + Math.Max(w, z.W) > f.X1 + 1e-6) Page(); cur.Add(c with { X = left, Y = y, W = z.W, H = h }); w = Math.Max(w, z.W); y += h; } Page();
            // sections of one column share a centreline
            for (int i = 0; i < made.Count; i++) made[i] = made[i] with { Charts = made[i].Charts.GroupBy(c => c.X).SelectMany(g => { var m = g.Max(c => c.W); return g.Select(c => c with { W = m }); }).ToArray() }; return (made, notes);
        }
        bool plan = s.Kind != SheetKind.Profile, prof = s.Kind != SheetKind.Plan; double ph = !prof ? fh : (fh - 3) * s.Share, ch = plan ? fh - 3 - ph : fh, m1 = s.Scale / 1000; double band = 12 * s.Text; if (prof && r.Lines.Count == 0 && r.Pr.V.Length < 2) throw new InvalidDataException("The road has neither a ground line nor a design profile. Make plan sheets only."); double most = Math.Min(prof ? (fw - band - 2) * m1 : double.MaxValue, plan ? (fw - 2 * Pad) * m1 * 20 : double.MaxValue); if (most <= 0) throw new InvalidDataException("The sheet is too narrow for that text height.");
        List<double> at; if (s.Breaks.Length > 0) { at = s.Breaks.Where(b => b > from + 1e-6 && b < to - 1e-6).Distinct().Order().Prepend(from).Append(to).ToList(); for (int i = 0; i + 1 < at.Count; i++) { bool bad = prof && at[i + 1] - at[i] > most + 1e-6; if (plan && !bad) { var (x, y, _) = Extent(s, r.Al, at[i], at[i + 1]); bad = x > fw * m1 || y > ph * m1; } if (bad) notes.Add($"{Geo.Sta(at[i])} to {Geo.Sta(at[i + 1])} does not fit completely."); } } else at = Cut(s, r.Al, from, to, plan ? (fw - 2 * Pad) * m1 : 0, (ph - 6) * m1, most);
        int n = at.Count - 1; SheetChart Chart(int i, double v) => new(f.X0, f.Y0, fw, ch, s.Road, at[i], at[i + 1], s.Scale, v) { Text = s.Text, Every = s.Every }; double vs = s.VScale > 0 ? s.VScale : s.Scale / 10;
        if (prof)
        {
            double Need(double v) { double h = 0; for (int i = 0; i < n; i++) try { h = Math.Max(h, Charts.Room(Chart(i, v), r.Al, r.Pr, r.Lines, r.Marks).H); } catch (InvalidDataException e) when (e.Message.StartsWith("There is no ground")) { } return h; }
            if (Need(vs) > ch - 1) { var fit = VScales.Append(s.Scale).Where(v => v > vs && v <= s.Scale).Order().FirstOrDefault(v => Need(v) <= ch - 1); if (fit == 0) throw new InvalidDataException("The profile does not fit in its part of the sheet, even at the horizontal scale. Use a larger paper, a smaller text, or less height for the plan."); if (s.VScale > 0) throw new InvalidDataException($"At 1:{s.VScale:0.##} the profile is higher than its part of the sheet. Use 1:{fit:0.##} or 0 for automatic."); vs = fit; }
        }
        for (int i = 0; i < n; i++)
        {
            var l = page; if (prof) l = l with { Charts = new[] { Chart(i, vs) } };
            if (plan) { var (_, _, mid) = Extent(s, r.Al, at[i], at[i + 1]); l = l with { Views = new[] { new SheetView(f.X0, f.Y1 - ph, fw, ph, mid, s.Scale) { Twist = Turn(s, r.Al, at[i], at[i + 1]), North = true, Bar = true } } }; }
            Add(l, (s.Kind switch { SheetKind.Plan => "PLAN", SheetKind.Profile => "PROFILE", _ => "PLAN AND PROFILE" }) + $" {Geo.Sta(at[i])} TO {Geo.Sta(at[i + 1])}");
        }
        if (plan) for (int i = 0; i < n; i++) { var q = new List<MatchLine>(); void M(int k, int see) { var (p, h, _) = r.Al.At(at[k]); q.Add(new(p, h, at[k], made[see].Name)); } if (i > 0) M(i, i - 1); if (i < n - 1) M(i + 1, i + 1); made[i] = made[i] with { Views = new[] { made[i].Views[0] with { Matches = q.ToArray() } } }; }
        return (made, notes);
    }
    /// <summary>Match lines of a window in paper millimetres.</summary>
    public static IEnumerable<Entity> Matches(SheetView v)
    {
        foreach (var m in v.Matches)
        {
            Pt c = v.ToPaper(m.At), d = Pt.Polar(m.Angle + v.Twist + Math.PI / 2); double a = double.MinValue, b = double.MaxValue; void Lim(double o, double k, double lo, double hi) { if (Math.Abs(k) < 1e-9) { if (o < lo || o > hi) b = double.MinValue; return; } double p = (lo - o) / k, q = (hi - o) / k; a = Math.Max(a, Math.Min(p, q)); b = Math.Min(b, Math.Max(p, q)); } Lim(c.X, d.X, v.X, v.X + v.W); Lim(c.Y, d.Y, v.Y, v.Y + v.H); if (b - a < 1) continue;
            for (var t = a; t < b; t += 11) yield return new LineEnt(Vtx.Of(c + d * t), Vtx.Of(c + d * Math.Min(b, t + 8)));
            var s = $"MATCH LINE {Geo.Sta(m.S)}" + (m.See == null ? "" : $"   SEE {m.See}"); const double h = 2.5; var g = Labels.Upright(d.Angle()); var w = TextEnt.Wide(s, null) * h; var u = Pt.Polar(g); bool same = u.Dot(d) > 0; var e = c + d * (same ? b - w - 4 : a + w + 4); if (b - a < w + 6) continue; var up = new Pt(-u.Y, u.X); yield return new TextEnt(Vtx.Of(e + up * 1.2), h, g, s);
        }
    }
}
