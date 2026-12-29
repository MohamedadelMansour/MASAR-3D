using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class ShapesTests
{
    static void Near(double a, double b, double t = 1e-6) => Assert.True(Math.Abs(a - b) <= t, $"{a} <> {b}");
    static readonly (Road, Corridor?)[] NoRoads = Array.Empty<(Road, Corridor?)>();
    static LineEnt L(double a, double b, double c, double d) => new(new(a, b), new(c, d));
    static PolyEnt P(bool closed, params double[] c) => new(Enumerable.Range(0, c.Length / 2).Select(i => new Vtx(c[2 * i], c[2 * i + 1])).ToArray(), closed);

    [Fact]
    public void Fillet_and_chamfer_of_lines()
    {
        var (gone, made) = Shapes.Join2(L(0, 0, 10, 0), new(2, 0), L(10, 0, 10, 10), new(10, 8), 2); Assert.Equal(2, gone.Length); Assert.Equal(3, made.Length); Near(((LineEnt)made[0]).B.X, 8); Near(((LineEnt)made[1]).A.Y, 2);
        var a = (ArcEnt)made[2]; Near(a.R, 2); Near(a.C.X, 8); Near(a.C.Y, 2); Near(a.Sweep, Math.PI / 2);
        // crossing lines keep the picked parts; short ones are extended
        made = Shapes.Join2(L(0, 0, 10, 0), new(9, 0), L(5, -5, 5, 5), new(5, 4), 0).Made; Assert.Equal(2, made.Length); Near(((LineEnt)made[0]).A.X, 5); Near(((LineEnt)made[1]).A.Y, 0);
        made = Shapes.Join2(L(0, 0, 4, 0), new(1, 0), L(10, 3, 10, 9), new(10, 8), 0).Made; Near(((LineEnt)made[0]).B.X, 10); Near(((LineEnt)made[1]).A.Y, 0);
        made = Shapes.Join2(L(0, 0, 10, 0), new(2, 0), L(10, 0, 10, 10), new(10, 8), null, 1, 3).Made; Near(((LineEnt)made[0]).B.X, 9); Near(((LineEnt)made[1]).A.Y, 3); Assert.Equal(3, made.Length);
        Assert.Throws<InvalidDataException>(() => Shapes.Join2(L(0, 0, 10, 0), new(2, 0), L(10, 0, 10, 10), new(10, 8), 50)); Assert.Throws<InvalidDataException>(() => Shapes.Join2(L(0, 0, 10, 0), new(2, 0), L(0, 5, 10, 5), new(2, 5), 1));
    }
    [Fact]
    public void Fillet_of_polylines()
    {
        var sq = P(true, 0, 0, 10, 0, 10, 10, 0, 10); var one = (PolyEnt)Shapes.Join2(sq, new(5, 0), sq, new(10, 5), 2).Made.Single(); Near(Geo.Area(one.Path(0).SkipLast(1).ToList()), 100 - (4 - Math.PI), .01); Assert.Equal(5, one.Corners().Count());
        var (all, done, left) = Shapes.Corners(sq, 2); Assert.Equal((4, 0), (done, left)); Near(all.Length(), 24 + 4 * Math.PI, .01); Assert.Equal(8, Shapes.Explode(all)!.Count); Assert.Equal(4, Shapes.Explode(all)!.OfType<ArcEnt>().Count(q => Math.Abs(q.R - 2) < 1e-4));
        Assert.Equal((0, 4), Shapes.Corners(sq, 20) is var z ? (z.Done, z.Left) : (-1, -1)); Assert.Equal(8, Shapes.Corners(sq, null, 1, 1).E.V.Length);
        var j = (PolyEnt)Shapes.Join2(P(false, 0, 5, 0, 0, 10, 0), new(5, 0), L(10, 0, 10, 10), new(10, 8), 2).Made.Single(); Near(j.Length(), 5 + 8 + 8 + Math.PI, .01); Near(j.V[^1].Y, 10);
    }
    [Fact]
    public void Stretch_moves_only_what_is_inside()
    {
        var w = Area.Rect(new(8, -1), new(12, 11)); var s = (PolyEnt)Shapes.Stretch(P(true, 0, 0, 10, 0, 10, 10, 0, 10), w, new(5, 0))!; Near(s.V[1].X, 15); Near(s.V[0].X, 0); Near(((LineEnt)Shapes.Stretch(L(0, 5, 10, 5), w, new(5, 0))!).B.X, 15); Assert.Null(Shapes.Stretch(L(0, 5, 5, 5), w, new(5, 0)));
        Near(((LineEnt)Shapes.Stretch(L(9, 5, 10, 5), w, new(5, 0))!).A.X, 14); Assert.Null(Shapes.Stretch(new CircleEnt(new(5, 5), 4), w, new(5, 0))); var d = (DimEnt)Shapes.Stretch(new DimEnt(DimKind.Linear, new(0, 0), new(10, 0), new(5, -3), .5), w, new(5, 0))!; Near(d.Value(), 15);
    }
    [Fact]
    public void Trim_of_closed_curves()
    {
        var x = new Entity[] { L(0, -9, 0, 9) }; var c = (ArcEnt)Modify.Trim(new CircleEnt(new(0, 0), 5), new(5, 0), x)!.Single(); Near(c.Sweep, Math.PI); Near(c.Mid().X, -5); Assert.Null(Modify.Trim(new CircleEnt(new(20, 0), 5), new(25, 0), x));
        var a = Modify.Trim(new ArcEnt(new(0, 0), 5, 0, Math.PI), new(4, 3), x)!.Cast<ArcEnt>().Single(); Near(a.P0().Y, 5); Near(a.P1().X, -5); var p = (PolyEnt)Modify.Trim(P(true, -5, -5, 5, -5, 5, 5, -5, 5), new(5, 0), x)!.Single(); Near(p.Length(), 20); Assert.All(p.V, v => Assert.True(v.X < 1e-9));
        p = (PolyEnt)Modify.Trim(P(true, -5, -5, 5, -5, 5, 5, -5, 5), new(-5, 0), x)!.Single(); Near(p.Length(), 20); Assert.All(p.V, v => Assert.True(v.X > -1e-9));
    }
    [Fact]
    public void Break_and_join()
    {
        var r = Shapes.Break(L(0, 0, 10, 0), new(6, 0), new(4, 0)); Assert.Equal(2, r.Count); Near(((LineEnt)r[0]).B.X, 4); Near(((LineEnt)r[1]).A.X, 6); Assert.Equal(2, Shapes.Break(L(0, 0, 10, 0), new(5, 0), new(5, 0)).Count);
        var a = (ArcEnt)Shapes.Break(new CircleEnt(new(0, 0), 5), new(5, 0), new(0, 5)).Single(); Near(a.Sweep, 1.5 * Math.PI); Near(a.P0().Y, 5);
        var sq = P(true, 0, 0, 10, 0, 10, 10, 0, 10); var c = Shapes.Break(sq, new(4, 0), new(6, 0)).Single(); Near(((PolyEnt)c).Length(), 38); var c2 = Shapes.Break(sq, new(0, 5), new(5, 0)).Single(); Near(((PolyEnt)c2).Length(), 30); Near(((PolyEnt)Shapes.Break(sq, new(5, 0), new(5, 0)).Single()).Length(), 40);
        var (gone, made) = Shapes.Join(new Entity[] { L(0, 0, 10, 0), L(10, 10, 10, 0), L(10, 10, 0, 10), L(0, 0, 0, 10), L(50, 50, 60, 60) }); Assert.Equal(4, gone.Count); var p = (PolyEnt)made.Single(); Assert.True(p.Closed); Assert.Equal(4, p.V.Length);
        Assert.Equal(new[] { 0.0, 20 }, Shapes.Join(new Entity[] { L(0, 0, 8, 0), L(20, 0, 12, 0) }).Made.OfType<LineEnt>().SelectMany(l => new[] { l.A.X, l.B.X }));
        var arc = new ArcEnt(new(0, 0), 5, 0, Math.PI); var m = (PolyEnt)Shapes.Join(new Entity[] { L(5, -4, 5, 0), arc }).Made.Single(); Near(m.Length(), 4 + 5 * Math.PI, .01); var x = Shapes.Explode(m)!; Assert.Equal(2, x.Count); Near(x.OfType<ArcEnt>().Single().R, 5, 1e-4);
    }
    [Fact]
    public void Overkill_never_loses_geometry()
    {
        var e = new Entity[] { L(0, 0, 10, 0), L(10, 0, 0, 0), L(5, 0, 20, 0), L(20, 0, 25, 0), L(30, 0, 35, 0), L(0, 0, 10, 0) with { Layer = "X" }, L(3, 3, 3, 3), new CircleEnt(new(0, 0), 1), new CircleEnt(new(0, 0), 1), P(true, 0, 0, 1, 0, 1, 1), P(true, 1, 1, 0, 0, 1, 0), P(true, 1, 1, 1, 0, 0, 0) };
        var r = Shapes.Overkill(e); Assert.Equal((4, 1, 2), (r.Same, r.Empty, r.Merged)); var l = (LineEnt)r.Made.Single(); Near(Math.Abs(l.B.X - l.A.X), 25); Assert.DoesNotContain(e[4], r.Gone); Assert.DoesNotContain(e[5], r.Gone);
        Assert.Empty(Shapes.Overkill(new Entity[] { new LineEnt(new(0, 0, 1), new(1, 0, 1)), new LineEnt(new(0, 0, 2), new(1, 0, 2)) }).Gone);
    }
    [Fact]
    public void Area_around_a_point()
    {
        var s = new[] { (new Pt(-2, 0), new Pt(12, 0)), (new Pt(10, -2), new Pt(10, 12)), (new Pt(12, 10), new Pt(-2, 10)), (new Pt(0, 12), new Pt(0, -2)), (new Pt(5, -1), new Pt(5, 11)), (new Pt(2, 3), new Pt(3, 3)) };
        Near(Geo.Area(Shapes.Around(s, new(1, 1))!), 50, 1e-3); Near(Geo.Area(Shapes.Around(s, new(7, 5))!), 50, 1e-3); Near(Geo.Area(Shapes.Around(s.Where((_, i) => i != 4), new(4, 7))!), 100, 1e-3); Assert.Null(Shapes.Around(s.Skip(1), new(7, 5))); Assert.Null(Shapes.Around(s, new(50, 50)));
        // an island to the right of the point is not taken for the outline
        var isl = Area.Rect(new(6, 4), new(8, 6)); var t = s.Where((_, i) => i != 4).Concat(isl.Zip(isl.Skip(1).Append(isl[0]))); Near(Geo.Area(Shapes.Around(t, new(3, 5))!), 100, 1e-3); Assert.Single(Shapes.Islands(Area.Rect(new(0, 0), new(10, 10)), new Entity[] { new PolyEnt(isl.Select(q => Vtx.Of(q)).ToArray(), true), P(true, 0, 0, 10, 0, 10, 10, 0, 10) }));
    }
    [Fact]
    public void Dimensions_measure()
    {
        Near(new DimEnt(DimKind.Aligned, new(0, 0), new(3, 4), new(0, 4), .3).Value(), 5); Near(new DimEnt(DimKind.Linear, new(0, 0), new(3, 4), new(0, 6), .3).Value(), 3); Near(new DimEnt(DimKind.Linear, new(0, 0), new(3, 4), new(6, 0), .3) { Dir = Math.PI / 2 }.Value(), 4);
        var d = new DimEnt(DimKind.Angular, new(5, 0), new(0, 5), new(2, 2), .3) { C = new(0, 0), Dec = 1 }; Assert.Equal("90.0°", d.Label()); Assert.Equal("270.0°", (d with { At = new(-2, -2) }).Label()); Assert.Equal("Ø10.00", new DimEnt(DimKind.Diameter, new(0, 0), new(5, 0), new(8, 0), .3) { Dec = 2 }.Label());
        Near(((DimEnt)new DimEnt(DimKind.Aligned, new(0, 0), new(3, 4), new(0, 4), .3).Apply(Xf.ScaleBy(new(0, 0), 2))).Value(), 10);
    }
    static Project Full()
    {
        const double X = 635971, Y = 2719422; var p = new Project(); p.Layers.Add(new("W", "#12AB34")); p.Layers.Add(new("ref|W", "#12AB34"));
        p.Blocks.Add(new("نخلة", new Entity[] { new CircleEnt(new(0, 0), 1), new LineEnt(new(0, 0), new(2, 0)) { Layer = "W" } })); p.Blocks.Add(new("Outer", new Entity[] { new InsertEnt("نخلة", new(10, 0)), new LineEnt(new(0, 0), new(10, 0)) }));
        p.Entities.AddRange(new Entity[] { new InsertEnt("Outer", new(X, Y), 2, Math.PI / 2, true) { Layer = "W" }, new MTextEnt(new(X, Y + 50), 1, 0, "سطر أول\nline {2} 90°"), new SplineEnt(new Vtx[] { new(X, Y), new(X + 10, Y + 5), new(X + 20, Y) }), new DimEnt(DimKind.Linear, new(X, Y), new(X + 10, Y), new(X, Y - 5), 1) }); p.Link(); return p;
    }
    [Fact]
    public void Blocks_place_nest_and_save()
    {
        var p = Full(); var i = (InsertEnt)p.Entities[0]; var c = i.Flat().OfType<CircleEnt>().Single(); Near(c.R, 2); Near(c.C.X, 635971); Near(c.C.Y, 2719422 + 20); Assert.Equal("W", c.Layer);
        var m = (InsertEnt)i.Apply(Xf.Mirror(new(635971, 0), new(635971, 1))); Assert.False(m.Flip); var before = i.Flat().OfType<LineEnt>().First().B; var after = m.Flat().OfType<LineEnt>().First().B; Near(after.X, 2 * 635971 - before.X, 1e-5); Near(after.Y, before.Y, 1e-5);
        var q = Project.FromJson(p.ToJson()); Assert.Contains("\"Version\": 3", p.ToJson().Replace("\"Version\":3", "\"Version\": 3")); Near(((InsertEnt)q.Entities[0]).Flat().OfType<CircleEnt>().Single().C.Y, c.C.Y); Assert.Equal(p.Entities[1], q.Entities[1]); Assert.Equal(p.Entities[3], q.Entities[3]); Assert.Contains("\"Version\": 2", new Project { Entities = { L(0, 0, 1, 1) } }.ToJson().Replace("\"Version\":2", "\"Version\": 2"));
        Assert.Equal(2, p.UsedBlocks(p.Entities).Count); p.Blocks[0] = p.Blocks[0] with { Items = new Entity[] { new InsertEnt("Outer", new(0, 0)) } }; Assert.Throws<InvalidDataException>(p.Link);
    }
    [Fact]
    public void New_objects_survive_dwg_and_dxf()
    {
        var p = Full(); var r = DwgFile.Open(DwgSave.Plan(p, null, NoRoads, false)).Read(); Assert.Empty(r.Skipped); var c = ((InsertEnt)p.Entities[0]).Flat().OfType<CircleEnt>().Single(); var k = r.Entities.OfType<CircleEnt>().Single(); Near(k.R, 2); Near(k.C.X, c.C.X, 1e-5); Near(k.C.Y, c.C.Y, 1e-5); Assert.Equal("W", k.Layer);
        Assert.Contains(r.Entities.OfType<TextEnt>(), t => t.Text == "line {2} 90°"); Assert.Contains(r.Entities.OfType<TextEnt>(), t => t.Text == "سطر أول"); Assert.Contains(r.Entities.OfType<TextEnt>(), t => t.Text == "10.000");
        var want = p.Entities[2].Path(.001); var got = r.Entities.OfType<PolyEnt>().Where(e => e.V.Length > 10).MaxBy(e => e.V.Length)!; foreach (var v in got.V) Assert.True(p.Entities[2].DistTo(v.P()) < .01); Near(got.Length(), want.Zip(want.Skip(1)).Sum(q => q.First.Dist(q.Second)), .02);
        p.Entities.Add(L(0, 0, 1, 1) with { Layer = "ref|W" }); Assert.Empty(DwgFile.Open(DwgSave.Plan(p, null, NoRoads, false)).Read().Skipped);
        Assert.NotEmpty(DxfReader.Read(Export.Plan(p, null, NoRoads, false)).Entities.OfType<CircleEnt>());
    }
    [Fact]
    public void Spline_goes_through_its_points()
    {
        var v = new Vtx[] { new(0, 0), new(10, 5), new(20, 0), new(30, 9) }; var s = new SplineEnt(v); foreach (var q in v) Near(s.DistTo(q.P()), 0); var b = s.Beziers(); for (int i = 1; i < b.Count; i++) { Pt u = b[i - 1][3] - b[i - 1][2], w = b[i][1] - b[i][0]; Near(u.Cross(w) / (u.Len() * w.Len()), 0); }
        var ring = new SplineEnt(Enumerable.Range(0, 8).Select(i => Vtx.Of(Pt.Polar(i * Math.PI / 4, 10))).ToArray(), true); foreach (var q in ring.Path(.001)) Near(q.Len(), 10, .03);
    }
}
