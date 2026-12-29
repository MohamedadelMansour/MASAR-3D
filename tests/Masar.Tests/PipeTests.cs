using Masar.Core;
namespace Masar.Tests;

public class PipeTests
{
    static Surface Slope(double z0 = 100, double gx = -.01, double gy = 0) { Pt3 P(double x, double y) => new(x, y, z0 + gx * x + gy * y); return new(new[] { P(-500, -500), P(500, -500), P(500, 500), P(-500, 500) }, new[] { 0, 1, 2, 0, 2, 3 }); }
    static NetStruct M(string n, double x, double y, double rim = 100, StructKind k = StructKind.Manhole) => new(n, k, x, y, rim);
    static PipeNetwork Three() => new("N", new[] { M("A", 0, 0) with { Area = 1, C = .8, Tc = 10 }, M("B", 60, 0) with { Area = .5, C = .6, Tc = 5 }, M("O", 120, 0, 100, StructKind.Outfall) }, new[] { new NetPipe("2", "B", "O", .6, 98, 97.4), new NetPipe("1", "A", "B", .6, 98.7, 98.1) }) { Rain = new(100) };

    [Fact]
    public void Manning_values_agree_with_published_ones()
    {
        // 600 mm at 1%, n = 0.013: A = 0.28274 m2, R = 0.15 m, so 0.6140 m3/s
        Assert.Equal(.6140, Drainage.Capacity(.6, .01, .013), 3); var h = Drainage.Part(.5); Assert.Equal(.5, h.Q, 9); Assert.Equal(1, h.V, 9); Assert.Equal(1.0757, Drainage.Part(.938).Q, 3); Assert.Equal(1.14, Drainage.Part(.81).V, 2); Assert.Equal(.0876, Drainage.Part(.2).Q, 3);
        foreach (var y in new[] { .05, .3, .5, .77, .93 }) if (Drainage.Part(y).Q < 1) Assert.Equal(y, Drainage.Depth(Drainage.Part(y).Q), 6);
    }
    [Fact]
    public void Flow_is_gathered_downstream_and_water_levels_go_up_from_the_outlet()
    {
        var f = Drainage.Analyze(Three()); Assert.Equal(new[] { "1", "2" }, f.Pipes.Select(p => p.P.Name)); Assert.Equal(1 * .8 * 100 / 360, f.Pipes[0].Q, 9); Assert.Equal((.8 + .3) * 100 / 360, f.Pipes[1].Q, 9); Assert.Equal(10 + 60 / f.Pipes[0].V / 60, f.Pipes[1].T, 9);
        // the speed is the discharge over the wetted part of the pipe
        var p = f.Pipes[1]; double t = 2 * Math.Acos(1 - 2 * p.Depth), a = .36 / 8 * (t - Math.Sin(t)); Assert.Equal(p.Q / a, p.V, 5); Assert.Equal(97.4 + p.Depth * .6, p.H1, 9); Assert.True(f.Head["B"] > p.H0);
        // drowned outlet: full pipe friction from the water level
        var n = Three(); n = n with { S = n.S.Select(s => s.Name == "O" ? s with { Water = 99 } : s).ToArray() }; var g = Drainage.Analyze(n).Pipes[1]; var sf = Math.Pow(g.Q / Drainage.Capacity(.6, 1, .013), 2); Assert.Equal(99, g.H1); Assert.Equal(99 + sf * 60, g.H0, 9);
        Assert.Contains(Drainage.Analyze(Three() with { Rain = new(400) }).Notes, s => s.Contains("too small")); Assert.Equal(1000 / Math.Pow(20, .8), new Rain(1000, 10, .8).At(10), 9);
    }
    [Fact]
    public void Rings_branches_and_broken_networks_are_refused()
    {
        var n = Three(); var ring = n with { P = n.P.Append(new("3", "O", "A", .3, 1, 0)).ToArray() }; Assert.Contains("ring", Assert.Throws<InvalidDataException>(() => Drainage.Analyze(ring)).Message); Assert.Contains("outgoing", Assert.Throws<InvalidDataException>(() => Drainage.Analyze(n with { P = n.P.Append(new("3", "A", "O", .3, 1, 0)).ToArray() })).Message);
        Assert.Contains("lost", Drainage.Error(n with { S = n.S.Take(2).ToArray() })!); Assert.Equal(1, Drainage.Without(n, n.S[0]).P.Length); Assert.Null(Drainage.Error(Drainage.Rename(n, n.S[1], n.S[1] with { Name = "X" })));
    }
    [Theory]
    [InlineData(-.01)]
    [InlineData(.004)]
    [InlineData(-.15)]
    public void Rules_keep_cover_slope_and_falls(double grade)
    {
        var g = Slope(100, grade, .002); var (n, _) = Drainage.Apply(Three(), g); var u = n.Rules; foreach (var s in n.S) Assert.Equal(g.ElevationAt(s.P())!.Value, s.Rim, 6);
        foreach (var p in n.P) { double L = Drainage.Len(n, p), k = (p.Z0 - p.Z1) / L * 100; Assert.InRange(k, u.MinSlope - 1e-6, u.MaxSlope + 1e-6); for (double x = 0; x <= 1; x += .05) { NetStruct a = n.Struct(p.From)!, b = n.Struct(p.To)!; var q = a.P() + (b.P() - a.P()) * x; Assert.True(g.ElevationAt(q) - (p.Z0 + (p.Z1 - p.Z0) * x + p.D + p.Wall) >= u.Cover - 1e-6); } }
        Assert.True(n.P[1].Z1 - n.P[0].Z0 >= u.Drop - 1e-9); if (grade == -.01) Assert.Equal(1, (n.P[1].Z0 - n.P[1].Z1) / 60 * 100, 6); // parallel to the ground
    }
    [Fact]
    public void Chosen_sizes_carry_the_flow_and_no_smaller_ones_do()
    {
        var g = Slope(); var (n, notes) = Drainage.Resize(Three() with { Rain = new(150) }, g); Assert.Empty(notes.Where(s => s.Contains("size"))); var f = Drainage.Analyze(n).Pipes; foreach (var p in f) { Assert.False(p.Over); Assert.True(p.Depth <= n.Rules.Fill + 1e-6, $"{p.Depth}"); }
        var first = f[0]; var less = n.Rules.Sizes.Where(d => d < first.P.D).DefaultIfEmpty(0).Max(); if (less > 0) Assert.True(Drainage.Capacity(less, first.Slope, .013) * Drainage.Part(.8).Q < first.Q); Assert.True(f[1].P.D >= first.P.D); Assert.Contains(Drainage.Resize(Three() with { Rain = new(5000) }, g).Notes, s => s.Contains("No listed size"));
    }
    [Fact]
    public void Gap_is_the_shortest_distance()
    {
        var r = new Random(5); Pt3 P() => new(r.NextDouble() * 10, r.NextDouble() * 10, r.NextDouble() * 10); for (int k = 0; k < 40; k++)
        {
            Pt3 a = P(), b = P(), c = P(), d = P(); if (k % 5 == 0) d = new(c.X + b.X - a.X, c.Y + b.Y - a.Y, c.Z + b.Z - a.Z); double best = 1e9; for (int i = 0; i <= 200; i++) for (int j = 0; j <= 200; j++) { double s = i / 200.0, t = j / 200.0, x = a.X + s * (b.X - a.X) - c.X - t * (d.X - c.X), y = a.Y + s * (b.Y - a.Y) - c.Y - t * (d.Y - c.Y), z = a.Z + s * (b.Z - a.Z) - c.Z - t * (d.Z - c.Z); best = Math.Min(best, Math.Sqrt(x * x + y * y + z * z)); }
            var g = Drainage.Gap(a, b, c, d).D; Assert.True(g <= best + 1e-9 && g > best - .12, $"{g} {best}");
        }
        var n = Three(); var o = new PipeNetwork("W", new[] { M("C", 30, -20), M("D", 30, 20) }, new[] { new NetPipe("9", "C", "D", .2, 97.9, 97.9) }); var clash = Assert.Single(Drainage.Clashes(new[] { n, o }, .5)); Assert.Equal((98.4 + .3) - (97.9 + .1) - .35 - .15, clash.Gap, 3); Assert.Empty(Drainage.Clashes(new[] { n, o }, .1));
    }
    [Fact]
    public void LandXml_keeps_networks_and_names_what_it_leaves_out()
    {
        var n = Three(); n = n with { S = n.S.Select(s => s with { Auto = false, Area = 0, C = .7, Tc = 10, Sump = s.Name == "B" ? .3 : 0 }).ToArray(), P = n.P.Select(p => p with { Material = "PVC" }).ToArray() }; var p = new Project(); p.Networks.Add(n); var x = LandXml.Write(p, null, Array.Empty<(string, Pt3[], int[])>()); var (r, t) = LandXml.ReadPipes(x); Assert.Empty(t); foreach (var (a, b) in n.P.Zip(r[0].P)) { Assert.Equal((a.Name, a.From, a.To, a.Material), (b.Name, b.From, b.To, b.Material)); Assert.Equal(a.D, b.D, 9); Assert.Equal(a.Z0, b.Z0, 6); Assert.Equal(a.Z1, b.Z1, 6); Assert.Equal(a.Wall, b.Wall, 9); Assert.Equal(a.N, b.N, 6); } foreach (var (a, b) in n.S.Zip(r[0].S)) { Assert.Equal((a.Name, a.Kind, a.X, a.Y, a.Rim), (b.Name, b.Kind, b.X, b.Y, b.Rim)); Assert.Equal(a.Sump, b.Sump, 6); }
        (r, t) = LandXml.ReadPipes(x.Replace("<CircPipe diameter=\"600.000000\" thickness=\"50.000000\" mannings=\"0.013000\" material=\"PVC\" />", "<EggPipe />")); Assert.Empty(r[0].P); Assert.Equal(2, t.Count(s => s.Contains("round")));
    }
    [Fact]
    public void Trench_volume_of_a_level_pipe()
    {
        var g = Slope(100, 0); var n = new PipeNetwork("N", new[] { M("A", 0, 0), M("B", 50, 0) }, new[] { new NetPipe("1", "A", "B", .5, 98, 98) }); var t = Drainage.Trenches(n, g, .3, .5, .1)[0]; double w = .5 + .1 + .6, h = 2 + .05 + .1; Assert.Equal(50 * h * (w + .5 * h), t.Dig, 6); Assert.Equal(2 - .55, t.MinCover, 9); Assert.Equal(t.Dig, t.Bed + t.Pipe + t.Back, 6);
    }
    [Fact]
    public void Profile_section_and_file()
    {
        var n = Three(); var al = new Alignment(new Pi[] { new(-20, 3), new(140, 3) }, 0); var (l, x) = Drainage.Onto(n, al); Assert.Empty(x); Assert.Contains((20.0, 98.7), l.Select(q => (Math.Round(q.S, 6), q.Z))); Assert.Equal(7, l.Count(q => double.IsNaN(q.Z))); var cross = Drainage.Onto(n, new(new Pi[] { new(30, -50), new(30, 50) }, 0)); Assert.Equal(98.4, Assert.Single(cross.Cross).Z, 9); Assert.Empty(cross.Lines);
        var s = Assert.Single(Drainage.InSection(new[] { n }, al, 50, 20)); Assert.Equal(-3, -s.X, 6); Assert.Equal(98.7 - .3 + .3, s.Z, 6); Assert.Equal(new[] { "A", "B", "O" }, Drainage.Down(n, "A").Select(q => q.Name));
        var p = new Project(); p.Networks.Add(n); var j = Project.FromJson(p.ToJson()); Assert.Equal(n.P, j.Networks[0].P); Assert.Equal(n.S, j.Networks[0].S); Assert.Contains("C-PIPE", Export.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false)); Assert.NotEmpty(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false));
        var f = Drainage.FromLines(new("L", Array.Empty<NetStruct>(), Array.Empty<NetPipe>()), new[] { new Pt[] { new(0, 0), new(10, 0), new(20, 0) }, new Pt[] { new(10, 30), new(10.01, 0) } }, .3, Slope()); Assert.Equal((4, 3), (f.S.Length, f.P.Length)); Assert.Null(Drainage.Error(f));
    }
}
