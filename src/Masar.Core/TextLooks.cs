namespace Masar.Core;

/// <summary>A font as it is written in <see cref="TextEnt.Font"/>, taken apart. Name "" = the program's own font, "*Arial" = an installed family, otherwise a file. Weight: 0 normal, 1 medium, 2 bold, 3 heavy.</summary>
public readonly record struct FontSpec(string Name, int Weight = 0, bool Italic = false)
{
    public static readonly string[] Weights = { "Normal", "Medium", "Bold", "Heavy" };
    public static FontSpec Of(string? s)
    {
        if (string.IsNullOrEmpty(s)) return new(""); var p = s.Split('|'); return new(p[0] == "*" ? "" : p[0], p.Contains("h") ? 3 : p.Contains("b") ? 2 : p.Contains("m") ? 1 : 0, p.Contains("i"));
    }
    /// <summary>Null when it is just the program's own font.</summary>
    public string? Text() => Name is null or "" && Weight == 0 && !Italic ? null : (string.IsNullOrEmpty(Name) ? "*" : Name) + Weight switch { 1 => "|m", 2 => "|b", 3 => "|h", _ => "" } + (Italic ? "|i" : "");
    public bool Bold => Weight >= 2;
    public bool Family => string.IsNullOrEmpty(Name) || Name[0] == '*';
    public bool Shx => !Family && Name.Split(',')[0].EndsWith(".shx", StringComparison.OrdinalIgnoreCase);
    /// <summary>Thickness of the strokes of an .shx font over the height of the text; 0 = a thin line.</summary>
    public static double Stroke(int weight) => weight switch { 1 => .1, 2 => .16, 3 => .22, _ => 0 };
    /// <summary>Slant given to fonts that have no italic letters of their own, radians.</summary>
    public const double Lean = .2094;
}

/// <summary>How the texts of one kind look. Null = as usual.</summary>
public sealed record TextLook(string Kind)
{
    public string? Font { get; init; }
    /// <summary>Height, mm on paper.</summary>
    public double? Mm { get; init; }
}

/// <summary>What the person changed for one kind; what is null stays as it is. Mm below 0 = back to the usual size.</summary>
public sealed record LookChange(string Kind, string? Name = null, int? Weight = null, bool? Italic = null, double? Mm = null)
{
    public bool Empty => Name == null && Weight == null && Italic == null && Mm == null;
    public string? On(string? font) { var f = FontSpec.Of(font); return new FontSpec(Name ?? f.Name, Weight ?? f.Weight, Italic ?? f.Italic).Text(); }
}

/// <summary>Font, size and weight of every kind of text that the program writes, kept with the project.</summary>
public static class TextLooks
{
    public const string Points = "Points", Contours = "Contours", Stations = "Stations", Curves = "Curves", Samples = "Samples", RoadName = "RoadName", Labels = "Labels", Networks = "Networks", Parcels = "Parcels", Dims = "Dimensions", Tables = "Tables", Profiles = "Profiles", Checks = "Checks", Title = "Title", Text = "Text", Panels = "Panels";
    /// <summary>Usual = the usual height, 0 where each has its own; Lo and Hi = sizes that make sense.</summary>
    public sealed record Kind(string Id, string Name, double Usual = 0, double Lo = .1, double Hi = 100);
    public static readonly Kind[] Kinds =
    {
        new(Points, "Survey points"), new(Contours, "Contours", Project.FirstContour, 0), new(Stations, "Road stations", Export.StationMm), new(Curves, "Curve points and PIs", Export.CurveMm), new(Samples, "Sample lines", 2.4), new(RoadName, "Road name"),
        new(Labels, "Station, level and slope labels"), new(Networks, "Pipe networks and basins"), new(Parcels, "Parcels"), new(Dims, "Dimensions"), new(Tables, "Tables"), new(Profiles, "Profiles and sections in the drawing"), new(Checks, "Checks, inspections, revisions"),
        new(Title, "Title block and sheet frame", 2.5, 1, 3), new(Text, "Texts (TEXT, MTEXT, imported)"), new(Panels, "Profile and Section tabs (pixels)", 11, 8, 16)
    };
    public static Kind Of(string id) => Kinds.First(k => k.Id == id);
    public static TextLook Of(Project p, string kind) => p.Texts.FirstOrDefault(t => t.Kind == kind) ?? new(kind);
    /// <summary>Height in mm on paper of a kind with one usual size.</summary>
    public static double Mm(Project p, string kind) => kind == Contours ? p.ContourMm : Of(p, kind).Mm ?? Of(kind).Usual;

