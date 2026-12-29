using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class SelectionTests
{
    static LineEnt L(double a, double b, double c, double d) => new(new(a, b), new(c, d));
    static readonly Pt[] Sq = Area.Rect(new(10, 10), new(0, 0)); // corners in any order

    [Fact]
    public void Window_takes_whole_objects_and_crossing_takes_parts()
    {
        Entity inside = L(1, 1, 9, 9), part = L(5, 5, 20, 5), through = L(-5, 5, 20, 5), outside = L(12, 0, 12, 9), round = new CircleEnt(new(5, 5), 3), around = new CircleEnt(new(5, 5), 50), nearBox = L(-5, 8, 2, 15), pt = new PointEnt(new(5, 5));
        Assert.All(new[] { inside, round, pt }, e => { Assert.True(Area.Inside(e, Sq)); Assert.True(Area.Touches(e, Sq)); }); Assert.All(new[] { part, through }, e => { Assert.False(Area.Inside(e, Sq)); Assert.True(Area.Touches(e, Sq)); });
        Assert.All(new[] { outside, around, nearBox }, e => { Assert.False(Area.Inside(e, Sq)); Assert.False(Area.Touches(e, Sq)); }); // nearBox: only its extents overlap the window
    }

    [Fact]
    public void Polygon_fence_and_filled_objects()
    {
        Pt[] u = { new(0, 0), new(30, 0), new(30, 30), new(20, 30), new(20, 10), new(10, 10), new(10, 30), new(0, 30) }; // U shape
        Entity across = L(5, 20, 25, 20), gap = L(12, 20, 18, 20), leg = L(5, 5, 5, 25); Assert.False(Area.Inside(across, u)); Assert.True(Area.Touches(across, u)); Assert.False(Area.Touches(gap, u)); Assert.True(Area.Inside(leg, u));
        Pt[] f = { new(0, 15), new(30, 15) }; Assert.True(Area.Fence(leg, f)); Assert.False(Area.Fence(across, f)); Assert.False(Area.Fence(leg, f[..1]));
        var h = new HatchEnt(new[] { Area.Rect(new(-50, -50), new(50, 50)), Area.Rect(new(20, 20), new(40, 40)) }, 0); Assert.True(Area.Touches(h, Sq)); Assert.False(Area.Inside(h, Sq)); Assert.False(Area.Touches(h, Area.Rect(new(25, 25), new(30, 30)))); // inside the hole
        Assert.True(Area.Inside(h, Area.Rect(new(-60, -60), new(60, 60))));
    }

    static SurveyPoint P(string id, double z, string desc = "", string? on = null) => new(id, long.TryParse(id, out var n) ? n % 7 * 3 : 1, long.TryParse(id, out n) ? n : 0, z, desc) { On = on };
    static string Ids(PointGroup g, IEnumerable<SurveyPoint> p) => string.Join(",", g.Members(p).Select(q => q.Id));

    [Fact]
    public void Group_rules()
    {
        var p = new[] { P("1", 10, "TREE oak"), P("2", 11, "tree"), P("3", 12, "BM1", "CTRL"), P("20", 13, "EG"), P("21", 14, "EG (old)"), P("A7", 15, "BM2"), P("8", 0, "EG") with { NoZ = true } }; PointGroup G(GroupRule r, params string[] ids) => new("g", ids) { Rule = r };
        Assert.Equal("1,2,3,20,A7", Ids(G(new("1-20, a7") { NotNumbers = "8" }), p)); Assert.Equal("1,2", Ids(G(new(Desc: "tree*")), p)); Assert.Equal("3,A7", Ids(G(new(Desc: "BM?")), p)); Assert.Equal("20,8", Ids(G(new(Desc: "EG")), p)); Assert.Equal("21", Ids(G(new(Desc: "EG (old)")), p)); Assert.Equal("3", Ids(G(new(Layer: "ctrl")), p));
        Assert.Equal("2,3", Ids(G(new(ZMin: 11, ZMax: 12)), p)); Assert.Equal("1", Ids(G(new(ZMax: 10)), p)); // no elevation never matches an elevation
        Assert.Equal("2", Ids(G(new(Desc: "TREE*", ZMin: 11)), p)); Assert.Equal("1,2,3,20,21,A7", Ids(G(new(Desc: "TREE*", ZMin: 11, Any: true)), p));
        Assert.Equal("2,21", Ids(G(new(Desc: "TREE*", NotNumbers: "1"), "21", "1"), p)); Assert.Equal("21", Ids(G(new(), "21"), p)); Assert.Equal("", Ids(G(new()), p)); Assert.Equal("3", Ids(new("g", new[] { "3", "99" }), p));
        Assert.Throws<InvalidDataException>(() => new GroupRule("20-1").Test()); Assert.Throws<InvalidDataException>(() => new GroupRule(ZMin: 5, ZMax: 4).Test());
    }

    [Fact]
    public void Points_are_put_in_and_taken_out_by_selection()
    {
        var p = Enumerable.Range(1, 12).Select(i => P($"{i}", i, i <= 6 ? "EG" : "TREE")).ToList(); var g = new PointGroup("G", Array.Empty<string>()) { Rule = new(Desc: "EG") };
        var a = g.With(new[] { "10", "9", "10", "2" }); Assert.Equal("1,2,3,4,5,6,9,10", Ids(a, p)); Assert.Equal(new[] { "2", "9", "10" }, a.Ids);
        var b = a.Without(p.Where(q => q.Id is "2" or "3" or "9" or "12").ToList()); Assert.Equal("1,4,5,6,10", Ids(b, p)); Assert.Equal("2, 3", b.Rule!.NotNumbers); Assert.Equal(new[] { "10" }, b.Ids);
        Assert.Equal("1,3,4,5,6,10", Ids(b.With(new[] { "3" }), p)); var only = new PointGroup("O", new[] { "4", "5" }).Without(p.Take(4).ToList()); Assert.Equal("5", Ids(only, p)); Assert.Null(only.Rule);
        // a range of excluded numbers opens around the point, and a rule left empty goes away
        var c = g with { Rule = new(Desc: "EG", NotNumbers: "A7, 1-5, 6") }; Assert.Equal("", Ids(c, p)); c = c.With(new[] { "3" }); Assert.Equal("A7, 1-2, 4-5, 6", c.Rule!.NotNumbers); Assert.Equal("3", Ids(c, p)); Assert.Null((g with { Rule = new(NotNumbers: "3") }).With(new[] { "3" }).Rule);
        Assert.Equal("2-5", GroupRule.Less("1-6", new HashSet<string> { "1", "6" })); Assert.Equal("", GroupRule.Less("1-1, a7", new HashSet<string> { "1", "A7" })); Assert.Equal("1-6", GroupRule.Less("1-6", new HashSet<string> { "x", "-3", "7" }));
    }
    [Fact]
    public void Group_labels_and_signs_are_kept_and_exported()
    {
        var p = new Project(); p.Points.AddRange(new[] { P("1", 10, "EG"), P("2", 11, "TREE"), P("3", 12, "TREE") with { NoZ = true } }); Assert.DoesNotContain("Styled", p.ToJson()); int V(Project q) => int.Parse(System.Text.RegularExpressions.Regex.Match(q.ToJson(), "\"Version\":(\\d+)").Groups[1].Value); int plain = V(p);
        p.Groups.Add(new("T", Array.Empty<string>()) { Rule = new(Desc: "TREE") }); int grouped = V(p); p.Groups[0] = p.Groups[0] with { Label = "ZD", Marker = "Circle", Size = 9, Note = "old trees" }; Assert.True(V(p) > Math.Max(plain, grouped)); var q = Project.FromJson(p.ToJson()); Assert.Equal(("ZD", "Circle", 9d, "old trees"), (q.Groups[0].Label, q.Groups[0].Marker, q.Groups[0].Size, q.Groups[0].Note));
        Assert.Equal("11.00  TREE", q.Groups[0].Dress(p.Points[1]).LabelText()); Assert.Equal("TREE", q.Groups[0].Dress(p.Points[2]).LabelText()); Assert.Equal("1  10.00", p.Points[0].LabelText());
        foreach (var h in new[] { 0, 2.5 }) { p.LabelH = h; var x = Export.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false); Assert.Contains("11.00  TREE", x); Assert.DoesNotContain("2  11.00", x); Assert.Contains("1  10.00", x); p.Groups[0] = p.Groups[0] with { Label = "" }; Assert.DoesNotContain("11.00  TREE", Export.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false)); p.Groups[0] = p.Groups[0] with { Label = "ZD" }; }
    }
    [Fact]
    public void Surface_from_a_group_and_saving()
    {
        var p = new Project(); foreach (var (x, y, z, d) in new[] { (0, 0, 1.0, "EG"), (10, 0, 1, "EG"), (0, 10, 1, "EG"), (10, 10, 1, "EG"), (5, 5, 99, "ROOF") }) p.Points.Add(new((p.Points.Count + 1).ToString(), y, x, z, d));
        p.Groups.Add(new("Ground", Array.Empty<string>()) { Rule = new(Desc: "EG"), Color = "#FF0000", Hidden = true }); double At() => p.BuildSurface().ElevationAt(new(5, 5))!.Value; Assert.Equal(99, At(), 6); p.SurfaceGroup = "Ground"; Assert.Equal(1, At(), 6);
        p.OthersHidden = true; var q = Project.FromJson(p.ToJson()); Assert.Equal(("Ground", true), (q.SurfaceGroup, q.OthersHidden)); Assert.Equal((p.Groups[0].Rule, "#FF0000", true), (q.Groups[0].Rule, q.Groups[0].Color, q.Groups[0].Hidden)); Assert.Equal(4, q.GroundPoints().Count());
        SiteTools.PutInGroup(p, "ground", new[] { "5" }, false); Assert.Equal("Ground", p.Groups[0].Name); Assert.Equal(5, p.GroundPoints().Count()); SiteTools.PutInGroup(p, "Ground", new[] { "5" }, true); Assert.Null(p.Groups[0].Rule); Assert.Single(p.GroundPoints());
        p.Groups.Clear(); Assert.Throws<InvalidDataException>(() => p.BuildSurface());
        var old = Project.FromJson("{\"Version\":2,\"Points\":[],\"Layers\":[],\"Entities\":[],\"Roads\":[],\"Groups\":[{\"Name\":\"G\",\"Ids\":[\"1\"]}]}"); Assert.Equal("G", old.Groups[0].Name); Assert.Null(old.SurfaceGroup); // files of earlier versions
    }

    [Fact]
    public void Direction_of_an_object_at_a_pick()
    {
        double D(Entity e, double x, double y) => Curves.Along(e, new(x, y))!.Value * 180 / Math.PI; var p = new PolyEnt(new Vtx[] { new(0, 0), new(10, 10), new(10, 30) }, false);
        Assert.Equal(45, D(p, 4, 5), 9); Assert.Equal(90, D(p, 11, 20), 9); Assert.Equal(180, D(L(10, 0, 0, 0), 5, 1), 9); Assert.Equal(90, D(new ArcEnt(new(0, 0), 5, 0, 2), 6, 0), 6); Assert.Null(Curves.Along(new PointEnt(new(0, 0)), new(0, 0)));
    }
}
