using System.Buffers.Binary;
using System.Text;
using Masar.Core;
namespace Masar.Tests;

public class GisTests
{
    static byte[] Part(List<(string End, byte[] Data)> f, string end) => f.First(x => x.End == end).Data;
    static ShapeSet Back(ShapeSet s) { var f = Shapefile.Write(s); return Shapefile.Read(Part(f, ".shp"), Part(f, ".dbf"), "UTF-8"); }
    static readonly GisWay Plain = new(false, null, null, null, "GIS", 0), Special = new(true, null, null, null, "GIS", 1);

    [Theory] // against PROJ
    [InlineData(36, 30.05, 31.23, false, 329359.6087, 3325645.9050)]
    [InlineData(36, 24.09, 32.9, false, 489835.9751, 2664194.4698)]
    [InlineData(35, 31.2, 29.9, false, 776327.1466, 3455391.8348)]
    [InlineData(36, 30, 36.5, false, 837672.6467, 3323946.2201)]
    [InlineData(1, 60, -179.5, false, 360577.9115, 6654046.0238)]
    [InlineData(34, -33.9, 18.4, true, 259583.2217, 6245888.0454)]
    public void Degrees_become_utm(int zone, double lat, double lon, bool south, double e, double n) { var p = Utm.Forward(lat, lon, zone, south); Assert.Equal(e, p.X, 3); Assert.Equal(n, p.Y, 3); if (lon != 36.5) Assert.Equal(zone, Utm.Zone(lon)); }

