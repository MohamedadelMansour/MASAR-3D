using Masar.Core;
namespace Masar.Tests;

public class CheckTests
{
    static NetStruct M(string n, double x, double y) => new(n, StructKind.Manhole, x, y, 100); static NetPipe Pp(string n, string a, string b, double d, double z0, double z1, double wall = .05) => new(n, a, b, d, z0, z1) { Wall = wall };
    static PipeNetwork Net(string n, double x0, double y0, double x1, double y1, double z0, double z1, double d = .3) => new(n, new[] { M(n + "1", x0, y0), M(n + "2", x1, y1) }, new[] { Pp("P", n + "1", n + "2", d, z0, z1) });
    static readonly PipeNetwork Sewer = Net("Sewer", 0, 0, 100, 0, 97, 96), Water = Net("Water", 25, -40, 25, 60, 97.6, 97.6, .2);

    [Fact]
    public void Crossing_has_levels_of_both_pipes_and_the_upright_distance()
    {
        var c = Assert.Single(Utilities.Run(new[] { Sewer, Water }, Array.Empty<Clearance>(), .3, 0).Cross); Assert.Equal("Water: P", c.Up.Name); Assert.Equal(97.55, c.Up.Low, 6); Assert.Equal(96.75 + .35, c.Low.High, 6); Assert.Equal(.45, c.Gap, 6); Assert.Equal(90, c.Angle, 6); Assert.Equal("good", c.Result); Assert.Equal(25, c.At.X, 6);
        var r = Utilities.Run(new[] { Sewer, Water }, new[] { new Clearance("Water", "Sewer", .5, 0) }, .3, 0); Assert.Equal("too near", r.Cross[0].Result); Assert.Equal(1, r.Bad);
        Assert.Equal("Sewer must be above", Utilities.Run(new[] { Sewer, Water }, new[] { new Clearance("Sewer", "Water", .3, 0, "Sewer") }, 0, 0).Cross[0].Result); Assert.Equal("CLASH", Utilities.Run(new[] { Sewer, Net("Water", 25, -40, 25, 60, 96.9, 96.9, .2) }, Array.Empty<Clearance>(), 0, 0).Cross[0].Result);
    }
    [Fact]
    public void Pipes_side_by_side_are_told_with_the_length_that_is_too_near()
    {
        // runs from 2 m to 6 m beside the sewer; 3 m between faces is 3.35 m between axes, reached at x = 33.75
        var w = Net("Water", 0, 2, 100, 6, 97, 97, .2); var s = Assert.Single(Utilities.Run(new[] { Sewer, w }, Array.Empty<Clearance>(), .1, 3).Side); Assert.Equal(2 - .35, s.Gap, 2); Assert.Equal(33.8, s.Length, 1); Assert.Empty(Utilities.Run(new[] { Sewer, w }, Array.Empty<Clearance>(), .1, 1.5).Side); Assert.Empty(Utilities.Run(new[] { Sewer, w }, new[] { new Clearance("Sewer", "Water", .1, 0) }, .1, 3).Side);
        Assert.Empty(Utilities.Run(new[] { Sewer, Water }, Array.Empty<Clearance>(), .3, 3).Side);
    }
    [Fact]
    public void Pipe_through_a_manhole_is_another_part_and_joined_pipes_are_not()
    {
        var g = Net("Gas", 100.3, -20, 100.3, 20, 98, 98, .1); var r = Utilities.Run(new[] { Sewer, g }, Array.Empty<Clearance>(), .3, 0); Assert.Empty(r.Cross); Assert.Contains(r.Other, c => c.A == "Gas: P" && c.B == "Sewer: Sewer2" && c.Gap < 0); var three = Sewer with { S = Sewer.S.Append(M("Sewer3", 100, 50)).ToArray(), P = Sewer.P.Append(Pp("Q", "Sewer2", "Sewer3", .3, 95.9, 95)).ToArray() }; Assert.Equal(0, Utilities.Run(new[] { three }, Array.Empty<Clearance>(), .3, 3).Bad);
        var t = Utilities.Tables(r); Assert.All(t, q => Assert.All(q.Rows, x => Assert.Equal(q.Head.Length, x.Length)));
    }
    [Fact]
    public void Many_pipes_give_the_same_crossings_as_checking_every_pair()
    {
        var rnd = new Random(5); PipeNetwork N(string n) { var s = new List<NetStruct>(); var p = new List<NetPipe>(); for (int i = 0; i < 60; i++) { double x = rnd.NextDouble() * 500, y = rnd.NextDouble() * 500; s.Add(M($"{n}a{i}", x, y)); s.Add(M($"{n}b{i}", x + rnd.NextDouble() * 80 - 40, y + rnd.NextDouble() * 80 - 40)); p.Add(Pp($"{i}", $"{n}a{i}", $"{n}b{i}", .3, 95 + rnd.NextDouble() * 3, 95)); } return new(n, s.ToArray(), p.ToArray()); }
        var (a, b) = (N("A"), N("B")); int all = 0; foreach (var p in a.P) foreach (var q in b.P) if (Geo.Intersect(a.Struct(p.From)!.P(), a.Struct(p.To)!.P(), b.Struct(q.From)!.P(), b.Struct(q.To)!.P()) != null) all++; Assert.True(all > 5); Assert.Equal(all, Utilities.Run(new[] { a, b }, Array.Empty<Clearance>(), .3, 0).Cross.Count(c => c.Up.Net != c.Low.Net));
    }

