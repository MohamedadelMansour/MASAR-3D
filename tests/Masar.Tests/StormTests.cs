using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class StormTests
{
    static Surface Grid(int nx, int ny, double d, Func<double, double, double> z)
    {
        var v = new List<Pt3>(); var t = new List<int>(); for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++) v.Add(new(i * d, j * d, z(i * d, j * d)));
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { int a = j * (nx + 1) + i; t.AddRange(new[] { a, a + 1, a + nx + 2, a, a + nx + 2, a + nx + 1 }); } return new(v.ToArray(), t.ToArray());
    }
    [Fact]
    public void Curve_is_found_again_from_its_own_values()
    {
        var was = new Rain(1250, 11.5, .82); var t = new double[] { 5, 10, 15, 30, 60, 120, 360 }; var r = Idf.Fit(t, t.Select(was.At).ToArray()); Assert.Equal(1250, r.A, 0); Assert.Equal(11.5, r.B, 2); Assert.Equal(.82, r.C, 4);
        var l = Idf.Read("min 2 10\n5 80 120\n10,60,95\n30;35;58\n60 21 36"); Assert.Equal(new[] { "2 years", "10 years" }, l.Select(x => x.Name)); Assert.All(l, x => Assert.True(x.Off() < .05)); Assert.Equal(new double[] { 120, 95, 58, 36 }, l[1].I); Assert.Equal(l.Select(x => x.Rain), Idf.Read(Idf.Text(l)).Select(x => x.Rain));
        Assert.Throws<InvalidDataException>(() => Idf.Read("min 2 10\n5 80\n10 60 95\n30 35 58")); Assert.Throws<InvalidDataException>(() => Idf.Fit(new double[] { 5, 10, 20 }, new double[] { 10, 20, 30 }));
    }
    [Fact]
    public void Water_of_a_valley_is_shared_between_the_points_on_its_line()
    {
        // two slopes of 4% fall to the line x = 100, which falls 2% to y = 0
        var s = Grid(20, 20, 10, (x, y) => 50 + .04 * Math.Abs(x - 100) + .02 * y); var r = Basins.Find(s, new[] { ("Low", new Pt(100, 0), 1.0), ("Mid", new Pt(100, 100), 1.0) }, 2, .3); double sum = r.At.Sum(a => a.Area) + r.Edge + r.Held; Assert.Equal(40000, sum, 0);
        // water runs 1 along for 2 across: Mid takes y > 100 + |x - 100| / 2, which is 200 x 100 less two triangles of 100 x 50 / 2
        Assert.InRange(r.At[1].Area, 14700, 15300); Assert.InRange(r.At[0].Area, 19000, 20600); Assert.InRange(Math.Abs(Geo.Area(r.At[1].Basin.Ring)), 14500, 15500); Assert.Equal(0, r.Held); Assert.InRange(r.At[1].L, 158, 162);
        Assert.InRange(r.At[1].Slope, .02, .04); Assert.InRange(Basins.Kirpich(100, .02), 3.0, 3.1); Assert.InRange(Basins.Faa(100, .02, .7), 10.3, 10.4);
    }
    [Fact]
    public void Hollows_fill_and_spill_only_up_to_the_given_depth()
    {
        // an even slope with a hollow of 0.5 m
        var s = Grid(40, 20, 5, (x, y) => 10 + .03 * x - (x == 100 && y == 50 ? .8 : 0)); var to = new[] { ("A", new Pt(0, 50), 60.0) }; var no = Basins.Find(s, to, 2, .1); var yes = Basins.Find(s, to, 2, 1); Assert.True(no.Held > 200, $"{no.Held}"); Assert.Equal(0, yes.Held); Assert.True(yes.At[0].Area > no.At[0].Area + 200);
    }
    [Fact]
    public void Gutter_and_inlet_match_hand_calculation()
    {
        var g = new Gutter(.02, .016, InletKind.Curb, 3, 0, 0); Assert.InRange(g.Spread(.05, .01), 2.70, 2.75); Assert.Equal(.05, g.Carry(g.Spread(.05, .01), .01), 9); double lt = .817 * Math.Pow(.05, .42) * Math.Pow(.01, .3) * Math.Pow(1 / (.016 * .02), .6); Assert.Equal(1 - Math.Pow(1 - 3 / lt, 1.8), g.Takes(.05, .01), 9); Assert.InRange(lt, 7.2, 7.5);
        var k = new Gutter(.02, .016, InletKind.Grate, .9, .6, 0); Assert.InRange(k.Takes(.05, .01), .62, .636); Assert.True(k.Takes(.02, .01) > k.Takes(.05, .01)); Assert.True((k with { Clog = .5 }).Takes(.05, .01) < k.Takes(.05, .01)); Assert.Equal(Math.Pow(.03 / (1.66 * 2.1), 2 / 3.0), k.Ponds(.03), 9);
    }
    [Fact]
    public void Inlets_keep_the_water_narrow_and_no_water_is_lost()
    {
        var pr = new Profile(new Pvi[] { new(0, 20), new(400, 12, 80), new(900, 24) }); var g = new Gutter(.02, .016, InletKind.Curb, 2, 0, 0); var (at, ends, notes) = Inlets.Place(pr, 0, 900, 10, .9, 100, g, 2); Assert.True(at.Count > 3); Assert.Single(at.Where(a => a.Sag)); Assert.All(at.Where(a => !a.Sag), a => Assert.True(a.Spread <= 2.1, string.Join(" ", at.Select(x => $"{x.S:0}:{x.Spread:0.00}:{x.Slope*100:0.00}")))); Assert.Equal(at.Select(a => a.S).Order(), at.Select(a => a.S)); double all = .9 * 100 * 10 * 900 / 3.6e6; Assert.Equal(all, at.Sum(a => a.Got) + ends.Sum(e => e.Q), 6); Assert.Equal(.9, at.Sum(a => a.Own), 6);
        foreach (var a in at.Where(a => a.Next >= 0)) Assert.True(pr.ZAt(at[a.Next].S) < pr.ZAt(a.S)); Assert.Throws<InvalidDataException>(() => Inlets.Place(new Profile(new Pvi[] { new(0, 5), new(100, 5) }), 0, 100, 10, .9, 100, g, 2));
    }
    [Fact]
    public void Hydrographs_hold_the_water_of_the_rain()
    {
        var r = new Rain(1000, 10, .8); var b = Hydrology.Blocks(r, 120, 5); Assert.Equal(r.At(120) * 2, b.Sum(), 6); Assert.Equal(r.At(5) / 12, b.Max(), 6); var h = Hydrology.Scs(20, 80, 30, b, 5); Assert.Equal(Hydrology.Runoff(b.Sum(), 80) * 200, h.Volume, 0); Assert.InRange(h.PeakAt, 60, 110);
        // peak of a short burst: qp = 2.08 A Q / Tp with km2, cm and hours
        var one = Hydrology.Scs(100, 100, 60, new double[] { 10 }, 6); Assert.InRange(one.Peak, 2.08 / .65 * .97, 2.08 / .65 * 1.03); Assert.Equal(10, Hydrology.Runoff(10, 100), 9); Assert.Equal(0, Hydrology.Runoff(10, 75), 9);
        var m = Hydrology.Rational(10, .5, 20, r, 60, 1); Assert.Equal(.5 * r.At(60) * 10 / 360, m.Peak, 9); Assert.Equal(m.Peak * 3600, m.Volume, 3); Assert.InRange(Hydrology.Rational(10, .5, 20, r, 10, 1).Volume / (.5 * r.At(10) * 10 / 360 / 2 * 600 * 2 / 2 * 2), .9, 1.1);
    }
    [Fact]
    public void Pond_storage_is_exact_and_routing_keeps_the_volume()
    {
        // a pit with a 20 x 20 m floor at 0 and sides 1:1 up to 2 m; two of its corners are cut off by the triangles
        var s = Grid(12, 12, 2, (x, y) => Math.Clamp(Math.Max(Math.Abs(x - 12), Math.Abs(y - 12)) - 10, 0, 2)); var t = Pond.Stages(s, null, .25); Assert.Equal(0, t[0].V, 6); Assert.Throws<InvalidDataException>(() => Pond.Stages(Grid(4, 4, 5, (x, y) => x), null, 1)); Assert.Equal(1.5, Pond.Stages(Grid(12, 12, 2, (x, y) => x == 12 && y == 0 ? 1.5 : Math.Clamp(Math.Max(Math.Abs(x - 12), Math.Abs(y - 12)) - 10, 0, 2)), null, .25)[^1].Z); double V(double h) =>  ((20 + 2 * h) * (20 + 2 * h) * (20 + 2 * h) - 8000) / 6 - h * h * h / 3; Assert.All(t, x => Assert.Equal(V(x.Z), x.V, 4)); Assert.Equal(572, t[^1].Area, 4); Assert.Equal(440.75, t.First(x => x.Z == .5).Area, 4); Assert.Equal(V(.6), Pond.Volume(t, .6), 2);
        var o = new Outlet(0, .3, .6, 1.5, 3, 1.7); var h = Hydrology.Rational(2, .8, 15, new Rain(60), 60, 1); var r = Pond.Route(t, o, h); double In = 0, Out = 0; for (int i = 1; i < r.In.Length; i++) { In += (r.In[i] + r.In[i - 1]) * 30; Out += (r.Out[i] + r.Out[i - 1]) * 30; } Assert.Equal(In - Out, r.V[^1] - r.V[0], 2); Assert.True(r.Peak < h.Peak); Assert.False(r.Over); int k = Array.IndexOf(r.Out, r.Peak); Assert.True(k >= 60); Assert.InRange(r.Out[k] - r.In[k], -.02, .03);
        Assert.Equal(.6 * Math.PI * .0225 * Math.Sqrt(2 * 9.80665 * .85), o.At(1), 9); Assert.True(o.At(.3 - 1e-9) > .95 * o.At(.3) && o.At(.3 - 1e-9) < 1.05 * o.At(.3)); Assert.True(Pond.Route(t, new(null, 0, 0, 1.9, .1, 1.7), Hydrology.Rational(3, .8, 15, new Rain(60), 60, 1)).Over);
    }
    internal static PipeNetwork Net()
    {
        NetStruct M(string n, double x, double y, double rim, double ha, StructKind k = StructKind.Manhole) => new(n, k, x, y, rim) { Area = ha, C = .8, Tc = 10, Auto = false }; var n = new PipeNetwork("N", new[] { M("A", 0, 0, 12, .8), M("B", 60, 0, 11.6, .5), M("C", 120, 0, 11.2, .6), M("D", 60, 50, 12, .7), M("O", 190, 0, 10.6, 0, StructKind.Outfall) }, new NetPipe[] { new("P1", "A", "B", .3, 0, 0), new("P2", "B", "C", .3, 0, 0), new("P3", "D", "B", .3, 0, 0), new("P4", "C", "O", .3, 0, 0) }) { Rain = new(1000, 10, .8) }; return Drainage.Resize(n, null).N;
    }
    [Fact]
    public void Swmm_file_has_every_part_and_the_peaks_of_the_analysis()
    {
        var n = Net(); var t = Swmm.Write(n, true, n.Rain, 60, 5); foreach (var x in new[] { "[JUNCTIONS]", "[OUTFALLS]", "[CONDUITS]", "[XSECTIONS]", "[INFLOWS]", "[COORDINATES]" }) Assert.Contains(x, t); double q = t[t.IndexOf("[INFLOWS]")..t.IndexOf("[REPORT]")].Split('\n').Where(l => l.Contains("FLOW ")).Sum(l => double.Parse(l.Trim().Split("  ")[^1], Geo.Inv)); Assert.Equal(Drainage.Analyze(n).Pipes[^1].Q * 1000, q, 3); var s = Swmm.Write(n, false, n.Rain, 60, 5); Assert.Contains("[RAINGAGES]", s); Assert.Contains("[SUBCATCHMENTS]", s);
        Assert.Throws<InvalidDataException>(() => Swmm.Write(n with { S = n.S, P = n.P.Append(new("P5", "D", "O", .3, 9, 8)).Where(p => p.Name != "P3").ToArray() }, true, n.Rain, 60, 5)); if (Environment.GetEnvironmentVariable("SWMM_OUT") is { } d) { File.WriteAllText(Path.Combine(d, "steady.inp"), t); File.WriteAllText(Path.Combine(d, "storm.inp"), s); File.WriteAllLines(Path.Combine(d, "ours.txt"), Drainage.Analyze(n).Pipes.Select(f => FormattableString.Invariant($"{f.P.Name} {f.Q * 1000:0.00} {f.V:0.000} {f.Depth:0.000} {f.H0:0.000} {f.P.D}"))); }
    }
    [Fact]
    public void Rain_and_catchments_are_saved_and_a_moved_structure_loses_its_outline()
    {
        var b = new Basin(new Pt[] { new(0, 0), new(9, 0), new(9, 9) }, new Pt3[] { new(9, 9, 5), new(0, 0, 4) }); var n = Net(); n = n with { S = n.S.Select((s, i) => i == 0 ? s with { Basin = b } : s).ToArray() }; var p = new Project(); p.Networks.Add(n); p.Storms.AddRange(Idf.Read("min 2 10\n5 80 120\n10 60 95\n30 35 58\n60 21 36")); var q = Project.FromJson(p.ToJson()); Assert.Contains("\"Version\":12", p.ToJson().Replace(" ", "")); Assert.Equal(b.Ring, q.Networks[0].S[0].Basin!.Ring); Assert.Equal(b.Path, q.Networks[0].S[0].Basin!.Path); Assert.Equal(p.Storms[1].Rain, q.Storms[1].Rain); Assert.Equal(p.Storms[1].I, q.Storms[1].I); Assert.Contains(Drainage.Draw(n, 1, true), e => e.Layer == Drainage.BasinLayer);
        var a = n.S[0]; Assert.Null(Drainage.Rename(n, a, a with { X = 5 }).S[0].Basin); Assert.Null(Drainage.Rename(n, a, a with { Area = 5 }).S[0].Basin); Assert.NotNull(Drainage.Rename(n, a, a with { Rim = 5 }).S[0].Basin); Assert.Throws<InvalidDataException>(() => Project.FromJson(p.ToJson().Replace("\"Rain\"", "\"Rein\"")));
    }
    [Fact]
    public void Water_line_of_the_analysis_runs_in_the_profile()
    {
        var n = Net(); var al = new Alignment(new Pi[] { new(-10, 0), new(200, 0) }, 0); var f = Drainage.Analyze(n); var w = new List<(double S, double Z)>(); Drainage.Onto(n, al, 10, f, w); Assert.Equal(9, w.Count); Assert.Equal(f.Pipes.First(p => p.P.Name == "P1").H0, w.First(q => Math.Abs(q.S - 10) < 1e-6).Z, 9); Assert.All(w.Where(q => !double.IsNaN(q.Z)), q => Assert.InRange(q.Z, 8, 12));
    }
}
