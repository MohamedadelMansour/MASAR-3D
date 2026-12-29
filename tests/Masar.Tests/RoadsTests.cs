using Masar.App;
using Masar.Core;
namespace Masar.Tests;

public class RoadsTests
{
    static Surface Flat(double z = 0) => Surface.Build(new Pt3[] { new(-400, -400, z), new(1400, -400, z), new(1400, 400, z), new(-400, 400, z), new(400, 10, z) }, new List<IReadOnlyList<Pt3>>());
    static Assembly Sec(Part[] right, Part[] left) => new() { DitchDepth = 0, Pavement = 0, CutSlope = 1, FillSlope = 2, Right = right, Left = left };
    static Road Rd(Pi[] p, double z, Assembly m) { double L = new Alignment(p, 0).End; return new("R", p) { Pvis = new Pvi[] { new(0, z), new(L, z) }, Section = m, Interval = 2 }; }
    static readonly Pi[] Line = { new(0, 0), new(1000, 0) };

    // ---- station equations ----
    // 0..400, a gap to 500..900 (running 400..800), then back to 700..900
    static readonly StaEq[] Eq = { new(400, 500), new(800, 700) };
    [Fact]
    public void Station_equations_label_and_read_stations()
    {
        var a = new Alignment(Line, 0, Eq); Assert.Equal("0+300.00", a.Sta(300)); Assert.Equal("0+600.00", a.Sta(500)); Assert.Equal(300, a.Read("0+300")); Assert.Equal(500, a.Read("600"));
        Assert.Throws<InvalidDataException>(() => a.Read("0+450")); var e = Assert.Throws<InvalidDataException>(() => a.Read("0+750")); Assert.Contains("(3)", e.Message); Assert.Equal(850, a.Read("0+750 (3)")!.Value, 6); Assert.Equal(650, a.Read("0+750 (2)")!.Value, 6); Assert.Null(a.Read("x"));
        foreach (var s in new[] { 0, 12.34, 399, 401, 555.5, 650, 799, 801, 850, 1000 }) Assert.Equal(s, a.Read(a.Sta(s))!.Value, 2); Assert.All(a.Ticks(100, 0, 1000), s => Assert.Matches(@"\+\d00\.00", a.Sta(s))); Assert.Contains(500, a.Ticks(100, 0, 1000).Select(x => Math.Round(x, 6)));
        Assert.NotNull(Alignment.Wrong(new StaEq[] { new(1200, 0) }, 0, 1000)); Assert.NotNull(Alignment.Wrong(new StaEq[] { new(500, 0), new(400, 0) }, 0, 1000)); Assert.Null(Alignment.Wrong(Eq, 0, 1000));
    }
    [Fact]
    public void Station_equations_are_kept_in_files()
    {
        var p = new Project(); p.Roads.Add(new Road("R", Line) { Equations = Eq }); var q = Project.FromJson(p.ToJson()); Assert.Equal(Eq, q.Roads[0].Equations); var (r, n) = LandXml.ReadRoads(LandXml.Write(p, null, Array.Empty<(string, Pt3[], int[])>())); Assert.Empty(n); Assert.Equal(Eq.Select(e => (Math.Round(e.S, 3), Math.Round(e.Ahead, 3))), r.Single().Equations.Select(e => (Math.Round(e.S, 3), Math.Round(e.Ahead, 3))));
        Assert.Empty(Route.Reverse(p.Roads[0]).Equations);
    }

