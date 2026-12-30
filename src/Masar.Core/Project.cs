using System.Globalization;
using System.Text;
using System.Text.Json;
namespace Masar.Core;

public readonly record struct SurveyPoint(string Id, double N, double E, double Z, string Desc = "")
{
    /// <summary>Layer name; null means layer 0, which also covers files saved before points had layers.</summary>
    public string? On { get; init; }
    /// <summary>The elevation is unknown (Z is 0 and must not be used).</summary>
    public bool NoZ { get; init; }
    /// <summary>Made by a tool on a drawing object: never part of the ground surface.</summary>
    public bool NotGround { get; init; }
    public LabelPos? Label { get; init; }
    public SourceLink? Src { get; init; }
    /// <summary>Number of the <see cref="Core.Link"/> that made it.</summary>
    public int? Link { get; init; }
    public string Layer() => On ?? "0";
    public double? Level() => NoZ ? null : Z;
    public bool Ground() => !NoZ && !NotGround;
    public string LabelText() => NoZ ? Id : $"{Id}  {Z.ToString("0.00", Geo.Inv)}";
    public Pt P() => new(E, N); public Pt3 P3() => new(E, N, Z);
}
/// <summary>Label position: lower-left corner relative to the point, metres, and rotation.</summary>
public sealed record LabelPos(double Dx, double Dy, double Angle);
/// <summary>The measured point a projected point came from; Offset is + left, - right of the line.</summary>
public sealed record SourceLink(string Id, double E, double N, double? Z, double Offset);
public sealed record NamedSurface(string Name, MeshData Mesh) { /// <summary>How it is built; null = fixed triangles.</summary>
    public SurfaceDef? Def { get; init; } public int? Link { get; init; } }
public sealed record Layer(string Name, string Color = "#FFFFFF", bool Visible = true, bool Locked = false);
public sealed record MeshData(Pt3[] V, int[] T);

