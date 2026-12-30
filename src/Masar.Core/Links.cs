namespace Masar.Core;

/// <summary>How something was made from the design, so that it can be made again when the design changes. The kind is "family-what", where the family tells what Source names: road, net, grading, junction, line.</summary>
public sealed record Link(int Id, string Kind, string Source, string[] Args)
{
    /// <summary>Corner or point where it was placed; it goes along when the result is moved.</summary>
    public Pt At { get; init; }
    /// <summary>Second point, outline or places that belong to the recipe, in drawing coordinates.</summary>
    public Pt[] Area { get; init; } = Array.Empty<Pt>();
    /// <summary>Only updated when the person asks for it.</summary>
    public bool Manual { get; init; }
    /// <summary>Why the result is not up to date; null when it is.</summary>
    public string? Stale { get; init; }
    /// <summary>Text height in mm on paper when it follows the drawing scale; the height in Args is then in metres at the present scale.</summary>
    public double? Paper { get; init; }
    /// <summary>Layer and colour that the person gave the whole result.</summary>
    public string? Layer { get; init; }
    public string? Color { get; init; }
    public string Family => Kind.Split('-')[0];
}
/// <summary>What a link gives: objects, survey points or a surface, with the layers they need.</summary>
public sealed record Made(IReadOnlyList<Entity> Items)
{
    public (string Name, string Color)[] Layers { get; init; } = Array.Empty<(string, string)>();
    public IReadOnlyList<(Vtx P, string Desc)> Points { get; init; } = Array.Empty<(Vtx, string)>();
    public MeshData? Mesh { get; init; }
    public bool Empty => Items.Count == 0 && Points.Count == 0 && !(Mesh?.T.Length > 0);
}
/// <summary>The places in the drawing that a dimension on a sheet measures, and the window it looks through.</summary>
public sealed record Anchor(int View, Pt A, Pt B);

/// <summary>Keeps results and their links together: adds, replaces, and notices what the person did to them.</summary>
public static class Linker
{
    public const string Waiting = "The design changed after it was made.";
    static readonly ReferenceEqualityComparer Ref = ReferenceEqualityComparer.Instance;

    /// <summary>Puts a new result in the project. Surface: the name, for a result that is a surface. Sheet: the layout, for a result on paper.</summary>
    public static Link Add(Project p, Link l, Made m, string? surface = null, string? sheet = null)
    {
        if (m.Empty) throw new InvalidDataException("There is nothing to make."); l = l with { Id = ++p.NextLink, Stale = null }; p.Links.Add(l); foreach (var (n, c) in m.Layers) SiteTools.Layer(p, n, c); var e = m.Items.Select(x => x with { Link = l.Id }).ToArray();
        if (m.Mesh != null) p.Surfaces.Add(new(surface ?? p.FreeName("Surface"), m.Mesh) { Link = l.Id });
        else if (m.Points.Count > 0) AddPoints(p, l.Id, m.Points, null);
        else if (sheet != null) { int i = p.Layouts.FindIndex(x => x.Name == sheet); if (i < 0) throw new InvalidDataException($"There is no layout \"{sheet}\"."); p.Layouts[i] = p.Layouts[i] with { Notes = p.Layouts[i].Notes.Concat(e).ToArray() }; }
        else p.Entities.AddRange(e); return l;
    }
    static void AddPoints(Project p, int id, IEnumerable<(Vtx P, string Desc)> at, string? layer) { long n = p.Points.Select(q => long.TryParse(q.Id, out var v) ? v : 0).DefaultIfEmpty(0).Max(); p.Points.AddRange(at.Select(a => Fill(new SurveyPoint((++n).ToString(Geo.Inv), 0, 0, 0) { On = layer, Link = id }, a))); }
    static SurveyPoint Fill(SurveyPoint q, (Vtx P, string Desc) a) => q with { E = a.P.X, N = a.P.Y, Z = a.P.Z ?? 0, NoZ = a.P.Z == null, NotGround = true, Desc = a.Desc };

