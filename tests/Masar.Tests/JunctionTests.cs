using Masar.Core;
namespace Masar.Tests;

public class JunctionTests
{
    static Surface Ground(double z = 100, double gx = 0, double gy = 0) { Pt3 P(double x, double y) => new(x, y, z + gx * x + gy * y); return new(new[] { P(-400, -400), P(400, -400), P(400, 400), P(-400, 400) }, new[] { 0, 1, 2, 0, 2, 3 }); }
    static Road Rd(string n, double z0, double z1, params Pi[] p) { var a = new Alignment(p, 0); return new(n, p) { Pvis = new Pvi[] { new(0, z0), new(a.End, z1) }, Section = new() { LaneWidth = 4, ShoulderWidth = 1.5, DitchDepth = 0 } }; }
    static readonly Road Main = Rd("Main", 101, 101, new(-200, 0), new(200, 0)), T = Rd("Side", 101, 101, new(0, 0), new(0, 150)), X = Rd("Side", 101, 101, new(0, -150), new(0, 150));
    static Junction J(double r = 10) => new("I", "Main", "Side", new(0, 0), new[] { r, r, r, r }) { EdgeMain = "Lane", EdgeSide = "Lane" };

    [Fact]
    public void Square_t_junction_has_the_computed_shape()
    {
        var r = Junctions.Run(J(), Main, T, Ground()); Assert.Empty(r.Notes.Where(n => !n.Contains("below") && !n.Contains("above"))); Assert.Equal(2, r.Returns.Count); Assert.Equal(90, r.Skew, 6); foreach (var c in r.Returns) { Assert.Equal(14, Math.Abs(c.SMain - 200), 5); Assert.Equal(14, c.SSide, 5); Assert.Equal(10 * Math.PI / 2, c.Length, 4); Assert.All(c.Edge, p => Assert.Equal(10, p.P().Dist(c.Centre), 6)); }
        double area = 2 * 4 * 10 + 2 * 100 * (1 - Math.PI / 4); Assert.Equal(area, new Surface(r.Pave.V, r.Pave.T).Stats().Area2D, 0); var o = Assert.Single(r.OnMain); Assert.Equal((186, 214, -1), (Math.Round(o.From, 4), Math.Round(o.To, 4), o.Side)); Assert.Equal(14, r.OnSide[0].To, 4);
        // level pavement: the edge of both roads is 2% of 4 m below the crown
        foreach (var c in r.Returns) Assert.All(c.Edge, p => Assert.Equal(100.92, p.Z, 6)); Assert.All(r.Returns, c => Assert.All(c.Outer, p => { Assert.Equal(8.5, p.P().Dist(c.Centre), 5); Assert.Equal(100.92 - .06, p.Z, 6); }));
    }
    [Fact]
    public void Corridors_leave_room_for_it_and_meet_it_without_a_step()
    {
        var g = Ground(100, .005, .01); var side = T with { Pvis = Junctions.Tie(J(), Main, T, 30, 10) }; var r = Junctions.Run(J(), Main, side, g); Assert.DoesNotContain(r.Notes, n => n.Contains("INTERSECTIONPROFILE")); var cm = Corridor.Build(Main, g, r.OnMain); var cs = Corridor.Build(side, g, r.OnSide);
        Assert.All(cm.Sections.Where(x => x.S > 187 && x.S < 213), x => { Assert.Equal(-4, x.Top[0].X, 6); Assert.True(x.Top[^1].X > 5.5); Assert.True(x.Ok); }); Assert.Equal(2, cm.Sections.Count(x => Math.Abs(x.S - 186) < 1e-6)); Assert.All(cs.Sections, x => Assert.True(x.S >= 14 - 1e-6)); Assert.Empty(cs.Warnings);
        var pave = new Surface(r.Pave.V, r.Pave.T); var top = new Surface(cm.Terrain(false).V, cm.Terrain(false).T); var st = new Surface(cs.Terrain(false).V, cs.Terrain(false).T); for (double x = -13; x <= 13; x += 1.7) Assert.Equal(top.ElevationAt(new(x, 3.999))!.Value, pave.ElevationAt(new(x, 4.001))!.Value, 3); for (double x = -3.9; x < 4; x += .7) Assert.Equal(st.ElevationAt(new(x, 14.001))!.Value, pave.ElevationAt(new(x, 13.999))!.Value, 2);
        // the pieces do not overlap
        var all = new[] { r.Top() }.Concat(new[] { cm, cs }.Select(c => c.Terrain(false))).Select(m => new Surface(m.V, m.T)).ToList(); foreach (var s in all) foreach (var u in all) if (!ReferenceEquals(s, u)) { double a = 0; try { a = Terrain.Between(s, u).Area; } catch (InvalidDataException) { } Assert.True(a < .3, $"overlap {a}"); }
    }
    [Fact]
    public void Volume_agrees_with_a_surface_comparison()
    {
        // level pavement 1 m above flat ground: every part is known
        var g = Ground(); var r = Junctions.Run(J(), Main, T, g); var v = Junctions.Volumes(r, g); var shoulder = r.Returns.Sum(_ => Math.PI / 4 * (100 - 8.5 * 8.5)); Assert.Equal(0, v.Cut, 3); var slope = Terrain.Between(g, new(Junctions.Join(new[] { r.Slopes }).V, Junctions.Join(new[] { r.Slopes }).T)); double h = 100.86 - 100, w = 2 * h; double foot = 2 * (Math.PI / 4 * (8.5 * 8.5 - Math.Pow(8.5 - w, 2))); Assert.Equal(foot, slope.Area, 0); Assert.InRange(v.Fill, .5 * v.Pave + .45 * shoulder, .6 * v.Pave + .6 * shoulder + slope.Fill + .1);
    }
    [Fact]
    public void Crossroads_with_skew_curves_and_different_radii()
    {
        var main = Rd("Main", 101, 105, new(-200, 0), new(0, 0, 150), new(180, 70)); var side = Rd("Side", 104, 100, new(-60, -150), new(20, 160)); var j = J() with { R = new[] { 8.0, 12, 15, 10 } }; side = side with { Pvis = Junctions.Tie(j, main, side, 40, 20) }; var g = Ground(101, .01, .005); var r = Junctions.Run(j, main, side, g); Assert.Equal(new[] { 8.0, 10, 12, 15 }, r.Returns.Select(c => c.R).Order()); Assert.Equal(2, r.OnMain.Count); Assert.DoesNotContain(r.Notes, n => n.Contains("folds") || n.Contains("INTERSECTIONPROFILE"));
        var am = new Alignment(main.Pis, 0); var sa = new Alignment(side.Pis, 0); foreach (var c in r.Returns) { foreach (var p in c.Edge) { Assert.True(Math.Abs(am.Project(p.P()).Off) >= 4 - 1e-5); Assert.True(Math.Abs(sa.Project(p.P()).Off) >= 4 - 1e-5); } Assert.Equal(4, Math.Abs(am.Project(c.Edge[0].P()).Off), 5); Assert.Equal(4, Math.Abs(sa.Project(c.Edge[^1].P()).Off), 5); }
        var cm = Corridor.Build(main, g, r.OnMain); var cs = Corridor.Build(side, g, r.OnSide); Assert.Equal(2, cs.Footprints().Count); Assert.All(cm.Sections, x => Assert.True(x.Ok)); Assert.True(Junctions.Volumes(r, g).Pave > 200);
    }
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, .4)]
    public void Corridors_and_intersection_together_give_the_volume_of_the_whole_design(bool cross, double pave)
    {
        // fine sections, so that the end-area method and the surface comparison can be held against each other; the pavement depth is taken off by its area
        var g = Ground(99, .004, .006); Road R(Road r) => r with { Interval = 2, Section = r.Section with { Pavement = pave } }; var m = R(Main); var s = R(cross ? X : T); s = s with { Pvis = Junctions.Tie(J(), m, s, 30, 10) }; var r = Junctions.Run(J(), m, s, g); Corridor cm = Corridor.Build(m, g, r.OnMain), cs = Corridor.Build(s, g, r.OnSide); var v = Junctions.Volumes(r, g);
        var parts = new[] { r.Top(), cm.Terrain(false), cs.Terrain(false) }.Select(x => Terrain.Between(g, new(x.V, x.T))).ToList(); double net = parts.Sum(x => x.Fill - x.Cut), mine = cm.Fill - cm.Cut + cs.Fill - cs.Cut + v.Fill - v.Cut; double hard = pave == 0 ? 0 : net - mine; if (pave == 0) Assert.InRange(mine / net, .985, 1.015);
        else { double L = 400 + 150, area = L * 11; Assert.InRange(hard / pave / area, .7, 1.1); }
    }
    [Fact]
    public void What_cannot_be_built_is_refused()
    {
        string E(Func<object> f) => Assert.Throws<InvalidDataException>(f).Message; Assert.Contains("fit", E(() => Junctions.Run(J(400), Main, T, null))); Assert.Contains("neither", E(() => Junctions.Run(J(), Main, Rd("Side", 101, 101, new(0, 40), new(0, 150)), null))); Assert.Contains("30", E(() => Junctions.Run(J(), Main, Rd("Side", 101, 101, new(-150, -20), new(150, 20)), null))); Assert.Contains("radius", E(() => Junctions.Run(J(1.5), Main, T, null))); Assert.Contains("shorter", E(() => Junctions.Tie(J(), Main, T, 500, 0)));
        var p = new Project(); p.Roads.Add(Main); p.Roads.Add(T); p.Junctions.Add(J()); var q = Project.FromJson(p.ToJson()); Assert.Equal(J().R, q.Junctions[0].R); Assert.Equal(J().At, q.Junctions[0].At);
    }
}
