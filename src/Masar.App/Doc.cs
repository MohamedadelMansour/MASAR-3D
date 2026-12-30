using System.Text;
using System.Text.RegularExpressions;
using Masar.Core;
namespace Masar.App;

/// <summary>Results derived from one road and one ground surface; computed on first use.</summary>
public sealed class RoadCalc
{
    public Road Road { get; }
    public Surface? Ground { get; }
    public Alignment Al { get; }
    public List<Pt> Path { get; }
    public Profile Pr { get; }
    public List<(double S, double Z)> GroundLine { get; }
    public string? CorridorError { get; private set; }
    readonly Lazy<Corridor?> cor; readonly Lazy<List<string>> checks;
    public Corridor? Cor => cor.Value; public List<string> Checks => checks.Value;
    LayerLevels? lev; public LayerLevels Levels(Corridor c) => lev ??= new(c, Pr);
    /// <summary>What the openings of the corridor depend on, so that it is made again when an intersection changes.</summary>
    public object[] Links { get; init; } = Array.Empty<object>();
    public RoadCalc(Road r, Surface? s, Func<IReadOnlyList<Opening>>? open = null, Func<string, Surface?>? surfaces = null)
    {
        Road = r; Ground = s; Al = Alignment.Of(r); Path = Al.Path(); Pr = new(r.Pvis); GroundLine = s == null ? new() : Export.GroundProfile(Al, s);
        cor = new(() =>
        {
            if (s == null) { CorridorError = "Build a ground surface first."; return null; }
            if (r.Pvis.Length < 2) { CorridorError = "Create a design profile first."; return null; }
            try { return Corridor.Build(r, s, open?.Invoke(), surfaces); } catch (InvalidDataException e) { CorridorError = e.Message; return null; }
        });
        checks = new(() => DesignCheck.Run(r));
    }
}

public sealed partial class Doc
{
    public Project P { get; private set; } = new();
    public string? Path { get; set; }
    public bool Dirty { get; private set; }
    public HashSet<Entity> Sel { get; private set; } = new(ReferenceEqualityComparer.Instance);
    public HashSet<SurveyPoint> SelPts { get; private set; } = new();
    public Surface? Surf { get; private set; }
    public string? SurfError { get; private set; }
    public List<Contour> Contours { get; private set; } = new();
    public string Current { get; set; } = "0";
    public int Active { get; set; }
    /// <summary>Font of new texts; null = the program's own.</summary>
    public string? Font { get; set; }
    /// <summary>Font of a new text: the one of TEXTFONT, or that of the label properties.</summary>
    public string? TextFont => Font ?? TextLooks.Of(P, TextLooks.Text).Font;
    public event Action? Changed, SelChanged;
    Stack<(string Name, Project? P, object? View)> undo = new(), redo = new();
    /// <summary>The plan view, so that turning it is an undo step too.</summary>
    public Func<object>? GetView; public Action<object>? SetView;
    Dictionary<Road, RoadCalc> calc = new(ReferenceEqualityComparer.Instance);
    Project? calcFor;