    // ---- sections on curves ----
    static Pi[] Quarter(double R) => new Pi[] { new(0, 0), new(R, 0, R), new(R, R) };
    [Theory, InlineData(true), InlineData(false)]
    public void Volume_on_an_arc_follows_the_centroid(bool right)
    {
        // a cutting 3 m deep, only on one side of the centre line of an arc that turns left; exact by Pappus
        const double R = 60, w = 8, d = 3; var one = new Part[] { new("Lane", w, 0) }; var none = new Part[] { new("Lane", .001, 0) }; var road = Rd(Quarter(R), -d, right ? Sec(one, none) : Sec(none, one)) with { Interval = 1 };
        double A = w * d + d * d, x = (w * d * w / 2 + d * d / 2 * (w + d / 3) - d * d / 2 * d / 3) / A, th = Math.PI / 2; var plain = Corridor.Build(road, Flat()); var arc = Corridor.Build(road with { CurveVolumes = true }, Flat());
        Assert.InRange(plain.Cut / (A * R * th), .998, 1.002); Assert.InRange(arc.Cut / (A * (R + (right ? x : -x)) * th), .998, 1.002); Assert.True(Math.Abs(arc.Cut / plain.Cut - 1) > .05);
    }
    [Fact]
    public void Sections_do_not_cross_inside_a_tight_curve()
    {
        // slopes reach 5 + 2 x 12 = 29 m, but the arc has a radius of 15 m
        var road = Rd(new Pi[] { new(0, 0), new(100, 0, 15), new(100, 100) }, 12, Sec(new Part[] { new("Lane", 5, 0) }, new Part[] { new("Lane", 5, 0) })) with { Interval = 1, CurveVolumes = true }; var c = Corridor.Build(road, Flat()); var al = Alignment.Of(road); var b = al.Bends.Single();
        var mid = c.Sections.Where(x => x.S > b.S0 + .5 && x.S < b.S1 - .5).ToList(); Assert.NotEmpty(mid); Assert.All(mid, x => { Assert.True(x.Short); Assert.InRange(-x.Top[0].X, 5, 15 + 1e-6); }); Assert.Contains(c.Sections, x => !x.Short && -x.Top[0].X > 28.9);
        // the trimmed sections cover every place once, so the volume is that of the embankment itself: columns under its surface, counted on a grid
        double grid = 0, k = .25; for (double x = -40; x < 145; x += k) for (double y = -45; y < 145; y += k) { var p = new Pt(x + k / 2, y + k / 2); if (p.X < 0 || p.Y > 100) continue; double dist = Math.Min(p.X < 85 ? Math.Abs(p.Y) : double.MaxValue, p.Y > 15 ? Math.Abs(p.X - 100) : double.MaxValue); if (p.X > 85 && p.Y < 15) dist = Math.Min(dist, Math.Abs(p.Dist(new(85, 15)) - 15)); grid += Math.Clamp(12 - Math.Max(0, dist - 5) / 2, 0, 12) * k * k; }
        Assert.InRange(c.Fill / grid, .985, 1.015);
    }