    public static string OfLink(string kind) => kind switch
    {
        "road-profileview" or "road-sections" or "road-mass" or "storm-graph" or "pond-graph" or "hydro-graph" => Profiles, "net-draw" or "surface-catch" => Networks, "parcel-labels" => Parcels, "surface-contourline" => Contours,
        "check-draw" or "net-clashmarks" or "road-designmarks" or "road-progress" => Checks, "road-station" or "junction-label" or "surface-spot" or "surface-spots" or "surface-slope" => Labels, _ => Tables
    };
    /// <summary>The kind of an object that is not made from the design any more; null when it has no text.</summary>
    public static string? OfEntity(Entity e) => e switch
    {
        DimEnt => Dims, ParcelEnt => Parcels, GroupEnt => Text,
        TextEnt or MTextEnt => e.Layer switch { "C-FEATURE-TEXT" or "C-TOPO-TEXT" or "C-STATION-TEXT" or "C-INTERSECTION-TEXT" => Labels, "REV-TEXT" or "QC-TEXT" => Checks, "P-TEXT" or "X-TEXT" or "M-TEXT" => Profiles, Drainage.NetText or Drainage.BasinLayer => Networks, _ => e.Layer.StartsWith("C-CHECK") ? Checks : Text }, _ => null
    };

    public static string? FontOf(Entity e) => e switch { TextEnt t => t.Font, MTextEnt m => m.Font, DimEnt d => d.Font, ParcelEnt p => p.Font, _ => null };
    /// <summary>The object with another font; the pieces of a group each get theirs.</summary>
    public static Entity Font(Entity e, Func<string?, string?> f) => e switch { TextEnt t => t with { Font = f(t.Font) }, MTextEnt m => m with { Font = f(m.Font) }, DimEnt d => d with { Font = f(d.Font) }, ParcelEnt p => p with { Font = f(p.Font) }, GroupEnt g => g with { Items = g.Items.Select(x => Font(x, f)).ToArray() }, _ => e };

    /// <summary>Runs something that makes drawing objects so that their texts are measured and written in this font where they name none.</summary>
    public static IReadOnlyList<Entity> Wear(string? font, Func<IReadOnlyList<Entity>> make)
    {
        if (font == null) return make(); return Dress(font, Under(font, make));
    }
    public static T Under<T>(string? font, Func<T> make) { var was = TextEnt.Own; TextEnt.Own = font; try { return make(); } finally { TextEnt.Own = was; } }
    public static List<Entity> Dress(string? font, IEnumerable<Entity> e) => font == null ? e.ToList() : e.Select(x => Font(x, f => f ?? font)).ToList();

