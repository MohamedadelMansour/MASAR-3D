using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>The style of one kind of label in a project; without one the label looks as usual.</summary>
public sealed record KindStyle(string Kind, PointLabelStyle Style);
/// <summary>How the preview shows the object under a label: a tick across a line, along a line, one place, or an area.</summary>
public enum LabelScene { Tick, Along, Spot, Area }
/// <summary>A number that is written with separators between the thousands.</summary>
public readonly record struct Big(double V);
/// <summary>One field: name, an example, and the decimals offered in the list; -1 = no choice of decimals.</summary>
public sealed record LabelField(string Name, object Sample, int Dec = -1) { public string Token => Dec < 0 ? $"<{Name}>" : $"<{Name}:{Dec}>"; }
/// <summary>A kind of label with components. Look = its line in <see cref="TextLooks"/>. Live = drawn on the screen from the design, not an object of the drawing.</summary>
public sealed record LabelKind(string Id, string Name, string Look, LabelScene Scene, LabelField[] Fields, PointLabelStyle Usual, bool Live, string About);

/// <summary>Styles for the labels of roads, contours, surfaces, parcels and pipes, with the same components as those of survey points.</summary>
public static class LabelKinds
{
    public const string Station = "station", Curve = "curve", Pi = "pi", Contour = "contour", Sample = "sample", Road = "road", Offset = "offset", Crossing = "crossing", Spot = "spot", Slope = "slope", Parcel = "parcel", Side = "side", Pipe = "pipe", Structure = "structure", Catchment = "catchment";
    static LabelField F(string n, object v, int d = -1) => new(n, v, d);
    static readonly LabelField E = F("Easting", 500123.456, 3), N = F("Northing", 3300456.789, 3);
    static PointLabelStyle S(string id, string place, double gap, params LabelLine[] l) => new(id, l.Select((x, i) => x with { Name = x.Name ?? $"Line {i + 1}" }).ToArray()) { Place = place, Gap = gap, Leader = false };
    static LabelLine Hung(string name, string text, string attach, double dx, double dy) => new(text) { Name = name, Anchor = "", AnchorAt = "Middle center", Attach = attach, Dx = dx, Dy = dy };
    const string OnBoth = "Drawn on the screen, on sheets and in DWG.";
    public static readonly LabelKind[] All =
    {
        new(Station, "Road stations", TextLooks.Stations, LabelScene.Tick, new[] { F("Station", "0+100.00"), F("Road", "Road 1"), F("Ground", 61.234, 2), F("Design", 62.075, 2), E, N }, S(Station, "Right", 0, new LabelLine("<Station>", Export.StationMm)) with { Level = true }, true, OnBoth),
        new(Curve, "Curve points (TS, SC, CS, ST...)", TextLooks.Curves, LabelScene.Tick, new[] { F("Code", "SC"), F("Station", "0+257.48"), F("Road", "Road 1"), E, N }, S(Curve, "Right", 0, new LabelLine("<Code> <Station>", Export.CurveMm)) with { Level = true }, true, "On the screen for the active road (ALIGNLABELS); in DWG for all roads."),
        new(Pi, "Intersection points (PI)", TextLooks.Curves, LabelScene.Tick, new[] { F("Number", 2.0), F("Radius", 200.0, 2), F("Spirals", "Ls 40"), F("Delta", "24°50'36\""), F("Tangent", 64.2, 2), F("Length", 126.73, 2), F("External", 6.1, 2), F("Road", "Road 1"), E, N }, S(Pi, "Right", 0, new LabelLine("PI <Number>   R <Radius>   <Spirals>   Δ <Delta>", Export.CurveMm)) with { Level = true }, true, "On the screen for the active road (ALIGNLABELS). With a style of its own also in DWG, for all roads."),
        new(Sample, "Sample lines", TextLooks.Samples, LabelScene.Tick, new[] { F("Name", "SL-5"), F("Station", "0+100.00"), F("Road", "Road 1") }, S(Sample, "Right", 0, new LabelLine("<Name>", 2.4)), true, "In DWG. With a style of its own also on the screen and on sheets."),
        new(Road, "Road name", TextLooks.RoadName, LabelScene.Spot, new[] { F("Name", "Road 1"), F("Length", 909.22, 2), F("Start", "0+000.00"), F("End", "0+909.22") }, S(Road, "Right above", 2, new LabelLine("<Name>", 3.5)) with { Level = true }, true, "Usually of one size on the screen. With a style of its own it is sized in mm on paper, and is also in DWG."),
        new(Contour, "Contours", TextLooks.Contours, LabelScene.Along, new[] { F("Elevation", 65.0, 2) }, S(Contour, "Centre", 0, new LabelLine("<Elevation>", Project.FirstContour)) with { Mask = true }, true, "The labels of main contours and those of CONTOURLABELLINE."),
        new(Offset, "Station and offset labels", TextLooks.Labels, LabelScene.Spot, new[] { F("Station", "0+125.00"), F("Offset", 7.3, 3), F("Side", "R"), F("Road", "Road 1"), F("Ground", 61.234, 2), F("Design", 62.075, 2), E, N }, S(Offset, "Right", 0, Hung("Station", "STA <Station>", "Bottom left", 0, .8), Hung("Offset", "OFF <Offset:3> <Side>", "Top left", 0, -.8)), false, "The labels of STATIONLABEL. Where the text stands to the left of the place, the label is mirrored."),
        new(Crossing, "Intersection labels", TextLooks.Labels, LabelScene.Spot, new[] { F("Name", "Intersection 1"), F("Main road", "Road 1"), F("Main station", "0+320.00"), F("Side road", "Road 2"), F("Side station", "0+000.00"), F("Angle", 87.5, 1), E, N }, S(Crossing, "Right below", 1, new("<Name>"), new("<Main road> <Main station>"), new("<Side road> <Side station>"), new("E <Easting:3>  N <Northing:3>"), new("ANGLE <Angle:1>")), false, "The labels of INTERSECTIONLABEL."),
        new(Spot, "Spot levels", TextLooks.Labels, LabelScene.Spot, new[] { F("Elevation", 62.075, 2), E, N }, S(Spot, "Right", 0, Hung("Level", "<Elevation:2>", "Middle left", 1.4, 0)), false, "The labels of SPOTLEVEL and SPOTGRID."),
        new(Slope, "Slope labels", TextLooks.Labels, LabelScene.Along, new[] { F("Slope", 2.35, 2), F("Ratio", "1:42.6"), F("Elevation", 62.075, 2) }, S(Slope, "Above", 1, new LabelLine("<Slope:2>%")), false, "The labels of SLOPELABEL."),
        new(Parcel, "Parcels", TextLooks.Parcels, LabelScene.Area, new[] { F("Name", "Parcel 12"), F("Number", 12.0), F("Area", new Big(1250.5), 2), F("Hectares", .12505, 4), F("Feddan", .29768, 3), F("Perimeter", new Big(145.2), 2), F("Note", "Residential") }, S(Parcel, "Centre", 0, new("<Name>"), new("<Area:2> m²")), false, "The label inside each parcel. One feddan is 4200.83 m²."),
        new(Side, "Parcel sides", TextLooks.Parcels, LabelScene.Along, new[] { F("Length", 25.4, 2), F("Azimuth", "45°00'00\""), F("Arc", "R 30.000"), F("Radius", 30.0, 3), F("Delta", "48°30'36\""), F("Chord", 24.6, 3) }, S(Side, "Centre", 0, Hung("Length", "<Length:2>  <Arc>", "Bottom center", 0, 1), Hung("Azimuth", "<Azimuth>", "Top center", 0, -1)), false, "The labels of PARCELLABEL with length and azimuth; tags stay as they are. Radius, delta and chord are empty on straight sides, the azimuth on arcs."),
        new(Pipe, "Pipes", TextLooks.Networks, LabelScene.Along, new[] { F("Name", "P-1"), F("Diameter", 300.0), F("Length", 42.5, 2), F("Slope", 1.2, 2), F("Material", "uPVC"), F("From", "MH-1"), F("To", "MH-2"), F("Invert start", 58.2, 2), F("Invert end", 57.69, 2) }, S(Pipe, "Above", 1.4, new LabelLine("<Name>  ø<Diameter>  L=<Length:2>  S=<Slope:2>%")), true, OnBoth + " Usually sized on the screen; with a style of its own in mm on paper. Left out where the pipe is much shorter than its label."),
        new(Structure, "Manholes and inlets", TextLooks.Networks, LabelScene.Spot, new[] { F("Name", "MH-1"), F("Kind", "Manhole"), F("Rim", 61.3, 2), F("Bottom", 58.2, 2), F("Depth", 3.1, 2), F("Pipes", "IN 58.25 (P-1)\nOUT 58.20 (P-2)"), E, N }, S(Structure, "Right below", 1.5, new("<Name>"), new("RIM <Rim:2>"), new("<Pipes>")), true, OnBoth),
        new(Catchment, "Catchments", TextLooks.Networks, LabelScene.Area, new[] { F("Name", "MH-1"), F("Area", .425, 3), F("C", .6, 2), F("Tc", 10.0, 1) }, S(Catchment, "Centre", 0, new("<Name>"), new("A=<Area:3> ha  C=<C>"), new("Tc=<Tc:1> min")), true, OnBoth)
    };
    public static LabelKind Kind(string id) => All.First(k => k.Id == id);
    /// <summary>The kinds of label that a result has, by the kind of its link.</summary>
    public static string[] OfLink(string link) => link switch { "road-station" => new[] { Offset }, "junction-label" => new[] { Crossing }, "surface-spot" or "surface-spots" => new[] { Spot }, "surface-slope" => new[] { Slope }, "surface-contourline" => new[] { Contour }, "parcel-labels" => new[] { Side }, "net-draw" => new[] { Pipe, Structure, Catchment }, _ => Array.Empty<string>() };
    /// <summary>The style of a kind, or null when it looks as usual. A style that names no font has that of the label properties.</summary>
    public static PointLabelStyle? Of(Project p, string kind) => p.KindStyles.FirstOrDefault(k => k.Kind == kind)?.Style is { } s ? s.Font == null ? s with { Font = TextLooks.Of(p, Kind(kind).Look).Font } : s : null;
    /// <summary>What the editor begins with: the style, or the usual look in the size that is set now.</summary>
    public static PointLabelStyle Start(Project p, string kind) { if (p.KindStyles.FirstOrDefault(k => k.Kind == kind)?.Style is { } s) return s; var k = Kind(kind); double? mm = k.Look == TextLooks.Contours ? p.ContourMm > 0 ? p.ContourMm : null : TextLooks.Of(p, k.Look).Mm; return mm is { } h ? Tall(k.Usual, h) : k.Usual; }
    /// <summary>All components in another height; what is shifted from the anchor moves with it.</summary>
    public static PointLabelStyle Tall(PointLabelStyle s, double h) => s with { Lines = s.Lines.Select(l => l.Height > 0 ? l with { Height = h, Dx = Math.Round(l.Dx * h / l.Height, 4), Dy = Math.Round(l.Dy * h / l.Height, 4) } : l with { Height = h }).ToArray() };
    public static object? Example(LabelKind k, string field) => k.Fields.FirstOrDefault(f => f.Name.Equals(field, StringComparison.OrdinalIgnoreCase))?.Sample;