    // ---- levels that follow something ----
    [Fact]
    public void Strips_meet_a_surface_or_a_profile()
    {
        var m = Sec(new Part[] { new("Lane", 4, -2), new("Walk", 2, 2) { Level = "surface:Yard" } }, new Part[] { new("Lane", 4, -2) { Level = "profile:Edge" } }); var r = Rd(Line, 10, m) with { Interval = 50, Others = new[] { new NamedProfile("Edge", new Pvi[] { new(0, 10), new(330, 9.5), new(1000, 9.8) }) } }; var yard = Flat(10.3); var c = Corridor.Build(r, Flat(), null, n => n == "Yard" ? yard : null);
        Assert.Empty(c.Warnings); Assert.All(c.Sections, x => { int i = Array.IndexOf(x.Codes, "R Walk"), j = Array.IndexOf(x.Codes, "L Lane"); Assert.Equal(10.3, x.Top[i].Z, 6); Assert.Equal(6, x.Top[i].X, 6); Assert.Equal(new Profile(r.Others[0].Pvis).ZAt(x.S)!.Value, x.Top[j].Z, 6); }); Assert.Contains(c.Sections, x => Math.Abs(x.S - 330) < 1e-6);
        Assert.Contains(Corridor.Build(r, Flat()).Warnings, w => w.Contains("Yard")); Assert.Contains(Corridor.Build(r with { Others = Array.Empty<NamedProfile>() }, Flat(), null, n => yard).Warnings, w => w.Contains("Edge")); var g = Corridor.Build(r with { Section = Sec(new Part[] { new("Lane", 4, -2) { Level = "surface:" } }, m.Left!) }, Flat(9.9)); Assert.All(g.Sections, x => Assert.Equal(9.9, x.Top[Array.IndexOf(x.Codes, "R Lane")].Z, 6));
        var p = new Project(); p.Roads.Add(r); Assert.Equal("surface:Yard", Project.FromJson(p.ToJson()).Roads[0].Section.Right![1].Level); Assert.Equal("profile:New", r.Renamed("Edge", "New").Section.Left![0].Level);
    }
    [Fact]
    public void A_corridor_follows_a_stored_surface_but_never_its_own()
    {
        var p = new Project { SurfaceOn = true }; foreach (var (x, y) in new[] { (-400, -400), (1400, -400), (1400, 400), (-400, 400) }) p.Points.Add(new($"{p.Points.Count + 1}", y, x, 0)); var y0 = Flat(10.3); p.Surfaces.Add(new("Yard", new(y0.V, y0.T))); p.Roads.Add(Rd(Line, 10, Sec(new Part[] { new("Lane", 4, -2) { Level = "surface:Yard" } }, new Part[] { new("Lane", 4, -2) })) with { Interval = 50 }); var d = new Doc(); d.Load(p, null);
        double Z() { var x = d.Of(d.P.Roads[0]).Cor!.Sections[0]; return x.Top[Array.IndexOf(x.Codes, "R Lane")].Z; } Assert.Equal(10.3, Z(), 6); d.Edit("raise", q => q.Surfaces[0] = q.Surfaces[0] with { Mesh = new(q.Surfaces[0].Mesh.V.Select(v => v with { Z = 10.5 }).ToArray(), q.Surfaces[0].Mesh.T) }); Assert.Equal(10.5, Z(), 6);
        d.Edit("name", q => q.Surfaces[0] = q.Surfaces[0] with { Name = "Site" }); Assert.Equal("surface:Site", d.P.Roads[0].Section.Right![0].Level); Assert.Equal(10.5, Z(), 6);
        var l = new Link(0, "road-surface", "R", new[] { "top" }); d.Edit("make", q => Linker.Add(q, l, d.Make(l), "Own")); d.SetRoad("loop", r => r with { Section = Sec(new Part[] { new("Lane", 4, -2) { Level = "surface:Own" } }, r.Section.Left!) }); var k = d.Of(d.P.Roads[0]); Assert.Null(k.Cor); Assert.Contains("made from R itself", k.CorridorError); d.Undo(); Assert.Equal(10.5, Z(), 6);
    }

    // ---- best fit ----
    [Theory, InlineData(0, .02), InlineData(.03, .12)]
    public void Best_fit_finds_the_lines_and_arcs(double noise, double tol)
    {
        var al = new Alignment(new Pi[] { new(0, 0), new(400, 0, 300), new(700, 300, 200), new(1100, 300) }, 0); var rnd = new Random(5); var p = new List<Pt>(); for (double s = 0; s <= al.End; s += 7) { var (q, h, _) = al.At(s); double n = noise * (rnd.NextDouble() * 2 - 1); p.Add(q + new Pt(-Math.Sin(h) * n, Math.Cos(h) * n)); }
        var f = HorizontalFit.Run(p, tol); Assert.True(f.Reached); Assert.Equal(4, f.Pis.Length); Assert.True(f.Max <= tol); Assert.InRange(f.Pis[1].R, noise == 0 ? 299 : 280, noise == 0 ? 301 : 320); Assert.InRange(f.Pis[2].R, noise == 0 ? 199 : 185, noise == 0 ? 201 : 215); Assert.True(f.Pis[1].P().Dist(new(400, 0)) < (noise == 0 ? .1 : 1.5));
        var mixed = p.OrderBy(_ => rnd.Next()).ToList(); var o = HorizontalFit.Order(mixed); if (o[0].Dist(p[0]) > 1) Array.Reverse(o); Assert.Equal(p, o); var line = HorizontalFit.Run(new Pt[] { new(0, 0), new(50, .01), new(100, 0) }, .05); Assert.Equal(2, line.Pis.Length); Assert.False(HorizontalFit.Run(p, .001, 0, 1).Reached);
    }