    /// <summary>Changes the look of some kinds in the whole project: what is drawn live, what was written before, and the recipes of results. Returns the links that must be made again.</summary>
    public static HashSet<int> Apply(Project p, IReadOnlyList<LookChange> all)
    {
        var again = new HashSet<int>(); var paper = p.Layouts.SelectMany(l => l.Notes).Where(e => e.Link != null).Select(e => e.Link!.Value).ToHashSet();
        foreach (var c in all)
        {
            if (c.Empty) continue; var k = Of(c.Kind); if (c.Mm is { } v && v >= 0 && !(v >= k.Lo && v <= k.Hi)) throw new InvalidDataException(FormattableString.Invariant($"{k.Name}: a size from {k.Lo:0.##} to {k.Hi:0.##}.")); bool font = c.Name != null || c.Weight != null || c.Italic != null; double? mm = c.Mm is > 0 ? c.Mm : null;
            if (c.Kind == Points)
            {
                for (int i = 0; i < p.LabelStyles.Count; i++) { var s = p.LabelStyles[i]; p.LabelStyles[i] = s with { Font = c.On(s.Font), Lines = s.Lines.Select(l => l with { Height = mm ?? l.Height, Font = l.Font == null ? null : c.On(l.Font) ?? "*" }).ToArray() }; } continue;
            }
            for (int i = 0; i < p.KindStyles.Count; i++) if (LabelKinds.All.FirstOrDefault(x => x.Id == p.KindStyles[i].Kind) is { } lk && lk.Look == c.Kind)
                { var s = p.KindStyles[i].Style; if (font) s = s with { Font = s.Font == null ? null : c.On(s.Font) ?? "*", Lines = s.Lines.Select(l => l with { Font = l.Font == null ? null : c.On(l.Font) ?? "*" }).ToArray() }; if (c.Mm is { } h && h != 0) s = LabelKinds.Tall(s, h > 0 ? h : lk.Usual.Lines[0].Height); p.KindStyles[i] = new(lk.Id, s); }
            var look = Of(p, c.Kind); look = look with { Font = c.On(look.Font), Mm = c.Mm == null ? look.Mm : mm }; if (c.Kind == Contours) { if (c.Mm is { } h) p.ContourMm = h < 0 ? Project.FirstContour : h; look = look with { Mm = null }; }
            p.Texts.RemoveAll(t => t.Kind == c.Kind); if (look.Font != null || look.Mm != null) p.Texts.Add(look);
            Entity New(Entity e, bool sheet)
            {
                if (e.Link != null || OfEntity(e) != c.Kind) return e; if (font) e = Font(e, c.On); if (mm is not { } h || Annotation.Height(e) == null) return e;
                return sheet ? Annotation.Sized(e, h) : Annotation.Fit(e with { Paper = h }, p.Scale);
            }
            for (int i = 0; i < p.Entities.Count; i++) p.Entities[i] = New(p.Entities[i], false);
            for (int i = 0; i < p.Layouts.Count; i++) { var l = p.Layouts[i]; p.Layouts[i] = l with { Notes = l.Notes.Select(e => New(e, true)).ToArray(), Charts = c.Kind == Profiles && mm is { } h ? l.Charts.Select(x => x with { Text = h }).ToArray() : l.Charts }; }
            for (int i = 0; i < p.Links.Count; i++)
            {
                var l = p.Links[i]; int hi = Annotation.HeightArg(l.Kind); if (OfLink(l.Kind) != c.Kind || hi < 0 || hi >= l.Args.Length) continue; if (l.Stale == null) again.Add(l.Id); if (mm is not { } h) continue;
                if (paper.Contains(l.Id)) { var a = (string[])l.Args.Clone(); a[hi] = h.ToString("R", Geo.Inv); p.Links[i] = l with { Args = a }; } else p.Links[i] = Annotation.Fit(l with { Paper = h }, p.Scale);
            }
        }
        return again;
    }
    /// <summary>True when an older program would show the project differently.</summary>
    public static bool Used(Project p) => p.Texts.Count > 0 || p.Entities.Concat(p.Layouts.SelectMany(l => l.Notes)).Any(e => e is DimEnt { Font: not null } or ParcelEnt { Font: not null } || FontOf(e) is { } f && Newer(f)) || p.LabelStyles.Any(s => s.Font is { } f && Newer(f));
    static bool Newer(string f) { var s = FontSpec.Of(f); return s.Weight is 1 or 3 || s.Name == "" || !s.Family && (s.Weight > 0 || s.Italic); }
    internal static bool Broken(Project p) => p.Texts.Any(t => t?.Kind is null || t.Mm is { } m && !(m > 0 && m < 1e6)) || p.Texts.GroupBy(t => t.Kind).Any(g => g.Count() > 1);
}