    /// <summary>Replaces what a link gave before. Point numbers and the names of feature lines stay with the result.</summary>
    public static void Put(Project p, Link l, Made m)
    {
        if (m.Empty) throw new InvalidDataException("The design no longer gives anything here."); foreach (var (n, c) in m.Layers) SiteTools.Layer(p, n, c);
        if (m.Mesh != null) { int i = p.Surfaces.FindIndex(s => s.Link == l.Id); if (i >= 0) p.Surfaces[i] = p.Surfaces[i] with { Mesh = m.Mesh }; return; }
        if (m.Points.Count > 0)
        {
            // a point keeps its number while its description stays; the others are used up in order
            var old = p.Points.Where(q => q.Link == l.Id).ToList(); if (old.Count == 0) return; var take = new SurveyPoint?[m.Points.Count]; var free = old.GroupBy(q => q.Desc).ToDictionary(g => g.Key, g => new Queue<SurveyPoint>(g)); for (int i = 0; i < take.Length; i++) if (free.TryGetValue(m.Points[i].Desc, out var q) && q.Count > 0) take[i] = q.Dequeue();
            var used = take.Where(q => q != null).Select(q => q!.Value.Id).ToHashSet(); var rest = new Queue<SurveyPoint>(old.Where(q => !used.Contains(q.Id))); for (int i = 0; i < take.Length; i++) if (take[i] == null && rest.Count > 0) take[i] = rest.Dequeue();
            int at = p.Points.FindIndex(q => q.Link == l.Id); p.Points.RemoveAll(q => q.Link == l.Id); p.Points.InsertRange(at, take.Select((q, i) => (q, i)).Where(x => x.q != null).Select(x => Fill(x.q!.Value, m.Points[x.i]))); AddPoints(p, l.Id, take.Select((q, i) => (q, i)).Where(x => x.q == null).Select(x => m.Points[x.i]), old[0].On); return;
        }
        Entity Look(Entity e) => e with { Link = l.Id, Layer = l.Layer ?? e.Layer, Color = l.Color ?? e.Color };
        for (int i = 0; i < p.Layouts.Count; i++) { var n = p.Layouts[i].Notes; int at = Array.FindIndex(n, e => e.Link == l.Id); if (at < 0) continue; p.Layouts[i] = p.Layouts[i] with { Notes = n.Take(at).Concat(m.Items.Select(Look)).Concat(n.Skip(at).Where(e => e.Link != l.Id)).ToArray() }; return; }
        int k = p.Entities.FindIndex(e => e.Link == l.Id); if (k < 0) return; var names = new Queue<string>(p.Entities.Where(e => e.Link == l.Id).OfType<PolyEnt>().Where(e => e.Name != null).Select(e => e.Name!)); p.Entities.RemoveAll(e => e.Link == l.Id); var made = m.Items.Select(e => Look(e is PolyEnt { Name: not null } q ? q with { Name = names.Count > 0 ? names.Dequeue() : p.FreeLine(q.Name!) } : e)).ToList(); p.Entities.InsertRange(k, made);
    }
    /// <summary>The result stays as plain objects.</summary>
    public static void Detach(Project p, ICollection<int> ids)
    {
        if (ids.Count == 0) return; bool In(int? i) => i is { } x && ids.Contains(x); p.Links.RemoveAll(l => ids.Contains(l.Id)); for (int i = 0; i < p.Entities.Count; i++) if (In(p.Entities[i].Link)) p.Entities[i] = p.Entities[i] with { Link = null }; for (int i = 0; i < p.Points.Count; i++) if (In(p.Points[i].Link)) p.Points[i] = p.Points[i] with { Link = null }; for (int i = 0; i < p.Surfaces.Count; i++) if (In(p.Surfaces[i].Link)) p.Surfaces[i] = p.Surfaces[i] with { Link = null };
        for (int i = 0; i < p.Layouts.Count; i++) if (p.Layouts[i].Notes.Any(e => In(e.Link))) p.Layouts[i] = p.Layouts[i] with { Notes = p.Layouts[i].Notes.Select(e => In(e.Link) ? e with { Link = null } : e).ToArray() };
    }