    public Road? Road => Active >= 0 && Active < P.Roads.Count ? P.Roads[Active] : null;
    public RoadCalc? Calc => Road is { } r ? Of(r) : null;
    public RoadCalc Of(Road r) => calc.TryGetValue(r, out var c) && c.Ground == Surf ? c : calc[r] = new(r, Surf, () => Openings(r), n => TargetSurface(r, n)) { Links = Links(r) };
    object[] Links(Road r) => P.Junctions.Where(j => j.Main == r.Name || j.Side == r.Name).SelectMany(j => new object?[] { j, P.Roads.FirstOrDefault(x => x.Name == j.Main), P.Roads.FirstOrDefault(x => x.Name == j.Side) }).OfType<object>().Concat(TargetNames(r).Select(n => (object?)P.Surfaces.FirstOrDefault(s => s.Name == n)?.Mesh).OfType<object>()).ToArray();
    /// <summary>Stored surfaces that strips of a road follow with their level.</summary>
    static IEnumerable<string> TargetNames(Road r) => r.AllParts().Select(p => p.Level).OfType<string>().Where(l => l.StartsWith("surface:") && l.Length > 8).Select(l => l[8..]).Distinct();
    Surface? TargetSurface(Road r, string name)
    {
        if (P.Surfaces.FirstOrDefault(s => s.Name == name) is not { } o) return name == P.SurfaceName ? Surf : null; if (o.Link is { } id && MadeFrom(id, r.Name, new())) throw new InvalidDataException($"The surface \"{name}\" is made from {r.Name} itself, so a strip of {r.Name} cannot follow it. Choose another surface (ASSEMBLY, column Level)."); return SurfaceBy(name);
    }
    /// <summary>True when a result comes from a road, directly or through other results.</summary>
    bool MadeFrom(int id, string road, HashSet<int> seen)
    {
        if (!seen.Add(id) || P.Links.FirstOrDefault(l => l.Id == id) is not { } l) return false; var from = l.Family switch { "road" => new[] { l.Source }, "junction" => P.Junctions.Where(j => j.Name == l.Source).SelectMany(j => new[] { j.Main, j.Side }).ToArray(), "volume" => l.Args.Skip(1).Take(2).Where(a => a.EndsWith(" design")).Select(a => a[..^7]).ToArray(), _ => Array.Empty<string>() };
        return from.Contains(road) || Sources(l).Concat(P.Roads.Where(r => from.Contains(r.Name)).SelectMany(TargetNames).Select(n => P.Surfaces.FirstOrDefault(s => s.Name == n)?.Link).OfType<int>()).Any(i => MadeFrom(i, road, seen));
    }
    public List<Opening> OpeningsOf(Road r) => Openings(r);
    List<Opening> Openings(Road r) => P.Junctions.SelectMany(j => Joined(j).R is { } q ? (j.Main == r.Name ? q.OnMain : new()).Concat(j.Side == r.Name ? q.OnSide : new()) : Array.Empty<Opening>()).ToList();
    Dictionary<Junction, (Road? M, Road? S, Surface? G, JunctionResult? R, string? E)> joined = new(ReferenceEqualityComparer.Instance);
    /// <summary>An intersection as it is now; made again only when a road, the ground or its settings changed.</summary>
    public (JunctionResult? R, string? Error) Joined(Junction j)
    {
        Road? m = P.Roads.FirstOrDefault(x => x.Name == j.Main), s = P.Roads.FirstOrDefault(x => x.Name == j.Side); if (joined.TryGetValue(j, out var k) && ReferenceEquals(k.M, m) && ReferenceEquals(k.S, s) && ReferenceEquals(k.G, Surf)) return (k.R, k.E); JunctionResult? r = null; string? e = null;
        if (m == null || s == null) e = $"The road \"{(m == null ? j.Main : j.Side)}\" is not in the project."; else try { r = Junctions.Run(j, m, s, Surf); } catch (InvalidDataException x) { e = x.Message; } if (joined.Count > 4 * P.Junctions.Count + 20) joined.Clear(); joined[j] = (m, s, Surf, r, e); return (r, e);
    }
    /// <summary>Edges of the intersections for the DXF and DWG.</summary>
    public List<(string Layer, IReadOnlyList<Pt3> V)> JunctionLines() => P.Junctions.Select(j => Joined(j).R).OfType<JunctionResult>().SelectMany(r => r.Lines).Select(l => ("C-INTERSECTION", (IReadOnlyList<Pt3>)l)).ToList();
    public Surface? SurfaceOf(PipeNetwork n) => n.Surface == null || n.Surface == P.SurfaceName ? Surf : P.Surfaces.FirstOrDefault(s => s.Name == n.Surface) is { } o ? meshes.GetValue(o.Mesh, m => new(m.V, m.T)) : null;
    /// <summary>The section with the pipes that it cuts, for drawing.</summary>
    public XSection WithPipes(Road r, XSection x) => P.Networks.Count == 0 ? x : x with { Pipes = Drainage.InSection(P.Networks, Of(r).Al, x.S, Math.Max(Math.Max(-x.Top[0].X, x.Top[^1].X) + 5, r.Samples is { } s ? Math.Max(s.Left, s.Right) : 0)).ToArray() };