public sealed class Project
{
    public const int FileVersion = 21;
    public int Version { get; set; } = FileVersion;
    public List<SurveyPoint> Points { get; set; } = new();
    public List<Layer> Layers { get; set; } = new() { new("0") };
    public List<Entity> Entities { get; set; } = new();
    public List<Road> Roads { get; set; } = new();
    /// <summary>Block definitions and external references.</summary>
    public List<BlockDef> Blocks { get; set; } = new();
    public List<PointGroup> Groups { get; set; } = new();
    /// <summary>Points that are in no group are not shown.</summary>
    public bool OthersHidden { get; set; }
    /// <summary>Point group the ground surface is built from; null = all ground points.</summary>
    public string? SurfaceGroup { get; set; }
    public List<NamedSurface> Surfaces { get; set; } = new();
    public const double FirstScale = 500, FirstContour = 1.8;
    /// <summary>Drawing scale 1 : n as written in the file; 0 in files from before it existed.</summary>
    public double PaperScale { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public double Scale => PaperScale > 0 ? PaperScale : FirstScale;
    /// <summary>Metres of the model for one mm on paper.</summary>
    public double Mm(double mm) => mm * Scale / 1000;
    /// <summary>Height of contour labels, mm on paper.</summary>
    public double ContourMm { get; set; } = FirstContour;
    /// <summary>Font and size of the kinds of text that do not look as usual.</summary>
    public List<TextLook> Texts { get; set; } = new();
    /// <summary>Styles of the labels of roads, contours, parcels and pipes; a kind that is not here looks as usual.</summary>
    public List<KindStyle> KindStyles { get; set; } = new();
    public List<PointStyle> PointStyles { get; set; } = PointLook.Points();
    public List<PointLabelStyle> LabelStyles { get; set; } = PointLook.Labels();
    /// <summary>PointLook of the points whose group names none.</summary>
    public string PointStyle { get; set; } = PointLook.Standard;
    public string LabelStyle { get; set; } = PointLook.Full;
    /// <summary>Only in files from before label styles: point label height in metres; 0 = constant size on the screen.</summary>
    public double LabelH { get; set; }
    /// <summary>Manual changes of the current surface, in order.</summary>
    public List<SurfaceEdit> Edits { get; set; } = new();
    public string? SurfaceName { get; set; }
    public List<Grading> Gradings { get; set; } = new();
    public List<Layout> Layouts { get; set; } = new();
    public List<SheetSet> Sets { get; set; } = new();
    public List<PipeNetwork> Networks { get; set; } = new();
    public List<Junction> Junctions { get; set; } = new();
    /// <summary>Design rains by return period.</summary>
    public List<Storm> Storms { get; set; } = new();
    /// <summary>Layers measured on site, how items are paid, and the payment certificates so far.</summary>
    public List<Inspection> Checks { get; set; } = new();
    public List<PayItem> Rates { get; set; } = new();
    public List<Certificate> Certificates { get; set; } = new();
    /// <summary>Distances asked for between two pipe networks.</summary>
    public List<Clearance> Clearances { get; set; } = new();
    /// <summary>Pictures that images and title blocks name.</summary>
    public List<Picture> Pictures { get; set; } = new();
    public Picture? Picture(string name) => Pictures.FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    /// <summary>The road design at earlier dates, and the surfaces they need; equal ones are kept once.</summary>
    public List<Revision> Revisions { get; set; } = new();
    public List<MeshData> Kept { get; set; } = new();
    public void Keep(string name, string date, string note, Surface? ground)
    {
        KeptSurface K(string n, MeshData m) { int i = Kept.FindIndex(q => Compare.Eq(q, m)); if (i < 0) { i = Kept.Count; Kept.Add(m); } return new(n, i); }
        var used = Roads.SelectMany(DesignState.Followed).ToHashSet(); var g = ground == null ? null : K(SurfaceName ?? "Ground", new(ground.V, ground.T)); Revisions.Add(new(name, date, note, Roads.ToArray(), Junctions.ToArray(), g, Surfaces.Where(s => used.Contains(s.Name)).Select(s => K(s.Name, s.Mesh)).ToArray()));
    }
    /// <summary>Removes a revision and the surfaces that no other one needs.</summary>
    public void Forget(string name)
    {
        Revisions.RemoveAll(r => r.Name == name); var used = Revisions.SelectMany(r => r.Surfaces.Append(r.Ground)).OfType<KeptSurface>().Select(k => k.Mesh).Distinct().Order().ToList(); KeptSurface M(KeptSurface k) => k with { Mesh = used.IndexOf(k.Mesh) }; Kept = used.Select(i => Kept[i]).ToList(); Revisions = Revisions.Select(r => r with { Ground = r.Ground is { } g ? M(g) : null, Surfaces = r.Surfaces.Select(M).ToArray() }).ToList();
    }
    /// <summary>A project with the design of a revision only.</summary>
    public Project Opened(Revision r) { var p = new Project { Roads = r.Roads.ToList(), Junctions = r.Junctions.ToList(), Minor = Minor, Major = Major }; if (r.Ground is { } g) { p.SurfaceOn = true; p.SurfaceName = g.Name; p.Imported = Kept[g.Mesh]; } p.Surfaces.AddRange(r.Surfaces.Select(s => new NamedSurface(s.Name, Kept[s.Mesh]))); return p; }
    /// <summary>What was made from the design and follows it.</summary>
    public List<Link> Links { get; set; } = new();
    public int NextLink { get; set; }
    public PolyEnt? FeatureLine(string name) => Entities.OfType<PolyEnt>().FirstOrDefault(p => p.Name == name);
    public string FreeLine(string n) { var u = n; for (int i = 2; FeatureLine(u) != null; i++) u = $"{n} {i}"; return u; }
    /// <summary>A copy of a feature line must not carry the name its gradings look for.</summary>
    public void NameCopies() { HashSet<string>? seen = null; for (int i = 0; i < Entities.Count; i++) if (Entities[i] is PolyEnt { Name: { } n } p && !(seen ??= new()).Add(n)) { var u = FreeLine(n); Entities[i] = p with { Name = u }; seen.Add(u); } }
    /// <summary>Layers whose breaklines and boundaries belong to the current surface (* and ? allowed); null = all.</summary>
    public string? SurfaceLines { get; set; }
    public List<DescKey> DescKeys { get; set; } = new();
    public bool SurfaceOn { get; set; }
    public double MaxEdge { get; set; }
    public double Minor { get; set; } = 1;
    public double Major { get; set; } = 5;
    /// <summary>Ground surface imported as faces; used instead of triangulating the points.</summary>
    public MeshData? Imported { get; set; }

    /// <summary>Shallow copy; safe for undo because the items are immutable.</summary>
    public Project Snapshot()
    {
        var p = (Project)MemberwiseClone();
        p.Points = new(Points); p.Layers = new(Layers); p.Entities = new(Entities); p.Roads = new(Roads); p.Groups = new(Groups); p.Surfaces = new(Surfaces); p.Blocks = new(Blocks); p.Edits = new(Edits); p.DescKeys = new(DescKeys); p.Gradings = new(Gradings); p.Layouts = new(Layouts); p.Sets = new(Sets); p.Networks = new(Networks); p.Junctions = new(Junctions); p.Links = new(Links); p.Storms = new(Storms); p.Checks = new(Checks); p.Rates = new(Rates); p.Certificates = new(Certificates); p.Revisions = new(Revisions); p.Kept = new(Kept); p.Clearances = new(Clearances); p.Pictures = new(Pictures); p.PointStyles = new(PointStyles); p.LabelStyles = new(LabelStyles); p.Texts = new(Texts); p.KindStyles = new(KindStyles); return p;
    }

    public BlockDef? Block(string name) => Blocks.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    /// <summary>Gives every placed block the pieces of its definition; call after a definition changed or a file was read.</summary>
    public void Link()
    {
        var ready = new Dictionary<string, Entity[]>(StringComparer.OrdinalIgnoreCase); var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Entity[] Of(string n) { if (ready.TryGetValue(n, out var r)) return r; if (Block(n) is not { } d) return ready[n] = Array.Empty<Entity>(); if (!open.Add(n)) throw new InvalidDataException($"Block \"{n}\" contains itself."); return ready[n] = d.Items.Select(One).ToArray(); }
        Entity One(Entity e) => e is InsertEnt i ? i with { Items = Of(i.Block) } : e;
        for (int k = 0; k < Blocks.Count; k++) if (Blocks[k].Items.Any(e => e is InsertEnt)) Blocks[k] = Blocks[k] with { Items = Of(Blocks[k].Name) }; for (int k = 0; k < Entities.Count; k++) if (Entities[k] is InsertEnt i && !ReferenceEquals(i.Items, Of(i.Block))) Entities[k] = One(i);
    }
    /// <summary>Gives the parcels the label style of the project.</summary>
    public void FaceParcels() { var s = LabelKinds.Of(this, LabelKinds.Parcel); for (int i = 0; i < Entities.Count; i++) if (Entities[i] is ParcelEnt e && (s == null ? e.Face != null : e.Face == null || !(ReferenceEquals(e.Face, s) || e.Face == s))) Entities[i] = e with { Face = s }; }
    /// <summary>Names of the blocks used by these objects, nested ones included.</summary>
    public HashSet<string> UsedBlocks(IEnumerable<Entity> ents)
    {
        var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase); void Go(IEnumerable<Entity> s) { foreach (var i in s.OfType<InsertEnt>()) if (r.Add(i.Block) && Block(i.Block) is { } d) Go(d.Items); } Go(ents); return r;
    }
    bool Newest() => Edits.Count + DescKeys.Count > 0 || SurfaceName != null || SurfaceGroup == NoPoints || SurfaceLines != null || Surfaces.Any(s => s.Def != null) || Entities.Any(e => e is PolyEnt { Role: PolyRole.Hole });
    bool Newer() => Blocks.Count > 0 || Entities.Any(e => e is Compound or SplineEnt);