    /// <summary>Call after a change made by a person: results that were moved as a whole keep following from their new place, copies become plain objects, and results changed in part are let go. Returns what to tell.</summary>
    public static List<string> Settle(Project was, Project now, Func<Link, string> name)
    {
        var say = new List<string>(); Dims(was, now); Renamed(was, now); if (now.Links.Count == 0 && now.NextLink == 0) return say; var alive = now.Links.Select(l => l.Id).ToHashSet(); var known = was.Links.Select(l => l.Id).ToHashSet();
        // every sheet is a place of its own: a copy of a sheet carries copies of its results
        static Dictionary<int, List<Entity>> Of(IEnumerable<Entity> s) { var r = new Dictionary<int, List<Entity>>(); foreach (var e in s) if (e.Link is { } i) { if (!r.TryGetValue(i, out var l)) r[i] = l = new(); l.Add(e); } return r; }
        var all0 = Of(was.Entities.Concat(was.Layouts.SelectMany(l => l.Notes))); var here = Of(now.Entities); var onSheet = new Dictionary<int, (int Sheet, List<Entity> E)>(); var strip = new HashSet<Entity>(Ref); var twice = new HashSet<(int Sheet, int Id)>(); // whole results on a second sheet
        for (int s = 0; s < now.Layouts.Count; s++) foreach (var (id, e) in Of(now.Layouts[s].Notes)) if (here.ContainsKey(id) || onSheet.ContainsKey(id)) twice.Add((s, id)); else onSheet[id] = (s, e);
        var drop = new HashSet<int>(); void Free(Link l, string why) { drop.Add(l.Id); say.Add($"{name(l)} no longer follows the design: {why}."); }
        var pts0 = was.Points.Where(q => q.Link != null).ToLookup(q => q.Link!.Value); var pts1 = now.Points.Where(q => q.Link != null).ToLookup(q => q.Link!.Value);
        for (int li = 0; li < now.Links.Count; li++)
        {
            var l = now.Links[li]; if (!known.Contains(l.Id)) continue; var surf = now.Surfaces.Any(s => s.Link == l.Id); if (surf) continue; if (was.Surfaces.FirstOrDefault(s => s.Link == l.Id) is { } gone) { drop.Add(l.Id); if (now.SurfaceOn && now.SurfaceName == gone.Name) say.Add($"\"{gone.Name}\" is the current surface now, so it no longer follows the design."); continue; }
            var p0 = pts0[l.Id].ToList(); if (p0.Count > 0) { var p1 = pts1[l.Id].ToList(); if (p1.Count == 0) drop.Add(l.Id); else if (p1.Count != p0.Count || p0.Zip(p1).Any(x => x.First.E != x.Second.E || x.First.N != x.Second.N || x.First.Z != x.Second.Z || x.First.NoZ != x.Second.NoZ || x.First.Desc != x.Second.Desc || x.First.NotGround != x.Second.NotGround)) Free(l, "some of its points were changed or deleted"); continue; }
            var a = all0.GetValueOrDefault(l.Id) ?? new(); var b = here.GetValueOrDefault(l.Id) ?? (onSheet.TryGetValue(l.Id, out var os) ? os.E : new()); if (b.Count == 0) { drop.Add(l.Id); continue; } if (a.Count == b.Count && a.SequenceEqual(b, Ref)) continue;
            var set = new HashSet<Entity>(b, Ref); if (a.Count > 0 && a.All(set.Contains)) { var own = new HashSet<Entity>(a, Ref); foreach (var e in b) if (!own.Contains(e)) strip.Add(e); continue; }
            if (Shift(a, b) is not { } d) { Free(l, a.Count > b.Count ? "a part of it was erased" : "a part of it was changed"); continue; }
            var n = l; if (d.Len() > 1e-9) n = n with { At = n.At + d, Area = n.Area.Select(q => q + d).ToArray() }; if (d.Len() > 1e-6 && !Movable(l.Kind)) { Free(l, "it was moved"); continue; }
            if (a.Zip(b).Any(x => x.First.Layer != x.Second.Layer)) { var y = b.Select(e => e.Layer).Distinct().ToList(); if (y.Count == 1) n = n with { Layer = y[0] }; } if (a.Zip(b).Any(x => x.First.Color != x.Second.Color)) { var c = b.Select(e => e.Color).Distinct().ToList(); if (c.Count == 1) n = n with { Color = c[0] }; } now.Links[li] = n;
        }
        bool Orphan(Entity e) => e.Link is { } i && !alive.Contains(i); Entity Clean(Entity e) => strip.Contains(e) || Orphan(e) ? e with { Link = null } : e;
        for (int i = 0; i < now.Entities.Count; i++) if (now.Entities[i].Link != null) now.Entities[i] = Clean(now.Entities[i]); for (int i = 0; i < now.Points.Count; i++) if (now.Points[i].Link is { } q && !alive.Contains(q)) now.Points[i] = now.Points[i] with { Link = null };
        for (int s = 0; s < now.Layouts.Count; s++) if (now.Layouts[s].Notes.Any(e => e.Link is { } i && (strip.Contains(e) || !alive.Contains(i) || twice.Contains((s, i))))) now.Layouts[s] = now.Layouts[s] with { Notes = now.Layouts[s].Notes.Select(e => e.Link is { } i && twice.Contains((s, i)) ? e with { Link = null } : Clean(e)).ToArray() };
        Detach(now, drop); return say;
    }
    /// <summary>Results that stand at a place the person chose; the others lie where the design is.</summary>
    static bool Movable(string kind) => kind is not ("road-lines" or "road-boundary" or "grading-lines" or "net-draw" or "surface-contours" or "surface-contourline" or "parcel-labels" or "roundabout" or "check-draw" or "net-clashmarks" or "road-designmarks");
    /// <summary>The displacement that turns the first list into the second, apart from layer and colour; null when it is more than that.</summary>
    static Pt? Shift(List<Entity> a, List<Entity> b)
    {
        if (a.Count != b.Count || a.Count == 0) return null; Pt? d = null; foreach (var (x, y) in a.Zip(b))
        {
            if (ReferenceEquals(x, y)) { if (d is { } z && z.Len() > 1e-6) return null; d ??= default(Pt); continue; } if (x.GetType() != y.GetType()) return null; var g = x.Grips(); var h = y.Grips(); if (g.Count != h.Count || g.Count == 0) return null; var by = d ??= h[0].P() - g[0].P(); for (int i = 0; i < g.Count; i++) if ((h[i].P() - g[i].P()).Dist(by) > 1e-5 || g[i].Z != h[i].Z) return null;
            var p = x.Bounds(); var q = y.Bounds(); if (Math.Abs(q.X0 - p.X0 - by.X) + Math.Abs(q.X1 - p.X1 - by.X) + Math.Abs(q.Y0 - p.Y0 - by.Y) + Math.Abs(q.Y1 - p.Y1 - by.Y) > 1e-5) return null; if (x is TextEnt t && y is TextEnt u && t.Text != u.Text || x is MTextEnt m && y is MTextEnt n && m.Text != n.Text || x is GroupEnt v && y is GroupEnt w && !Same(v, w)) return null;
        }
        return d; static bool Same(GroupEnt v, GroupEnt w) => v.Items.Length == w.Items.Length && v.Items.Zip(w.Items).All(x => (x.First as TextEnt)?.Text == (x.Second as TextEnt)?.Text);
    }
    /// <summary>A road, network, grading, intersection or surface that got another name is still the same source.</summary>
    static void Renamed(Project was, Project now)
    {
        // roads name the surfaces that their ground lines and strips use
        if (was.Surfaces.Count == now.Surfaces.Count && now.Roads.Count > 0) for (int i = 0; i < was.Surfaces.Count; i++)
            {
                string o = was.Surfaces[i].Name, n = now.Surfaces[i].Name; if (o == n || now.Surfaces.Any(s => s.Name == o) || !ReferenceEquals(was.Surfaces[i].Mesh, now.Surfaces[i].Mesh)) continue; string f = "surface:" + o; Part[]? P(Part[]? p) => p?.Select(q => q.Level == f ? q with { Level = "surface:" + n } : q).ToArray(); Assembly A(Assembly m) => m with { Right = P(m.Right), Left = P(m.Left) };
                for (int k = 0; k < now.Roads.Count; k++) { var r = now.Roads[k]; if (r.AllParts().Any(p => p.Level == f)) r = r with { Section = A(r.Section), Assemblies = r.Assemblies.Select(a => a with { Section = A(a.Section) }).ToArray() }; if (r.Grounds.Any(g => g.Surface == o)) r = r with { Grounds = r.Grounds.Select(g => g.Surface == o ? g with { Surface = n } : g).ToArray() }; now.Roads[k] = r; }
            }
        if (now.Links.Count == 0) return; void Go(string family, IEnumerable<string> a0, IEnumerable<string> b0) { var a = a0.ToList(); var b = b0.ToList(); if (a.Count != b.Count || a.SequenceEqual(b)) return; for (int i = 0; i < a.Count; i++) { var (o, n) = (a[i], b[i]); if (o == n || b.Contains(o) || a.Contains(n)) continue; for (int k = 0; k < now.Links.Count; k++) { var l = now.Links[k]; if (l.Family == family && l.Source == o) now.Links[k] = l = l with { Source = n }; if (l.Family is "volume" or "pond" && family is "surface" or "road") now.Links[k] = l with { Args = l.Args.Select(x => family == "surface" ? x == o ? n : x : x == o + " design" ? n + " design" : x).ToArray() }; } } }
        Go("road", was.Roads.Select(r => r.Name), now.Roads.Select(r => r.Name)); Go("net", was.Networks.Select(r => r.Name), now.Networks.Select(r => r.Name)); Go("grading", was.Gradings.Select(r => r.Name), now.Gradings.Select(r => r.Name)); Go("junction", was.Junctions.Select(r => r.Name), now.Junctions.Select(r => r.Name)); if (was.Surfaces.Count == now.Surfaces.Count && was.Surfaces.Zip(now.Surfaces).All(x => x.First.Name == x.Second.Name || ReferenceEquals(x.First.Mesh, x.Second.Mesh))) Go("surface", was.Surfaces.Select(r => r.Name), now.Surfaces.Select(r => r.Name));
        // points and parcels are known by their number and title
        void Items(Func<Link, bool> of, int skip, IEnumerable<string> a0, IEnumerable<string> b0) { if (!now.Links.Any(of)) return; var a = a0.ToList(); var b = b0.ToList(); if (a.Count != b.Count || a.SequenceEqual(b)) return; var m = new Dictionary<string, string>(); for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) m.TryAdd(a[i], b[i]); for (int k = 0; k < now.Links.Count; k++) if (of(now.Links[k])) now.Links[k] = now.Links[k] with { Args = now.Links[k].Args.Select((x, i) => i >= skip && m.TryGetValue(x, out var y) ? y : x).ToArray() }; }
        Items(l => l.Kind == "point-list", 5, was.Points.Select(q => q.Id), now.Points.Select(q => q.Id)); Items(l => l.Family == "parcel", 3, was.Entities.OfType<ParcelEnt>().Select(q => q.Title()), now.Entities.OfType<ParcelEnt>().Select(q => q.Title()));
        // a comparison with the current surface keeps its surface when another one becomes the current
        if (was.SurfaceOn && was.SurfaceName != now.SurfaceName && (was.SurfaceName ?? "Ground") is var c && was.Surfaces.All(s => s.Name != c) && now.Surfaces.Any(s => s.Name == c)) for (int k = 0; k < now.Links.Count; k++) if (now.Links[k].Family is "volume" or "pond") now.Links[k] = now.Links[k] with { Args = now.Links[k].Args.Select((x, i) => i is 1 or 2 && x == "" ? c : x).ToArray() };
        IEnumerable<string> Fl(Project p) => p.Entities.OfType<PolyEnt>().Where(e => e.Name != null).Select(e => e.Name!); if (now.Links.Any(l => l.Family == "line")) Go("line", Fl(was), Fl(now));
    }

    // ---- dimensions on sheets ----
    /// <summary>Gives the window a number that dimensions can refer to.</summary>
    public static (Layout L, int Id) Tag(Layout l, int view) { if (l.Views[view].Id > 0) return (l, l.Views[view].Id); int id = l.Views.Max(v => v.Id) + 1; return (l with { Views = l.Views.Select((v, i) => i == view ? v with { Id = id } : v).ToArray() }, id); }
    /// <summary>The dimension as it stands when its window looks like this.</summary>
    public static DimEnt Through(DimEnt d, SheetView v)
    {
        var o = d.On!; Pt a = v.ToPaper(o.A), b = v.ToPaper(o.B), a0 = d.A.P(), b0 = d.B.P(), off = d.At.P() - (a0 + b0) * .5; var t = (b - a).Angle() - (b0 - a0).Angle(); double c = Math.Cos(t), s = Math.Sin(t); return d with { A = Vtx.Of(a), B = Vtx.Of(b), At = Vtx.Of((a + b) * .5 + new Pt(off.X * c - off.Y * s, off.X * s + off.Y * c)), K = v.Scale / 1000 };
    }
    static void Dims(Project was, Project now)
    {
        for (int i = 0; i < now.Layouts.Count; i++)
        {
            var l = now.Layouts[i]; if (was.Layouts.Any(x => ReferenceEquals(x, l)) || l.Views.All(v => v.Id == 0) && !l.Notes.Any(e => e is DimEnt { On: not null })) continue; var seen = new HashSet<int>(); if (l.Views.Any(v => v.Id > 0 && !seen.Add(v.Id))) { seen.Clear(); l = l with { Views = l.Views.Select(v => v.Id > 0 && !seen.Add(v.Id) ? v with { Id = 0 } : v).ToArray() }; } // a copied window is another window
            var before = was.Layouts.FirstOrDefault(x => x.Name == l.Name); var n = l.Notes.Select(e =>
            {
                if (e is not DimEnt { On: { } o } d) return e; if (l.Views.FirstOrDefault(v => v.Id == o.View) is not { } v) return d with { On = null }; var w = Through(d, v); if (w.A.P().Dist(d.A.P()) < 1e-6 && w.B.P().Dist(d.B.P()) < 1e-6 && Math.Abs(w.K - d.K) < 1e-12) return e;
                var old = before?.Views.FirstOrDefault(x => x.Id == o.View); bool same = old != null && (old.X, old.Y, old.W, old.H, old.Center, old.Scale, old.Twist) == (v.X, v.Y, v.W, v.H, v.Center, v.Scale, v.Twist); return same ? d with { On = null } : w; // moved by hand: it no longer points at those places
            }).ToArray(); now.Layouts[i] = l with { Notes = n };
        }
    }
}