    [Fact]
    public void Best_fit_of_a_road_with_spirals_takes_a_few_arcs_more()
    {
        var al = new Alignment(new Pi[] { new(0, 0), new(350, 60, 150, 40), new(600, 350, 180, 50), new(1000, 400) }, 0); var p = Enumerable.Range(0, 401).Select(i => al.At(al.End * i / 400, 4)).ToList(); var w = System.Diagnostics.Stopwatch.StartNew();
        foreach (var tol in new[] { .1, .03 }) { var f = HorizontalFit.Run(p, tol); Assert.True(f.Reached, $"{f.Max} with {f.Pis.Length} PIs"); Assert.InRange(f.Pis.Length, 4, 24); Assert.All(p, q => { var a = new Alignment(f.Pis, 0); Assert.Empty(a.Errors); Assert.True(Math.Abs(a.Project(q).Off) <= tol + 1e-3); }); }
        Assert.True(w.Elapsed.TotalSeconds < 60, $"{w.Elapsed.TotalSeconds} s");
    }

    // ---- mass haul ----
    [Fact]
    public void Haul_of_a_triangle_and_of_what_is_left_over()
    {
        // up to 1000 m3 at 100, back to zero at 200, then 500 m3 of borrow: the mean distance of a triangle is half its base
        var c = new List<(double, double)> { (0, 0), (100, 1000), (200, 0), (300, -500) }; var r = MassHaul.Run(c, 100); var l = r.Loops[0]; Assert.True(l.Ahead); Assert.Equal((0, 200), (l.From, l.To)); Assert.Equal(1000, l.Volume, 6); Assert.Equal(100, l.Average, 6); Assert.Equal(500, l.OverVolume, 0); Assert.InRange(l.Over, 24900, 25100); Assert.Equal(-500, r.End, 9); Assert.Single(r.Loops); var f = Assert.Single(r.Free); Assert.InRange(f.B - f.A, 98, 100.001); Assert.InRange(f.M, 499, 510);
        Assert.Equal(0, MassHaul.Run(c, 0).Loops[0].OverVolume); var back = MassHaul.Run(c.Take(3).Select(q => (q.Item1, -q.Item2)).ToList(), 0); Assert.False(back.Loops.Single().Ahead); Assert.Equal(100, back.Loops[0].Average, 6); Assert.Empty(MassHaul.Run(new[] { (0d, 0d), (10d, 0d) }, 5).Loops);
        // two hills with a valley that does not reach zero: 0-100-40-100-0 at 0,50,100,150,200
        var two = MassHaul.Run(new[] { (0d, 0d), (50, 100), (100, 40), (150, 100), (200, 0) }, 0).Loops.Single(); Assert.Equal(160, two.Volume, 6); Assert.Equal(0.5 * (50 * 100 + 50 * 140 + 50 * 140 + 50 * 100), two.Haul, 3);
        var t = MassHaul.Table(r, new Alignment(Line, 0)); Assert.Equal("Missing (borrow)", t[^1][0]); Assert.Equal("500.00", t[^1][3]); var e = MassHaul.Draw("R", new Alignment(Line, 0), c, r, 100, new(1000, 2000), 2, 100, 50); var b = Box.Empty; foreach (var x in e.OfType<LineEnt>()) b = b.Add(x.Bounds()); Assert.Equal((1000d, 1300d, 2000d, 2100d), (b.X0, b.X1, b.Y0, b.Y1)); Assert.Throws<InvalidDataException>(() => MassHaul.Draw("R", new Alignment(Line, 0), new[] { (0d, 0d), (10d, 0d) }, r, 1, new(0, 0), 1, 10, 10));
    }

