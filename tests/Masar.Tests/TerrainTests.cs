using Masar.Core;
namespace Masar.Tests;

public class TerrainTests
{
    static void Near(double a, double b, double t = 1e-6) => Assert.InRange(a, b - t, b + t);
    static Surface Grid(int n, double step, Func<double, double, double> z, double x0 = 0, double y0 = 0) { var p = new List<Pt3>(); for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++) p.Add(new(x0 + i * step, y0 + j * step, z(x0 + i * step, y0 + j * step))); return Surface.Build(p, Array.Empty<IReadOnlyList<Pt3>>(), null, 0); }
    static double Plan(Surface s) => Enumerable.Range(0, s.T.Length / 3).Sum(i => Math.Abs((s.V[s.T[3 * i + 1]].P() - s.V[s.T[3 * i]].P()).Cross(s.V[s.T[3 * i + 2]].P() - s.V[s.T[3 * i]].P())) / 2);
    static Surface S(MeshData m) => new(m.V, m.T);
    static Pt[] Box(double a, double b, double c, double d) => new Pt[] { new(a, b), new(c, b), new(c, d), new(a, d) };
    static Project Proj(int n = 4, double z = 10) { var p = new Project { SurfaceOn = true }; int k = 0; for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++) p.Points.Add(new((++k).ToString(), j * 10, i * 10, z)); return p; }

    [Fact]
    public void Volume_between_surfaces_is_exact()
    {
        var flat = Grid(4, 10, (_, _) => 10); var v = Terrain.Between(flat, Grid(5, 8, (_, _) => 12)); Near(v.Fill, 3200, 1e-3); Near(v.Cut, 0); Near(v.Area, 1600, 1e-3);
        var t = Terrain.Between(flat, Grid(5, 8, (x, _) => 10 + (x - 20) / 10)); Near(t.Fill, 800, 1e-3); Near(t.Cut, 800, 1e-3); // wedge: 20*2/2*40
        var part = Terrain.Between(flat, Grid(4, 10, (_, _) => 11, 20, 20)); Near(part.Area, 400, 1e-3); Near(part.Fill, 400, 1e-3);
        var b = Terrain.Between(flat, Grid(5, 8, (_, _) => 12), Box(5, 5, 15, 25)); Near(b.Area, 200, 1e-3); Near(b.Fill, 400, 1e-3);
        Near(S(t.Diff).ElevationAt(new(33, 7))!.Value, 1.3, 1e-6); Near(Plan(S(t.Diff)), 1600, 1e-2); Assert.Throws<InvalidDataException>(() => Terrain.Between(flat, Grid(2, 5, (_, _) => 1, 500, 500)));
        var o = Terrain.Between(Grid(4, 10, (_, _) => 10, 640000, 3320000), Grid(5, 8, (_, _) => 12, 640000, 3320000)); Near(o.Fill, 3200, .01);
    }
    [Fact]
    public void Rough_surfaces_agree_with_sampling()
    {
        var a = Grid(12, 5, (x, y) => 3 * Math.Sin(x / 9) + 2 * Math.Cos(y / 7)); var b = Grid(9, 60 / 9.0, (x, y) => 2 * Math.Cos(x / 11 + y / 13)); var v = Terrain.Between(a, b); double c = 0, f = 0; const int n = 600; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { var p = new Pt((i + .5) * 60 / n, (j + .5) * 60 / n); var d = b.ElevationAt(p)!.Value - a.ElevationAt(p)!.Value; if (d > 0) f += d * .01; else c -= d * .01; }
        Near(v.Area, 3600, 1e-3); Near(v.Cut, c, c * .001); Near(v.Fill, f, f * .001);
    }
    [Fact]
    public void Crop_follows_the_outline_and_keeps_levels()
    {
        var s = Grid(4, 10, (x, y) => x + 2 * y); var tri = new Pt[] { new(3, 4), new(33, 7), new(15, 36) }; var area = Geo.Area(tri); var c = S(Terrain.Crop(s, tri, true)); Near(Plan(c), area, 1e-3); Near(c.ElevationAt(new(17, 15))!.Value, 47); Assert.Null(c.ElevationAt(new(5, 30)));
        var o = S(Terrain.Crop(s, tri, false)); Near(Plan(o), 1600 - area, 1e-3); Assert.Null(o.ElevationAt(new(17, 15))); Near(o.ElevationAt(new(5, 30))!.Value, 65); Assert.Throws<InvalidDataException>(() => Terrain.Crop(s, new Pt[] { new(0, 0), new(10, 10), new(10, 0), new(0, 10) }, true)); Assert.Throws<InvalidDataException>(() => Terrain.Crop(s, Box(100, 100, 110, 110), true));
    }
    [Fact]
    public void Paste_replaces_only_its_own_area()
    {
        var a = Grid(6, 10, (_, _) => 10); var p = S(Terrain.Paste(new(a.V, a.T), Terrain.Crop(Grid(6, 10, (_, _) => 15), Box(13, 13, 37, 37), true))); Near(Plan(p), 3600, 1e-2); Near(p.ElevationAt(new(25, 25))!.Value, 15); Near(p.ElevationAt(new(14, 30))!.Value, 15); Near(p.ElevationAt(new(55, 5))!.Value, 10); Near(p.ElevationAt(new(5, 55))!.Value, 10);
        var same = S(Terrain.Paste(new(a.V, a.T), new(Grid(2, 10, (_, _) => 12, 20, 20).V, Grid(2, 10, (_, _) => 12, 20, 20).T))); Near(Plan(same), 3600, 1e-2); Near(same.ElevationAt(new(30, 30))!.Value, 12); Near(same.ElevationAt(new(5, 5))!.Value, 10);
    }
    [Fact]
    public void Triangle_edits()
    {
        MeshData m = new(new Pt3[] { new(0, 0, 0), new(10, 0, 0), new(10, 10, 10), new(0, 10, 0) }, new[] { 0, 1, 2, 0, 2, 3 }); Near(S(m).ElevationAt(new(5, 5))!.Value, 5);
        SurfaceEdit E(EditKind k, Pt3 p, Pt3 q = default) => new(k, p, q); var (w, l) = Terrain.Edit(m, new[] { E(EditKind.SwapLine, new(0, 0, 0), new(10, 10, 0)) }); Assert.Equal(0, l); Near(S(w).ElevationAt(new(5, 5))!.Value, 0); Near(Plan(S(w)), 100);
        var (d, _) = Terrain.Edit(m, new[] { E(EditKind.DeleteLine, new(0, 0, 0), new(10, 0, 0)) }); Near(Plan(S(d)), 50); var (r, _) = Terrain.Edit(m, new[] { E(EditKind.Raise, default, new(0, 0, 2.5)) }); Near(S(r).ElevationAt(new(5, 5))!.Value, 7.5);
        var (i, _) = Terrain.Edit(m, new[] { E(EditKind.AddPoint, new(5, 5, 20)), E(EditKind.AddPoint, new(2, 5, 3)) }); Near(Plan(S(i)), 100); Near(S(i).ElevationAt(new(5, 5))!.Value, 20); Near(S(i).ElevationAt(new(2, 5))!.Value, 3);
        var (x, lost) = Terrain.Edit(new(S(i).V, S(i).T), new[] { E(EditKind.DeletePoint, new(5, 5, 0)), E(EditKind.DeletePoint, new(2, 5, 0)), E(EditKind.DeletePoint, new(77, 5, 0)) }); Assert.Equal(1, lost); Near(Plan(S(x)), 100); Assert.Equal(2, x.T.Length / 3);
        var (n, _) = Terrain.Edit(m, new[] { E(EditKind.MovePoint, new(10, 10, 0), new(10, 10, 4)) }); Near(S(n).ElevationAt(new(5, 5))!.Value, 2); Assert.Throws<InvalidDataException>(() => Terrain.Edit(m, new[] { E(EditKind.DeleteLine, new(0, 0, 0), new(10, 10, 0)) }));
    }
    [Fact]
    public void Random_inserts_and_deletes_keep_the_area()
    {
        var r = new Random(5); var g = Grid(5, 10, (x, y) => x * y / 50); var ed = new List<SurfaceEdit>(); var at = Enumerable.Range(0, 60).Select(_ => new Pt3(1 + 48 * r.NextDouble(), 1 + 48 * r.NextDouble(), 5)).ToList(); ed.AddRange(at.Select(p => new SurfaceEdit(EditKind.AddPoint, p))); ed.AddRange(at.OrderBy(_ => r.Next()).Take(50).Select(p => new SurfaceEdit(EditKind.DeletePoint, p)));
        var (m, lost) = Terrain.Edit(new(g.V, g.T), ed); Assert.Equal(0, lost); Near(Plan(S(m)), 2500, 1e-6); Assert.Equal(46, m.V.Length);
    }
    [Fact]
    public void Project_edits_holes_and_layers()
    {
        var p = Proj(); p.Edits.Add(new(EditKind.MovePoint, new(20, 20, 10), new(20, 20, 14))); p.Edits.Add(new(EditKind.Raise, default, new(0, 0, 1))); p.Edits.Add(new(EditKind.AddPoint, new(5, 5, 30))); p.Edits.Add(new(EditKind.DeletePoint, new(0, 0, 0))); p.Edits.Add(new(EditKind.DeletePoint, new(3, 3, 0)));
        var s = p.BuildSurface(); Near(s.ElevationAt(new(20, 20))!.Value, 15); Near(s.ElevationAt(new(5, 5))!.Value, 30); Near(s.ElevationAt(new(40, 40))!.Value, 11); Assert.Equal(1, s.Lost); Assert.Single(s.Warnings, w => w.Contains("manual edit")); Assert.DoesNotContain(s.V, v => v.X == 0 && v.Y == 0);
        p.Entities.Add(new PolyEnt(Box(22, 22, 28, 28).Select(v => Vtx.Of(v)).ToArray(), true) { Role = PolyRole.Hole, Layer = "H" }); Assert.Null(p.BuildSurface().ElevationAt(new(25, 25))); p.SurfaceLines = "X*"; Near(p.BuildSurface().ElevationAt(new(25, 35))!.Value, 11, 1); Assert.NotNull(p.BuildSurface().ElevationAt(new(25, 25)));
        var q = Project.FromJson(p.ToJson()); Assert.Equal(5, q.Edits.Count); Assert.Equal(new Pt3(20, 20, 14), q.Edits[0].Q); Assert.Equal(PolyRole.Hole, ((PolyEnt)q.Entities[0]).Role); Assert.Contains("\"Version\":4", p.ToJson().Replace(" ", "")); Assert.Contains("\"Version\":2", Proj().ToJson().Replace(" ", "")); var snap = p.Snapshot(); p.Edits.Clear(); Assert.Equal(5, snap.Edits.Count);
    }
    [Fact]
    public void Water_runs_downhill()
    {
        var (path, end) = Terrain.WaterDrop(Grid(4, 10, (x, y) => 100 - x - .3 * y), new(3, 5)); Assert.Equal("edge of the surface", end); Near(path[^1].X, 40, 1e-6); Near(path[^1].Y, 5 + 37 * .3, 1e-6);
        var (b, low) = Terrain.WaterDrop(Grid(8, 5, (x, y) => (x - 20) * (x - 20) + (y - 20) * (y - 20)), new(3, 9)); Assert.Equal("low point", low); Near(b[^1].Z, 0, 1e-9); Assert.True(b.Zip(b.Skip(1)).All(z => z.Second.Z <= z.First.Z + 1e-9));
        var (c, _) = Terrain.WaterDrop(Grid(8, 5, (x, y) => Math.Abs(x - 20) - y * .1), new(3, 9)); Near(c[^1].X, 20, 1e-6); Near(c[^1].Y, 40, 1e-6); var rough = Grid(20, 5, (x, y) => 5 * Math.Sin(x / 8) * Math.Cos(y / 9) + y / 20); var r = new Random(1);
        for (int i = 0; i < 200; i++) { var (w, e) = Terrain.WaterDrop(rough, new(100 * r.NextDouble(), 100 * r.NextDouble())); Assert.NotEqual("too many steps", e); Assert.True(w.Zip(w.Skip(1)).All(z => z.Second.Z <= z.First.Z + 1e-6)); }
    }
    [Fact]
    public void Dem_grid()
    {
        var (m, k) = Terrain.Dem("ncols 3\nnrows 2\nxllcorner 100\nyllcorner 200\ncellsize 10\nNODATA_value -9999\n1 2 3\n4 5 -9999\n"); Assert.Equal(1, k); var s = S(m); Near(s.ElevationAt(new(105, 215))!.Value, 1); Near(s.ElevationAt(new(115, 205))!.Value, 5); Assert.Equal(3, m.T.Length / 3); Assert.Throws<InvalidDataException>(() => Terrain.Dem("P,N,E\n1,2,3"));
    }
    [Fact]
    public void Crossing_breaklines()
    {
        PolyEnt L(double a, double b, double c, double d, double z) => new(new[] { new Vtx(a, b, z), new Vtx(c, d, z) }); Assert.Single(Terrain.Crossings(new[] { L(0, 0, 10, 10, 1), L(0, 10, 10, 0, 2), L(0, 5, 10, 5.001, 1) }), x => x.P.Dist(new(5, 5)) < .1 && x.Z2 != x.Z1 && Math.Abs(x.P.Y - 5) < 1e-9); Assert.Empty(Terrain.Crossings(new[] { L(0, 0, 10, 10, 1), L(0, 10, 10, 0, 1) }));
    }

    [Fact]
    public void Directions()
    {
        void A(string s, double az) { var a = Survey.Direction(s)!.Value; Near(Geo.Wrap(a - (Math.PI / 2 - az * Math.PI / 180)), 0, 1e-9); } A("45", 45); A("45-30-36", 45.51); A("45°30'36\"", 45.51); A("N45-30E", 45.5); A("S45E", 135); A("S 10-15 W", 190.25); A("N30W", 330); A("359.5", 359.5);
        foreach (var bad in new[] { "", "N45", "45E", "N100E", "45-70", "400", "abc" }) Assert.Null(Survey.Direction(bad));
    }
    [Fact]
    public void Resection()
    {
        Pt st = new(640123.4, 3320456.7); var k = new Pt[] { new(640000, 3320600), new(640300, 3320650), new(640350, 3320300), new(639990, 3320310) }; double R(Pt p) => Math.Atan2((p - st).X, (p - st).Y) - 1.234;
        foreach (var n in new[] { 3, 4 }) { var (p, e) = Survey.Resect(k.Take(n).Select(x => (x, R(x))).ToList()); Assert.True(p.Dist(st) < 1e-4, $"{p.Dist(st)}"); Assert.True(e < 1e-7); }
        var c = Enumerable.Range(0, 3).Select(i => st + Pt.Polar(i, 100) - Pt.Polar(5, 100)).ToList(); Assert.Throws<InvalidDataException>(() => Survey.Resect(c.Select(x => (x, R(x))).ToList())); Assert.Throws<InvalidDataException>(() => Survey.Resect(k.Take(2).Select(x => (x, R(x))).ToList()));
    }
    [Fact]
    public void Interpolation_and_circles()
    {
        Vtx a = new(0, 0, 10), b = new(100, 0, 20); var v = Survey.On(a, b, new[] { 25.0 }, 3).Single(); Near(v.X, 25); Near(v.Y, -3); Near(v.Z!.Value, 12.5); Assert.Equal(new[] { 10.0, 12.5, 15, 17.5, 20 }, Survey.ByLevel(a, b, 2.5).Select(x => x.Z!.Value)); Near(Survey.ByLevel(a, b, 4).First().X, 20);
        var h = Survey.HighLow(new(0, 0, 10), 2, new(100, 0, 10), 2); Near(h.X, 50); Near(h.Z!.Value, 11); var g = Survey.HighLow(new(0, 0, 10), -2, new(100, 0, 11), -3); Near(g.Z!.Value, 10 - .02 * g.X); Near(g.Z.Value, 11 - .03 * (100 - g.X)); Assert.Throws<InvalidDataException>(() => Survey.HighLow(a, 1, b, -1));
        var c = Survey.DistDist(new(0, 0), 5, new(8, 0), 5); Assert.Equal(2, c.Count); Assert.Contains(c, p => p.Dist(new(4, 3)) < 1e-9); Assert.Single(Survey.DistDist(new(0, 0), 5, new(10, 0), 5)); Assert.Empty(Survey.DistDist(new(0, 0), 4, new(10, 0), 5));
    }
    [Fact]
    public void Keys_formats_and_station_files()
    {
        var p = new Project(); p.Points.Add(new("1", 0, 0, 0, "TREE 5M")); p.Points.Add(new("2", 0, 0, 0, "BM1")); p.Points.Add(new("3", 0, 0, 0, "X")); p.DescKeys.Add(new("TREE*", "V-TREE", "#00FF00")); p.DescKeys.Add(new("BM?", "V-BM")); Assert.Equal(2, Survey.ApplyKeys(p, _ => true)); Assert.Equal("V-TREE", p.Points[0].Layer()); Assert.Equal("0", p.Points[2].Layer()); Assert.Contains(p.Layers, l => l.Name == "V-BM"); Assert.Equal(0, Survey.ApplyKeys(p, _ => true)); Assert.Equal(2, Project.FromJson(p.ToJson()).DescKeys.Count);
        var (r, bad) = PointFile.Read("7,ignored,TREE,100.5,200.5,3.25\n8,x,BM,1,2,\n", "PXDENZ"); Assert.Empty(bad); Assert.Equal(100.5, r[0].E); Assert.Equal(200.5, r[0].N); Assert.Equal("TREE", r[0].Desc); Assert.Equal(3.25, r[0].Z); Assert.True(r[1].NoZ); Assert.Throws<InvalidDataException>(() => PointFile.Read("1", "PZD")); Assert.Throws<InvalidDataException>(() => PointFile.Read("1", "PNNE"));
        var (n, _) = PointFile.Read("5 10 20 30 MAN HOLE\n", "PNEZD"); Assert.Equal("MAN HOLE", n[0].Desc);
        var (s, b) = Survey.StationFile("Station,Offset,Elev,Desc\n0+120.5,-3.5,12.25,EDGE\n150,4\n0+130,+2.5,,NOZ\nxx,1\n"); Assert.Equal(3, s.Count); Near(s[0].S, 120.5); Near(s[0].Off, -3.5); Assert.Equal("EDGE", s[0].Desc); Near(s[1].S, 150); Near(s[1].Off, 4); Assert.Null(s[1].Z); Near(s[2].Off, 2.5); Assert.Null(s[2].Z); Assert.Equal("NOZ", s[2].Desc); Assert.Single(b);
    }
    [Fact]
    public void Damaged_edit_mesh_is_refused()
    {
        var p = Proj(); p.Edits.Add(new(EditKind.Paste, default) { Mesh = new(new Pt3[] { new(0, 0, 0) }, new[] { 0, 1, 2 }), Name = "x" }); Assert.Throws<InvalidDataException>(() => Project.FromJson(p.ToJson()));
    }
    [Fact]
    public void Stations_on_objects_and_alignments()
    {
        var t = new Track(new PolyEnt(new Vtx[] { new(0, 0, 0), new(10, 0, 10), new(10, 10, 20) })); Near(t.Length, 20); var a = t.At(5, 2); Near(a.X, 5); Near(a.Y, -2); Near(a.Z!.Value, 5); var b = t.At(15, 2); Near(b.X, 12); Near(b.Y, 5); Assert.Throws<InvalidDataException>(() => t.At(21));
        var c = new Track(new CircleEnt(new(0, 0), 10)); Assert.Equal(4, c.Divide(4).Count()); Near(c.At(0, 3).X, 13); Assert.Equal(5, t.Divide(4).Count()); Assert.Equal(new[] { 0.0, 7, 14, 20 }, t.Measure(0, 20, 7, false)); Assert.Equal(new[] { 3.0, 5, 10, 12 }, t.Measure(3, 12, 5, true));
        var al = new Track(new Alignment(new Pi[] { new(0, 0), new(100, 0) }, 1000)); var p = al.At(1030, 4); Near(p.X, 30); Near(p.Y, -4); Near(al.End, 1100);
    }
    [Fact]
    public void Point_changes_keep_numbers_unique_and_groups_right()
    {
        var p = Proj(1); p.Groups.Add(new("G", new[] { "1", "2" })); Survey.Change(p, new[] { (0, p.Points[0] with { Id = "2" }), (1, p.Points[1] with { Id = "1", Desc = "x" }) }); Assert.Equal(new[] { "1", "2" }, p.Groups[0].Ids.OrderBy(x => x)); Assert.Equal("x", p.Points[1].Desc);
        Survey.Change(p, new[] { (0, p.Points[0] with { Id = "77" }) }); Assert.Contains("77", p.Groups[0].Ids); Assert.DoesNotContain("2", p.Groups[0].Ids); Assert.Throws<InvalidDataException>(() => Survey.Change(p, new[] { (0, p.Points[0] with { Id = "3" }) })); Assert.Throws<InvalidDataException>(() => Survey.Change(p, new[] { (0, p.Points[0] with { Id = "" }) })); Assert.Equal("77", p.Points[0].Id);
    }
    [Fact]
    public void Bands_cover_the_surface_once()
    {
        var s = Grid(4, 10, (x, _) => x / 2); var a = new double[4]; foreach (var (p, b) in Terrain.Bands(s, new double[] { 0, 5, 10, 15, 20 }, false)) a[b] += Geo.Area(p); foreach (var x in a) Near(x, 400, 1e-6); Assert.All(Terrain.Bands(s, new double[] { 0, 25, 60 }, true), x => Assert.Equal(1, x.Band)); var f = Terrain.Bands(Grid(2, 10, (_, _) => 5), new double[] { 5, 5.5, 6 }, false); Near(f.Sum(x => Geo.Area(x.Poly)), 400);
    }
    [Fact]
    public void Switching_between_surfaces_loses_nothing()
    {
        var p = Proj(); p.Edits.Add(new(EditKind.Raise, default, new(0, 0, 1))); var g = p.BuildSurface(); p.StoreSurface(g); p.StartSurface("Lines", new(Project.NoPoints, 0, null, Array.Empty<SurfaceEdit>(), "L")); Assert.Throws<InvalidDataException>(() => p.BuildSurface()); p.Entities.Add(new PolyEnt(new Vtx[] { new(0, 0, 1), new(10, 0, 1), new(10, 10, 1) }) { Role = PolyRole.Breakline, Layer = "L" }); var l = p.BuildSurface(); Near(l.ElevationAt(new(8, 2))!.Value, 1);
        p = Project.FromJson(p.ToJson()); p.UseSurface(p.Surfaces.Single(), p.BuildSurface()); Assert.Null(p.SurfaceGroup); Near(p.BuildSurface().ElevationAt(new(5, 35))!.Value, 11); var o = p.Surfaces.Single(); Assert.Equal("Lines", o.Name); Assert.Equal("Ground", p.SurfaceName); Assert.Single(p.Edits);
        p.Surfaces.Add(new("Fixed", new(l.V, l.T))); p.UseSurface(p.Surfaces[^1], p.BuildSurface()); Near(p.BuildSurface().ElevationAt(new(8, 2))!.Value, 1); Assert.Equal(new[] { "Ground", "Lines" }, p.Surfaces.Select(s => s.Name).OrderBy(x => x));
    }
}
