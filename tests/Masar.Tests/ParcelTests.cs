using Masar.Core;
namespace Masar.Tests;

public class ParcelTests
{
    static PolyEnt Rect(double a, double b, double c, double d) => new(Area.Rect(new(a, b), new(c, d)).Select(p => Vtx.Of(p)).ToArray(), true);
    static LineEnt L(double a, double b, double c, double d) => new(new(a, b), new(c, d));
    static List<List<Side>> Of(params Entity[] e) => Parcels.Loops(e.SelectMany(Curves.Of));
    static List<Side> Big(double x = 0) => ParcelEnt.Of(Of(Rect(x, 0, x + 100, 60))[0]).Sides();

    [Fact]
    public void Areas_are_found_between_crossing_lines()
    {
        var f = Of(Rect(0, 0, 100, 60), L(40, -5, 40, 70), L(-3, 30, 40, 30), L(70, 10, 80, 20)); Assert.Equal(new[] { 1200.0, 1200, 3600 }, f.Select(x => Math.Round(Parcels.Area(x), 6)).OrderBy(x => x)); // the loose line inside is ignored
        Assert.Empty(Of(L(0, 0, 10, 0), L(10, 0, 10, 10))); Assert.Equal(2, Of(Rect(0, 0, 9, 9), Rect(20, 0, 30, 9)).Count);
    }
    [Fact]
    public void Arcs_stay_exact()
    {
        // half round end on a rectangle, and a circle cut by a line
        var f = Of(L(0, 0, 50, 0), new ArcEnt(new(50, 10), 10, -Math.PI / 2 + 2 * Math.PI, Math.PI), L(50, 20, 0, 20), L(0, 20, 0, 0)); Assert.Single(f); Assert.Equal(1000 + Math.PI * 50, Parcels.Area(f[0]), 8); var p = ParcelEnt.Of(f[0]); Assert.Equal(120 + Math.PI * 10, p.Perimeter(), 8);
        var c = Of(new CircleEnt(new(500000, 3000000), 20), L(499970, 3000010, 500030, 3000010)); Assert.Equal(2, c.Count); double seg = 400 * Math.Acos(.5) - 10 * Math.Sqrt(300); Assert.Equal(new[] { seg, Math.PI * 400 - seg }, c.Select(Parcels.Area).OrderBy(x => x).ToArray(), new Near(1e-4)); Assert.Single(Of(new CircleEnt(new(0, 0), 5)));
        var m = (ParcelEnt)p.Apply(Xf.Mirror(new(0, 0), new(1, 3))); Assert.Equal(p.Area(), m.Area(), 6); Assert.Equal(p.Perimeter(), m.Perimeter(), 6); Assert.Equal(4 * p.Area(), ((ParcelEnt)p.Apply(Xf.ScaleBy(new(3, 3), 2))).Area(), 6);
    }
    sealed class Near(double t) : IEqualityComparer<double> { public bool Equals(double a, double b) => Math.Abs(a - b) <= t; public int GetHashCode(double d) => 0; }
    [Fact]
    public void Taking_an_area_is_exact_for_slide_and_swing()
    {
        var (a, b) = Parcels.Take(Big(), 1500, -Math.PI / 2 + Math.PI); Assert.Equal(1500, Parcels.Area(a), 5); Assert.Equal(4500, Parcels.Area(b), 5); Assert.Equal(25, a.Max(s => s.A.X), 6); // left of a line going north
        var s = Parcels.Take(Big(), 2000, 0, new Pt(0, 0)); Assert.Equal(2000, Parcels.Area(s.Part), 5); Assert.Contains(s.Part, x => x.A.Dist(new(0, 0)) < 1e-6);
        var r = ParcelEnt.Of(Of(L(0, 0, 50, 0), new ArcEnt(new(50, 10), 10, 1.5 * Math.PI, Math.PI), L(50, 20, 0, 20), L(0, 20, 0, 0))[0]).Sides(); var t = Parcels.Take(r, 60, -Math.PI / 2); Assert.Equal(60, Parcels.Area(t.Part), 5); Assert.Contains(t.Part, x => x.Bulge != 0); Assert.Throws<InvalidDataException>(() => Parcels.Take(r, 5000, 0));
    }
    [Fact]
    public void Left_area_matches_a_count_for_random_shapes()
    {
        var rnd = new Random(3); for (int k = 0; k < 30; k++) { int n = rnd.Next(3, 9); var v = Enumerable.Range(0, n).Select(i => Vtx.Of(Pt.Polar(2 * Math.PI * i / n, 20 + 10 * rnd.NextDouble()))).ToArray(); var p = new ParcelEnt(v, v.Select(_ => rnd.NextDouble() * .5 - .1).ToArray()); var s = p.Sides(); var o = Pt.Polar(rnd.NextDouble() * 6, 8); var d = rnd.NextDouble() * 6; Assert.Equal(p.Area(), Parcels.LeftOf(s, o, d) + Parcels.LeftOf(s, o, d + Math.PI), 6); var l = Parcels.Outline(s, 1e-4); Assert.InRange(Geo.Area(l) - p.Area(), -.05, .05); double num = 0; Pt u = Pt.Polar(d), q = new(-u.Y, u.X); var clip = new List<Pt>(); for (int i = 0; i < l.Count; i++) { Pt a = l[i], b = l[(i + 1) % l.Count]; double x = (a - o).Dot(q), y = (b - o).Dot(q); if (x >= 0) clip.Add(a); if (x * y < 0) clip.Add(a + (b - a) * (x / (x - y))); } num = Geo.Area(clip); Assert.InRange(Math.Abs(Parcels.LeftOf(s, o, d)) - num, -.05, .05); /* sides that cross near a corner can give a small negative piece */ }
    }
    [Fact]
    public void Merge_undoes_a_split()
    {
        var (a, b) = Parcels.Take(Big(), 1500, Math.PI / 2); var m = Parcels.Merge(new[] { a, b }); Assert.Equal(6000, Parcels.Area(m), 5); Assert.Equal(4, m.Count); Assert.Throws<InvalidDataException>(() => Parcels.Merge(new[] { Big(), Big(500) }));
        var side = Parcels.Merge(new[] { Big(), ParcelEnt.Of(Of(Rect(100, 20, 130, 50))[0]).Sides() }); Assert.Equal(6900, Parcels.Area(side), 5); Assert.Equal(8, side.Count);
    }
    [Fact]
    public void Road_strip_is_taken_out_of_a_parcel()
    {
        var al = new Alignment(new Pi[] { new(-50, 30), new(150, 30) }, 0); var (road, rest) = Parcels.RightOfWay(Big(), al, 5, 7); Assert.Single(road); Assert.Equal(1200, Parcels.Area(road[0]), 6); Assert.Equal(4800, rest.Sum(Parcels.Area), 6); Assert.Equal(2, rest.Count);
        var c = new Alignment(new Pi[] { new(-50, 10), new(50, 10, 60, 20), new(50, 200) }, 0); (road, rest) = Parcels.RightOfWay(Big(), c, 6, 6); Assert.Equal(6000, road.Concat(rest).Sum(Parcels.Area), 3); Assert.Single(road);
    }
    [Fact]
    public void Reports_and_landxml()
    {
        var p = ParcelEnt.Of(Of(L(0, 0, 50, 0), new ArcEnt(new(50, 10), 10, 1.5 * Math.PI, Math.PI), L(50, 20, 0, 20), L(0, 20, 0, 0))[0]) with { Number = 7, Name = "Plot 7", Note = "corner" }; var (e, k, a) = Parcels.MapCheck(p); Assert.InRange(e.Len(), 0, .003); Assert.True(k > 40000); Assert.InRange(a - p.Area(), -.1, .1); Assert.Equal(4, Parcels.Inverse(p).Count); Assert.Equal("7", Parcels.List(new[] { p })[0][0]);
        var pr = new Project(); pr.Entities.Add(p); var x = LandXml.Write(pr, null, Array.Empty<(string, Pt3[], int[])>()); var (r, n) = LandXml.ReadParcels(x); Assert.Empty(n); Assert.Equal(p.Area(), r[0].Area(), 4); Assert.Equal(("Plot 7", 7, "corner"), (r[0].Name, r[0].Number, r[0].Note)); var j = Project.FromJson(pr.ToJson()); Assert.Equal(p.Area(), ((ParcelEnt)j.Entities[0]).Area(), 9);
        Assert.Equal(7, Parcels.Unique(new[] { ParcelEnt.Of(Big()), ParcelEnt.Of(Big(100)) }).Count);
    }
    [Fact]
    public void Layout_keeps_scale_and_survives_saving()
    {
        var l = Sheets.New("Plan", 420, 297, new(500000, 3000000, 500150, 3000080), new("Co", "Road", "", "D-01")); var v = l.Views[0]; Assert.Equal(500, v.Scale); var w = v.ToWorld(new(100, 90)); Assert.Equal(new Pt(100, 90).X, v.ToPaper(w).X, 6); Assert.Equal(50, v.ToWorld(new(200, 90)).Dist(w), 6); var t = v with { Twist = .7 }; Assert.Equal(90, t.ToPaper(t.ToWorld(new(100, 90))).Y, 6);
        var f = Sheets.Frame(l, 1, 3); Assert.Contains(f, e => e is TextEnt { Text: "1:500" }); Assert.Contains(f, e => e is TextEnt { Text: "1 of 3 / 0" }); Assert.All(f, e => Assert.True(new Box(0, 0, 420, 297).Has(e.Bounds()))); var p = new Project(); p.Layouts.Add(l with { Notes = new Entity[] { new TextEnt(new(5, 5), 3, 0, "n") } }); p.Gradings.Add(new("G", "Pad", GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface) })); var q = Project.FromJson(p.ToJson()); Assert.Equal(v.Center, q.Layouts[0].Views[0].Center); Assert.Equal(GradeTo.Surface, q.Gradings[0].Steps[0].To); Assert.Single(q.Layouts[0].Notes);
        p = new(); for (int i = 0; i < 3; i++) p.Entities.Add(new PolyEnt(new Vtx[] { new(0, i, 0), new(9, i, 0) }) { Name = "A" }); p.NameCopies(); Assert.Equal(new[] { "A", "A 2", "A 3" }, p.Entities.Select(e => ((PolyEnt)e).Name));
    }
}