    public PointGroup? Group(string name) => Groups.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    /// <summary>Points that make the ground surface.</summary>
    /// <summary>Value of SurfaceGroup for a surface made of lines only.</summary>
    public const string NoPoints = "-";
    /// <summary>Puts the current surface among the others with its definition, so another can take its place.</summary>
    public void StoreSurface(Surface? built)
    {
        if (!SurfaceOn) return; if (built == null) throw new InvalidDataException("The current surface is not built. Correct or remove it first."); var n = FreeName(SurfaceName ?? "Ground"); Surfaces.Add(new(n, Edits.Count == 0 && Imported != null ? Imported : new(built.V, built.T)) { Def = new(SurfaceGroup, MaxEdge, Imported, Edits.ToArray(), SurfaceLines) });
    }
    /// <summary>Starts a new current surface.</summary>
    public void StartSurface(string name, SurfaceDef d) { SurfaceOn = true; SurfaceName = name; SurfaceGroup = d.Group; MaxEdge = d.MaxEdge; Imported = d.Imported; Edits = d.Edits.ToList(); SurfaceLines = d.Lines; }
    public void UseSurface(NamedSurface s, Surface? built) { StoreSurface(built); Surfaces.Remove(s); StartSurface(s.Name, s.Def ?? new(null, 0, s.Mesh, Array.Empty<SurfaceEdit>(), NoPoints)); }
    public string FreeName(string n) { var u = n; for (int i = 2; Surfaces.Any(s => s.Name.Equals(u, StringComparison.OrdinalIgnoreCase)); i++) u = $"{n} {i}"; return u; }
    public IEnumerable<SurveyPoint> GroundPoints() => SurfaceGroup == NoPoints ? Array.Empty<SurveyPoint>() : (SurfaceGroup == null ? Points : (Group(SurfaceGroup) ?? throw new InvalidDataException($"The point group \"{SurfaceGroup}\" of the surface no longer exists.")).Members(Points)).Where(p => p.Ground());