    static readonly Regex Token = new(@"<\s*([A-Za-z][A-Za-z ]*?)\s*(?::\s*(\d))?\s*>", RegexOptions.Compiled);
    /// <summary>A row with its fields filled in; null when all of them are empty.</summary>
    public static string? Say(string text, Func<string, object?> get)
    {
        bool any = false, some = false; var s = Token.Replace(text, m =>
        {
            any = true; string N(double v, string sep) => double.IsFinite(v) ? v.ToString(m.Groups[2].Success ? sep + "0" + (m.Groups[2].Value == "0" ? "" : "." + new string('0', m.Groups[2].Value[0] - '0')) : sep + "0.###", Geo.Inv) : "";
            var t = get(m.Groups[1].Value.ToLowerInvariant()) switch { double d => N(d, ""), Big b => N(b.V, "#,"), { } o => o.ToString() ?? "", _ => "" }; some |= t != ""; return t;
        }).Trim(); return any && !some || s == "" ? null : s;
    }
    public static string? Error(LabelKind k, string text) { foreach (Match m in Regex.Matches(text, "<[^<>]*>")) if (Token.Match(m.Value) is not { Success: true } t || Example(k, t.Groups[1].Value) == null) return $"There is no field {m.Value}. The fields are {string.Join(", ", k.Fields.Select(f => f.Token))}."; return null; }