    /// <summary>What a road's profile shows besides its own ground and design: more ground lines, other designs, and crossing alignments.</summary>
    public sealed record ProfExtra(List<ProfileSheet.Line> Lines, List<ProfMark> Cross, List<string> Notes);
    Dictionary<Road, ProfExtra> extra = new(ReferenceEqualityComparer.Instance); readonly System.Runtime.CompilerServices.ConditionalWeakTable<MeshData, Surface> meshes = new();
    static readonly string[] Hues = { "#4DC4E8", "#E8B878", "#C58BFF", "#9AE66E", "#FF9A4D", "#7AA2FF" };
    public ProfExtra Extra(Road r)
    {
        if (extra.TryGetValue(r, out var x)) return x; x = extra[r] = new(new(), new(), new()); var k = Of(r); if (k.Al.Elems.Count == 0) return x; string Hue() => Hues[x.Lines.Count % Hues.Length];
        foreach (var g in r.Grounds)
        {
            var n = (g.Surface ?? P.SurfaceName ?? "Ground") + (g.Off == 0 ? "" : FormattableString.Invariant($" {Math.Abs(g.Off):0.##} {(g.Off < 0 ? "L" : "R")}")); var s = g.Surface == null || g.Surface == P.SurfaceName ? Surf : P.Surfaces.FirstOrDefault(q => q.Name == g.Surface) is { } o ? meshes.GetValue(o.Mesh, m => new Surface(m.V, m.T)) : null;
            if (s == null) { x.Notes.Add($"The surface \"{g.Surface ?? "Ground"}\" of a ground line is not there."); continue; } var l = Grade.Beside(k.Al, s, g.Off); if (l.All(q => double.IsNaN(q.Z))) x.Notes.Add($"{n}: the line does not cross that surface."); else x.Lines.Add(new(n, Hue(), l));
        }
        foreach (var n in P.Networks) { bool on = n.Shown.Contains(r.Name); NetFlow? flow = null; var wet = new List<(double S, double Z)>(); if (on) try { flow = Drainage.Analyze(n); } catch (InvalidDataException) { } var (l, c) = Drainage.Onto(n, k.Al, 10, flow, wet); if (on) { if (l.Count > 0) x.Lines.Add(new(n.Name, "#4DA3FF", l)); if (wet.Count > 0) x.Lines.Add(new(n.Name + " water", "#4DDCF0", wet)); if (l.Count > 0) { } else if (c.Count == 0) x.Notes.Add($"{n.Name}: no pipe runs within 10 m beside this alignment."); x.Cross.AddRange(c); } }
        foreach (var o in P.Roads) { if (ReferenceEquals(o, r)) continue; var q = Of(o); if (r.Shown.Contains(o.Name)) { var l = Grade.Onto(k.Al, q.Al, q.Pr, 100); if (l.Count(z => !double.IsNaN(z.Z)) < 2) x.Notes.Add($"{o.Name}: it has no design profile, or does not run beside this alignment."); else x.Lines.Add(new(o.Name, Hue(), l)); } foreach (var (s, t) in Route.Crossings(k.Al, q.Al)) if ((q.Pr.ZAt(t) ?? Surf?.ElevationAt(k.Al.At(s).P)) is { } z) x.Cross.Add(new($"{o.Name} {Geo.Sta(t)}", s, z)); }
        return x;
    }
    /// <summary>Ground lines of a road's profile; the first is its own ground.</summary>
    public List<ProfileSheet.Line> GroundLines(Road r) { var l = new List<ProfileSheet.Line>(); var k = Of(r); var x = Extra(r).Lines; if (k.GroundLine.Count > 0) l.Add(new("Ground", null, k.GroundLine)); else if (x.Count > 0) l.Add(new("Ground", null, new())); l.AddRange(x); return l; }
    /// <summary>What a profile or section on a sheet looks like now, in paper millimetres.</summary>
    public List<Entity> Chart(SheetChart c) => TextLooks.Wear(TextLooks.Of(P, TextLooks.Profiles).Font, () => Chart_(c)).ToList();
    List<Entity> Chart_(SheetChart c)
    {
        var r = P.Roads.FirstOrDefault(x => x.Name == c.Road); if (r == null || Of(r).Al.Elems.Count == 0) return new() { new TextEnt(new(c.X + 3, c.Y + 3), 2.5, 0, $"The road \"{c.Road}\" is not in the project") { Layer = "P-TEXT" } };
        return c.Section ? Charts.Section(c, Of(r).Cor, x => WithPipes(r, x)) : Charts.Profile(c, Of(r).Al, Of(r).Pr, GroundLines(r), r.Marks.Concat(Extra(r).Cross).ToArray());
    }
    public Surface? TargetOf(Grading g) => g.Target == null ? Surf : P.Surfaces.FirstOrDefault(s => s.Name == g.Target) is { } n ? meshes.GetValue(n.Mesh, m => new(m.V, m.T)) : null;
    Dictionary<Grading, (PolyEnt? L, Surface? S, GradeResult? R, string? E)> graded = new(ReferenceEqualityComparer.Instance);
    /// <summary>Slopes of a grading; computed again only when its line, its surface or its criteria changed.</summary>
    public (GradeResult? R, string? Error) Graded(Grading g)
    {
        var l = P.FeatureLine(g.Line); var s = TargetOf(g); if (graded.TryGetValue(g, out var x) && ReferenceEquals(x.L, l) && ReferenceEquals(x.S, s)) return (x.R, x.E); GradeResult? r = null; string? e = null; if (l == null) e = $"The feature line \"{g.Line}\" is not in the drawing."; else try { r = Grader.Run(l, g.Side, g.Steps, s, g.Infill, g.Spacing); } catch (InvalidDataException q) { e = q.Message; }
        if (graded.Count > 4 * P.Gradings.Count + 40) graded.Clear(); graded[g] = (l, s, r, e); return (r, e);
    }
    public void Load(Project p, string? path) { P = p; Path = path; Dirty = false; undo.Clear(); redo.Clear(); Sel.Clear(); SelPts.Clear(); Current = "0"; Active = 0; calcFor = null; Compute(); Settled(); Tell(); }
    /// <summary>True when there is more than a DWG can keep as working data: survey points, surfaces, roads.</summary>
    public bool HasModel => P.Points.Count + P.Roads.Count + P.Surfaces.Count + P.Groups.Count > 0 || P.SurfaceOn || P.Imported != null || P.Blocks.Count + P.Gradings.Count + P.Layouts.Count + P.Networks.Count + P.Junctions.Count > 0 || P.Entities.Any(e => e is ParcelEnt or PolyEnt { Name: not null } or PolyEnt { Role: not PolyRole.None } or DimEnt or SplineEnt);
    /// <summary>A drawing that was just read from another format: nothing to save yet, and nothing to undo.</summary>
    public void JustRead() { Dirty = false; undo.Clear(); redo.Clear(); Changed?.Invoke(); }

