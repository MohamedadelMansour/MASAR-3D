using System.IO.Compression;
using Masar.Core;
using Xunit;
using static Masar.Core.SiteTools;
namespace Masar.Tests;

public class SiteToolsTests
{
    const double E0 = 330000, N0 = 3325000;
    static Vtx V(double x, double y, double? z = null) => new(E0 + x, N0 + y, z);
    static PolyEnt Sq(double x, double y, double s, double? z = null) => new(new[] { V(x, y, z), V(x + s, y, z), V(x + s, y + s, z), V(x, y + s, z) }, true);
    static SurveyPoint P(string id, double x, double y, double z = 0) => new(id, N0 + y, E0 + x, z);
    static void Near(double a, double b, double t = 1e-6) => Assert.InRange(a - b, -t, t);

    [Fact]
    public void Intersections_are_exact_on_arcs_and_merged()
    {
        var c = new CircleEnt(V(0, 0), 10); var l = new LineEnt(V(-20, 6), V(20, 6)); var r = Curves.Intersections(new Entity[] { c, l }); Assert.Equal(2, r.Count); Near(r[0].X, E0 - 8); Near(r[1].X, E0 + 8); Near(r[1].Y, N0 + 6);
        Assert.Single(Curves.Intersections(new Entity[] { c, new LineEnt(V(-5, 10), V(5, 10)) })); // tangent
        Assert.Equal(2, Curves.Intersections(new Entity[] { c, new CircleEnt(V(12, 0), 10) }).Count);
        Assert.Single(Curves.Intersections(new Entity[] { new LineEnt(V(-1, 0), V(1, 0)), new LineEnt(V(0, -1), V(0, 1)), new LineEnt(V(-1, -1), V(1, 1)) })); // three through one point
        Assert.Single(Curves.Intersections(new Entity[] { new LineEnt(V(0, 0), V(5, 0)), new LineEnt(V(5, 0), V(9, 0)) }));
        Assert.Empty(Curves.Intersections(new Entity[] { new ArcEnt(V(0, 0), 10, 0, Math.PI / 2), new LineEnt(V(-20, -6), V(20, -6)) }));
        Assert.Empty(Curves.Intersections(new Entity[] { Sq(0, 0, 5) }));
        Near(Curves.Intersections(new Entity[] { new LineEnt(V(0, 0, 10), V(10, 0, 20)), new LineEnt(V(5, -5), V(5, 5)) })[0].Z!.Value, 15); Assert.Null(Curves.Intersections(new Entity[] { new LineEnt(V(0, 0, 10), V(10, 0, 20)), new LineEnt(V(5, -5, 1), V(5, 5, 1)) })[0].Z);
    }
    [Fact]
    public void Intersections_match_brute_force()
    {
        var r = new Random(3); var e = Enumerable.Range(0, 300).Select(_ => { double x = r.NextDouble() * 100, y = r.NextDouble() * 100; return (Entity)new LineEnt(V(x, y), V(x + r.NextDouble() * 20 - 10, y + r.NextDouble() * 20 - 10)); }).ToList(); int n = 0;
        for (int i = 0; i < 300; i++) for (int j = i + 1; j < 300; j++) { var a = (LineEnt)e[i]; var b = (LineEnt)e[j]; if (Geo.Intersect(a.A.P(), a.B.P(), b.A.P(), b.B.P()) != null) n++; }
        Assert.Equal(n, Curves.Intersections(e).Count); Assert.True(n > 50);
    }
    [Fact]
    public void Points_along_a_closed_polyline()
    {
        var q = Sq(0, 0, 10, 5); Assert.Equal(4, Curves.Merge(Curves.Along(q, true, 0), 1e-3).Count); var i = Curves.Merge(Curves.Along(q, false, 3), 1e-3); Assert.Equal(14, i.Count); Near(i[4].X, E0 + 10); Near(i[4].Y, N0 + 2); Assert.All(i, v => Assert.Equal(5, v.Z));
        Assert.Equal(16, Curves.Merge(Curves.Along(q, true, 3), 1e-3).Count); var a = Curves.Along(new ArcEnt(V(0, 0), 10, 0, Math.PI), false, 5 * Math.PI); Assert.Equal(3, a.Count); Near(a[1].X, E0); Near(a[1].Y, N0 + 10);
    }
    [Fact]
    public void Tool_points_never_enter_the_surface()
    {
        var p = new Project { SurfaceOn = true }; p.Points.AddRange(new[] { P("1", 0, 0, 10), P("2", 20, 0, 10), P("3", 0, 20, 10), P("4", 20, 20, 10) }); var m = AddPoints(p, new[] { V(10, 10), V(5, 5, 0) }, "T", "#FFFFFF", "X"); Assert.Equal(new[] { "5", "6" }, m.Select(q => q.Id)); Assert.True(m[0].NoZ);
        Near(p.BuildSurface().ElevationAt(new(E0 + 10, N0 + 10))!.Value, 10); var b = Project.FromJson(p.ToJson()); Assert.Equal(p.Points, b.Points); Assert.Equal(2, b.Points.Count(q => q.Ground()) - 2);
    }
    [Fact]
    public void Old_project_files_still_load()
    {
        var p = Project.FromJson("{\"Version\":1,\"Points\":[{\"Id\":\"7\",\"N\":1,\"E\":2,\"Z\":3,\"Desc\":\"a\"}],\"Layers\":[{\"Name\":\"0\"}],\"Entities\":[{\"$type\":\"line\",\"A\":{\"X\":0,\"Y\":0},\"B\":{\"X\":1,\"Y\":1}}],\"Roads\":[]}");
        Assert.Equal("0", p.Points[0].Layer()); Assert.True(p.Points[0].Ground()); Assert.Empty(p.Groups); Assert.Contains("\"Version\":2", p.ToJson());
    }
    [Fact]
    public void Renumber_skips_used_numbers_and_updates_groups()
    {
        var p = new Project(); foreach (var i in new[] { "30", "4", "10", "2", "A1" }) p.Points.Add(P(i, 0, p.Points.Count)); p.Groups.Add(new("G", new[] { "30", "2", "4" }));
        var sel = p.Points.Where(q => q.Id != "2").ToList(); var r = Renumber(p, sel, 1); Assert.Equal((4, "1", "5", true), r); Assert.Equal(new[] { "4", "1", "3", "2", "5" }, p.Points.Select(q => q.Id)); Assert.Equal(new[] { "4", "2", "1" }, p.Groups[0].Ids);
    }
    [Fact]
    public void Column_shift_and_rotation()
    {
        var p = new Project(); var d = Sq(0, 0, 0.6); p.Entities.Add(d); p.Entities.Add(new TextEnt(V(.2, .2), .1, 0, "C7")); var c = new Pt(E0 + .3, N0 + .3); double t = .01;
        var ab = d.V.Select((v, i) => ((i + 1).ToString(), Xf.Move(new(.012, -.02)).Do(Xf.Rotate(c, t).Do(v.P())), (double?)null)).Reverse().ToList(); var r = ColumnOffset(p, new[] { d }, ab, .3, .025, .1); var x = Assert.Single(r);
        Assert.Equal("C7", x.Name); Near(x.DE, -.012); Near(x.DN, .02); Near(x.Rot, t); Assert.Equal(4, x.Used); Assert.Equal(new[] { "1", "2", "3", "4" }, x.Corners.Select(q => q.AbNo)); Assert.True(x.Max > .02);
        int n = p.Entities.Count; ColumnOffset(p, new[] { d }, ab, .3, .025, .1); Assert.Equal(n, p.Entities.Count); // old results replaced
        var s = ColumnSheets(r, .025, true); Assert.Equal(2, s.Length); Assert.Equal("NO AS BUILT", ColumnSheets(ColumnOffset(p, new[] { d }, ab.Take(3).ToList(), .3, .025, .1), .025, false)[0].Cells.Values.Last(v => v.V is string z && z.StartsWith("NO")).V);
    }
    [Fact]
    public void Round_column_centre_comes_from_a_circle_fit()
    {
        var p = new Project(); var d = new CircleEnt(V(5, 5), .5); var c = new Pt(E0 + 5.02, N0 + 4.99); var ab = new[] { .1, 1.7, 2.9 }.Select((a, i) => ($"{i + 1}", c + Pt.Polar(a, .5), (double?)null)).ToList(); var x = ColumnOffset(p, new[] { d }, ab, .3, .025, .1)[0]; Near(x.DE, -.02); Near(x.DN, .01); Assert.Equal(3, x.Corners.Count); Assert.Equal("COL 1", x.Name);
    }
    [Fact]
    public void Column_names_come_from_the_grid()
    {
        var p = new Project(); void G(Vtx a, Vtx b, string s) { p.Entities.Add(new LineEnt(a, b) { Layer = "S-GRID" }); p.Entities.Add(new TextEnt(new(a.X - 1, a.Y - 1), .5, 0, s) { Layer = "S-Grid-Text" }); }
        G(V(0, -10), V(0, 50), "C1"); G(V(8, -10), V(8, 50), "C2"); G(V(-10, 0), V(50, 0), "CA"); G(V(-10, 8), V(50, 8), "CB"); var cols = new[] { Sq(-.3, -.3, .6), Sq(7.7, 7.7, .6), Sq(7.7, 3.7, .6) }; p.Entities.AddRange(cols);
        Assert.Equal(new[] { "C1/CA", "C2/(CA-CB)", "C2/CB" }, ColumnOffset(p, cols, new(), .3, .025, .1).Select(c => c.Name).OrderBy(s => s, StringComparer.Ordinal));
    }
    [Fact]
    public void Corner_comparison_reuses_points_and_finds_missing()
    {
        var p = new Project(); var th = Sq(0, 0, 1, 4); var ab = Sq(.03, 0, 1, 4.01); p.Entities.AddRange(new[] { th, ab }); (List<Entity>, List<SurveyPoint>) S(Entity e) => (new() { e }, new());
        var (r, a, b) = Compare(p, S(th), S(ab), .3, .025, 2, .1); Assert.Equal((4, 4), (a, b)); Assert.Equal(8, p.Points.Count); var pr = PairsOf(r); Assert.Equal(4, pr.Count); Assert.All(pr, q => { Near(q.DE, -.03); Near(q.DZ!.Value, -.01); }); Assert.Equal("1", r[0].Rows[0].Th.Id);
        (_, a, b) = Compare(p, S(th), S(ab), .3, .025, 2, .1); Assert.Equal((0, 0), (a, b)); Assert.Equal(8, p.Points.Count);
        var loose = new[] { P("20", 11, 11), P("21", 10, 10), P("22", 11, 10), P("23", 10, 11) }.ToList(); p.Points.AddRange(loose); var bl = new[] { P("40", 10, 10.01) }.ToList(); p.Points.AddRange(bl); var (q2, _, _) = Compare(p, (new(), loose), (new(), bl), .3, .025, 2, .1);
        Assert.Equal(new[] { "21", "22", "20", "23" }, Assert.Single(q2).Rows.Select(x => x.Th.Id)); Assert.Equal(1, q2[0].Rows.Count(x => x.Ab != null)); Assert.Null(PairsOf(q2)[0].DZ);
    }
    [Fact]
    public void Level_check_is_design_minus_actual()
    {
        var p = new Project(); var r = LevelCheck(p, new[] { P("1", 0, 0, 9.98), P("2", 1, 0, 10.005), P("3", 99, 0, 10), P("4", 2, 0) with { NoZ = true } }, q => q.X > E0 + 50 ? null : 10, .01, .1);
        Assert.Equal((1, 1, 1), (r.Over, r.Outside, r.NoLevel)); Near(r.Largest, .02); Near(r.Mean, .0075); Assert.Contains(p.Entities.OfType<TextEnt>(), t => t.Text == "+0.020" && t.Color == Red); Assert.Contains(p.Entities.OfType<TextEnt>(), t => t.Text == "-0.005" && t.Color == Green);
        Assert.Equal(1, LabelPairs(p, r.Pairs, "Level", .01, .1)); Assert.Equal(2, p.Entities.Count(e => e.Layer == "MATCH-LABELS"));
    }
    [Fact]
    public void Net_area_with_hole_and_island()
    {
        var r = NetArea(new Entity[] { Sq(0, 0, 10), Sq(2, 2, 6), Sq(4, 4, 2), Sq(20, 0, 3), new LineEnt(V(0, 0), V(1, 1)) }, .5, false); Near(r.Area, 100 - 36 + 4 + 9); Assert.Equal((4, 2, false), (r.Used, r.Inside, r.Crossing)); Assert.True(NetArea(new Entity[] { Sq(0, 0, 10), Sq(5, 5, 10) }, .5, false).Crossing);
        Near(r.Hatch.Lines().Sum(l => l.A.Dist(l.B)) * .5, r.Area, 2); Near(r.Hatch.Quads().Sum(q => Geo.Area(q)), r.Area); Assert.False(r.Hatch.Inside(new(E0 + 3, N0 + 3))); Assert.True(r.Hatch.Inside(new(E0 + 5, N0 + 5)));
    }
    [Fact]
    public void Offsets_by_side_and_refuses_collapse()
    {
        var q = Sq(0, 0, 10, 3); var o = (PolyEnt)Assert.Single(Offset(q, 1, "Out", default)); Near(Geo.Area(o.V.Select(v => v.P()).ToList()), 144); Assert.Equal(3, o.V[0].Z); Near(Geo.Area(((PolyEnt)Offset(q, 1, "In", default)[0]).V.Select(v => v.P()).ToList()), 64);
        Assert.Empty(Offset(q, 6, "In", default)); Assert.Empty(Offset(new LineEnt(V(0, 0), V(5, 0)), 1, "Out", default)); Assert.Equal(2, Offset(new LineEnt(V(0, 0), V(5, 0)), 1, "Both", default).Count); Assert.Empty(Offset(new CircleEnt(V(0, 0), 1), 2, "In", default)); Near(((CircleEnt)Offset(new CircleEnt(V(0, 0), 1), 2, "Out", default)[0]).R, 3);
        var l = (LineEnt)Offset(new LineEnt(V(5, 0), V(0, 0)), 1, "Pick", new(E0 + 90, N0 + 40))[0]; Near(l.A.Y, N0 + 1); var a = Offset(new ArcEnt(V(0, 0), 10, 0, 2), 1, "Both", default).Cast<ArcEnt>().Select(x => x.R).OrderBy(x => x).ToArray(); Near(a[0], 9); Near(a[1], 11);
        var u = new PolyEnt(new[] { V(0, 0), V(10, 0), V(10, 10), V(6, 10), V(6, 4), V(4, 4), V(4, 10), V(0, 10) }, true); Assert.Empty(Offset(u, 2.5, "In", default)); Assert.Single(Offset(u, 1, "In", default));
    }
    [Fact]
    public void Projection_keeps_link_side_and_uses_each_point_once()
    {
        var p = new Project(); var s = new[] { P("1", 2, .1, 7), P("2", 8, -.2, 7), P("3", 5, .3, 7), P("4", 30, 0, 7) }; p.Points.AddRange(s); var l = new LineEnt(V(0, 0, 5), V(10, 0, 5)); var m = ProjectOnto(p, new Entity[] { l }, s, 2, 1); Assert.Equal(new[] { "1", "2" }, m.Select(x => x.Src!.Id)); Near(m[0].Src!.Offset, .1); Near(m[1].Src!.Offset, -.2); Near(m[0].N, N0); Assert.Equal(5, m[0].Z);
        var (sh, over, g) = ProjectionSheet(p, m, .15); Assert.Equal((1, 0), (over, g)); Assert.Equal("L", sh.Cells[(2, 14)].V); Assert.Equal("R", sh.Cells[(3, 14)].V); Assert.Equal(2.0, sh.Cells[(2, 12)].V);
        Assert.Equal(2, ProjectOnto(p, new Entity[] { l, new LineEnt(V(0, 1), V(10, 1)) }, s.Take(2).ToList(), 2, 5).Count);
    }
    [Theory, InlineData(LabelMode.Align), InlineData(LabelMode.Keep), InlineData(LabelMode.Angle), InlineData(LabelMode.Line)]
    public void Labels_do_not_overlap(LabelMode mode)
    {
        const double h = .25; var pts = new List<SurveyPoint>(); int n = 1; void A(double x, double y) => pts.Add(P((n++).ToString(), x, y, 12.34)); for (int i = 0; i < 20; i++) A(i * 1.5, i * .4); for (int i = 0; i < 12; i++) A(40 + i * 3, 0); for (int k = 0; k < 5; k++) foreach (var (x, y) in new[] { (0, 0), (.6, 0), (.6, .6), (0, .6) }) A(k * 8 + x, 30 + y); A(100, 100);
        var line = new LineEnt(V(0, 0), V(30, 8)); var r = Labels.Arrange(pts, Enumerable.Range(0, pts.Count).ToList(), h, mode, .3, line); Assert.Equal(0, r.Touching); var done = pts.Select((q, i) => q with { Label = r.Pos[i] }).ToList(); var b = done.Select(q => Labels.Box(q, h, Labels.Width)).ToList();
        for (int i = 0; i < b.Count; i++) { for (int j = i + 1; j < b.Count; j++) Assert.False(b[i].Hits(b[j]), $"{i} {j}"); foreach (var q in pts) Assert.False(Geo.Inside(q.P(), b[i].Corners())); }
        if (mode == LabelMode.Align) { Near(done[25].Label!.Angle, 0); Assert.Equal(1, done.Skip(20).Take(12).Select(q => Math.Round(q.Label!.Dy, 6)).Distinct().Count()); Near(done[3].Label!.Angle, Math.Atan2(.4, 1.5)); }
        if (mode == LabelMode.Keep) Assert.Equal(new LabelPos(.6 * h, .6 * h, 0), r.Pos[pts.Count - 1]);
    }
    [Fact]
    public void Soft_vertices_are_not_corners()
    {
        const string d = "0\nSECTION\n2\nENTITIES\n0\nLWPOLYLINE\n8\nA\n62\n1\n70\n1\n10\n0\n20\n0\n10\n10\n20\n0\n42\n1\n10\n10\n20\n10\n10\n0\n20\n10\n0\nPOINT\n8\nSURV\n10\n1\n20\n2\n30\n0\n0\nENDSEC\n0\nEOF\n";
        var r = DxfReader.Read(d); var p = (PolyEnt)r.Entities[0]; Assert.Equal(4, p.Corners().Count()); Assert.True(p.V.Length > 20); Assert.Equal("#FF0000", p.Color); Near(Geo.Area(p.V.Select(v => v.P()).ToList()), 100 + Math.PI * 12.5, .01); Assert.Equal("SURV", r.Points[0].Layer); Assert.Equal(4, ((PolyEnt)p.Apply(Xf.Move(new(1, 1)))).Corners().Count());
    }
    [Fact]
    public void Tables_text_and_workbook()
    {
        var p = new Project(); var rows = Enumerable.Range(1, 5).Select(i => new LevelRow(i.ToString(), E0, N0, 10, null, i == 5 ? null : 10.25)).ToList(); Assert.Equal(3, LevelTables(p, rows, "T", "s", 2, .5, new(E0, N0), .5)); var t = p.Entities.OfType<TextEnt>().Select(x => x.Text).ToList(); Assert.Equal(4, t.Count(x => x == "0.250")); Assert.Contains("T (3/3)", t);
        var pts = new[] { P("10", 1, 2, 3), P("2", 1.23456, 2, 3) with { NoZ = true, Desc = "a,b" } }; Assert.Equal("2,330001.235,3325002.000,,\"a,b\"\r\n10,330001.000,3325002.000,3.000,\r\n", PointText(pts, "PENZD", ","));
        var x = Xlsx.Write(Report(pts, "A & <B>", "d", "-", "01/01/2026"), XSheet.Table("a/b", new[] { "x" }, new[] { new object?[] { 1.5 } }, _ => true)); using var z = new ZipArchive(new MemoryStream(x)); Assert.Equal(7, z.Entries.Count); foreach (var e in z.Entries) { using var s = e.Open(); System.Xml.Linq.XDocument.Load(s); }
    }
    [Fact]
    public void Align_maps_both_points()
    {
        Pt a1 = new(5, 5), a2 = new(15, 5), b1 = new(E0, N0), b2 = new(E0 + 6, N0 + 8.1), far = new(5, 15); var u = (b2 - b1) * (1 / b1.Dist(b2)); var m = Xf.Align(a1, b1, a2, b2, true); Near(m.Do(a1).Dist(b1), 0); Near(m.Do(a2).Dist(b2), 0); Assert.False(m.Mirrored());
        var r = Xf.Align(a1, b1, a2, b2, false); Near(r.Scale(), 1); Near(r.Do(a2).Dist(b1 + u * 10), 0); Near(r.Do(far).Dist(b1 + new Pt(-u.Y, u.X) * 10), 0); Assert.Throws<InvalidDataException>(() => Xf.Align(a1, b1, a1, b2, false));
        var s = Xf.Align(new(E0, N0), new(E0 + 1, N0 + 1), new(E0 + 50, N0), new(E0 + 1, N0 + 51), false); Near(s.Do(new Pt(E0 + 50, N0)).Dist(new(E0 + 1, N0 + 51)), 0); var t = (TextEnt)new TextEnt(V(0, 0), 2, 0, "x").Apply(s); Near(t.Angle, Math.PI / 2); Near(t.H, 2);
    }
    [Fact]
    public void Snap_points_are_exact_on_arcs()
    {
        var c = Curves.Of(new CircleEnt(V(0, 0, 7), 10))[0]; var o = new Pt(E0 + 26, N0); var t = Curves.Tangent(c, o).ToList(); Assert.Equal(2, t.Count); Assert.All(t, x => { Near((x.P() - c.C).Dot(x.P() - o), 0); Near(x.P().Dist(c.C), 10); Assert.Equal(7, x.Z); }); Assert.Empty(Curves.Tangent(c, new(E0 + 3, N0)));
        var h = Curves.Of(new ArcEnt(V(0, 0), 10, 0, Math.PI))[0]; Assert.Single(Curves.Tangent(h, o)); Assert.Equal(2, Curves.Perp(c, o).Count()); Near(Assert.Single(Curves.Perp(h, new(E0, N0 + 30))).Y, N0 + 10); Near(Curves.Nearest(c, new(E0 + 3, N0 + 4)).P().Dist(new(E0 + 6, N0 + 8)), 0); Near(Curves.Nearest(h, new(E0 + 9, N0 - 5)).P().Dist(h.A), 0);
        var l = Curves.Of(new LineEnt(V(0, 0, 1), V(10, 0, 3)))[0]; Near(Curves.Nearest(l, new(E0 + 5, N0 + 2)).Z!.Value, 2); Near(Curves.Nearest(l, new(E0 + 50, N0 + 2)).X, E0 + 10); Assert.Empty(Curves.Perp(l, new(E0 + 20, N0 + 1))); Assert.Empty(Curves.Tangent(l, o));
    }
    static byte[] Dwg(Action<ACadSharp.CadDocument> fill) { var d = new ACadSharp.CadDocument(ACadSharp.ACadVersion.AC1032); fill(d); var s = new MemoryStream(); using (var w = new ACadSharp.IO.DwgWriter(s, d)) w.Write(); return s.ToArray(); }
    [Fact]
    public void Dwg_blocks_are_placed_scaled_and_coloured()
    {
        var data = Dwg(d =>
        {
            d.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters; var ly = new ACadSharp.Tables.Layer("COL") { Color = new(1), IsOn = false }; d.Layers.Add(ly); var b = new ACadSharp.Tables.BlockRecord("B"); d.BlockRecords.Add(b); b.BlockEntity.BasePoint = new(1, 0, 0);
            b.Entities.Add(new ACadSharp.Entities.Line { StartPoint = new(1, 0, 0), EndPoint = new(3, 0, 5), Color = ACadSharp.Color.ByBlock }); b.Entities.Add(new ACadSharp.Entities.Circle { Center = new(1, 0, 0), Radius = 1 }); b.Entities.Add(new ACadSharp.Entities.Arc { Center = new(1, 0, 0), Radius = 1, StartAngle = 0, EndAngle = Math.PI / 2 });
            d.Entities.Add(new ACadSharp.Entities.Insert(b) { InsertPoint = new(100, 200, 10), Rotation = Math.PI / 2, XScale = 2, YScale = 2, ZScale = 2, Layer = ly, Color = new(3) }); d.Entities.Add(new ACadSharp.Entities.Insert(b) { InsertPoint = new(0, 0, 0), XScale = 3, YScale = 1 }); d.Entities.Add(new ACadSharp.Entities.Insert(b) { InsertPoint = new(50, 0, 0), XScale = -1 }); d.Entities.Add(new ACadSharp.Entities.Point { Location = new(7000, 8000, 9000) });
        });
        var f = DwgFile.Open(data); Assert.Equal(.001, f.Metres); var r = f.Read(); Assert.Empty(r.Skipped); var l = (LineEnt)r.Entities[0]; Near(l.A.X, 100); Near(l.A.Y, 200); Near(l.B.X, 100); Near(l.B.Y, 204); Near(l.A.Z!.Value, 10); Near(l.B.Z!.Value, 20); Assert.Equal(("COL", "#00FF00"), (l.Layer, l.Color)); Near(((CircleEnt)r.Entities[1]).R, 2); Assert.False(r.Layers.Single(x => x.Name == "COL").Visible);
        var e = (PolyEnt)r.Entities[4]; Near(e.V.Max(v => v.X), 3, 1e-3); Near(e.V.Max(v => v.Y), 1, 1e-3); var m = (ArcEnt)r.Entities[8]; Near(m.Mid().X, 50 - Math.Sqrt(.5)); Near(m.Mid().Y, Math.Sqrt(.5));
        var k = f.Read(.001); Near(((LineEnt)k.Entities[0]).B.Y, .204); Near(((LineEnt)k.Entities[0]).B.Z!.Value, .02); Near(k.Points[0].P.Z, 9); Near(k.Points[0].P.X, 7);
    }
    [Fact]
    public void Bad_dwg_is_refused_with_a_message() { Assert.Throws<InvalidDataException>(() => DwgFile.Open(new byte[] { 1, 2, 3 })); var g = Dwg(_ => { }); Assert.Throws<InvalidDataException>(() => DwgFile.Open(g[..200])); Assert.Empty(DwgFile.Open(g).Read().Entities); }
    [Fact]
    public void Mtext_codes_become_plain_text() => Assert.Equal("90° 1/2\\Pنص", DxfReader.Un(DxfReader.Plain("{\\fArial|b0;90\\U+00B0}\\S1#2;\n\\H2.5x;نص")));
}