    /// <summary>Breaklines and boundaries of the current surface.</summary>
    public IEnumerable<PolyEnt> SurfaceParts() { Func<string, bool> on = string.IsNullOrWhiteSpace(SurfaceLines) ? _ => true : GroupRule.ByText(SurfaceLines); return Entities.OfType<PolyEnt>().Where(p => p.Role != PolyRole.None && on(p.Layer)); }
    public Surface BuildSurface()
    {
        var pl = SurfaceParts().ToList(); Surface s; int lost = 0; IEnumerable<SurfaceEdit> later = Edits;
        if (Imported is { } m) s = new Surface(m.V, m.T);
        else
        {
            var br = pl.Where(p => p.Role == PolyRole.Breakline).Select(p =>
            {
                if (p.V.Any(v => v.Z is null)) throw new InvalidDataException("A breakline has vertices without elevation.");
                var l = p.V.Select(v => new Pt3(v.X, v.Y, v.Z!.Value)).ToList(); if (l.Count < 2) throw new InvalidDataException("A breakline needs at least two points."); if (p.Closed) l.Add(l[0]); return (IReadOnlyList<Pt3>)l;
            });
            // points added, moved or left out go into the triangulation itself, up to the first pasted surface; Raise comes last, so its amount is taken off points edited after it
            var pts = GroundPoints().Select(p => p.P3()).ToList(); double up = 0; int first = Edits.FindIndex(e => e.Kind == EditKind.Paste); if (first < 0) first = Edits.Count; int Find(Pt3 p) => pts.FindIndex(q => q.P().Dist(p.P()) < 1e-3);
            foreach (var e in Edits.Take(first)) switch (e.Kind)
                {
                    case EditKind.AddPoint: { var i = Find(e.P); var n = e.P with { Z = e.P.Z - up }; if (i < 0) pts.Add(n); else pts[i] = n; break; }
                    case EditKind.DeletePoint: { var p = e.P.P(); if (pts.RemoveAll(q => q.P().Dist(p) < 1e-3) == 0) lost++; break; }
                    case EditKind.MovePoint: { var i = Find(e.P); if (i < 0) lost++; else pts[i] = e.Q with { Z = e.Q.Z - up }; break; }
                    case EditKind.Raise: up += e.Q.Z; break;
                }
            s = Surface.Build(pts, br, null, MaxEdge); if (pl.LastOrDefault(p => p.Role == PolyRole.Boundary) is { } bd)
            {
                // triangle edits belong to whole triangles, so the boundary cuts after them, but before a pasted surface
                var own = Edits.Take(first).Where(e => e.Kind is EditKind.DeleteLine or EditKind.SwapLine or EditKind.Raise).ToList(); if (own.Count > 0) { var (x, n) = Terrain.Edit(new(s.V, s.T), own); lost += n; var u = new Surface(x.V, x.T); u.Warnings.AddRange(s.Warnings); s = u; }
                s = s.Within(bd.V.Select(v => v.P()).ToList()); later = Edits.Skip(first);
            }
            else later = Edits.Where((e, i) => i >= first || e.Kind is EditKind.DeleteLine or EditKind.SwapLine or EditKind.Raise);
        }
        var warn = s.Warnings; if (later.Any()) { var (x, n) = Terrain.Edit(new(s.V, s.T), later); lost += n; s = new Surface(x.V, x.T); }
        foreach (var h in pl.Where(p => p.Role == PolyRole.Hole)) if (h.Bounds().Hits(s.Bounds)) { var x = Terrain.Crop(s, h.V.Select(v => v.P()).ToList(), false); s = new Surface(x.V, x.T); }
        if (!ReferenceEquals(warn, s.Warnings)) s.Warnings.AddRange(warn); s.Lost = lost; if (lost > 0) s.Warnings.Add($"{lost} manual edit(s) no longer fit, because the points or triangles they changed are gone."); return s;
    }