    /// <summary>Everything that belongs to one open file, with its undo steps, selection and computed results. What is the same for all files (events, automatic updating) stays with the Doc.</summary>
    public sealed class Parked
    {
        public Project P { get; init; } = new(); public string? Path { get; init; } public bool Dirty { get; init; } public bool Blank => Path == null && !Dirty && IsBlank(P);
        internal object?[]? Rest;
    }
    static bool IsBlank(Project p) => p.Entities.Count + p.Points.Count + p.Roads.Count + p.Surfaces.Count + p.Networks.Count + p.Layouts.Count + p.Junctions.Count + p.Blocks.Count + p.Groups.Count == 0;
    /// <summary>True for an empty drawing that was never touched.</summary>
    public bool Blank => Path == null && !Dirty && IsBlank(P);
    /// <summary>Takes the open file out, to be put back later with Enter. The Doc must be given another one right after.</summary>
    public Parked Leave() => new() { P = P, Path = Path, Dirty = Dirty, Rest = new object?[] { Sel, SelPts, Surf, SurfError, Contours, Current, Active, Font, undo, redo, calc, calcFor, joined, extra, graded, shown, shownFor, steps, Previous, lastCheck, keys, force } };
    public void Enter(Parked f)
    {
        P = f.P; Path = f.Path; Dirty = f.Dirty; if (f.Rest is not { } r) throw new InvalidOperationException("This file is not parked."); f.Rest = null; int i = 0; T Next<T>() => (T)r[i++]!;
        Sel = Next<HashSet<Entity>>(); SelPts = Next<HashSet<SurveyPoint>>(); Surf = Next<Surface?>(); SurfError = Next<string?>(); Contours = Next<List<Contour>>(); Current = Next<string>(); Active = Next<int>(); Font = Next<string?>(); undo = Next<Stack<(string, Project?, object?)>>(); redo = Next<Stack<(string, Project?, object?)>>();
        calc = Next<Dictionary<Road, RoadCalc>>(); calcFor = Next<Project?>(); joined = Next<Dictionary<Junction, (Road?, Road?, Surface?, JunctionResult?, string?)>>(); extra = Next<Dictionary<Road, ProfExtra>>(); graded = Next<Dictionary<Grading, (PolyEnt?, Surface?, GradeResult?, string?)>>(); shown = Next<Dictionary<string, PointGroup>?>(); shownFor = Next<Project?>(); steps = Next<Stack<(Entity[], SurveyPoint[])>>(); Previous = Next<(List<Entity>, List<SurveyPoint>)>(); lastCheck = Next<(RoadCalc, PipeNetwork[], string, RoadReport)?>(); keys = Next<Dictionary<int, object?[]>>(); force = Next<HashSet<int>?>(); Tell();
    }
    /// <summary>A new empty file in place of the one that was taken out or closed; nothing of the old one is shared with it.</summary>
    public void Renew()
    {
        Sel = new(ReferenceEqualityComparer.Instance); SelPts = new(); undo = new(); redo = new(); calc = new(ReferenceEqualityComparer.Instance); joined = new(ReferenceEqualityComparer.Instance); extra = new(ReferenceEqualityComparer.Instance); graded = new(ReferenceEqualityComparer.Instance); steps = new(); Previous = (new(), new()); lastCheck = null; keys = new(); force = null; shown = null; shownFor = null; Font = null; Load(new(), null);
    }
    public void MarkSaved(string path) { Path = path; Dirty = false; Changed?.Invoke(); }

