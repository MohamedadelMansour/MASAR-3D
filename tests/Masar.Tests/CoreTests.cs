using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class TinTests
{
    static double Area(Surface s) => s.Stats().Area2D;
    static double Hull(IEnumerable<Pt> ps)
    {
        var p = ps.OrderBy(a => a.X).ThenBy(a => a.Y).ToList(); var h = new List<Pt>();
        foreach (var pass in new[] { p, Enumerable.Reverse(p).ToList() })
        { int b = h.Count; foreach (var q in pass) { while (h.Count >= b + 2 && (h[^1] - h[^2]).Cross(q - h[^2]) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); } h.RemoveAt(h.Count - 1); }
        return Geo.Area(h);
    }
    static void CheckDelaunay(Surface s)
    {
        for (int i = 0; i < s.T.Length; i += 3)
        {
            Pt a = s.V[s.T[i]].P(), b = s.V[s.T[i + 1]].P(), c = s.V[s.T[i + 2]].P(); Assert.True((b - a).Cross(c - a) > 0);
            var arc = ArcEnt.Through(a, b, c); if (arc == null || arc.R > 1e5) continue;
            Assert.DoesNotContain(s.V, v => v.P().Dist(arc.C.P()) < arc.R - 1e-3);
        }
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void Random_points_are_delaunay_and_fill_the_hull(int seed)
    {
        var r = new Random(seed); var p = Enumerable.Range(0, 600).Select(_ => new Pt3(330000 + r.NextDouble() * 900, 3325000 + r.NextDouble() * 500, r.NextDouble() * 10)).ToList();
        var s = Surface.Build(p, new List<IReadOnlyList<Pt3>>()); CheckDelaunay(s);
        Assert.Equal(Hull(p.Select(q => q.P())), Area(s), 0);
    }

    [Fact]
    public void Regular_grid_with_cocircular_and_collinear_points()
    {
        var p = from i in Enumerable.Range(0, 40) from j in Enumerable.Range(0, 40) select new Pt3(i * 10, j * 10, i);
        var s = Surface.Build(p, new List<IReadOnlyList<Pt3>>()); Assert.Equal(39 * 39 * 2, s.T.Length / 3); Assert.Equal(390 * 390, Area(s), 6);
        Assert.Equal(12.34, s.ElevationAt(new(123.4, 77.7))!.Value, 9);
    }

    [Theory, InlineData(11), InlineData(12), InlineData(13), InlineData(14)]
    public void Breaklines_become_edges(int seed)
    {
        var r = new Random(seed); var p = Enumerable.Range(0, 800).Select(_ => new Pt3(r.NextDouble() * 1000, r.NextDouble() * 1000, 0)).ToList();
        var lines = Enumerable.Range(0, 12).Select(_ => (IReadOnlyList<Pt3>)Enumerable.Range(0, 4).Select(_ => new Pt3(r.NextDouble() * 1000, r.NextDouble() * 1000, 5)).ToList()).ToList();
        var s = Surface.Build(p, lines); Assert.DoesNotContain(s.Warnings, w => w.Contains("could not") || w.Contains("skipped"));
        Assert.Equal(Hull(s.V.Select(v => v.P())), Area(s), 0);
        // the whole breakline must be ridge at elevation 5
        foreach (var l in lines) for (int i = 0; i + 1 < l.Count; i++) for (int k = 0; k <= 50; k++)
                    Assert.Equal(5, s.ElevationAt(l[i].P() + (l[i + 1].P() - l[i].P()) * (k / 50.0))!.Value, 2);
    }

    [Fact]
    public void Plane_volume_section_contours()
    {
        var p = from i in Enumerable.Range(0, 11) from j in Enumerable.Range(0, 11) select new Pt3(i * 10 + (j % 2) * (i is > 0 and < 10 ? 3 : 0), j * 10, 0.0);
        var s = Surface.Build(p.Select(q => q with { Z = q.X / 10 }), new List<IReadOnlyList<Pt3>>());
        var (c, f) = s.VolumeToLevel(4); Assert.Equal(6 * 60 / 2 * 100, c, 6); Assert.Equal(4 * 40 / 2 * 100, f, 6);
        var g = s.Section(new(-10, 33), new(110, 57)); Assert.All(g, q => { double X(double d) => -10 + d * 120 / new Pt(120, 24).Len(); Assert.Equal(X(q.X0) / 10, q.Z0, 6); Assert.Equal(X(q.X1) / 10, q.Z1, 6); });
        for (int i = 1; i < g.Count; i++) Assert.Equal(g[i - 1].X1, g[i].X0, 6);
        var k = s.Contours(1).Single(q => q.Z == 5); Assert.Equal(100, k.Path[0].Dist(k.Path[^1]), 6); Assert.All(k.Path, q => Assert.Equal(50, q.X, 6));
    }

    [Fact]
    public void Peak_contours_are_closed_and_max_edge_peels()
    {
        var p = (from i in Enumerable.Range(-10, 21) from j in Enumerable.Range(-10, 21) select new Pt3(i, j, 20 - Math.Sqrt(i * i + j * j))).ToList();
        var s = Surface.Build(p, new List<IReadOnlyList<Pt3>>()); Assert.True(s.Contours(3).Single(c => c.Z == 15).Closed);
        p.Add(new(100, 0, 0)); Assert.Equal(400, Area(Surface.Build(p, new List<IReadOnlyList<Pt3>>(), null, 5)), 6);
    }

    [Fact]
    public void Bad_input_is_rejected()
    {
        var none = new List<IReadOnlyList<Pt3>>();
        Assert.Throws<InvalidDataException>(() => Surface.Build(new Pt3[] { new(0, 0, 0), new(1, 1, 0), new(2, 2, 0) }, none));
        Assert.Throws<InvalidDataException>(() => Surface.Build(new Pt3[] { new(0, 0, 0), new(0, 0, 1), new(2, 2, 0) }, none));
    }
}

public class RoadTests
{
    [Fact]
    public void Circular_curve_matches_hand_calculation()
    {
        // 90° left, R=100: T=100, L=157.0796
        var a = new Alignment(new Pi[] { new(0, 0), new(300, 0, 100), new(300, 300) }, 1000); Assert.Empty(a.Errors);
        Assert.Equal(1000 + 200 + 50 * Math.PI + 200, a.End, 6); var (p, _, _) = a.At(1200 + 25 * Math.PI);
        Assert.Equal(200 + 100 * Math.Sin(Math.PI / 4), p.X, 6); Assert.Equal(100 - 100 * Math.Cos(Math.PI / 4), p.Y, 6);
        Assert.True(a.At(a.End).P.Dist(new(300, 300)) < 1e-6);
    }

    [Theory, InlineData(1), InlineData(-1)]
    public void Spiral_curve_closes_and_is_continuous(int side)
    {
        // independent clothoid series: R=300, Ls=60, deflection 40°
        double R = 300, L = 60, D = 40 * Math.PI / 180, th = L / (2 * R);
        double x = L * (1 - th * th / 10 + Math.Pow(th, 4) / 216), y = L * (th / 3 - Math.Pow(th, 3) / 42), T = (R + y - R * (1 - Math.Cos(th))) * Math.Tan(D / 2) + x - R * Math.Sin(th);
        var end = new Pt(500, 0) + Pt.Polar(side * D, 500); var a = new Alignment(new Pi[] { new(0, 0), new(500, 0, R, L), new(end.X, end.Y) }, 0);
        Assert.Equal(5, a.Elems.Count); Assert.Equal(500 - T, a.Elems[0].L, 5); Assert.Equal(R * (D - 2 * th), a.Elems[2].L, 6);
        for (int i = 1; i < 5; i++) { var e = a.Elems[i - 1]; Assert.True(e.At(e.L).Dist(a.Elems[i].P0) < 1e-6); Assert.Equal(0, Geo.Wrap(e.Heading(e.L) - a.Elems[i].H0), 9); }
        Assert.True(a.At(a.End).P.Dist(end) < 1e-5);
        for (double s = 5; s < a.End; s += 17) foreach (var o in new[] { -12.0, 9 }) { var (s2, o2) = a.Project(a.At(s, o)); Assert.Equal(s, s2, 5); Assert.Equal(o, o2, 5); }
    }

    [Fact]
    public void Oversized_curves_are_reported() => Assert.NotEmpty(new Alignment(new Pi[] { new(0, 0), new(50, 0, 500), new(50, 50) }, 0).Errors);

    [Fact]
    public void Vertical_curve_matches_hand_calculation()
    {
        // g1=+3%, g2=-2%, L=100 at 500, z=50: BVC 48.5, high point x=60 -> 49.4, K=20
        var p = new Profile(new Pvi[] { new(0, 35), new(500, 50, 100), new(1000, 40) }); var c = p.Curves.Single();
        Assert.Equal(20, c.K, 9); Assert.True(c.Crest); Assert.Equal(510, c.ExtremeS!.Value, 6); Assert.Equal(49.4, c.ExtremeZ!.Value, 6);
        Assert.Equal(49.375, p.ZAt(500)!.Value, 9); Assert.Equal(48.5, p.ZAt(450)!.Value, 9); Assert.Equal(49, p.ZAt(550)!.Value, 9); Assert.Null(p.ZAt(1001));
        Assert.False(new Profile(new Pvi[] { new(0, 0), new(50, 5, 80), new(90, 0, 80), new(200, 0) }).Valid);
    }

    static Surface Flat(double z = 0) => Surface.Build(new Pt3[] { new(-200, -200, z), new(1200, -200, z), new(1200, 200, z), new(-200, 200, z), new(400, 10, z) }, new List<IReadOnlyList<Pt3>>());
    static Road Straight(double z) => new Road("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, z), new(1000, z) }, Section = new Assembly { LaneWidth = 4, LaneSlope = 0, ShoulderWidth = 1, ShoulderSlope = 0, Pavement = 0, FillSlope = 2, CutSlope = 1, DitchDepth = 0 } };

    [Fact]
    public void Fill_and_cut_prisms_match_formula()
    {
        var f = Corridor.Build(Straight(3), Flat()); Assert.Empty(f.Warnings); Assert.Equal((10 + 2 * 3) * 3 * 1000, f.Fill, 4); Assert.Equal(0, f.Cut, 6);
        var c = Corridor.Build(Straight(-3), Flat()); Assert.Equal((10 + 3) * 3 * 1000, c.Cut, 4); Assert.Equal(0, c.Fill, 6);
        var r = Straight(-3); r = r with { Section = r.Section with { Pavement = 0.5 } }; Assert.Equal(39000 + 0.5 * 10 * 1000, Corridor.Build(r, Flat()).Cut, 4);
    }

    [Fact]
    public void Ditch_adds_expected_area()
    {
        var r = Straight(-3); r = r with { Section = r.Section with { DitchDepth = 1, DitchWidth = 1 } };
        // half section: 5x3 + foreslope 2x(3+4)/2 + bottom 1x4 + backslope 4x4/2
        Assert.Equal(2 * (15 + 7 + 4 + 8), Corridor.Build(r, Flat()).Sections[3].Cut, 6);
    }

    [Fact]
    public void Tapered_fill_mesh_volume_agrees_with_average_end_area()
    {
        var r = Straight(2) with { Pvis = new Pvi[] { new(0, 2), new(1000, 6) }, Interval = 5 }; var c = Corridor.Build(r, Flat());
        // integral of (10h + 2h²), h: 2->6 over 1000 m
        Assert.InRange(c.Fill / (250 * (5 * (36 - 4) + 2.0 / 3 * (216 - 8))), 0.9999, 1.0001);
        var (v, t) = c.Mesh(); Assert.InRange(new Surface(v, t).VolumeToLevel(0).Cut / c.Fill, 0.9995, 1.0005); Assert.Equal(0, new Surface(v, t).VolumeToLevel(0).Fill, 3);
        for (int i = 0; i < t.Length; i += 3) Assert.True((v[t[i + 1]].P() - v[t[i]].P()).Cross(v[t[i + 2]].P() - v[t[i]].P()) > -1e-9);
    }

    [Fact]
    public void Sections_off_the_surface_are_flagged_not_counted()
    {
        var r = Straight(3) with { Pis = new Pi[] { new(0, 0), new(1500, 0) }, Pvis = new Pvi[] { new(0, 3), new(1500, 3) } };
        var c = Corridor.Build(r, Flat()); Assert.Contains(c.Warnings, w => w.Contains("NOT included")); Assert.Equal(48.0 * 1200, c.Fill, 3);
    }

    [Fact]
    public void Aashto_limits() { Assert.Equal(394, DesignCheck.MinRadius(100), 0); Assert.Equal(52, DesignCheck.MinK(100, true)); Assert.Equal(18, DesignCheck.MinK(60, false)); }
}

public class IoTests
{
    static readonly Project P = Demo.Create();
    [Fact]
    public void Project_round_trip()
    {
        P.Entities.Clear(); P.Entities.AddRange(new Entity[] { new LineEnt(new(1, 2, 3), new(4, 5)), new PolyEnt(new Vtx[] { new(0, 0, 1), new(5, 5, 2) }, true, PolyRole.Breakline), new CircleEnt(new(1, 1), 5), new ArcEnt(new(0, 0), 2, 1, 2), new TextEnt(new(3, 3), 2, .5, "طريق") });
        var j = P.ToJson(); var q = Project.FromJson(j); Assert.Equal(j, q.ToJson()); Assert.Equal(P.Points.Count, q.Points.Count); Assert.Equal(P.Roads[0].Pis, q.Roads[0].Pis); Assert.IsType<ArcEnt>(q.Entities[3]);
    }
    [Fact]
    public void Points_parse_all_formats_and_report_bad_rows()
    {
        var (p, bad) = PointFile.Read("Point,N,E,Z,D\n1,100.5,200.25,10,GL a\n2,x,1,2\n3,101,201,11\n", "PNEZD"); Assert.Equal(2, p.Count); Assert.Single(bad); Assert.Equal(new SurveyPoint("1", 100.5, 200.25, 10, "GL a"), p[0]);
        Assert.Equal(200, PointFile.Read("200 100 5", "ENZD").Points[0].E); Assert.Equal(p, PointFile.Read(PointFile.Write(p), "PNEZD").Points);
    }
    [Fact]
    public void Landxml_surface_round_trip()
    {
        var s = P.BuildSurface(); var (pts, m, _) = LandXml.Read(LandXml.Write(P, s, new[] { ("FG", Corridor.Build(P.Roads[0], s).Mesh().V, Corridor.Build(P.Roads[0], s).Mesh().T) }));
        Assert.Equal(P.Points.Count, pts.Count); Assert.Equal(s.VolumeToLevel(60).Cut, new Surface(m!.V, m.T).VolumeToLevel(60).Cut, 1);
    }
    [Fact]
    public void Dxf_round_trip()
    {
        var w = new DxfWriter(); var a = new ArcEnt(new(10, 10), 5, 1, 2) { Layer = "طرق" }; w.Add(a); w.Add(new TextEnt(new(1, 1), 2, 0, "محور")); w.Add(new PolyEnt(new Vtx[] { new(0, 0, 5), new(1, 1, 6) }, true));
        var r = DxfReader.Read(w.Finish()); var b = Assert.IsType<ArcEnt>(r.Entities[0]); Assert.True(a.P0().Dist(b.P0()) < 1e-6 && a.P1().Dist(b.P1()) < 1e-6); Assert.Equal("محور", ((TextEnt)r.Entities[1]).Text); Assert.Equal(6, ((PolyEnt)r.Entities[2]).V[1].Z);
    }
    [Fact]
    public void Dxf_bulge_is_half_circle()
    {
        var r = DxfReader.Read("0\nSECTION\n2\nENTITIES\n0\nLWPOLYLINE\n8\n0\n90\n2\n70\n0\n10\n0\n20\n0\n42\n1\n10\n10\n20\n0\n0\nENDSEC\n0\nEOF\n");
        var v = ((PolyEnt)r.Entities[0]).V; Assert.All(v, q => Assert.Equal(5, q.P().Dist(new(5, 0)), 6)); Assert.True(v.Min(q => q.Y) < -4.9); // ccw from (0,0) to (10,0) passes below
    }
    [Fact]
    public void Demo_corridor_and_exports_work()
    {
        var s = P.BuildSurface(); var c = Corridor.Build(P.Roads[0], s); Assert.All(c.Sections, x => Assert.True(x.Ok)); Assert.True(c.Cut > 0 && c.Fill > 0);
        var d = Environment.GetEnvironmentVariable("MASAR_OUT"); var plan = Export.Plan(P, s, new[] { (P.Roads[0], (Corridor?)c) }, true); var sh = Export.Sheets(P.Roads[0], s, c);
        if (d != null) { File.WriteAllText(d + "/plan.dxf", plan); File.WriteAllText(d + "/sheets.dxf", sh); File.WriteAllText(d + "/p.xml", LandXml.Write(P, s, new[] { ("FG", c.Mesh().V, c.Mesh().T) })); }
    }
    [Fact]
    public void Entity_edits()
    {
        var sq = new PolyEnt(new Vtx[] { new(0, 0), new(10, 0), new(10, 10), new(0, 10) }, true); Assert.Equal(144, Geo.Area(((PolyEnt)sq.Offset(1, new(5, -3))!).V.Select(v => v.P()).ToList()), 6);
        Assert.Equal(64, Geo.Area(((PolyEnt)sq.Offset(1, new(5, 3))!).V.Select(v => v.P()).ToList()), 6);
        var a = new ArcEnt(new(0, 0), 5, 0, Math.PI / 2); var m = (ArcEnt)a.Apply(Xf.Mirror(new(0, 0), new(0, 1))); Assert.True(m.P0().Dist(new(0, 5)) < 1e-9 && m.P1().Dist(new(-5, 0)) < 1e-9);
        Assert.True(((ArcEnt)a.Apply(Xf.Rotate(new(0, 0), 1))).P0().Dist(Pt.Polar(1, 5)) < 1e-9);
    }
    [Fact]
    public void Trim_and_extend()
    {
        var l = new LineEnt(new(0, 0, 0), new(10, 0, 10)); Entity Wall(double x) => new LineEnt(new(x, -5), new(x, 5));
        var t = Modify.Trim(l, new(5, 0), new[] { Wall(3), Wall(7) })!; Assert.Equal(new LineEnt(new(0, 0, 0), new(3, 0, 3)), t[0]); Assert.Equal(7, ((LineEnt)t[1]).A.X, 9);
        Assert.Null(Modify.Trim(l, new(5, 0), new[] { Wall(20) })); Assert.Equal(20, ((LineEnt)Modify.Extend(l, new(9, 0), new[] { Wall(20), Wall(30), Wall(-4) })!).B.X, 6);
    }
    [Fact]
    public void Ground_around_road_plus_road_covers_the_site()
    {
        var s = P.BuildSurface(); var c = Corridor.Build(P.Roads[0], s); var g = c.GroundAround(s)!; var (v, t) = c.Mesh();
        Assert.InRange((g.Stats().Area2D + new Surface(v, t).Stats().Area2D) / s.Stats().Area2D, 0.999, 1.001);
    }
}
