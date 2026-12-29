using Masar.Core;
using Xunit.Abstractions;
namespace Masar.Tests;

public class EconomyTests
{
    readonly ITestOutputHelper say; public EconomyTests(ITestOutputHelper s) => say = s;
    static readonly EarthPrices Pr = new(30, 20, 60, 15, 8);
    static VolRow Row(double s, double c, double f) => new(s, 0, 0, 0, 0, c, f, c - f);
    static Surface Hills(double amp, double len = 2000, double tilt = 0) { var p = new List<Pt3>(); for (int i = -2; i <= len / 20 + 2; i++) for (int j = -4; j <= 4; j++) { double x = i * 20, y = j * 20; p.Add(new(x, y, 50 + amp * Math.Sin(x / 320) + amp * .4 * Math.Sin(x / 95) + tilt * y)); } return Surface.Build(p.ToArray(), new List<IReadOnlyList<Pt3>>()); }
    static Road Rd(double len = 2000, Pvi[]? v = null) => new("R", new Pi[] { new(0, 0), new(len, 0) }) { Pvis = v ?? Array.Empty<Pvi>(), Speed = 80, MaxGrade = 5, Interval = 20, FillFactor = 1.1 };
    static readonly GradeLimits Lim = new(80, 5, 0, 150);

    [Fact]
    public void Earth_is_carried_until_borrowing_and_wasting_are_cheaper()
    {
        // 1000 m3 dug at the start, needed after 1 km: 8 per m3 to carry against 75 to borrow and throw away
        var v = new[] { Row(0, 0, 0), Row(.001, 1000, 0), Row(1000, 1000, 0), Row(1000.001, 1000, 1000) }; var b = Economy.Bill(v, 1, Pr); Assert.Equal(1000, b.Haul, 1); Assert.Equal(0, b.Borrow, 6); Assert.Equal(0, b.Waste, 6); Assert.Equal(50000 + 8000, b.Cost, 0);
        b = Economy.Bill(v, 1, Pr with { Haul = 80 }); Assert.Equal(0, b.Haul, 1); Assert.Equal(1000, b.Borrow, 6); Assert.Equal(1000, b.Waste, 6);
        b = Economy.Bill(new[] { Row(0, 0, 0), Row(100, 500, 0) }, 1, Pr); Assert.Equal(500, b.Waste, 6); Assert.Equal(0, b.Haul, 6); b = Economy.Bill(new[] { Row(0, 0, 0), Row(100, 0, 500) }, 1.2, Pr); Assert.Equal(600, b.Borrow, 6);
        b = Economy.Bill(v, 1, Pr with { Usable = .4 }); Assert.Equal(600, b.Waste, 3); Assert.Equal(600, b.Borrow, 3); Assert.Equal(400, b.Haul, 1);
    }
    [Fact]
    public void Haul_is_the_cheapest_there_is()
    {
        // against a plain search over whole numbers of cubic metres
        var r = new Random(5); for (int n = 0; n < 200; n++)
        {
            int k = 7; var d = Enumerable.Range(0, k).Select(_ => (double)r.Next(1, 9)).ToArray(); var m = Enumerable.Range(0, k).Select(_ => (double)r.Next(-6, 7)).ToArray(); double end = r.Next(-6, 7), h = r.Next(0, 5), w = r.Next(0, 20), b = r.Next(1, 20); var s = new HaulSolver(k); var got = s.Run(d, m, end, h, w, b);
            double Tv(double a, double c) => c > a ? w * (c - a) : b * (a - c); var best = Enumerable.Range(-8, 17).ToDictionary(u => u, u => Tv(0, u)); for (int i = 0; i < k; i++) best = best.Keys.ToDictionary(u => u, u => (i == 0 ? best[u] : best.Min(q => q.Value + Tv(q.Key, u))) + h * d[i] * Math.Abs(u - m[i])); double want = best.Min(q => q.Value + Tv(q.Key, end)); Assert.Equal(want, got, 6);
            var (pw, pb, pq) = s.Parts(d, m, end); Assert.Equal(got, pw * w + pb * b + pq * h, 6); Assert.Equal(end, pw - pb, 6);
        }
    }
    static (Economy.Areas A, Economy.Found F, EarthBill B, Corridor C) Go(Road r, Surface g, GradeLimits l, EarthPrices p, double? z0 = null, double? z1 = null, double from = double.MinValue, double to = double.MaxValue)
    { double e = Alignment.Of(r).End; var a = Economy.Areas.Make(r, g, null, null, l, 0, e); var f = Economy.Search(a, p, l, r.FillFactor, r.Pvis, from, to, z0, z1, default, .1); var c = Corridor.Build(r with { Pvis = f.V }, g); return (a, f, Economy.Bill(c.Volumes, r.FillFactor, p), c); }
    [Fact]
    public void Cheaper_than_the_usual_ways_and_within_the_limits()
    {
        var g = Hills(8, 2000, .03); var r = Rd(); var t = System.Diagnostics.Stopwatch.StartNew(); var (a, f, b, c) = Go(r, g, Lim, Pr); say.WriteLine($"{t.ElapsedMilliseconds} ms, {f.Tried} tried, {f.V.Length} PVIs, {b}"); Assert.Equal(0, f.Broken, 6); Assert.Empty(Economy.Broken(f.V, Lim, a, Geo.Sta)); Assert.InRange(f.Cost / b.Cost, .985, 1.015); Assert.True(new Profile(f.V).Valid);
        foreach (var step in new[] { 150.0, 200, 300, 400 }) { int n = (int)(2000 / step); var v = Grade.MinCurves(Grade.Fit(Export.GroundProfile(Alignment.Of(r), g), Enumerable.Range(0, n + 1).Select(i => 2000.0 * i / n).ToArray(), false), 80, true).V; var o = Economy.Bill(Corridor.Build(r with { Pvis = v }, g).Volumes, 1.1, Pr); var bad = Economy.Broken(v, Lim, a, Geo.Sta).Count; say.WriteLine($"fit {step}: {o.Cost:0} broken {bad}"); if (bad == 0) Assert.True(b.Cost < o.Cost); }
        var again = Economy.Search(a, Pr, Lim, 1.1, r.Pvis, double.MinValue, double.MaxValue, null, null, default, .1); Assert.Equal(f.V, again.V);
    }
    [Fact]
    public void Flat_ground_needs_nothing()
    {
        // the pavement box is dug anyway; with dear fill the road stays where digging and filling cost least
        var g = Hills(0); var (_, f, b, _) = Go(Rd(), g, Lim, Pr); Assert.Equal(0, f.Broken, 6); var lift = Enumerable.Range(-20, 60).Min(i => Economy.Bill(Corridor.Build(Rd(v: new Pvi[] { new(0, 50 + i * .02), new(2000, 50 + i * .02) }), g).Volumes, 1.1, Pr).Cost); say.WriteLine($"{b.Cost:0} {lift:0} {f.V.Length}"); Assert.True(b.Cost <= lift * 1.01);
    }
    [Fact]
    public void Levels_depths_and_the_part_outside_are_kept()
    {
        var g = Hills(8); var l = Lim with { MinGrade = .5, Cut = 5, Fill = 6, Rules = new[] { new LevelRule(700, 700, 55, 0), new LevelRule(1200, 1400, 46, 1) } }; var (a, f, _, _) = Go(Rd(), g, l, Pr, 50, 52); say.WriteLine(string.Join(" | ", Economy.Broken(f.V, l, a, Geo.Sta))); Assert.Empty(Economy.Broken(f.V, l, a, Geo.Sta)); var p = new Profile(f.V); Assert.Equal(50, f.V[0].Z); Assert.Equal(52, f.V[^1].Z); Assert.Equal(55, p.ZAt(700)!.Value, 2);
        var old = new Pvi[] { new(0, 50), new(300, 56, 100), new(900, 52, 100), new(1600, 48, 100), new(2000, 50) }; var (_, q, _, _) = Go(Rd(v: old), g, Lim, Pr, null, null, 500, 1500); Assert.Equal(old[0], q.V[0]); Assert.Equal((300.0, 56.0), (q.V[1].S, q.V[1].Z)); Assert.Equal((1600.0, 48.0), (q.V[^2].S, q.V[^2].Z)); Assert.Equal(old[^1], q.V[^1]);
        var no = l with { Rules = new[] { new LevelRule(100, 100, 50, 0), new LevelRule(200, 200, 90, 0) } }; var (a2, x, _, _) = Go(Rd(), g, no, Pr); Assert.True(x.Broken > 0); Assert.NotEmpty(Economy.Broken(x.V, no, a2, Geo.Sta));
    }
    [Fact]
    public void Level_text_is_read()
    {
        double St(string s) => double.Parse(s.Replace("+", ""), Geo.Inv); var r = Economy.Rules("0+250 = 12.5; 1+100 > 14; 0+500 to 0+300 < 11", St); Assert.Equal(new LevelRule(250, 250, 12.5, 0), r[0]); Assert.Equal(1, r[1].Side); Assert.Equal(new LevelRule(300, 500, 11, -1), r[2]); Assert.Empty(Economy.Rules(" ", St)); Assert.Throws<InvalidDataException>(() => Economy.Rules("0+250 12", St)); Assert.Throws<InvalidDataException>(() => Economy.Rules("0+250 = x", St));
    }
}
