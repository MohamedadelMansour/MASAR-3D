using Masar.Core;
namespace Masar.Tests;

public class GradingTests
{
    static Surface Plane(double z0, double sx, double half = 200, double sy = 0) { var p = new[] { (-half, -half), (half, -half), (half, half), (-half, half) }.Select(q => new Pt3(q.Item1, q.Item2, z0 + sx * q.Item1 + sy * q.Item2)).ToArray(); return new(p, new[] { 0, 1, 2, 0, 2, 3 }); }
    static PolyEnt Pad(double w, double h, double z) => new(new Vtx[] { new(0, 0, z), new(w, 0, z), new(w, h, z), new(0, h, z) }, true) { Name = "Pad" };
    static readonly GradeStep[] ToGround = { new(GradeTo.Surface, 2, 3) };
    static double Vol(GradeResult r, Surface g, out Terrain.Volumes v) { v = Terrain.Between(g, new(r.Mesh.V, r.Mesh.T)); return v.Net; }

    [Fact]
    public void Platform_on_flat_ground_has_the_volume_of_a_cone_cornered_frustum()
    {
        var g = Plane(0, 0); var r = Grader.Run(Pad(40, 30, 4), GradeSide.Outside, ToGround, g, true); Vol(r, g, out var v);
        // 12 m out: prism + slopes along the sides + a full cone at the four corners
        double exact = 40 * 30 * 4 + 140 * 4 * 12 / 2.0 + Math.PI * 144 * 4 / 3; Assert.Equal(0, v.Cut, 3); Assert.InRange(v.Fill, exact * .9995, exact * 1.0001); Assert.Equal(0, r.Missed); Assert.Single(r.Ends); Assert.True(r.Ends[0].Closed);
        var c = Grader.Run(Pad(40, 30, -4), GradeSide.Outside, ToGround, g, true); Vol(c, g, out v); exact = 40 * 30 * 4 + 140 * 4 * 8 / 2.0 + Math.PI * 64 * 4 / 3; Assert.InRange(v.Cut, exact * .9995, exact * 1.0001);
    }
    [Fact]
    public void Pond_graded_inwards_is_a_true_frustum()
    {
        var r = Grader.Run(Pad(40, 30, 0), GradeSide.Inside, new[] { new GradeStep(GradeTo.Relative, 2, 2, -3) }, null, true); var g = Plane(0, 0); var v = Terrain.Between(g, new(r.Mesh.V, r.Mesh.T));
        double a1 = 40 * 30, a2 = 28 * 18, m = 34 * 24; Assert.Equal((a1 + a2 + 4 * m) * 3 / 6.0, v.Cut, 2); Assert.InRange(v.Area, 1199.99, 1200.01);
    }
    [Fact]
    public void Inward_slopes_that_meet_first_form_a_ridge()
    {
        // 2:1 from both long sides, 30 m apart, meet 7.5 m down, before the asked 10 m
        var r = Grader.Run(Pad(60, 30, 0), GradeSide.Inside, new[] { new GradeStep(GradeTo.Relative, 2, 2, -10) }, null, true); var s = new Surface(r.Mesh.V, r.Mesh.T); Assert.Equal(-7.5, s.Stats().MinZ, 3); Assert.Equal(1800, s.Stats().Area2D, 2); Assert.Equal(-7.5, s.ElevationAt(new(30, 15))!.Value, 3); Assert.Equal(-2.5, s.ElevationAt(new(30, 5))!.Value, 3);
    }
    [Fact]
    public void Concave_corner_meets_on_one_crease_without_overlap()
    {
        var L = new PolyEnt(new Vtx[] { new(0, 0, 3), new(40, 0, 3), new(40, 15, 3), new(20, 15, 3), new(20, 40, 3), new(0, 40, 3) }, true); var g = Plane(0, 0); var r = Grader.Run(L, GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface, 2, 2) }, g, true); var s = new Surface(r.Mesh.V, r.Mesh.T);
        double sum = 0; for (int i = 0; i < s.T.Length; i += 3) sum += Math.Abs((s.V[s.T[i + 1]].P() - s.V[s.T[i]].P()).Cross(s.V[s.T[i + 2]].P() - s.V[s.T[i]].P())) / 2; var v = Terrain.Between(g, s); Assert.Equal(sum, v.Area, 2); // no triangle lies over another
        // on the plane x = 20 + d, y = 15 + d the two slopes agree
        Assert.Equal(3 - 2 / 2.0, s.ElevationAt(new(22, 17))!.Value, 3); Assert.Equal(3 - 1 / 2.0, s.ElevationAt(new(30, 16))!.Value, 3); double A = 40 * 15 + 20 * 25, P = 160; double exact = A * 3 + 3 * 3 * P + 5 * Math.PI * 36 / 4 * 1.0 - 2 * 0; // see below
        // sides: 6 m x 3 / 2 each metre; five convex quarter cones; the concave corner loses the pyramid counted twice, 6 x 6 x 3 / 3
        exact = A * 3 + 9 * P + 5 * (Math.PI * 36 * 3 / 3 / 4) - 6 * 6 * 3 / 3.0; Assert.InRange(v.Fill, exact * .9995, exact * 1.0002);
    }
    [Fact]
    public void Sloping_ground_gives_cut_and_fill_and_ends_on_the_ground()
    {
        var g = Plane(0, .1); var line = Pad(40, 30, 2); var r = Grader.Run(line, GradeSide.Outside, ToGround, g, true); Vol(r, g, out var v); Assert.True(v.Cut > 0 && v.Fill > 0); Assert.Equal(0, r.Missed); foreach (var p in r.Ends.SelectMany(e => e.Line)) Assert.Equal(g.ElevationAt(p.P())!.Value, p.Z, 3);
        // numerical check with the slope rule: fill height falls 1 in 3 with the distance to the footprint, cut rises 1 in 2
        double fill = 0, cut = 0; const double h = .1; for (double x = -40 + h / 2; x < 90; x += h) for (double y = -40 + h / 2; y < 70; y += h) { double dx = Math.Max(Math.Max(-x, x - 40), 0), dy = Math.Max(Math.Max(-y, y - 30), 0), d = Math.Sqrt(dx * dx + dy * dy), z = .1 * x; if (2 - d / 3 > z) fill += 2 - d / 3 - z; else if (2 + d / 2 < z) cut += z - 2 - d / 2; }
        Assert.InRange(v.Fill, fill * h * h * .998, fill * h * h * 1.002); Assert.InRange(v.Cut, cut * h * h * .99, cut * h * h * 1.01);
    }
    [Fact]
    public void Open_line_berm_then_slope()
    {
        var g = Plane(0, 0); var l = new PolyEnt(new Vtx[] { new(0, 0, 10), new(100, 0, 10) }); var r = Grader.Run(l, GradeSide.Left, new[] { new GradeStep(GradeTo.Relative, 2, 2, -5), new GradeStep(GradeTo.Distance, Value: 3, Grade: -2), new GradeStep(GradeTo.Surface, 2, 2) }, g, true);
        var s = new Surface(r.Mesh.V, r.Mesh.T); Assert.Equal(5, s.ElevationAt(new(50, 10))!.Value, 6); Assert.Equal(4.94, s.ElevationAt(new(50, 13))!.Value, 6); Assert.Equal(22.88, s.Bounds.Y1, 6); Assert.Equal(100, s.Bounds.X1, 6); Assert.Equal(3, r.Ends.Count); Assert.Null(s.ElevationAt(new(50, -1)));
        var right = Grader.Run(l, GradeSide.Right, new[] { new GradeStep(GradeTo.Surface, 2, 2) }, g, true); Assert.Equal(-20, new Surface(right.Mesh.V, right.Mesh.T).Bounds.Y0, 6);
    }
    [Fact]
    public void Berm_around_a_closed_pad_continues_round_the_corners()
    {
        var g = Plane(0, 0); var r = Grader.Run(Pad(40, 30, 10), GradeSide.Outside, new[] { new GradeStep(GradeTo.Relative, 2, 2, -5), new GradeStep(GradeTo.Distance, Value: 3), new GradeStep(GradeTo.Surface, 2, 2) }, g, true); var s = new Surface(r.Mesh.V, r.Mesh.T); Assert.Equal(-23, s.Bounds.X0, 2); var k = 1 / Math.Sqrt(2); Assert.Equal(5, s.ElevationAt(new(-11.5 * k, -11.5 * k))!.Value, 2);
        double area = 0; for (int i = 0; i < s.T.Length; i += 3) area += Math.Abs((s.V[s.T[i + 1]].P() - s.V[s.T[i]].P()).Cross(s.V[s.T[i + 2]].P() - s.V[s.T[i]].P())) / 2; double exact = 1200 + 140 * 23 + Math.PI * 23 * 23; Assert.InRange(area, exact * .999, exact * 1.0005);
    }
    [Fact]
    public void Slope_that_never_meets_the_ground_is_reported()
    {
        var g = Plane(0, 0, 45); var r = Grader.Run(new(new Vtx[] { new(-20, 0, 30), new(20, 0, 30) }), GradeSide.Left, new[] { new GradeStep(GradeTo.Surface, 2, 2) }, g, true); Assert.Equal(40, r.Missed, 3); Assert.Empty(r.Mesh.T);
        Assert.Throws<InvalidDataException>(() => Grader.Run(new(new Vtx[] { new(0, 0, 1), new(9, 0, 1) }), GradeSide.Outside, ToGround, g, true));
    }
    [Fact]
    public void Balance_finds_the_level_with_equal_cut_and_fill()
    {
        var g = Plane(0, .05); var (dz, v) = Grader.Balance(z => { var r = Grader.Run(Pad(60, 40, 5 + z), GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface, 2, 2) }, g, true); return Terrain.Between(g, new(r.Mesh.V, r.Mesh.T)); }, 0, 1); Assert.InRange(Math.Abs(v.Net), 0, .6); Assert.InRange(5 + dz, 1.4, 1.6);
    }
    [Fact]
    public void Random_footprints_never_overlap_and_match_the_distance_rule()
    {
        var rnd = new Random(5); for (int k = 0; k < 25; k++)
        {
            int n = rnd.Next(4, 12); var v = Enumerable.Range(0, n).Select(i => { var r0 = 15 + rnd.NextDouble() * 25; var a = 2 * Math.PI * i / n; return new Vtx(r0 * Math.Cos(a), r0 * Math.Sin(a), 3); }).ToArray(); if (k % 2 == 1) Array.Reverse(v); var g = Plane(0, .02 * (k % 3)); var o = v.Select(p => p.P()).ToList(); var r = Grader.Run(new(v, true), GradeSide.Outside, new[] { new GradeStep(GradeTo.Surface, 2, 2) }, g, true); var s = new Surface(r.Mesh.V, r.Mesh.T);
            double sum = 0; for (int i = 0; i < s.T.Length; i += 3) sum += Math.Abs((s.V[s.T[i + 1]].P() - s.V[s.T[i]].P()).Cross(s.V[s.T[i + 2]].P() - s.V[s.T[i]].P())) / 2; Assert.InRange(sum - Terrain.Between(g, s).Area, -.05, .05);
            for (int q = 0; q < 300; q++) { var p = new Pt(rnd.NextDouble() * 100 - 50, rnd.NextDouble() * 100 - 50); double d = Geo.Inside(p, o) ? 0 : Enumerable.Range(0, n).Min(i => Geo.SegDist(p, o[i], o[(i + 1) % n])), h = 3 - d / 2, z = g.ElevationAt(p)!.Value; if (Math.Abs(h - z) < .05) continue; var got = s.ElevationAt(p); if (h > z) { Assert.True(got != null, $"case {k}: hole at {p}"); Assert.InRange(got!.Value - h, -.02, .02); } else Assert.True(got == null, $"case {k}: extra at {p}"); }
        }
    }
    [Fact]
    public void Feature_line_tools()
    {
        var p = new PolyEnt(new Vtx[] { new(0, 0, 10), new(50, 0, 11), new(100, 0, 10) }) { Name = "A" }; Assert.Equal(12, Feature.SetGrade(p, 0, 2, 2).V[2].Z); Assert.Equal(10, Feature.Even(p, 0, 2).V[1].Z!.Value, 9); var q = Feature.InsertAt(p, 25, null); Assert.Equal(10.5, q.V[1].Z!.Value, 9); Assert.Equal(4, q.V.Length); Assert.Equal(3, Feature.Weed(q, .01, .01).V.Length);
        var hl = Feature.HighLow(new(new Vtx[] { new(0, 0, 10), new(100, 0, 10) }), 0, -1, -1); Assert.Equal(50, hl.V[1].X, 9); Assert.Equal(9.5, hl.V[1].Z!.Value, 9); Assert.Throws<InvalidDataException>(() => Feature.HighLow(p, 0, 1, 0)); var st = Feature.Step(p, 2, new(50, 5), .15); Assert.Equal(new Vtx(50, 2, 11.15), st.V[1]);
        var (a, b, n) = Feature.Cross(p, new(new Vtx[] { new(25, -10, 0), new(25, 10, 0) }) { Name = "B" }); Assert.Equal(1, n); Assert.Equal(10.5, b.V[1].Z!.Value, 9); Assert.Equal(4, a.V.Length); var d = Feature.Drape(new(new Vtx[] { new(-50, 20), new(50, 20) }), Plane(5, .1), true); Assert.Equal(0, d.V[0].Z!.Value, 9); Assert.Equal(10, d.V[^1].Z!.Value, 9); Assert.Equal("2.00", Feature.Table(p)[0][6]);
    }
    [Fact]
    public void Sloping_footprints_do_not_overlap_and_reach_the_ground()
    {
        var rnd = new Random(8); for (int k = 0; k < 25; k++)
        {
            int n = rnd.Next(4, 10); double tx = rnd.NextDouble() * .1 - .05, ty = rnd.NextDouble() * .1 - .05; var v = Enumerable.Range(0, n).Select(i => { var r0 = 15 + rnd.NextDouble() * 25; var a = 2 * Math.PI * i / n; Pt p = new(r0 * Math.Cos(a), r0 * Math.Sin(a)); return Vtx.Of(p, (k % 2 == 0 ? 4 : 0) + tx * p.X + ty * p.Y); }).ToArray(); var g = Plane(0, .02, 300);
            var r = Grader.Run(new(v, true), GradeSide.Outside, ToGround, g, true); var s = new Surface(r.Mesh.V, r.Mesh.T); double sum = 0; for (int i = 0; i < s.T.Length; i += 3) sum += Math.Abs((s.V[s.T[i + 1]].P() - s.V[s.T[i]].P()).Cross(s.V[s.T[i + 2]].P() - s.V[s.T[i]].P())) / 2; Assert.Equal(0, r.Missed); double over = sum - Terrain.Between(g, s).Area; Assert.True(Math.Abs(over) < .003 * sum, $"case {k}: {over:0.00} of {sum:0.0}"); foreach (var p in r.Ends.SelectMany(e => e.Line)) Assert.InRange(p.Z - g.ElevationAt(p.P())!.Value, -.02, .02);
        }
    }
    [Fact]
    public void Flat_arcs_are_drawn_within_the_tolerance() { var a = new ArcEnt(new(0, 0), 8000, 1, .2); var p = a.Path(.001); for (int i = 0; i + 1 < p.Count; i++) Assert.InRange(8000 - ((p[i] + p[i + 1]) * .5).Len(), 0, .0011); }
}