    internal static JsonSerializerOptions Compact => Opt;
    static readonly JsonSerializerOptions Opt = new() { IgnoreReadOnlyProperties = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { SkipFalse } }, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    /// <summary>Leaves unset point flags out of the file; there can be hundreds of thousands of points.</summary>
    static void SkipFalse(System.Text.Json.Serialization.Metadata.JsonTypeInfo t) { if (t.Type == typeof(SurveyPoint)) foreach (var p in t.Properties) if (p.PropertyType == typeof(bool)) p.ShouldSerialize = (_, v) => v is true; }
    /// <summary>References are saved as a path only, and the version stays 2 while an older program can still read everything.</summary>
    public string ToJson() { var p = Snapshot(); var used = Core.Pictures.Used(this); p.Pictures.RemoveAll(q => !used.Contains(q.Name)); p.PaperScale = Scale; p.Version = KindStyles.Count > 0 ? 21 : PointLook.Rich(this) ? 20 : TextLooks.Used(this) ? 19 : PointLook.Used(this) ? 18 : used.Count > 0 ? 17 : Clearances.Count > 0 ? 16 : Revisions.Count > 0 ? 15 : Checks.Count + Rates.Count + Certificates.Count > 0 ? 14 : Roads.Any(r => r.HasTargets()) || Groups.Any(g => g.Styled()) ? 13 : Storms.Count > 0 || Networks.Any(n => n.S.Any(s => s.Basin != null)) ? 12 : Links.Count > 0 || Layouts.Any(l => l.Notes.Any(e => e is DimEnt { On: not null })) ? 11 : Layouts.Any(l => l.Views.Any(v => v.Clip.Length > 0 || v.Grid > 0) || l.Notes.Any(e => e is GroupEnt or DimEnt)) ? 10 : Networks.Count + Junctions.Count > 0 ? 9 : Sets.Count > 0 || Layouts.Any(l => l.Charts.Length > 0) ? 8 : Gradings.Count + Layouts.Count > 0 || Entities.Any(e => e is ParcelEnt or PolyEnt { Name: not null }) || Blocks.Any(b => b.Items.Any(e => e is ParcelEnt)) ? 7 : Roads.Any(r => r.HasCorridorExtras()) ? 6 : Roads.Any(r => r.HasExtras()) ? 5 : Newest() ? 4 : Newer() ? 3 : 2; p.Blocks = Blocks.Select(b => b.Source == null ? b : b with { Items = Array.Empty<Entity>() }).ToList(); return JsonSerializer.Serialize(p, Opt); }
    public static Project FromJson(string s)
    {
        var p = JsonSerializer.Deserialize<Project>(s, Opt) ?? throw new InvalidDataException("Empty project file.");
        if (p.Version > FileVersion) throw new InvalidDataException("This project was saved by a newer version of the program.");
        if (p.Points is null || p.Layers is null || p.Entities is null || p.Roads is null) throw new InvalidDataException("The project file is damaged.");
        // null elements or names inside the lists are a damaged file too, not a crash later in export or drawing
        if (p.Points.Any(q => q.Id is null || q.Desc is null) || p.Layers.Any(l => l is null || l.Name is null || l.Color is null) || p.Entities.Any(e => e is null || e.Layer is null) || p.Roads.Any(r => r is null)) throw new InvalidDataException("The project file is damaged.");
        for (int i = 0; i < p.Roads.Count; i++) { var r = p.Roads[i]; if (r.Pis is null || r.Pvis is null || r.Section is null) throw new InvalidDataException("The project file is damaged."); p.Roads[i] = r with { Offsets = r.Offsets ?? Array.Empty<OffsetLine>(), Others = r.Others ?? Array.Empty<NamedProfile>(), Grounds = r.Grounds ?? Array.Empty<GroundRef>(), Marks = r.Marks ?? Array.Empty<ProfMark>(), Shown = r.Shown ?? Array.Empty<string>(), Assemblies = r.Assemblies ?? Array.Empty<NamedAssembly>(), Regions = r.Regions ?? Array.Empty<Region>(), Super = r.Super ?? Array.Empty<SuperPoint>(), Equations = r.Equations ?? Array.Empty<StaEq>() }; }
        p.Groups ??= new(); p.Surfaces ??= new(); p.Blocks ??= new(); p.Edits ??= new(); p.DescKeys ??= new(); p.Gradings ??= new(); p.Layouts ??= new(); p.Sets ??= new(); p.Networks ??= new(); p.Junctions ??= new(); p.Links ??= new(); p.Storms ??= new(); p.Checks ??= new(); p.Rates ??= new(); p.Certificates ??= new(); p.Revisions ??= new(); p.Kept ??= new(); p.Clearances ??= new(); p.Pictures ??= new(); if (p.Groups.Any(g => g is null || g.Name is null || g.Ids is null) || p.Surfaces.Any(x => x is null || x.Name is null) || p.Blocks.Any(b => b is null || b.Name is null || b.Items is null) || p.Gradings.Any(g => g is null) || p.Layouts.Any(l => l is null) || p.Sets.Any(x => x is null) || p.Networks.Any(n => n is null) || p.Junctions.Any(j => j is null) || p.DescKeys.Any(k => k is null || k.Pattern is null || k.Layer is null) || p.Entities.OfType<PolyEnt>().Any(e => e.V is null)) throw new InvalidDataException("The project file is damaged."); if (p.Pictures.Any(q => q?.Name is null || q.W < 1 || q.H < 1) || p.Clearances.Any(c => c is null || c.Error() != null) || p.Kept.Any(m => m?.V is null || m.T is null || m.T.Length % 3 != 0 || m.T.Any(i => i < 0 || i >= m.V.Length)) || p.Revisions.Any(r => r?.Name is null || r.Date is null || r.Roads is null || r.Junctions is null || r.Surfaces is null || r.Surfaces.Append(r.Ground).Any(k => k != null && (k.Name is null || k.Mesh < 0 || k.Mesh >= p.Kept.Count)) || r.Roads.Any(q => q?.Name is null || q.Pis is null || q.Pvis is null || q.Section is null) || r.Junctions.Any(j => j?.Main is null || j.Side is null || j.R is not { Length: 4 }))) throw new InvalidDataException("The project file is damaged."); if (p.Checks.Any(c => c is null || c.Error() != null) || p.Rates.Any(r => r?.Item is null || r.Unit is not ("m3" or "m2" or "t")) || p.Certificates.Any(c => c?.Lines is null || c.Ranges is null || c.Date is null || c.Earth is null || c.Note is null || c.Lines.Any(l => l?.Road is null || l.Item is null || l.Unit is null) || c.Ranges.Any(r => r?.Road is null || r.Item is null))) throw new InvalidDataException("The project file is damaged."); if (p.Storms.Any(s => s?.Name is null || s.Rain is null || s.T is null || s.I is null || s.T.Length != s.I.Length) || p.Networks.Any(n => n.S.Any(s => s.Basin is { } b && (b.Ring is null || b.Path is null)))) throw new InvalidDataException("The project file is damaged."); if (p.Links.Any(l => l?.Kind is null || l.Source is null || l.Args is null || l.Args.Any(a => a is null) || l.Area is null) || p.Links.Select(l => l.Id).Distinct().Count() != p.Links.Count) throw new InvalidDataException("The project file is damaged."); p.NextLink = Math.Max(p.NextLink, p.Links.Select(l => l.Id).DefaultIfEmpty(0).Max()); if (p.Networks.Any(n => n.Name is null || n.S is null || n.P is null || n.Rules?.Sizes is null || n.Rain is null || n.Shown is null || n.S.Any(x => x?.Name is null) || n.P.Any(x => x?.From is null || x.To is null) || Drainage.Error(n) != null) || p.Junctions.Any(j => j.Name is null || j.Main is null || j.Side is null || j.R is not { Length: 4 }) || p.Sets.Any(s => s.Name is null || s.Road is null || s.Breaks is null) || p.Layouts.Any(l => l.Charts is null || l.Views?.Any(v => v.Matches is null || v.Clip is null) == true || l.Notes?.Any(e => e is null or GroupEnt { Items: null }) == true) || p.Gradings.Any(g => g.Steps is null || g.Line is null) || p.Layouts.Any(l => l.Views is null || l.Notes is null || l.Title is null) || p.Entities.OfType<ParcelEnt>().Any(e => e.V is null || e.Bulge is null || e.V.Length < 2 || e.V.Length != e.Bulge.Length)) throw new InvalidDataException("The project file is damaged."); p.Link(); p.Version = FileVersion;
        if (p.Surfaces.Select(s => s.Mesh).Concat(p.Surfaces.Select(s => s.Def?.Imported)).Concat(p.Edits.Concat(p.Surfaces.SelectMany(s => s.Def?.Edits ?? Array.Empty<SurfaceEdit>())).Select(e => e.Mesh)).Append(p.Imported).Any(m => m != null && (m.T.Length % 3 != 0 || m.T.Any(i => i < 0 || i >= m.V.Length)))) throw new InvalidDataException("The project file has an invalid surface.");
        p.PointStyles ??= new(); p.LabelStyles ??= new(); p.PointStyle ??= PointLook.Standard; p.LabelStyle ??= PointLook.Full; p.Texts ??= new(); p.KindStyles ??= new(); if (LabelKinds.Broken(p) || PointLook.Broken(p) || TextLooks.Broken(p) || !double.IsFinite(p.PaperScale) || p.PaperScale is < 0 or > 1e7 || !(p.ContourMm >= 0)) throw new InvalidDataException("The project file is damaged."); if (p.PaperScale == 0) PointLook.Upgrade(p);
        if (p.Layers.All(l => l.Name != "0")) p.Layers.Insert(0, new("0"));
        p.KindStyles.RemoveAll(k => LabelKinds.All.All(x => x.Id != k.Kind)); p.FaceParcels(); return p;
    }
    /// <summary>Writes to a side file first so a failed save never destroys the previous one.</summary>
    public void Save(string path) { var t = path + ".tmp"; File.WriteAllText(t, ToJson()); File.Move(t, path, true); }
    public static Project Load(string path) => FromJson(File.ReadAllText(path));
}