    static Surface Flat(double z) => Surface.Build(new Pt3[] { new(-100, -100, z), new(1100, -100, z), new(1100, 100, z), new(-100, 100, z), new(500, 7, z) }, new List<IReadOnlyList<Pt3>>());
    static readonly Part[] Side = { new("Lane", 8, -2) { Super = true, Layers = new PaveLayer[] { new("Asphalt", .1), new("Base", .3) } }, new("Verge", 1, 0) };
    static (Corridor C, Profile P, Alignment Al) Rd(double grade, params SuperPoint[] sup) { var r = new Road("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, 10), new(1000, 10 + 10 * grade) }, Super = sup, Section = new() { Right = Side, Left = Side, DitchDepth = 0 } }; return (Corridor.Build(r, Flat(5)), new(r.Pvis), Alignment.Of(r)); }

    [Fact]
    public void Superelevation_transition_on_a_level_road_has_a_flat_place_and_a_grade_removes_it()
    {
        // the left side turns from -2 to +4 between 400 and 460, so it is level across at 420
        var s = new SuperPoint[] { new(400, -2, -2), new(460, 4, -4), new(700, 4, -4) }; var (c, p, _) = Rd(0, s); var f = Assert.Single(new Runoff(c, p).Flats(.5)); Assert.InRange(f.S, 418, 422); Assert.True(f.X1 <= 1e-9 && f.X0 >= -8 - 1e-9, $"{f.X0} {f.X1}"); Assert.InRange(f.From, 412, 418); Assert.InRange(f.To, 422, 428);
        (c, p, _) = Rd(1.5, s); Assert.Empty(new Runoff(c, p).Flats(.5)); (c, p, _) = Rd(0); Assert.Empty(new Runoff(c, p).Flats(1.9)); Assert.Equal(16000, Assert.Single(new Runoff(c, p).Flats(2.1)).Area, 0);
    }
    [Fact]
    public void Section_without_layers_is_checked_too()
    {
        var r = new Road("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, 10), new(1000, 10) }, Section = new() { LaneWidth = 4, ShoulderWidth = 1, DitchDepth = 0, Pavement = 0 } }; var w = new Runoff(Corridor.Build(r, Flat(5)), new(r.Pvis)); Assert.True(w.Bare); Assert.Equal(10000, w.Area, 0); Assert.Equal(10000, w.Flats(9).Sum(f => f.Area), 0); var (c, p, _) = Rd(0); w = new(c, p); Assert.False(w.Bare); Assert.Equal(16000, w.Area, 0);
    }
    [Fact]
    public void Water_depth_follows_the_formula_along_the_way_of_the_water()
    {
        // 2% across and 2% along: the way is 45 degrees, 8 * sqrt 2 long, with a slope of 2.83%
        var (c, p, _) = Rd(-2); var w = Assert.Single(new Runoff(c, p).Films(new(Rain: 100, Film: .5))); Assert.InRange(w.Way, 10.4, 11.4); Assert.Equal(2.83, w.Slope, 1); Assert.Equal(Runoff.Depth(w.Way, w.Slope, 100, .5), w.Depth, 6); Assert.True(w.From < 20 && w.To > 980); Assert.InRange(Math.Abs(w.X), 7.4, 8);
        Assert.Equal(.103 * Math.Pow(.5, .11) * Math.Pow(20, .43) * Math.Pow(50, .59) / Math.Pow(2, .42) - .5, Runoff.Depth(20, 2, 50, .5), 9); Assert.InRange(Runoff.Depth(20, 2, 50, .5), 2.1, 2.9); Assert.Empty(new Runoff(c, p).Films(new(Rain: 100, Film: 5)));
    }
    [Fact]
    public void Water_that_crosses_over_in_a_transition_goes_a_longer_way()
    {
        var s = new SuperPoint[] { new(300, -2, -2), new(400, 5, -5), new(600, 5, -5), new(700, -2, -2) }; var (c, p, _) = Rd(-3, s); var l = new Runoff(c, p).Films(new(Rain: 50, Film: 1.7)); Assert.NotEmpty(l); Assert.True(l.Max(w => w.Way) > 25, $"{l.Max(w => w.Way)}"); Assert.All(l, w => Assert.InRange(w.S, 280, 760));
    }
    [Fact]
    public void Pipe_cover_is_least_below_the_surface_and_below_the_pavement()
    {
        var (c, _, al) = Rd(0); Surface S(bool d) { var m = c.Terrain(d); return new(m.V, m.T); } var n = Net("W", 200, -60, 200, 60, 8.5, 8.5, .4); var u = Assert.Single(Utilities.Under(new[] { n, Net("Far", 0, 80, 100, 80, 3, 3) }, S(false), S(true), al)); double crown = 8.95; Assert.Equal(200, u.S, 3);
        Assert.True(u.Top < 0 && Math.Abs(u.Off) > 9, "the side slopes fall below the pipe"); var low = Assert.Single(Utilities.Under(new[] { Net("W", 200, -8, 200, 8, 8.5, 8.5, .4) }, S(false), S(true), al)); Assert.Equal(10 - .16 - crown, low.Top, 3); Assert.Equal(10 - .16 - .4 - crown, low.Bed, 3); Assert.False(Runoff.Good(low, 1, .3)); Assert.True(Runoff.Good(low, .8, .4)); Assert.Equal("STICKS OUT", Runoff.Table(new[] { u }, al.Sta, 1, 0)[0][7]);
    }
    [Fact]
    public void Rules_are_checked_and_saved()
    {
        var p = new Project(); p.Clearances.Add(new("A", "B", .5, 3, "A")); var j = p.ToJson(); Assert.Contains("\"Version\":16", j); Assert.Equal(p.Clearances[0], Assert.Single(Project.FromJson(j).Clearances)); Assert.Throws<InvalidDataException>(() => Project.FromJson(j.Replace("\"Top\":\"A\"", "\"Top\":\"C\""))); Assert.NotNull(new Clearance("A", "A", 1, 1, "A").Error()); Assert.NotNull(new Clearance("A", "B", -1, 0).Error()); Assert.DoesNotContain("\"Version\":16", new Project().ToJson());
    }
}