    /// <summary>A label where it stands: its texts, the lines under them, and its frame.</summary>
    public sealed record Placed(PointLabel L, Labels.OBox At, PointLabelStyle Style)
    {
        /// <summary>The label as drawing objects; those without a colour of their own have none.</summary>
        public List<Entity> Items()
        {
            var o = new List<Entity>(); foreach (var (t, c) in PointLook.Texts(L, At, Style.Font)) o.Add(t with { Color = c ?? Style.Color }); foreach (var (a, b, c) in PointLook.Rules(L, At)) o.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b)) { Color = c ?? Style.Color });
            if (Style.Frame) o.Add(new PolyEnt(Export.Framed(At, L.Base).SkipLast(1).Select(q => Vtx.Of(q)).ToArray(), true) { Color = Style.Color }); return o;
        }
    }
    /// <summary>Puts a label at a place; dir = direction that is "right" for the label, view = turn of the view it must read well in. A label that would stand on its head is turned round where it is.</summary>
    public static Placed? Put(PointLabelStyle s, Pt at, double dir, double k, Func<string, object?> get, double view = 0)
    {
        if (PointLook.Lay(s, t => Say(t, get), k) is not { } l) return null; double turn = s.Level ? -view : dir; var u = Pt.Polar(l.Usual.Angle); var mid = new Pt(l.Usual.Dx, l.Usual.Dy) + u * (l.W / 2) + new Pt(-u.Y, u.X) * (l.H / 2);
        if (s.Level && Math.Cos(dir + view) < -1e-6) mid = new(-mid.X, mid.Y); var r = Pt.Polar(turn); mid = at + r * mid.X + new Pt(-r.Y, r.X) * mid.Y; double a = Labels.Upright(turn + l.Usual.Angle + view) - view; u = Pt.Polar(a); return new(l, new(mid - u * (l.W / 2) - new Pt(-u.Y, u.X) * (l.H / 2), a, l.W, l.H), s);
    }

    // ---- what the fields say ----
    public static Func<string, object?> OfStation(Road r, Alignment a, double s, string code = "", Func<Pt, double?>? ground = null, Func<double, double?>? design = null) { var p = a.At(s).P; return f => f switch { "station" => a.Sta(s), "code" => code, "road" => r.Name, "easting" => p.X, "northing" => p.Y, "ground" => ground?.Invoke(p), "design" => design?.Invoke(s), _ => null }; }
    public static Func<string, object?> OfBend(Road r, Bend b) => f => f switch { "number" => (double)(b.Pi + 1), "radius" => b.R, "spirals" => b.L1 + b.L2 > 0 ? FormattableString.Invariant($"Ls {b.L1:0.##}{(b.L1 == b.L2 ? "" : FormattableString.Invariant($" / {b.L2:0.##}"))}") : "", "delta" => Geo.Azimuth(Math.PI / 2 - Math.Abs(b.Defl)), "tangent" => b.T1, "length" => b.S1 - b.S0, "external" => b.E, "road" => r.Name, "easting" => b.At.X, "northing" => b.At.Y, _ => null };
    public static Func<string, object?> OfRoad(Road r, Alignment a) => f => f switch { "name" => r.Name, "length" => a.End - a.Start, "start" => a.Sta(a.Start), "end" => a.Sta(a.End), _ => null };
    public static Func<string, object?> OfSpot(Pt p, double z) => f => f switch { "elevation" => z, "easting" => p.X, "northing" => p.Y, _ => null };
    public static Func<string, object?> OfParcel(ParcelEnt p) => f => f switch { "name" => p.Title(), "number" => (double)p.Number, "area" => new Big(p.Area()), "hectares" => p.Area() / 1e4, "feddan" => p.Area() / 4200.83, "perimeter" => new Big(p.Perimeter()), "note" => p.Note, _ => null };
    /// <summary>Where the label of a PI stands and which way it goes: outside the curve.</summary>
    public static (Pt At, double Dir) AtBend(Alignment a, Bend b, double mm) { var d = b.At - a.At((b.S0 + b.S1) / 2).P; var h = d.Len() < 1e-9 ? 0 : d.Angle(); return (b.At + Pt.Polar(h, 3 * mm), h); }

    internal static bool Broken(Project p) => p.KindStyles.Any(k => k?.Kind is null || k.Style is null || PointLook.Broken(k.Style)) || p.KindStyles.GroupBy(k => k.Kind).Any(g => g.Count() > 1);
}
