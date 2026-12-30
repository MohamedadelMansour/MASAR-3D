using Masar.App;
using Masar.Core;
namespace Masar.Tests;

/// <summary>Results made from the design follow it.</summary>
public class LinkTests
{
    static readonly Pi[] Line = { new(-200, 0), new(200, 0) };
    static Road Rd(string n = "Main", double z = 101) => new(n, Line) { Pvis = new Pvi[] { new(0, z), new(400, z) }, Interval = 20, Section = new() { LaneWidth = 4, ShoulderWidth = 1.5, DitchDepth = 0 } };
    static Doc New(List<string>? say = null)
    {
        var p = new Project { SurfaceOn = true }; foreach (var (x, y) in new[] { (-400, -400), (400, -400), (400, 400), (-400, 400) }) p.Points.Add(new($"{p.Points.Count + 1}", y, x, 100)); p.Roads.Add(Rd()); var d = new Doc(); d.Load(p, null); if (say != null) d.Notice += say.Add; Assert.NotNull(d.Surf); Assert.NotNull(d.Of(d.P.Roads[0]).Cor); return d;
    }
    static Link L(string kind, string src, params string[] a) => new(0, kind, src, a);
    static int Add(Doc d, Link l, string? surface = null, string? sheet = null) { d.Edit("make", p => Linker.Add(p, l, d.Make(l), surface, sheet)); return d.P.NextLink; }
    static void Raise(Doc d, double z) => d.SetRoad("profile", r => r with { Pvis = r.Pvis.Select(v => v with { Z = z }).ToArray() });
    static List<Entity> Of(Doc d, int id) => d.P.Entities.Where(e => e.Link == id).ToList();
    static Link Get(Doc d, int id) => d.P.Links.Single(l => l.Id == id);
    static string Text(IEnumerable<Entity> e) => string.Join("|", e.SelectMany(x => x is GroupEnt g ? g.Items : new[] { x }).OfType<TextEnt>().Select(t => t.Text));