public static class PointFile
{
    public static readonly string[] Formats = { "PNEZD", "PENZD", "NEZD", "ENZD", "PNEZ", "PENZ", "NEZ", "ENZ" };
    /// <summary>Column letters: P number, N northing, E easting, Z elevation, D description, X a column to skip.</summary>
    public static string Format(string s) { s = s.Trim().ToUpperInvariant(); if (s.Length == 0 || s.Any(c => !"PNEZDX".Contains(c)) || "PNEZD".Any(c => s.Count(x => x == c) > 1) || !s.Contains('N') || !s.Contains('E')) throw new InvalidDataException("A format is made of the letters P N E Z D and X (skip), each once except X, and needs N and E."); return s; }
    /// <summary>Reads comma, semicolon, tab or space separated points. Unreadable rows are reported, not guessed.</summary>
    public static (List<SurveyPoint> Points, List<string> Bad) Read(string text, string format)
    {
        format = Format(format); int C(char c) => format.IndexOf(c); int ip = C('P'), inn = C('N'), ie = C('E'), iz = C('Z'), id = C('D'); var r = new List<SurveyPoint>(); var bad = new List<string>(); int row = 0;
        // Decimal commas in a comma separated file (1,2765432,5,512345,2,100,5) split every coordinate in two and would shift the columns. They show as twice as many whole numbers as coordinates, or as an elevation that no ground has.
        int from = Math.Min(inn, ie); bool plain = iz == from + 2 && Math.Abs(inn - ie) == 1; string[] Cells(string l) => l.Split(',').Select(s => s.Trim().Trim('"')).ToArray();
        int Whole(string[] f) { int n = 0; while (from + n < f.Length && Geo.Digits(f[from + n]) is { Length: > 0 } t && t.TrimStart('-').All(char.IsAsciiDigit)) n++; return n; }
        bool commas = plain && text.Split('\n').Where(l => l.Contains(',') && !l.Contains('\t') && !l.Contains(';')).Select(Cells).Any(f => Whole(f) is var n && (n >= 6 || n >= 4 && double.TryParse(Geo.Digits(f[iz]), NumberStyles.Float, Geo.Inv, out var z) && Math.Abs(z) > 10000)); bool first = true;
        foreach (var raw in text.Split('\n'))
        {
            row++; var line = raw.Trim().TrimStart('\uFEFF'); if (line.Length == 0 || line[0] == '#') continue;
            char? sep = line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : line.Contains(',') ? ',' : null;
            var f = (sep is { } c ? line.Split(c) : line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(s => s.Trim().Trim('"')).ToArray();
            // a semicolon file from an Arabic or European Excel writes decimals with a comma: 2765432,5;512345,2
            double D(int i) => double.Parse(Geo.Digits(sep == ';' ? f[i].Replace(',', '.') : f[i]), NumberStyles.Float, Geo.Inv);
            try
            {
                if (sep == ',' && commas && Whole(f) > 3) throw new FormatException();
                double n = D(inn), east = D(ie); bool no = iz < 0 || f[iz] == ""; var z = no ? 0 : D(iz); if (!double.IsFinite(n + east + z)) throw new FormatException();
                r.Add(new(ip >= 0 ? f[ip] : (r.Count + 1).ToString(), n, east, z, id < 0 ? "" : string.Join(" ", id == format.Length - 1 ? f.Skip(id) : f.Skip(id).Take(1)).Trim()) { NoZ = no });
            }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException) { if (!(first && r.Count == 0 && Geo.Header(line))) bad.Add($"line {row}: {(line.Length > 60 ? line[..60] : line)}" + (commas && sep == ',' ? "  (decimal commas: separate the columns with ; or a tab)" : "")); }
            first = false;
        }
        return (r, bad);
    }
    /// <summary>What an export of some groups writes: one file without repeated points, or a file for each group under a name that Windows accepts. The empty name stands for the single file.</summary>
    public static List<(string Name, List<SurveyPoint> Points)> Files(IReadOnlyList<SurveyPoint> all, IReadOnlyList<(string Name, List<SurveyPoint> Points)> parts, bool each)
    {
        if (!each) { var s = parts.SelectMany(x => x.Points).ToHashSet(); return new() { ("", all.Where(s.Contains).ToList()) }; }
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var r = new List<(string, List<SurveyPoint>)>();
        foreach (var (name, p) in parts) if (p.Count > 0) { var n = string.Concat(name.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c)).Trim(' ', '.'); if (n == "") n = "group"; var u = n; for (int i = 2; !used.Add(u); i++) u = $"{n} ({i})"; r.Add((u, p)); }
        return r;
    }
    static string Q(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    public static string Write(IEnumerable<SurveyPoint> p) => string.Concat(p.Select(q => string.Create(Geo.Inv, $"{Q(q.Id)},{q.N:0.0000},{q.E:0.0000},{(q.NoZ ? "" : q.Z.ToString("0.0000", Geo.Inv))},{Q(q.Desc)}\r\n")));

    public static string VolumeCsv(Corridor c)
    {
        var s = new StringBuilder("Station,Cut area m2,Fill area m2,Cut m3,Fill m3,Cum cut m3,Cum fill m3,Mass ordinate m3\r\n");
        foreach (var v in c.Volumes) s.Append(Geo.Inv, $"{Geo.Sta(v.S)},{v.CutA:0.000},{v.FillA:0.000},{v.Cut:0.00},{v.Fill:0.00},{v.CumCut:0.00},{v.CumFill:0.00},{v.Mass:0.00}\r\n");
        return s.ToString();
    }
}