    // ---- roundabout ----
    [Theory, InlineData(true), InlineData(false)]
    public void Roundabout_edges_touch_the_circle_and_the_approaches(bool right)
    {
        var u = new Roundabout.Setup { Right = right }; var c = new Pt(500, 0); (string, Alignment, Func<double, bool, double>) A(string n, params Pi[] p) => (n, new Alignment(p, 0), (_, _) => 3.5); var (legs, notes) = Roundabout.Legs(c, new[] { A("Main", Line), A("Side", new(500, 0), new(520, 300)), A("Far", new(0, 200), new(100, 200)) }, 20, 60); Assert.Equal(3, legs.Count); Assert.Empty(notes);
        var e = Roundabout.Draw(c, legs, u); var kerb = e.Where(x => x.Layer == "C-ROUNDABOUT").Cast<PolyEnt>().ToList(); Assert.Equal(3, kerb.Count); Assert.Equal(new[] { 12d, 14d }, e.OfType<CircleEnt>().Select(x => x.R).OrderBy(x => x));
        foreach (var k in kerb)
        {
            // never inside the circle, touches it, starts and ends at the edges of the present roads, and bends without a kink
            var d = k.V.Select(v => v.P().Dist(c)).ToList(); Assert.InRange(d.Min(), 20 - .003, 20 + .003); foreach (var end in new[] { k.V[0].P(), k.V[^1].P() }) Assert.Contains(legs, l => Math.Abs((end - c).Dot(Pt.Polar(l.Angle)) - 60) < 1e-6 && Math.Abs(Math.Abs((end - c).Cross(Pt.Polar(l.Angle))) - 3.5) < 1e-6);
            for (int i = 1; i + 1 < k.V.Length; i++) Assert.True(Math.Abs(Geo.Wrap((k.V[i + 1].P() - k.V[i].P()).Angle() - (k.V[i].P() - k.V[i - 1].P()).Angle())) < .12, $"kink at vertex {i} of {k.V.Length}");
        }
        Assert.Throws<InvalidDataException>(() => Roundabout.Draw(c, legs.Take(1).ToList(), u)); Assert.Throws<InvalidDataException>(() => Roundabout.Draw(c, legs, u with { Ring = 18 })); Assert.Throws<InvalidDataException>(() => Roundabout.Draw(c, legs, u with { Reach = 30 }));
    }

    // ---- overlay and connection ----
    [Fact]
    public void Overlay_keeps_the_thickness_everywhere()
    {
        var r = Rd(Line, 0, Sec(new Part[] { new("Lane", 4, -2) { Layers = new[] { new PaveLayer("Asphalt", .05) } }, new("Shoulder", 1, -4) }, new Part[] { new("Lane", 4, -2) { Layers = new[] { new PaveLayer("Asphalt", .05) } } })); var al = new Alignment(Line, 0); var need = RoadTools.Over(r, al, Flat(10), .06, 20); Assert.All(need, q => Assert.Equal(10 + .06 + 4 * .02, q.Z, 6)); Assert.Equal((0, 1000), (need[0].S, need[^1].S));
        var pts = new List<Pt3>(); for (int x = -20; x <= 1020; x += 10) for (int y = -10; y <= 10; y += 5) pts.Add(new(x, y, 10 + Math.Sin(x / 70.0) + .03 * Math.Cos(x * 1.3 + y))); var old = Surface.Build(pts, new List<IReadOnlyList<Pt3>>()); need = RoadTools.Over(r, al, old, .05, 10); var (v, up) = RoadTools.Above(need, 100, 60); var p = new Profile(v); Assert.True(p.Valid); Assert.All(need, q => Assert.True(p.ZAt(q.S)!.Value >= q.Z - 1e-6)); Assert.True(up > 0); Assert.Contains(need, q => p.ZAt(q.S)!.Value - q.Z < .002);
        // measured on the finished road itself, between the checked lines too
        for (double s = 0; s <= 1000; s += 10) for (double y = -4; y <= 4; y += .5) Assert.True(p.ZAt(s)!.Value - Math.Abs(y) * .02 - old.ElevationAt(new(s, y))!.Value >= .05 - 1e-4, $"{s} {y}");
    }
    [Fact]
    public void A_connecting_road_touches_both_alignments()
    {
        var a = new Alignment(Line, 0); var b = new Alignment(new Pi[] { new(600, 100), new(600, 500) }, 0); var p = RoadTools.Connect(a, 500, b, 100, 50); var al = new Alignment(p, 0); Assert.Empty(al.Errors); Assert.Equal(100 + 200 - 100 + Math.PI * 25, al.End, 6); Assert.Equal(0, Geo.Wrap(al.At(0).H), 9); Assert.Equal(Math.PI / 2, Geo.Wrap(al.At(al.End).H), 9);
        Assert.Contains("100.0 m at most", Assert.Throws<InvalidDataException>(() => RoadTools.Connect(a, 500, b, 100, 150)).Message); Assert.Throws<InvalidDataException>(() => RoadTools.Connect(a, 100, new Alignment(new Pi[] { new(0, 50), new(500, 50) }, 0), 300, 20));
    }
}