    /// <summary>All model changes go through here, so each one is a single undo step and a failure changes nothing.</summary>
    public void Edit(string name, Action<Project> f)
    {
        var before = P; var next = P.Snapshot(); f(next); next.NameCopies(); next.FaceParcels(); var say = Linker.Settle(before, next, KindName); P = next;
        undo.Push((name, before, null)); redo.Clear(); Dirty = true; Compute(); Follow(before, say); Tell(); foreach (var s in say) Notice?.Invoke(s);
    }
    public string? Undo() => Step(undo, redo);
    public string? Redo() => Step(redo, undo);
    /// <summary>Records the view as it is now; call before changing it. The project is not touched.</summary>
    public void KeepView(string name) { if (GetView == null) return; undo.Push((name, null, GetView())); redo.Clear(); }
    string? Step(Stack<(string Name, Project? P, object? View)> from, Stack<(string Name, Project? P, object? View)> to)
    {
        if (from.Count == 0) return null; var (n, p, w) = from.Pop(); if (p == null) { to.Push((n, null, GetView!())); SetView!(w!); return n; } to.Push((n, P, null)); P = p; Dirty = true; Compute(); Settled(); Tell(); return n;
    }

    static IEnumerable<Entity> Lines(Project p) => p.Entities.Where(e => e is PolyEnt { Role: not PolyRole.None });
    static List<Pt3>? Ground(Project p) { try { return p.GroundPoints().Select(q => q.P3()).ToList(); } catch (InvalidDataException) { return null; } }
    Dictionary<string, PointGroup>? shown; Project? shownFor;
    /// <summary>The group that decides how a point is shown: the first in the list that holds it.</summary>
    public PointGroup? GroupOf(SurveyPoint p)
    {
        if (P.Groups.Count == 0) return null;
        if (!ReferenceEquals(shownFor, P)) { shownFor = P; shown = new(); foreach (var g in P.Groups) try { foreach (var q in g.Members(P.Points)) shown.TryAdd(q.Id, g); } catch (InvalidDataException) { } }
        return shown!.GetValueOrDefault(p.Id);
    }
    /// <summary>False when the point's group is switched off.</summary>
    public bool Shown(SurveyPoint p) => GroupOf(p) is { } g ? !g.Hidden : !P.OthersHidden;
    public string? GroupColor(SurveyPoint p) => GroupOf(p)?.Color;
    void Compute()
    {
        extra.Clear(); var o = calcFor;
        bool ground = o == null || o.SurfaceOn != P.SurfaceOn || o.MaxEdge != P.MaxEdge || o.Imported != P.Imported || o.SurfaceGroup != P.SurfaceGroup || o.SurfaceLines != P.SurfaceLines || !o.Edits.SequenceEqual(P.Edits, ReferenceEqualityComparer.Instance) || !Lines(o).SequenceEqual(Lines(P), ReferenceEqualityComparer.Instance) || !Same(Ground(o), Ground(P)); static bool Same(List<Pt3>? a, List<Pt3>? b) => a == null || b == null ? a == b : a.SequenceEqual(b);
        if (ground)
        {
            Surf = null; SurfError = null;
            if (P.SurfaceOn) try { Surf = P.BuildSurface(); } catch (InvalidDataException e) { SurfError = e.Message; }
        }
        if (ground || o!.Minor != P.Minor)
        {
            Contours = new();
            if (Surf != null) try { Contours = Surf.Contours(P.Minor); } catch (ArgumentException e) { SurfError = e.Message; }
        }
        calcFor = P.Snapshot(); foreach (var k in calc.Keys.Where(k => !P.Roads.Any(r => ReferenceEquals(r, k)) || !calc[k].Links.SequenceEqual(Links(k), ReferenceEqualityComparer.Instance)).ToList()) calc.Remove(k);
        if (Sel.Count > 0) Sel.IntersectWith(P.Entities);
        if (SelPts.Count > 0) SelPts.IntersectWith(P.Points);
        if (P.Layers.All(l => l.Name != Current)) Current = "0"; Active = Math.Clamp(Active, 0, Math.Max(0, P.Roads.Count - 1));
    }
    void Tell() { Changed?.Invoke(); SelChanged?.Invoke(); }
    public void Select(IEnumerable<Entity> e, bool add, bool remove = false) { if (!add && !remove) { Sel.Clear(); SelPts.Clear(); } foreach (var x in e) if (remove) Sel.Remove(x); else Sel.Add(x); SelChanged?.Invoke(); }
    public void SelectPoints(IEnumerable<SurveyPoint> p, bool remove = false) { if (remove) SelPts.ExceptWith(p); else SelPts.UnionWith(p); SelChanged?.Invoke(); }
    Stack<(Entity[] E, SurveyPoint[] P)> steps = new();
    /// <summary>What the last command worked on.</summary>
    public (List<Entity> E, List<SurveyPoint> P) Previous { get; private set; } = (new(), new());
    public void Remember(IEnumerable<Entity> e, IEnumerable<SurveyPoint> p) => Previous = (e.ToList(), p.ToList());
    public void NewPick() => steps.Clear();
    /// <summary>One selection step; it can be taken back with UndoPick. Returns how many objects changed.</summary>
    public int Pick(IReadOnlyCollection<Entity> e, IReadOnlyCollection<SurveyPoint> p, bool remove)
    {
        int had = Sel.Count + SelPts.Count; if (e.Count + p.Count > 0) steps.Push((Sel.ToArray(), SelPts.ToArray())); if (remove) { Sel.ExceptWith(e); SelPts.ExceptWith(p); } else { Sel.UnionWith(e); SelPts.UnionWith(p); }
        SelChanged?.Invoke(); return Math.Abs(Sel.Count + SelPts.Count - had);
    }
    public bool UndoPick() { if (steps.Count == 0) return false; var (e, p) = steps.Pop(); Sel.Clear(); SelPts.Clear(); Sel.UnionWith(e); SelPts.UnionWith(p); Sel.IntersectWith(P.Entities); SelPts.IntersectWith(P.Points); SelChanged?.Invoke(); return true; }
    public void Activate(int i) { if (i == Active || i < 0) return; Active = i; Changed?.Invoke(); }
    public bool Usable(Entity e) => P.Layers.FirstOrDefault(l => l.Name == e.Layer) is not { } l || l.Visible && !l.Locked;
    public void SetRoad(string name, Func<Road, Road> f) { var i = Active; Edit(name, p =>
        {
            var was = p.Roads[i].Name; p.Roads[i] = f(p.Roads[i]); var now = p.Roads[i].Name; if (was == now || p.Roads.Any(r => r.Name == was)) return; // sheets know the road by its name
            for (int k = 0; k < p.Junctions.Count; k++) { var j = p.Junctions[k]; if (j.Main == was || j.Side == was) p.Junctions[k] = j with { Main = j.Main == was ? now : j.Main, Side = j.Side == was ? now : j.Side }; } for (int k = 0; k < p.Networks.Count; k++) if (p.Networks[k].Shown.Contains(was)) p.Networks[k] = p.Networks[k] with { Shown = p.Networks[k].Shown.Select(x => x == was ? now : x).ToArray() }; for (int k = 0; k < p.Checks.Count; k++) if (p.Checks[k].Road == was) p.Checks[k] = p.Checks[k] with { Road = now }; for (int k = 0; k < p.Certificates.Count; k++) { var c = p.Certificates[k]; if (c.Lines.Any(l => l.Road == was)) p.Certificates[k] = c with { Lines = c.Lines.Select(l => l.Road == was ? l with { Road = now } : l).ToArray(), Ranges = c.Ranges.Select(l => l.Road == was ? l with { Road = now } : l).ToArray() }; } for (int k = 0; k < p.Sets.Count; k++) if (p.Sets[k].Road == was) p.Sets[k] = p.Sets[k] with { Road = now }; for (int k = 0; k < p.Layouts.Count; k++) if (p.Layouts[k].Charts.Any(c => c.Road == was)) p.Layouts[k] = p.Layouts[k] with { Charts = p.Layouts[k].Charts.Select(c => c.Road == was ? c with { Road = now } : c).ToArray() };
        }); }

    /// <summary>UTF-8 when valid, otherwise the code page named in a DXF header, otherwise Arabic Windows.</summary>
    public static string ReadText(string path)
    {
        var b = File.ReadAllBytes(path);
        if (b.Length > 1 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return Encoding.GetEncoding(b[0] == 0xFF ? 1200 : 1201).GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch (DecoderFallbackException) { }
        var m = Regex.Match(Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 20000)), @"\$DWGCODEPAGE\s+3\s+ANSI_(\d+)", RegexOptions.IgnoreCase);
        try { return Encoding.GetEncoding(m.Success ? int.Parse(m.Groups[1].Value) : 1256).GetString(b); } catch (Exception e) when (e is ArgumentException or NotSupportedException) { return Encoding.GetEncoding(1256).GetString(b); }
    }
}
