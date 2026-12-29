using Masar.Core;
using Xunit;
namespace Masar.Tests;

/// <summary>Faults found when 0.14 was compared with AutoCAD and Civil 3D.</summary>
public class FieldReportTests
{
    static readonly (Road, Corridor?)[] NoRoads = Array.Empty<(Road, Corridor?)>();
    static Project Site(Func<double, double, double> z, int n = 12)
    {
        var p = new Project { SurfaceOn = true }; var r = new Random(3); int id = 1; for (int i = 0; i <= n; i++) for (int j = 0; j <= n; j++) { double e = 500000 + i * 10 + (i > 0 && i < n ? r.NextDouble() * 4 : 0), y = 3000000 + j * 10 + (j > 0 && j < n ? r.NextDouble() * 4 : 0); p.Points.Add(new((id++).ToString(), y, e, z(e - 500000, y - 3000000))); } return p;
    }
    static PolyEnt Ring(PolyRole role, params (double X, double Y)[] v) => new(v.Select(q => new Vtx(500000 + q.X, 3000000 + q.Y)).ToArray(), true, role);

    [Fact]
    public void Boundary_cuts_triangles_exactly_along_the_line()
    {
        var p = Site((x, y) => 50 + x * .1 + y * .05); var ring = Ring(PolyRole.Boundary, (13.3, 21.7), (97.1, 8.2), (108.6, 77), (60, 55.5), (31, 101.4)); p.Entities.Add(ring); var s = p.BuildSurface(); var st = s.Stats(); var area = Geo.Area(ring.V.Select(v => v.P()).ToList());
        Assert.Equal(area, st.Area2D, 4); Assert.Equal(area * Math.Sqrt(1 + .01 + .0025), st.Area3D, 4); double Z(double x, double y) => 50 + x * .1 + y * .05; Assert.Equal(ring.V.Min(v => Z(v.X - 500000, v.Y - 3000000)), st.MinZ, 5); Assert.Equal(ring.V.Max(v => Z(v.X - 500000, v.Y - 3000000)), st.MaxZ, 5);
        Assert.All(s.V, v => Assert.Equal(Z(v.X - 500000, v.Y - 3000000), v.Z, 5)); Assert.Null(s.ElevationAt(new(500010, 3000060))); Assert.Equal(s.V.Length, s.T.Distinct().Count());
    }
    [Fact]
    public void Boundary_keeps_the_ground_as_it_was_and_joins_without_gaps()
    {
        double G(double x, double y) => 60 + 5 * Math.Sin(x / 17) + 3 * Math.Cos(y / 11); var p = Site(G); var all = p.BuildSurface(); p.Entities.Add(Ring(PolyRole.Boundary, (13.3, 21.7), (97.1, 8.2), (140, 77), (60, 55.5), (31, 101.4))); var s = p.BuildSurface(); var r = new Random(8); int n = 0;
        for (int i = 0; i < 3000; i++) { var q = new Pt(500000 + r.NextDouble() * 120, 3000000 + r.NextDouble() * 120); if (s.ElevationAt(q) is { } z) { n++; Assert.Equal(all.ElevationAt(q)!.Value, z, 5); } } Assert.True(n > 800);
        // every side belongs to two triangles, or is on the rim
        var c = new Dictionary<(int, int), int>(); for (int i = 0; i < s.T.Length; i++) { int a = s.T[i], b = s.T[i % 3 == 2 ? i - 2 : i + 1]; var k = a < b ? (a, b) : (b, a); c[k] = c.GetValueOrDefault(k) + 1; } var ring = ((PolyEnt)p.Entities[0]).V.Select(v => v.P()).ToList(); var hull = Area.Rect(new(500000, 3000000), new(500120, 3000120));
        Assert.All(c.Where(k => k.Value == 1), k => { var m = (s.V[k.Key.Item1].P() + s.V[k.Key.Item2].P()) * .5; bool On(IReadOnlyList<Pt> l) => Enumerable.Range(0, l.Count).Any(i => Geo.SegDist(m, l[i], l[(i + 1) % l.Count]) < 1e-3); Assert.True(On(ring) || On(hull), m.ToString()); }); Assert.All(c.Values, v => Assert.InRange(v, 1, 2));
    }
    [Fact]
    public void Boundary_through_the_points_and_around_everything()
    {
        var p = Site((x, y) => x); var all = p.BuildSurface(); p.Entities.Add(Ring(PolyRole.Boundary, (0, 0), (120, 0), (120, 120), (0, 120))); Assert.Equal(14400, p.BuildSurface().Stats().Area2D, 4); p.Entities[0] = Ring(PolyRole.Boundary, (-50, -50), (200, -50), (200, 200), (-50, 200)); Assert.Equal(all.T.Length, p.BuildSurface().T.Length);
        p.Entities[0] = Ring(PolyRole.Boundary, (300, 300), (400, 300), (400, 400)); Assert.Throws<InvalidDataException>(() => p.BuildSurface());
    }
    [Fact]
    public void Triangle_edits_still_work_with_a_boundary()
    {
        var p = Site((x, y) => 0); p.Entities.Add(Ring(PolyRole.Boundary, (15, 15), (95, 15), (95, 95), (15, 95))); p.Edits.Add(new(EditKind.Raise, default, new(0, 0, 2))); var s = p.BuildSurface(); Assert.Equal(6400, s.Stats().Area2D, 4); Assert.All(s.V, v => Assert.Equal(2, v.Z, 9)); Assert.Equal(0, s.Lost);
    }
    [Fact]
    public void Projected_point_takes_the_measured_level_when_the_line_has_none()
    {
        var p = new Project(); p.Points.Add(new("5", .3, 4, 881.1, "PJ")); var m = SiteTools.ProjectOnto(p, new Entity[] { new LineEnt(new(0, 0), new(10, 0)) }, p.Points.ToList(), 2, 1); Assert.Equal(881.1, m[0].Z); Assert.False(m[0].NoZ); Assert.False(m[0].Ground());
        p = new Project(); p.Points.Add(new("5", .3, 4, 0) { NoZ = true }); Assert.True(SiteTools.ProjectOnto(p, new Entity[] { new LineEnt(new(0, 0), new(10, 0)) }, p.Points.ToList(), 2, 1)[0].NoZ);
    }
    [Fact]
    public void Hatch_area_subtracts_a_hole_that_touches_the_outline()
    {
        var o = Area.Rect(new(0, 0), new(20, 10)).ToArray(); var h = new Pt[] { new(0, 2), new(3, 2), new(3, 5), new(0, 5) }; Assert.Equal(191, Shapes.HatchArea(new[] { o, h }), 9); Assert.Equal(191, Shapes.HatchArea(new[] { h, o }), 9); Assert.Equal(192, Shapes.HatchArea(new[] { o, h, Area.Rect(new(1, 3), new(2, 4)).ToArray() }), 9); Assert.Equal(209, Shapes.HatchArea(new[] { o, Area.Rect(new(30, 0), new(33, 3)).ToArray() }), 9);
    }
    [Fact]
    public void Points_come_back_from_a_masar_dwg_with_number_description_and_no_extra_labels()
    {
        var p = new Project(); p.Points.Add(new("1204", 3000010.1234, 500001.5, 88.125, "حائط C1, شمال") { On = "V-NODE" }); p.Points.Add(new("7A", 3000020, 500002, 0, new string('x', 500)) { NoZ = true }); p.Points.Add(new("3", 3000030, 500003, 12) { NotGround = true, Label = new(1, 2, .5) }); p.Entities.Add(new TextEnt(new(0, 0), 1, 0, "plain"));
        p.LabelH = 1; for (int round = 0; round < 3; round++)
        {
            var r = DwgFile.Open(DwgSave.Plan(p, null, NoRoads, false)).Read(); var n = new Project { LabelH = 1 }; n.Entities.AddRange(r.Drawing()); Assert.Equal(0, r.AddOwn(n)); Assert.Equal(p.Points, n.Points); Assert.Equal("plain", Assert.IsType<TextEnt>(Assert.Single(n.Entities)).Text); p = n;
        }
        var x = DwgFile.Open(DwgSave.Plan(p, null, NoRoads, false)).Read(); Assert.Equal(3, x.AddOwn(p)); Assert.Equal(6, p.Points.Select(q => q.Id).Distinct().Count());
        // points of other programs are left to the caller
        var plain = new DwgSave(); plain.Point("A", new(1, 2, 3)); Assert.Empty(DwgFile.Open(plain.Finish()).Read().Own);
    }
    [Fact]
    public void Dwg_has_no_table_style_of_its_own()
    {
        var w = new DwgSave(); w.Line("0", new(0, 0, 0), new(1, 1, 0)); using var m = new MemoryStream(w.Finish()); var d = ACadSharp.IO.DwgReader.Read(m); Assert.Empty(d.TableStyles ?? Enumerable.Empty<ACadSharp.Objects.TableStyle>()); Assert.Single(d.ModelSpace.Entities);
    }
    [Fact]
    public void Mtext_has_a_line_spacing_style_that_autocad_accepts()
    {
        // AUDIT refuses 0; in the model and on a sheet, and the text itself stays as it was
        var t = new MTextEnt(new(10, 20), 2.5, 0, "منسوب 880.15\nC1") { Layer = "0" }; var p = new Project(); p.Entities.Add(t); p.Layouts.Add(new("S1", 420, 297, new[] { new SheetView(20, 20, 200, 200, new(0, 0), 500) }, new Entity[] { t with { P = new(30, 150) } }, new()));
        using var m = new MemoryStream(DwgSave.Plan(p, null, NoRoads, false, _ => new())); var d = ACadSharp.IO.DwgReader.Read(m); var all = d.BlockRecords.SelectMany(b => b.Entities).OfType<ACadSharp.Entities.MText>().ToList(); Assert.Equal(2, all.Count); Assert.All(all, x => { Assert.Equal(ACadSharp.Entities.LineSpacingStyleType.AtLeast, x.LineSpacingStyle); Assert.Equal(1, x.LineSpacing); Assert.Equal(2.5, x.Height); }); Assert.Contains(all, x => x.InsertPoint.X == 10 && x.InsertPoint.Y == 20); Assert.Contains(all, x => x.InsertPoint.X == 30 && x.InsertPoint.Y == 150);
    }
}