    [Fact]
    public void Everything_from_a_corridor_follows_the_profile_in_one_undo_step()
    {
        var say = new List<string>(); var d = New(say); int s = Add(d, L("road-surface", "Main", "top"), "Top"), l = Add(d, L("road-lines", "Main", "")), p = Add(d, L("road-points", "Main", "", "station")), b = Add(d, L("road-boundary", "Main")), q = Add(d, L("road-quantities", "Main", "1", "", "") with { At = new(0, 500) }), x = Add(d, L("road-sections", "Main", "1", "1", "20", "5", "No", "3", "", "") with { At = new(0, 900) });
        double Top() => new Surface(d.P.Surfaces.Single(m => m.Link == s).Mesh.V, d.P.Surfaces.Single(m => m.Link == s).Mesh.T).ElevationAt(new(0, 0.001))!.Value; Assert.Equal(101, Top(), 3); var old = Text(Of(d, q)); var ids = d.P.Points.Where(k => k.Link == p).Select(k => k.Id).ToList(); int n = d.P.Entities.Count; var at = Of(d, q)[0].Bounds();
        Raise(d, 103); Assert.Equal(103, Top(), 3); Assert.NotEqual(old, Text(Of(d, q))); Assert.Contains(F(d.Of(d.P.Roads[0]).Cor!.Fill), Text(Of(d, q))); Assert.Contains(Of(d, l).OfType<PolyEnt>(), e => e.V.All(v => Math.Abs(v.Z!.Value - 103) < 1e-6)); Assert.True(Of(d, b)[0].Bounds().Y1 > 8); Assert.Equal(ids, d.P.Points.Where(k => k.Link == p).Select(k => k.Id)); Assert.All(d.P.Points.Where(k => k.Link == p), k => Assert.True(k.Z > 99.9 && k.NotGround)); Assert.Contains("6 results made from the design were updated.", say); Assert.Equal(0, d.Waiting); Assert.NotEmpty(Of(d, x));
        d.Undo(); Assert.Equal(101, Top(), 3); Assert.Equal(old, Text(Of(d, q))); d.Redo(); Assert.Equal(103, Top(), 3);
        static string F(double v) => v.ToString("0.00", Geo.Inv);
    }
    [Fact]
    public void Nothing_is_made_again_without_a_reason()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "")), g = Add(d, L("surface-legend", "", "1", "Elevation", "5")); var a = Of(d, q).Concat(Of(d, g)).ToList(); d.Edit("other", p => p.Entities.Add(new LineEnt(new(0, 0), new(1, 1)))); Assert.True(a.SequenceEqual(Of(d, q).Concat(Of(d, g)), ReferenceEqualityComparer.Instance));
    }
    [Fact]
    public void A_moved_result_follows_from_its_new_place_and_keeps_its_layer()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "") with { At = new(0, 500) }); var b = Of(d, q).Aggregate(Box.Empty, (x, e) => x.Add(e.Bounds())); d.Edit("move", p => { for (int i = 0; i < p.Entities.Count; i++) p.Entities[i] = p.Entities[i].Apply(Xf.Move(new(30, -40))) with { Layer = "MINE" }; }); Assert.Equal(new Pt(30, 460), Get(d, q).At); Raise(d, 104);
        var c = Of(d, q).Aggregate(Box.Empty, (x, e) => x.Add(e.Bounds())); Assert.Equal(b.X0 + 30, c.X0, 6); Assert.Equal(b.Y1 - 40, c.Y1, 6); Assert.All(Of(d, q), e => Assert.Equal("MINE", e.Layer));
    }
    [Fact]
    public void What_a_person_changes_in_part_is_never_overwritten()
    {
        var say = new List<string>(); var d = New(say); int q = Add(d, L("road-quantities", "Main", "1", "", "")), l = Add(d, L("road-lines", "Main", "")), p0 = Add(d, L("road-points", "Main", "", "")); int n = d.P.Entities.Count;
        d.Edit("text", p => { int i = p.Entities.FindIndex(e => e.Link == q && e is TextEnt); p.Entities[i] = (TextEnt)p.Entities[i] with { Text = "BY HAND" }; }); d.Edit("erase", p => p.Entities.RemoveAt(p.Entities.FindIndex(e => e.Link == l))); d.Edit("point", p => { int i = p.Points.FindIndex(k => k.Link == p0); p.Points[i] = p.Points[i] with { Z = 55 }; }); Assert.Empty(d.P.Links); Assert.Equal(3, say.Count(s => s.Contains("no longer follows"))); var all = d.P.Entities.ToList(); Raise(d, 105); Assert.True(all.SequenceEqual(d.P.Entities)); Assert.Contains(d.P.Points, k => k.Z == 55); Assert.Equal(n - 1, all.Count); Assert.All(all, e => Assert.Null(e.Link)); d.Undo(); d.Undo(); Assert.Single(d.P.Links);
    }
    [Fact]
    public void A_copy_is_plain_and_the_original_goes_on()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "")); int n = Of(d, q).Count; d.Edit("copy", p => p.Entities.AddRange(p.Entities.Select(e => e.Apply(Xf.Move(new(100, 0)))).ToList())); Assert.Equal(n, Of(d, q).Count); Assert.Equal(2 * n, d.P.Entities.Count); var copy = d.P.Entities.Skip(n).ToList(); Raise(d, 104); Assert.True(copy.SequenceEqual(d.P.Entities.Where(e => e.Link == null), ReferenceEqualityComparer.Instance));
        d.Edit("erase", p => p.Entities.RemoveAll(e => e.Link == q)); Assert.Empty(d.P.Links);
    }
    [Fact]
    public void When_the_design_cannot_give_it_the_old_result_stays_and_says_so()
    {
        var say = new List<string>(); var d = New(say); int q = Add(d, L("road-quantities", "Main", "1", "", "")); var t = Text(Of(d, q)); d.SetRoad("no profile", r => r with { Pvis = Array.Empty<Pvi>() }); Assert.Equal(t, Text(Of(d, q))); Assert.NotNull(Get(d, q).Stale); Assert.Contains(say, s => s.StartsWith("Warning")); Assert.Equal(1, d.Waiting); Raise(d, 0); d.SetRoad("again", r => r with { Pvis = Rd(z: 102).Pvis }); Assert.Null(Get(d, q).Stale); Assert.NotEqual(t, Text(Of(d, q)));
        d.Edit("delete road", p => p.Roads.Clear()); Assert.Contains("not in the project", Get(d, q).Stale); Assert.NotEmpty(Of(d, q));
    }
    [Fact]
    public void By_hand_waits_until_asked()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "")); var t = Text(Of(d, q)); d.Auto = false; Raise(d, 104); Assert.Equal(t, Text(Of(d, q))); Assert.Equal(1, d.Waiting); var r = Project.FromJson(d.P.ToJson()); Assert.Contains("\"Version\":11", d.P.ToJson().Replace(" ", "")); Assert.Equal(Linker.Waiting, Assert.Single(r.Links).Stale); Assert.Equal(Of(d, q).Count, r.Entities.Count(e => e.Link == q));
        Assert.Equal(1, d.UpdateLinks(new[] { q })); Assert.NotEqual(t, Text(Of(d, q))); Assert.Equal(0, d.Waiting); d.Auto = true; d.Edit("hand", p => p.Links[0] = p.Links[0] with { Manual = true }); t = Text(Of(d, q)); Raise(d, 106); Assert.Equal(t, Text(Of(d, q))); Assert.Equal(1, d.Waiting);
    }
    [Fact]
    public void Another_name_is_still_the_same_design()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "")), v = Add(d, L("volume-table", "", "1", "", "Main design", "1", "1")); d.SetRoad("name", r => r with { Name = "Ring" }); Assert.Equal("Ring", Get(d, q).Source); Assert.Equal("Ring design", Get(d, v).Args[2]); Assert.Equal(0, d.Waiting); Assert.Contains("Ring", Text(Of(d, v)).Replace("RING", "Ring")); var t = Text(Of(d, v)); Raise(d, 104); Assert.NotEqual(t, Text(Of(d, v)));
    }
    [Fact]
    public void One_result_can_be_the_design_of_the_next()
    {
        // corridor surface, then a volume that compares it with the ground, then the difference as a surface
        var d = New(); int s = Add(d, L("road-surface", "Main", "top"), "Top"), v = Add(d, L("volume-table", "", "1", "", "Top", "1", "1")), w = Add(d, L("volume-surface", "", "1", "", "Top", "1", "1"), "Diff"); Raise(d, 104); var f = Terrain.Between(d.Surf!, new(d.P.Surfaces.Single(x => x.Link == s).Mesh.V, d.P.Surfaces.Single(x => x.Link == s).Mesh.T)).Fill; Assert.Contains(f.ToString("#,0.0", Geo.Inv), Text(Of(d, v))); Assert.InRange(d.P.Surfaces.Single(x => x.Link == w).Mesh.V.Max(p => p.Z), 3.9, 4.1);
        d.Edit("ground", p => { for (int i = 0; i < 4; i++) p.Points[i] = p.Points[i] with { Z = 102 }; }); Assert.InRange(d.P.Surfaces.Single(x => x.Link == w).Mesh.V.Max(p => p.Z), 1.9, 2.1); Assert.Equal(0, d.Waiting);
        d.Auto = false; Raise(d, 105); Assert.Equal(3, d.Waiting); d.UpdateLinks(new[] { v }); Assert.Equal(3, d.Waiting); d.UpdateLinks(new[] { s, v, w }); Assert.Equal(0, d.Waiting);
    }
    [Fact]
    public void A_surface_in_use_as_the_ground_is_let_go_and_a_comparison_keeps_its_surface()
    {
        var say = new List<string>(); var d = New(say); Add(d, L("road-surface", "Main", "top"), "Top"); int v = Add(d, L("volume-table", "", "1", "", "Top", "1", "1")); var t = Text(Of(d, v)); d.Edit("use", p => p.UseSurface(p.Surfaces[0], d.Surf)); Assert.Single(d.P.Links); Assert.Contains(say, s => s.Contains("current surface")); Assert.Equal(new[] { "Ground", "Top" }, Get(d, v).Args.Skip(1).Take(2)); Assert.Null(Get(d, v).Stale); Assert.Equal(t.Split('|').Skip(3), Text(Of(d, v)).Split('|').Skip(3));
    }
    [Fact]
    public void Gradings_lines_and_labels_follow()
    {
        var d = New(); d.Edit("pad", p => { p.Entities.Add(new PolyEnt(new Vtx[] { new(0, 100, 105), new(40, 100, 105), new(40, 140, 105), new(0, 140, 105) }, true) { Name = "Pad" }); p.Gradings.Add(new("G", "Pad", GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface) })); }); Assert.Null(d.Graded(d.P.Gradings[0]).Error);
        int l = Add(d, L("grading-lines", "G")), s = Add(d, L("grading-surface", "G", ""), "GS"), t = Add(d, L("line-points", "Pad", "1", "", "")), g = Add(d, L("gradings-list", "", "1", "", "")), a = Add(d, L("road-align", "Main", "1", "1", "") with { At = new(0, 700) }), k = Add(d, L("road-station", "Main", "2") with { At = new(20, 20), Area = new[] { new Pt(0, 5) } }), z = Add(d, L("surface-spot", "", "2") with { At = new(300, 300) });
        var name = Of(d, l).OfType<PolyEnt>().Single().Name; var w = Of(d, l)[0].Bounds(); d.Edit("lower", p => { int i = p.Entities.FindIndex(e => e is PolyEnt { Name: "Pad" }); var q = (PolyEnt)p.Entities[i]; p.Entities[i] = q with { V = q.V.Select(v => v with { Z = 102 }).ToArray() }; }); var u = Of(d, l)[0].Bounds(); Assert.Equal(name, Of(d, l).OfType<PolyEnt>().Single().Name); Assert.Equal(6, w.X1 - u.X1, 1); Assert.Equal(102, d.P.Surfaces.Single(x => x.Link == s).Mesh.V.Max(p => p.Z), 6); Assert.Contains("102", Text(Of(d, t))); Assert.Equal(0, d.Waiting);
        d.SetRoad("bend", r => r with { Pis = new Pi[] { new(-300, 10), new(200, 10) } }); Assert.Contains("OFF 5.000 R", Text(Of(d, k))); Assert.Contains("STA 0+300", Text(Of(d, k))); d.Edit("ground", p => { for (int i = 0; i < 4; i++) p.Points[i] = p.Points[i] with { Z = 101.5 }; }); Assert.Equal("101.50", Text(Of(d, z))); Assert.NotEmpty(Of(d, g)); Assert.NotEmpty(Of(d, a)); Assert.Equal(0, d.Waiting);
        // the label is moved by its text and still points at the same place of the road
        d.Edit("rename", p => { int i = p.Entities.FindIndex(e => e is PolyEnt { Name: "Pad" }); p.Entities[i] = (PolyEnt)p.Entities[i] with { Name = "Yard" }; p.Gradings[0] = p.Gradings[0] with { Line = "Yard" }; }); Assert.Equal("Yard", Get(d, t).Source); Assert.Equal(0, d.Waiting);
    }
    [Fact]
    public void Tables_and_dimensions_on_a_sheet_follow()
    {
        var d = New(); d.Edit("sheet", p => p.Layouts.Add(new("S1", 420, 297, new[] { new SheetView(20, 20, 200, 200, new(0, 0), 500) }, Array.Empty<Entity>(), new()))); int q = Add(d, L("road-quantities", "Main", "2.5", "0", "sheet") with { At = new(250, 280) }, null, "S1"); GroupEnt G() => (GroupEnt)d.P.Layouts[0].Notes.Single(e => e.Link == q); var t = Text(new[] { G() }); Assert.Equal(280, G().Bounds().Y1, 6);
        d.Edit("dim", p => { var (l, id) = Linker.Tag(p.Layouts[0], 0); var v = l.Views[0]; Pt a = new(-10, 0), b = new(30, 0); p.Layouts[0] = l with { Notes = l.Notes.Append(new DimEnt(DimKind.Aligned, Vtx.Of(v.ToPaper(a)), Vtx.Of(v.ToPaper(b)), Vtx.Of(v.ToPaper(new(10, 5))), 2.5) { K = .5, On = new(id, a, b) }).ToArray() }; }); DimEnt D() => d.P.Layouts[0].Notes.OfType<DimEnt>().Single();
        Raise(d, 104); Assert.NotEqual(t, Text(new[] { G() })); Assert.Equal(280, G().Bounds().Y1, 6); Assert.Equal(80, D().A.P().Dist(D().B.P()), 6);
        void View(Func<SheetView, SheetView> f) => d.Edit("window", p => p.Layouts[0] = p.Layouts[0] with { Views = p.Layouts[0].Views.Select(f).ToArray() }); View(v => v with { Scale = 1000, Center = new(5, 5), Twist = 30 }); var w = d.P.Layouts[0].Views[0]; Assert.Equal(40, D().A.P().Dist(D().B.P()), 6); Assert.Equal(40, D().A.P().Dist(D().B.P()) * D().K, 6); Assert.Equal(0, w.ToPaper(new(-10, 0)).Dist(D().A.P()), 6); Assert.NotNull(D().On);
        d.Edit("copy sheet", p => p.Layouts.Add(p.Layouts[0] with { Name = "S2" })); Assert.All(d.P.Layouts[1].Notes, e => Assert.Null(e.Link)); Assert.NotNull(G()); d.Edit("rename", p => p.Layouts[0] = p.Layouts[0] with { Name = "Plan" }); Raise(d, 102); Assert.Equal(0, d.Waiting);
        d.Edit("drag", p => p.Layouts[0] = p.Layouts[0] with { Notes = p.Layouts[0].Notes.Select(e => e is DimEnt x ? x.Apply(Xf.Move(new(3, 0))) : e).ToArray() }); Assert.Null(D().On); var a0 = D().A; View(v => v with { Scale = 200 }); Assert.Equal(a0, D().A);
    }
    [Fact]
    public void A_stored_surface_of_a_point_group_is_built_again_but_one_of_all_points_is_not()
    {
        var say = new List<string>(); var d = New(say); d.Edit("group", p => { p.Groups.Add(new("New", Array.Empty<string>()) { Rule = new(Desc: "N*") }); foreach (var (x, y) in new[] { (0, 0), (50, 0), (50, 50), (0, 50) }) p.Points.Add(new($"{p.Points.Count + 1}", y, x, 110) { Desc = "NEW", NotGround = false }); }); Assert.Equal(4, d.P.Groups[0].Members(d.P.Points).Count());
        MeshData M(double z) => new(new Pt3[] { new(0, 0, z), new(50, 0, z), new(50, 50, z) }, new[] { 0, 1, 2 }); d.Edit("stored", p => { p.Surfaces.Add(new("A", M(110)) { Def = new("New", 0, null, Array.Empty<SurfaceEdit>(), null) }); p.Surfaces.Add(new("B", M(110)) { Def = new(null, 0, null, Array.Empty<SurfaceEdit>(), null) }); }); d.Edit("raise", p => { for (int i = 4; i < 8; i++) p.Points[i] = p.Points[i] with { Z = 111 }; }); Assert.Equal(111, d.P.Surfaces[0].Mesh.V.Max(v => v.Z)); Assert.Equal(110, d.P.Surfaces[1].Mesh.V.Max(v => v.Z)); Assert.Contains(say, s => s.Contains("\"A\" was built again"));
    }
    [Fact]
    public void A_damaged_or_foreign_link_does_not_stop_the_program()
    {
        var d = New(); int q = Add(d, L("road-quantities", "Main", "1", "", "")); d.Edit("odd", p => p.Links[0] = p.Links[0] with { Kind = "future-thing" }); d.UpdateLinks(new[] { q }); Assert.Contains("newer version", Get(d, q).Stale); d.Edit("short", p => p.Links[0] = p.Links[0] with { Kind = "volume-table", Args = Array.Empty<string>() }); d.UpdateLinks(new[] { q }); Assert.NotNull(Get(d, q).Stale); Assert.NotEmpty(Of(d, q)); var j = d.P.ToJson(); Assert.Single(Project.FromJson(j).Links);
    }
    [Fact]
    public void Every_kind_can_be_made_and_made_again()
    {
        var d = New(); d.Edit("rest", p =>
        {
            p.Roads.Add(new("Side", new Pi[] { new(0, 0), new(0, 150) }) { Pvis = new Pvi[] { new(0, 101), new(150, 100) }, Section = Rd().Section }); p.Junctions.Add(new("I", "Main", "Side", new(0, 0), new[] { 10.0, 10, 10, 10 }) { EdgeMain = "Lane", EdgeSide = "Lane" });
            p.Networks.Add(new("Net", new[] { new NetStruct("A", StructKind.Manhole, 100, 50, 100) { Area = .5 }, new NetStruct("B", StructKind.Manhole, 150, 50, 100) }, new[] { new NetPipe("P1", "A", "B", .3, 98, 97.5) }));
            p.Entities.Add(new ParcelEnt(new Vtx[] { new(200, 200), new(240, 200), new(240, 230), new(200, 230) }, new double[4])); p.Entities.Add(new PolyEnt(new Vtx[] { new(0, 300, 105), new(40, 300, 105), new(40, 340, 105), new(0, 340, 105) }, true) { Name = "Pad" }); p.Gradings.Add(new("G", "Pad", GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface) })); p.Layouts.Add(new("S1", 420, 297, Array.Empty<SheetView>(), Array.Empty<Entity>(), new()));
            p.Points[0] = p.Points[0] with { Z = 90 };
        }); Assert.Null(d.Joined(d.P.Junctions[0]).Error); d.Edit("site", p => { p.Checks.Add(new("Q1", "Main", LayerLevels.Formation, "2026-01-01", 10, 60, 0) { Points = new CheckPt[] { new("1", 20, 1, 100, 20, -1, 100.005) } }); p.Certificates.Add(new(1, "2026-01-31", "", new CertLine[] { new("Main", "Cut", "m3", 10, 0, 5, 2, 0) }, new CertRange[] { new("Main", LayerLevels.Formation, 10, 60, 1) })); }); d.Edit("rain", p => { p.Storms.Add(new("10 years", new(1000, 10, .8))); p.Surfaces.Add(new("Pit", new(new Pt3[] { new(0, 0, 5), new(30, 0, 5), new(30, 30, 5), new(0, 30, 5), new(15, 15, 2) }, new[] { 0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4 }))); }); var Pd = new[] { "Pit", "", "1", "80", ".3", ".6", "", "3", "1.7", "", "SCS", "5", "85", "30", "10 years", "60", "120", "5" }; string[] T(params string[] a) => a.Prepend("").Prepend("").Prepend("1").ToArray(); var far = new Pt(1000, 0);
        var kinds = new (Link L, string? Surface)[] { (L("road-surface", "Main", "datum"), "s1"), (L("road-lines", "Main", ""), null), (L("road-points", "Main", "", ""), null), (L("road-boundary", "Side"), null), (L("road-sections", "Main", "1", "1", "0", "5", "Yes", "2", "0", "100"), null), (L("road-profileview", "Main", "10", "2", "50", "5", "150", "", ""), null), (L("road-station", "Main", "1") with { Area = new[] { new Pt(50, 9) } }, null), (L("road-align", "Main", T()), null), (L("road-profile", "Main", T()), null), (L("road-quantities", "Main", T()), null), (L("road-mass", "Main", "2", "100", "50", "50"), null), (L("road-haul", "Main", T("100")), null), (L("net-clash", "", T(".3", "1")), null), (L("net-clashmarks", "", "1", "60", "0"), null), (L("road-design", "Main", T(".5", "50", ".5", "2.5", "1", ".3")), null), (L("road-designmarks", "Main", "1", "5", "50", ".5", "2.5", "1", ".3"), null), (L("road-progress", "Main", "1", "50"), null), (L("road-checks", "Main", T()), null), (L("check-table", "Q1", T()), null), (L("check-draw", "Q1", "1"), null), (L("cert-table", "1", T()), null), (L("roundabout", "", "40", "6", "2", "4.5", "5", "20", "25", "15", "5", "60", "Right") with { At = new(0, 1) }, null),
            (L("grading-surface", "G", "both"), "s2"), (L("grading-lines", "G"), null), (L("gradings-list", "", T()), null), (L("junction-surface", "I", "only"), "s3"), (L("junction-surface", "I", "roads"), "s4"), (L("junction-surface", "I", "all"), "s5"), (L("junction-label", "I", "1") with { At = new(30, 40) }, null), (L("junction-returns", "I", T()), null), (L("junctions-list", "", T()), null), (L("net-draw", "Net", "1"), null), (L("net-parts", "Net", T()), null), (L("net-flow", "Net", T()), null), (L("net-trench", "Net", T(".3", ".1", "0")), null), (L("line-points", "Pad", T()), null),
            (L("net-storms", "Net", T()), null), (L("net-catch", "Net", T()), null), (L("storm-list", "", T()), null), (L("storm-graph", "", "1"), null), (L("road-inlets", "Side", T("Right", "0", "150", "5", "5", ".9", "10 years", "60", "5", ".016", "2", "Curb", "1", "0", "0", "1.5")), null), (L("surface-catch", "", "1", "20", ".5", "30", ".6") with { At = new(100, 20) }, null), (L("pond-stages", "", T("Pit", "", "1")), null), (L("pond-route", "", T(Pd)), null), (L("pond-graph", "", T(Pd)), null), (L("hydro-table", "", T(Pd[10..])), null), (L("hydro-graph", "", T(Pd[10..])), null),
            (L("parcel-list", "", T("*")), null), (L("parcel-labels", "", "text", "1", "0", "*"), null), (L("parcel-sides", "", T("0", "*")), null), (L("sheets-list", "", T()), null), (L("point-list", "", "1", "", "", "POINTS", "2", "1", "2", "3"), null), (L("volume-table", "", "1", "", "Main design", "1", "1"), null), (L("volume-surface", "", "1", "Main design", "", "1", "1"), "s6"), (L("surface-legend", "", "1", "Slope", "5"), null), (L("surface-spot", "", "1") with { At = new(9, 9) }, null), (L("surface-spots", "", "1") with { Area = new[] { new Pt(9, 9), new Pt(9000, 9) } }, null), (L("surface-slope", "", "1") with { At = new(9, 9) }, null), (L("surface-contours", ""), null), (L("surface-contourline", "", "1", "All") with { Area = new[] { new Pt(-390, -399), new Pt(300, 380) } }, null) };
        foreach (var (l, s) in kinds) try { Add(d, l.At == default ? l with { At = far } : l, s); } catch (Exception e) { Assert.Fail($"{l.Kind}: {e.Message}"); } foreach (var l in d.P.Links) Assert.DoesNotContain("-", Doc.KindName(l).Split(' ')[0].Replace("Cross-sections", "")); Assert.Equal(kinds.Length, d.P.Links.Count);
        var before = d.P.Links.ToList(); Assert.Equal(kinds.Length, d.UpdateLinks(d.P.Links.Select(l => l.Id).ToList())); foreach (var l in d.P.Links) Assert.Null(l.Stale); var j = Project.FromJson(d.P.ToJson()); Assert.Equal(d.P.Links.Select(l => (l.Kind, l.Source, l.At)), j.Links.Select(l => (l.Kind, l.Source, l.At))); var open = new Doc(); open.Load(j, null); int n = open.P.Entities.Count; open.Edit("x", p => p.Entities.Add(new LineEnt(new(0, 0), new(1, 1)))); Assert.Equal(n + 1, open.P.Entities.Count); Assert.Equal(0, open.Waiting);
        // everything changes at once: nothing gets lost
        d.Edit("all", p => { for (int i = 0; i < 4; i++) p.Points[i] = p.Points[i] with { Z = p.Points[i].Z - 1 }; }); Assert.All(d.P.Links, l => Assert.True(l.Stale == null, $"{l.Kind}: {l.Stale}")); Assert.Equal(kinds.Length, d.P.Links.Count);
        // twice the scale: every text of a result is twice as high, and UNDO brings the old size back
        d.Edit("paper", p => { for (int i = 0; i < p.Links.Count; i++) if (Annotation.HeightArg(p.Links[i].Kind) is >= 0 and var h) p.Links[i] = p.Links[i] with { Paper = double.Parse(p.Links[i].Args[h], Geo.Inv) * 1000 / p.Scale }; }); double High(Link l) => d.P.Entities.Where(e => e.Link == l.Id).Flat().OfType<TextEnt>().Select(t => t.H).DefaultIfEmpty(0).Max(); var was = d.P.Links.ToDictionary(l => l.Id, High);
        d.SetScale(1000); Assert.All(d.P.Links, l => Assert.True(l.Stale == null && Math.Abs(High(l) - was[l.Id] * (l.Paper != null ? 2 : 1)) < 1e-6 && (l.Paper == null || High(l) > 0), $"{l.Kind}: {was[l.Id]} -> {High(l)} {l.Stale}")); d.Undo(); Assert.Equal(500, d.P.Scale); Assert.All(d.P.Links, l => Assert.Equal(was[l.Id], High(l), 9));
    }

    [Fact]
    public void Marks_and_table_of_a_clash_follow_when_it_is_put_right()
    {
        var d = New(); PipeNetwork N(string n, double x0, double y0, double x1, double y1, double z) => new(n, new[] { new NetStruct(n + "1", StructKind.Manhole, x0, y0, 100), new NetStruct(n + "2", StructKind.Manhole, x1, y1, 100) }, new[] { new NetPipe("P", n + "1", n + "2", .3, z, z) }); d.Edit("n", p => { p.Networks.Add(N("A", 0, 500, 100, 500, 97)); p.Networks.Add(N("B", 50, 450, 50, 550, 97.2)); });
        Add(d, L("net-clashmarks", "", "1", "0.3", "0")); Add(d, L("net-clash", "", "1", "", "", "0.3", "0") with { At = new(1000, 0) }); Assert.Contains(d.P.Entities, e => e.Layer == "C-PIPE-CLASH"); d.Edit("lift", p => p.Networks[1] = N("B", 50, 450, 50, 550, 99)); Assert.All(d.P.Links, l => Assert.Null(l.Stale)); Assert.DoesNotContain(d.P.Entities, e => e.Layer == "C-PIPE-CLASH"); Assert.Contains(d.P.Entities, e => e.Layer == "C-PIPE-CROSS");
        d.Edit("away", p => p.Networks[1] = N("B", 250, 450, 250, 550, 99)); Assert.All(d.P.Links, l => Assert.Null(l.Stale)); Assert.Contains(d.P.Entities.OfType<TextEnt>(), t => t.Text == "Utilities: no remarks"); d.Edit("back", p => p.Networks[1] = N("B", 50, 450, 50, 550, 97.2)); Assert.Contains(d.P.Entities, e => e.Layer == "C-PIPE-CLASH"); d.Edit("rule", p => p.Clearances.Add(new("A", "B", 0, 0))); Assert.Equal(2, d.P.Links.Count); Assert.All(d.P.Links, l => Assert.Null(l.Stale));
    }
}
