using Masar.Core;
namespace Masar.Tests;

public class CorridorTests
{
    static Surface Flat(double z = 0) => Surface.Build(new Pt3[] { new(-200, -300, z), new(1200, -300, z), new(1200, 300, z), new(-200, 300, z), new(400, 10, z) }, new List<IReadOnlyList<Pt3>>());
    static readonly PaveLayer[] Two = { new("Asphalt", .05), new("Base", .2) };
    static Road Straight(double z) => new Road("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, z), new(1000, z) }, Section = new Assembly { LaneWidth = 4, LaneSlope = 0, ShoulderWidth = 1, ShoulderSlope = 0, Pavement = 0, FillSlope = 2, CutSlope = 1, DitchDepth = 0 } };
    static Assembly Kerb => Straight(0).Section with { Right = new Part[] { new("Lane", 4, 0) { Layers = Two, Super = true }, new("Kerb", .2, 0) { Step = .15 }, new("Sidewalk", 2, 0) }, Left = new Part[] { new("Lane", 4, 0) { Layers = Two, Super = true } } };

    [Fact]
    public void Section_volumes_agree_with_the_surface_between_datum_and_ground()
    {
        static double G(double x, double y) => 3 * Math.Sin(x / 60) + 2 * Math.Cos(y / 45) + y * .03; var g = new List<Pt3>(); for (double x = -100; x <= 900; x += 10) for (double y = -150; y <= 350; y += 10) g.Add(new(x + (y % 20) * .01, y + (x % 30) * .01, G(x, y)));
        var s = Surface.Build(g, new List<IReadOnlyList<Pt3>>()); var r = Straight(0) with { Pis = new Pi[] { new(0, 0), new(400, 0, 250, 40), new(700, 200) }, Interval = 2, Section = Kerb with { Left = null, Right = null, Pavement = .4 } }; r = r with { Pvis = new Pvi[] { new(0, 1), new(300, 3, 80), new(760, -1) } };
        var c = Corridor.Build(r, s); Assert.Empty(c.Warnings); var d = c.Terrain(true); var m = new Surface(d.V, d.T); double cut = 0, fill = 0; const double k = .5;
        for (double x = -60; x < 800; x += k) for (double y = -100; y < 300; y += k) if (m.ElevationAt(new(x, y)) is { } a && s.ElevationAt(new(x, y)) is { } b) { if (b > a) cut += (b - a) * k * k; else fill += (a - b) * k * k; }
        Assert.InRange(c.Cut / cut, .985, 1.015); Assert.InRange(c.Fill / fill, .985, 1.015); Assert.True(cut > 1000 && fill > 1000, $"{cut} {fill}");
    }
    [Fact]
    public void Kerb_sidewalk_and_layers_on_uneven_sides()
    {
        var c = Corridor.Build(Straight(1) with { Section = Kerb }, Flat()); Assert.Empty(c.Warnings); Assert.Equal((4 + 2.2 * 1.15 + 1.15 * 1.15 + 5 - 8 * .25) * 1000, c.Fill, 4); Assert.Equal(0, c.Cut, 6);
        var (n, rows, t) = c.Materials(); Assert.Equal(new[] { "Asphalt", "Base" }, n); Assert.Equal(400, t[0], 6); Assert.Equal(1600, t[1], 6); Assert.Equal(c.Sections.Count, rows.Count);
        var x = c.Sections[2]; Assert.Equal(new[] { "L Daylight", "L Lane", "CL", "R Lane", "R Kerb step", "R Kerb", "R Sidewalk", "R Daylight" }, x.Codes); Assert.Equal(2, x.C); Assert.Equal(1.15, x.Top[4].Z, 9);
        var top = c.Terrain(false); Assert.Equal((4 + 2.2 * 1.15 + 1.15 * 1.15 + 5) * 1000, new Surface(top.V, top.T).VolumeToLevel(0).Cut, 2); var low = c.Terrain(true); Assert.Equal(c.Fill, new Surface(low.V, low.T).VolumeToLevel(0).Cut, 2);
        var (v, tr, of) = c.MeshNamed(); Assert.Equal(tr.Length / 3, of.Length); Assert.Contains("Kerb step", of); for (int i = 0; i < of.Length; i++) if (of[i] == "Sidewalk") for (int k = 0; k < 3; k++) Assert.InRange(-v[tr[3 * i + k]].Y, 4.2 - 1e-9, 6.2 + 1e-9);
        Assert.Equal(8, c.Lines().Count); Assert.All(c.Lines(), l => Assert.Equal(1000, l.P[^1].S - l.P[0].S, 9));
    }
    [Theory, InlineData(0, 200), InlineData(50, 250)]
    public void Lane_follows_a_widened_offset_line(double taper, double length)
    {
        var r = Straight(3) with { Section = Straight(3).Section with { Right = new Part[] { new("Lane", 4, 0) { Target = "Edge" }, new("Shoulder", 1, 0) }, Left = new Part[] { new("Lane", 4, 0), new("Shoulder", 1, 0) } }, Offsets = new[] { new OffsetLine("Edge", 4) { Widths = new[] { new Widening(303, 503, 2, taper, taper) } } } };
        var c = Corridor.Build(r, Flat()); Assert.Empty(c.Warnings); Assert.Equal(48000 + 2 * 3 * length, c.Fill, 1); Assert.Contains(Corridor.Build(r with { Offsets = Array.Empty<OffsetLine>() }, Flat()).Warnings, w => w.Contains("Edge"));
    }
    [Fact]
    public void Regions_change_the_section_and_leave_gaps()
    {
        var wide = Straight(3).Section with { LaneWidth = 6 }; var r = Straight(3) with { Assemblies = new[] { new NamedAssembly("Wide", wide) }, Regions = new[] { new Region(305, 505, ""), new Region(705, 1000, "Wide") } }; var c = Corridor.Build(r, Flat());
        Assert.Equal(48.0 * 505 + (48 + 12) * 295, c.Fill, 4); Assert.Equal(2, c.Footprints().Count); Assert.Equal(2, c.Lines().Count(l => l.Code == "CL")); Assert.Contains(c.Sections, x => x.S == 705 && x.Name == ""); Assert.Contains(c.Sections, x => x.S == 705 && x.Name == "Wide"); Assert.DoesNotContain(c.Sections, x => x.S > 306 && x.S < 504);
        var (v, t) = c.Mesh(); for (int i = 0; i < t.Length; i += 3) Assert.False(Enumerable.Range(0, 3).Any(k => v[t[i + k]].X < 306) && Enumerable.Range(0, 3).Any(k => v[t[i + k]].X > 504)); var m = c.Terrain(false); Assert.Equal(c.Fill, new Surface(m.V, m.T).VolumeToLevel(0).Cut, 2);
        Assert.Throws<InvalidDataException>(() => Corridor.Build(r with { Assemblies = Array.Empty<NamedAssembly>() }, Flat())); Assert.NotNull(c.GroundAround(Flat()));
    }
    [Fact]
    public void Berms_in_a_deep_cut_and_high_fill()
    {
        var r = Straight(-10); r = r with { Section = r.Section with { CutBenchH = 4, CutBenchW = 2, FillBenchH = 4, FillBenchW = 2 } }; Assert.Equal(232, Corridor.Build(r, Flat()).Sections[4].Cut, 6);
        // fill 10 high, 2:1: 5x10 + 8x8 + 2x6 + 8x4 + 2x2 + 4x1 on each side
        var f = Corridor.Build(r with { Pvis = Straight(10).Pvis }, Flat()).Sections[4]; Assert.Equal(2 * (50 + 64 + 12 + 32 + 4 + 4), f.Fill, 6); Assert.Contains("R Berm 2", f.Codes);
        var s = Corridor.Build(r with { Section = r.Section with { MaxReach = 12 } }, Flat()); Assert.All(s.Sections, x => Assert.False(x.Ok));
    }
    [Fact]
    public void Superelevation_table_and_slopes()
    {
        Assert.Equal(8, Superelevation.Rate(Superelevation.Rule.Irc, 200, 60, 10)); Assert.Equal(7, Superelevation.Rate(Superelevation.Rule.Irc, 200, 60, 7)); Assert.Equal(4, Superelevation.Rate(Superelevation.Rule.Irc, 400, 60, 7)); Assert.InRange(Superelevation.Rate(Superelevation.Rule.Aashto1, DesignCheck.MinRadius(60) * 2, 60, 8), 3.9, 4.1); Assert.Equal(.6, Superelevation.Gradient(60), 9); Assert.Equal(.525, Superelevation.Gradient(75), 9);
        var a = new Alignment(new Pi[] { new(0, 0), new(500, 0, 200), new(900, 400) }, 0); var arc = a.Elems.Single(e => e.Kind == ElemKind.Arc); var m = new Assembly { LaneWidth = 3.6, LaneSlope = -2, MaxReach = 60 }; var (t, n) = Superelevation.Compute(a, m, 60, Superelevation.Rule.Irc, 7);
        Assert.Equal(8, t.Length); double L = 42; Assert.Equal(arc.S0 - 28 - L * 2 / 7, t[0].S, 3); Assert.Equal(new[] { -2.0, 0, 2, 7, 7, 2, 0, -2 }, t.Select(x => x.R)); Assert.Equal(new[] { -2.0, -2, -2, -7, -7, -2, -2, -2 }, t.Select(x => x.L)); Assert.Equal(arc.S0 + 14, t[3].S, 3); Assert.Contains(n, x => x.Contains("11.0%"));
        var r = new Road("C", new Pi[] { new(0, 0), new(500, 0, 200), new(900, 400) }) { Pvis = new Pvi[] { new(0, 5), new(a.End, 5) }, Super = t, Section = m, Interval = 10 }; var big = Surface.Build(new Pt3[] { new(-200, -300, 0), new(1500, -300, 0), new(1500, 900, 0), new(-200, 900, 0) }, new List<IReadOnlyList<Pt3>>()); var c = Corridor.Build(r, big);
        var mid = c.Sections.MinBy(x => Math.Abs(x.S - (arc.S0 + arc.S1) / 2))!; Assert.Equal(5 + 3.6 * .07, mid.Top[mid.C + 1].Z, 9); Assert.Equal(5 - 3.6 * .07, mid.Top[mid.C - 1].Z, 9); Assert.Equal(5 - 3.6 * .02, c.Sections[1].Top[c.Sections[1].C + 1].Z, 9);
        var q = Corridor.Build(Route.Reverse(r), big); Assert.Equal(c.Fill / q.Fill, 1, 3);
    }
    [Fact]
    public void Superelevation_between_close_reverse_curves_runs_straight_through()
    {
        var a = new Alignment(new Pi[] { new(0, 0), new(300, 0, 150, 40), new(430, 130, 150, 40), new(800, 130) }, 0); Assert.Empty(a.Errors); var (t, n) = Superelevation.Compute(a, new Assembly(), 60, Superelevation.Rule.Irc, 6); for (int i = 1; i < t.Length; i++) Assert.True(t[i].S > t[i - 1].S); Assert.Contains(n, x => x.Contains("too close")); Assert.Equal(6, t.Max(x => x.R)); Assert.Equal(6, t.Max(x => x.L)); foreach (var e in a.Elems.Where(e => e.Kind == ElemKind.Arc)) Assert.Contains(t, x => Math.Abs(x.S - e.S0) < 1e-2 && Math.Abs(Math.Abs(x.L) - 6) < 1e-9);
        var s = Superelevation.Compute(new(new Pi[] { new(0, 0), new(300, 0, 150), new(600, 20) }, 0), new Assembly(), 60, Superelevation.Rule.Irc, 6); Assert.Contains(s.Notes, x => x.Contains("too short")); Assert.Equal(1, s.Table.Count(x => x.R == 6 || x.L == 6));
    }
    [Fact]
    public void Sample_lines_decide_where_volumes_are_counted()
    {
        var r = Straight(2) with { Pvis = new Pvi[] { new(0, 2), new(1000, 6) }, Interval = 5 }; var all = Corridor.Build(r, Flat()); var c = Corridor.Build(r with { Samples = new(250, 15, 15) { Extra = new[] { 333.0 } } }, Flat()); Assert.Equal(new[] { 0.0, 250, 333, 500, 750, 1000 }, c.Volumes.Select(v => v.S)); double A(double s) { var h = 2 + s * .004; return 10 * h + 2 * h * h; }
        double e = 0; for (int i = 1; i < 6; i++) e += (A(c.Volumes[i].S) + A(c.Volumes[i - 1].S)) / 2 * (c.Volumes[i].S - c.Volumes[i - 1].S); Assert.Equal(e, c.Fill, 4); Assert.True(c.Fill > all.Fill); Assert.Equal(all.Sections.Count + 1, c.Sections.Count);
        Assert.Equal(48.0 * 900, Corridor.Build(Straight(3) with { Samples = new(250, 9, 9), Regions = new[] { new Region(310, 410, "") } }, Flat()).Fill, 4);
    }
    [Fact]
    public void Uneven_road_reversed_keeps_volumes()
    {
        var p = Demo.Create(); var s = p.BuildSurface(); var r = p.Roads[0] with { Section = Kerb, Assemblies = new[] { new NamedAssembly("B", Kerb.Mirror()) }, Regions = new[] { new Region(200, 420, "B"), new Region(500, 540, "") }, Super = new SuperPoint[] { new(100, -2, -2), new(300, -5, 5), new(700, 0, 0) }, Interval = 5, Samples = null }; var a = Corridor.Build(r, s); var b = Corridor.Build(Route.Reverse(r), s); Assert.True(a.Cut > 100 && a.Fill > 100); Assert.InRange(a.Cut / b.Cut, .995, 1.005); Assert.InRange(a.Fill / b.Fill, .995, 1.005); Assert.Equal(r.Super, Route.Reverse(Route.Reverse(r)).Super.Select(x => x with { S = Math.Round(x.S, 6) }));
        // average end area against the solid between two surfaces
        var m = a.Terrain(true); var d = new Surface(m.V, m.T); double net = 0; for (int i = 0; i < m.T.Length; i += 3) { Pt3 u = m.V[m.T[i]], v = m.V[m.T[i + 1]], w = m.V[m.T[i + 2]]; double ar = (v.P() - u.P()).Cross(w.P() - u.P()) / 2; double G(Pt3 q) => q.Z - (s.ElevationAt(q.P()) ?? q.Z); net += ar * (G(u) + G(v) + G(w)) / 3; } Assert.InRange(net - (a.Fill - a.Cut), -.02 * (a.Fill + a.Cut), .02 * (a.Fill + a.Cut));
    }
    [Fact]
    public void Section_drawing_shows_levels_and_does_not_overlap()
    {
        var c = Corridor.Build(Straight(1) with { Section = Kerb, Interval = 100 }, Flat()); var u = new SectionSheet.Setup(.5, 2) { Level = 1 }; var e = SectionSheet.Draw(c.Sections[1], new(100, 50), u); var g = Assert.Single(e, x => x.Layer == "X-GROUND" && x is LineEnt); Assert.Equal(50 + 2.0, ((LineEnt)g).A.Y, 9); Assert.Contains(e.OfType<LineEnt>(), l => l.Layer == "X-DESIGN" && Math.Abs(l.A.X - 104) < 1e-9 && Math.Abs(l.B.Y - l.A.Y - .3) < 1e-9); Assert.Contains(e.OfType<TextEnt>(), t => t.Text.Contains("FILL")); Assert.Contains(e.OfType<TextEnt>(), t => t.Text == "1.15");
        Box Of(XSection x) { var (w, up, down) = SectionSheet.Size(x, u); var b = Box.Empty; foreach (var q in SectionSheet.Draw(x, new(0, 0), u)) b = b.Add(q.Bounds()); Assert.True(b.Y1 <= up + 1e-6 && b.Y0 >= -down - 1e-6 && b.X1 - b.X0 <= w + 1.5, $"{b} {w} {up} {down}"); return b; } foreach (var x in c.Sections) Of(x);
        Assert.Contains("X-PAVE", Export.Sheets(Straight(1) with { Section = Kerb }, Flat(), c));
    }
    [Fact]
    public void Strips_from_a_line()
    {
        var p = Assembly.FromLine(new Pt[] { new(10, 5), new(6, 4.92), new(6, 5.07), new(5.8, 5.07), new(4, 5.106) }); Assert.Equal(3, p.Length); Assert.Equal(new Part("Part 1", 4, -2), p[0] with { Layers = p[0].Layers }); Assert.Equal(.15, p[1].Step, 9); Assert.Equal(2, p[2].Slope, 9); Assert.Throws<InvalidDataException>(() => Assembly.FromLine(new Pt[] { new(0, 0), new(4, 0), new(3, 1), new(8, 0) }));
    }
    [Fact]
    public void Project_file_keeps_corridor_parts()
    {
        var p = new Project(); p.Roads.Add(Straight(1) with { ProfileName = "x" }); Assert.Contains("\"Version\":5", p.ToJson()); p.Roads[0] = Straight(1) with { Section = Kerb, Assemblies = new[] { new NamedAssembly("B", Kerb) }, Regions = new[] { new Region(1, 2, "B") }, Super = new[] { new SuperPoint(1, 2, 3) }, CurveInterval = 5, Samples = new(20, 10, 12) { Geometry = true } };
        var s = p.ToJson(); Assert.Contains("\"Version\":6", s); var r = Project.FromJson(s).Roads[0]; Assert.Equal(.15, r.Section.Right![1].Step); Assert.Equal(Two[1], r.Section.Right[0].Layers[1]); Assert.Equal(12, r.Samples!.Right); Assert.True(r.Samples.Geometry); Assert.Equal(new SuperPoint(1, 2, 3), r.Super[0]); Assert.Equal(Corridor.Build(p.Roads[0] with { Regions = Array.Empty<Region>() }, Flat()).Fill, Corridor.Build(r with { Regions = Array.Empty<Region>() }, Flat()).Fill, 9);
    }
}