    [Fact]
    public void Prj_names_unit_and_datum()
    {
        var g = GeoSystem.Read(Utm.Prj(36, false))!; Assert.False(g.Degrees); Assert.Equal(1, g.Metre); Assert.True(g.IsWgs84); Assert.Null(GeoSystem.Read("hello"));
        var o = GeoSystem.Read("GEOGCS[\"GCS_Egypt_1907\",DATUM[\"D_Egypt_1907\",SPHEROID[\"Helmert_1906\",6378200.0,298.3]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]]")!; Assert.True(o.Degrees); Assert.False(o.IsWgs84); Assert.Equal(6378200, o.A); Assert.Equal(298.3, o.InvF); Assert.Equal(1, o.Metre);
        var f = GeoSystem.Read("PROJCS[\"X\",GEOGCS[\"G\",DATUM[\"D_North_American_1983\",SPHEROID[\"GRS_1980\",6378137.0,298.257222101]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]],PROJECTION[\"Lambert\"],UNIT[\"US survey foot\",0.304800609601219]]")!; Assert.Equal(.304800609601219, f.Metre, 12);
    }
    [Fact]
    public void Survey_points_go_out_and_come_back_with_arabic_text()
    {
        var pts = new[] { new SurveyPoint("7", 3325645.905, 329359.609, 21.35, "غرفة تفتيش"), new SurveyPoint("A-8", 3325600, 329300, 0, "طريق") { On = "ROAD" } }; var s = Back(Gis.Points(pts)); Assert.Equal(ShapeKind.Points, s.Kind); Assert.Empty(s.Notes);
        var (p, _, _) = Gis.Objects(s, Special with { Level = "ELEV", Label = "DESCR", LayerField = "LAYER", Number = "POINT" }, 1); Assert.Equal(new[] { "7", "A-8" }, p.Select(q => q.Id)); Assert.Equal((329359.609, 3325645.905, 21.35, "غرفة تفتيش"), (p[0].E, p[0].N, p[0].Z, p[0].Desc)); Assert.False(p[0].NoZ); Assert.Equal("ROAD", p[1].On);
    }
    [Fact]
    public void Lines_keep_parts_levels_and_closing()
    {
        var a = new PolyEnt(new Vtx[] { new(0, 0, 1), new(10, 0, 2), new(10, 10, 3) }); var b = new PolyEnt(new Vtx[] { new(0, 0, 5), new(4, 0, 5), new(4, 4, 5) }, true); var s = Back(Gis.Lines(new Entity[] { a, b })); var e = Gis.Objects(s, Plain, 1).Entities.Cast<PolyEnt>().ToList();
        Assert.Equal(a.V, e[0].V); Assert.False(e[0].Closed); Assert.True(e[1].Closed); Assert.Equal(b.V, e[1].V); Assert.Equal("20", s.Shapes[0].Row[2]);
        var arc = Gis.Lines(new Entity[] { new ArcEnt(new(0, 0), 100, 0, Math.PI) }); Assert.All(arc.Shapes[0].Parts[0], v => Assert.Equal(100, v.P().Len(), 6)); Assert.True(arc.Shapes[0].Parts[0].Length > 50);
    }
    [Fact]
    public void Areas_become_parcels_and_holes_are_told()
    {
        Vtx[] R(double x, double y, double w) => new Vtx[] { new(x, y), new(x + w, y), new(x + w, y + w), new(x, y + w) }; var s = Back(new(ShapeKind.Areas, new[] { new GisField("NAME") }, new() { new(new[] { R(0, 0, 100), R(40, 40, 20) }, new[] { "Lot A" }), new(new[] { R(200, 0, 50) }, new[] { "Lot B" }) }, new()));
        Assert.True(Shapefile.Turn(s.Shapes[0].Parts[0]) < 0); Assert.True(Shapefile.Turn(s.Shapes[0].Parts[1]) > 0); var (_, e, n) = Gis.Objects(s, Special with { Label = "NAME" }, 5); var l = e.Cast<ParcelEnt>().ToList(); Assert.Equal(2, l.Count); Assert.Equal((5, "Lot A"), (l[0].Number, l[0].Name)); Assert.Equal(10000, l[0].Area(), 6); Assert.Contains(n, x => x.Contains("hole"));
        Assert.Equal(3, Gis.Objects(s, Plain, 1).Entities.Count); var lots = Back(Gis.Lots(l)); Assert.Equal("2500", lots.Shapes[1].Row[2]);
    }
    [Fact]
    public void Pipes_and_manholes_carry_their_levels()
    {
        var n = new PipeNetwork("N1", new[] { new NetStruct("MH1", StructKind.Manhole, 0, 0, 12), new NetStruct("MH2", StructKind.Manhole, 30, 40, 11.5) }, new[] { new NetPipe("P1", "MH1", "MH2", .3, 10, 9.5) }); var p = Back(Gis.Pipes(new[] { n })); Assert.Equal(new[] { "N1", "P1", "MH1", "MH2", "300", "10", "9.5", "50", "1", "Concrete" }, p.Shapes[0].Row); Assert.Equal(9.5, p.Shapes[0].Parts[0][1].Z);
        var s = Back(Gis.Structures(new[] { n })); Assert.Equal("9.5", s.Shapes[1].Row[4]); Assert.Equal(12, s.Shapes[0].Parts[0][0].Z);
    }
    [Fact]
    public void Old_arabic_code_page_and_damaged_files()
    {
        var f = Shapefile.Write(Gis.Points(new[] { new SurveyPoint("1", 1, 2, 3, "abcdef") })); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); var dbf = Part(f, ".dbf"); var shp = Part(f, ".shp"); int at = dbf.AsSpan().IndexOf("abcdef"u8); Encoding.GetEncoding(1256).GetBytes("شارع").CopyTo(dbf, at); dbf[at + 4] = dbf[at + 5] = 32; dbf[29] = 0x57; Assert.Equal("شارع", Shapefile.Read(shp, dbf, null).Shapes[0].Row[4]); Assert.Equal("شارع", Shapefile.Read(shp, dbf, "1256").Shapes[0].Row[4]);
        Assert.Throws<InvalidDataException>(() => Shapefile.Read(new byte[200], null, null)); Assert.Single(Shapefile.Read(shp, null, null).Notes); var l = Part(Shapefile.Write(Gis.Lines(new Entity[] { new LineEnt(new(0, 0), new(5, 5)) })), ".shp"); BinaryPrimitives.WriteInt32LittleEndian(l.AsSpan(108 + 40), 1 << 30); Assert.Throws<InvalidDataException>(() => Shapefile.Read(l, null, null)); var rnd = new Random(3); for (int i = 0; i < 3000; i++) { var x = (byte[])shp.Clone(); var y = (byte[])dbf.Clone(); for (int k = 0; k < 4; k++) { x[rnd.Next(24, x.Length)] = (byte)rnd.Next(256); y[rnd.Next(y.Length)] = (byte)rnd.Next(256); } try { Shapefile.Read(x, y, null); } catch (InvalidDataException) { } }
    }

    /// <summary>LAS 1.2, point format 2.</summary>
    static string Las(IEnumerable<(double X, double Y, double Z, byte C)> p, bool laz = false)
    {
        var l = p.ToList(); var h = new byte[227]; "LASF"u8.CopyTo(h); h[24] = 1; h[25] = 2; void U2(int i, int v) => BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(i), (ushort)v); void I(byte[] b, int i, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(i), v); void D(int i, double v) => BinaryPrimitives.WriteDoubleLittleEndian(h.AsSpan(i), v); U2(94, 227); I(h, 96, 227); h[104] = (byte)(laz ? 130 : 2); U2(105, 26); I(h, 107, l.Count); for (int i = 0; i < 3; i++) D(131 + 8 * i, .001); D(155, 300000); D(163, 3000000); var m = new MemoryStream(); m.Write(h);
        foreach (var q in l) { var r = new byte[26]; I(r, 0, (int)Math.Round((q.X - 300000) * 1000)); I(r, 4, (int)Math.Round((q.Y - 3000000) * 1000)); I(r, 8, (int)Math.Round(q.Z * 1000)); r[15] = q.C; r[21] = 200; r[23] = 100; m.Write(r); } var f = Path.GetTempFileName(); File.WriteAllBytes(f, m.ToArray()); return f;
    }
    static double G(double x, double y) => 50 + 2 * Math.Sin((x - 300000) / 30) + .05 * (y - 3000000);
    static List<(double, double, double, byte)> Site() { var r = new Random(5); var o = new List<(double, double, double, byte)>(); for (int i = 0; i < 60000; i++) { double x = 300000 + r.NextDouble() * 120, y = 3000000 + r.NextDouble() * 120, z = G(x, y); byte c = 2; if (x is > 300050 and < 300062 && y is > 3000040 and < 3000055) { z = 62; c = 6; } else if (i % 5000 == 7) { z -= 9; c = 7; } else if (i % 11 == 0 && Math.Sin(x) > .6) { z += 3; c = 5; } o.Add((x, y, z, c)); } return o; }
    static double Worst(CloudResult g) { var s = new Surface(g.Mesh.V, g.Mesh.T); double w = 0; for (int i = 5; i < 116; i += 5) for (int j = 5; j < 116; j += 5) if (!(i is > 47 and < 65 && j is > 37 and < 58)) { double x = 300000 + i, y = 3000000 + j; w = Math.Max(w, Math.Abs(s.ElevationAt(new(x, y))!.Value - G(x, y))); } return w; }

    [Fact]
    public void Ground_is_found_under_buildings_trees_and_false_echoes()
    {
        var site = Site(); var f = Las(site.Select(q => (q.Item1, q.Item2, q.Item3, (byte)0))); try
        {
            var c = new PointCloud(f); Assert.Equal(60000, c.Count); Assert.True(c.Colour); var g = c.Ground(new(CloudGround.Find, 1, 20, .3, .02, 50000)); Assert.InRange(Worst(g), 0, .1); Assert.True(g.Low > 5); Assert.True(g.Mesh.V.Length < g.Cells / 2, $"{g.Mesh.V.Length} of {g.Cells}"); Assert.InRange(g.Worst, 0, .0201);
            var s = new Surface(g.Mesh.V, g.Mesh.T); Assert.InRange(s.ElevationAt(new(300056, 3000047))!.Value - G(300056, 3000047), -.5, .5); var all = c.Ground(new(CloudGround.All, 1, 20, .3, .02, 50000)); Assert.True(new Surface(all.Mesh.V, all.Mesh.T).ElevationAt(new(300056, 3000047)) > 61);
            var (b, w, h, px) = c.FromAbove(1); Assert.Equal((w * h * 4, 120, 120), (b.Length, w, h)); int i = (60 * w + 60) * 4; Assert.Equal((200, 100, 0, 255), (b[i], b[i + 1], b[i + 2], b[i + 3]));
        }
        finally { File.Delete(f); }
    }
    [Fact]
    public void Classes_are_used_and_a_hole_without_ground_stays_open()
    {
        var f = Las(Site().Where(q => !(q.Item1 is > 300070 and < 300110 && q.Item2 is > 3000070 and < 3000110))); try { var c = new PointCloud(f); Assert.True(c.Classes[2] > 1000); var g = c.Ground(new(CloudGround.Classed, 1, 20, .3, .02, 50000)); var s = new Surface(g.Mesh.V, g.Mesh.T); Assert.Null(s.ElevationAt(new(300090, 3000090))); Assert.NotNull(s.ElevationAt(new(300056, 3000047))); Assert.InRange(g.Area, 12200, 13400); } finally { File.Delete(f); }
    }
    [Fact]
    public void Text_clouds_and_files_that_cannot_be_read()
    {
        var f = Path.GetTempFileName(); try
        {
            File.WriteAllText(f, "3\nX Y Z R G B\n1,2,3,10,20,30\n2 2 4 10 20 30\n1;3;5;10;20;30\n"); var c = new PointCloud(f); Assert.Equal((3L, 1), (c.Count, c.Skipped)); Assert.True(c.Colour); Assert.Equal(2, new PointCloud(f, true).Bounds.X0); File.WriteAllText(f, "ncols 3\nnrows 3\n"); Assert.Contains("DEM", Assert.Throws<InvalidDataException>(() => new PointCloud(f)).Message); File.WriteAllText(f, "a b c\n"); Assert.Throws<InvalidDataException>(() => new PointCloud(f));
        }
        finally { File.Delete(f); }
        var z = Las(Site().Take(10), true); try { Assert.Contains("LAZ", Assert.Throws<InvalidDataException>(() => new PointCloud(z)).Message); } finally { File.Delete(z); }
    }
}
