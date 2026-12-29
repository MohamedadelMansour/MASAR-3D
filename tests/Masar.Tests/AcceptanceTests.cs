using Masar.App;
using Masar.Core;
namespace Masar.Tests;

public class AcceptanceTests
{
    static Surface Flat(double z, double x0 = -100, double x1 = 1100) => Surface.Build(new Pt3[] { new(x0, -100, z), new(x1, -100, z), new(x1, 100, z), new(x0, 100, z), new((x0 + x1) / 2, 7, z) }, new List<IReadOnlyList<Pt3>>());
    static readonly PaveLayer[] Lay = { new("Asphalt", .05), new("Base", .15), new("Base", .20) };
    static Part[] Side => new Part[] { new("Lane", 4, -2) { Layers = Lay }, new("Shoulder", 1, -4) { Layers = new[] { new PaveLayer("Base", .15) } } };
    /// <summary>1000 m, 4 m lanes with 5 + 15 + 20 cm, 1 m shoulders with 15 cm; a vertical curve in the middle.</summary>
    static Road Rd(double interval = 20) => new("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, 10), new(500, 20, 200), new(1000, 10) }, Interval = interval, Section = new() { DitchDepth = 0, CutSlope = 1, FillSlope = 2, Right = Side, Left = Side } };
    static (Corridor C, Alignment Al, LayerLevels L, Profile P) Calc(Road r, Surface? g = null) { var c = Corridor.Build(r, g ?? Flat(12)); var p = new Profile(r.Pvis); return (c, Alignment.Of(r), new(c, p), p); }
    static SurveyPoint Pt_(int i, double e, double n, double z) => new($"{i}", n, e, z);

    [Fact]
    public void Level_of_every_layer_is_exact_between_sections_and_on_a_vertical_curve()
    {
        var (_, _, l, p) = Calc(Rd(50)); Assert.Equal(new[] { LayerLevels.Finished, "Asphalt", "Base", "Base 2", LayerLevels.Formation }, l.Items);
        foreach (var s in new[] { 3.7, 412.3, 487.9, 500, 533.3, 999 }) { double z = p.ZAt(s)!.Value; void Eq(string i, double x, double d) => Assert.Equal(z + d, l.At(i, s, x)!.Value, 6); Eq(LayerLevels.Finished, 3, -.06); Eq("Asphalt", -3, -.06); Eq("Base", 3, -.11); Eq("Base 2", 3, -.26); Eq(LayerLevels.Formation, 3, -.46); Eq("Base", -4.5, -.10); Eq(LayerLevels.Formation, 4.5, -.25); Eq(LayerLevels.Finished, 0, 0); }
        Assert.Null(l.At("Asphalt", 100, 4.5)); Assert.NotNull(l.At("Asphalt", 100, 4.05)); Assert.Null(l.At(LayerLevels.Finished, 100, 5.3)); Assert.Null(l.At("Asphalt", 1200, 0));
    }
    [Fact]
    public void Level_follows_a_widening_and_stops_at_a_region()
    {
        var part = new Part[] { new("Lane", 4, -2) { Layers = Lay, Target = "Edge" } }; var r = Rd(50) with { Section = Rd().Section with { Right = part, Left = Side }, Offsets = new[] { new OffsetLine("Edge", 4) { Widths = new Widening[] { new(300, 400, 2, 100, 100) } } }, Regions = new[] { new Region(600, 700, "") } };
        var (_, _, l, p) = Calc(r); Assert.Equal(p.ZAt(250)!.Value - .02 * 4.9, l.At("Asphalt", 250, 4.9)!.Value, 6); Assert.Null(l.At("Asphalt", 250, 5.2)); Assert.NotNull(l.At("Asphalt", 350, 5.9)); Assert.Null(l.At("Asphalt", 650, 1)); Assert.NotNull(l.At("Asphalt", 599, 1)); Assert.NotNull(l.At("Asphalt", 701, 1));
    }

    static List<SurveyPoint> Grid(LayerLevels l, string item, double a, double b, Func<double, double, double> off, double step = 10) { var r = new List<SurveyPoint>(); int i = 1; for (double s = a; s <= b + 1e-9; s += step) foreach (var x in new[] { -3.5, 0, 3.5 }) r.Add(Pt_(i++, s, -x, l.At(item, s, x)!.Value + off(s, x))); return r; }
    static Inspection Insp(LayerLevels l, Alignment al, string item, double a, double b, string date, Func<double, double, double>? off = null, IEnumerable<Inspection>? before = null) { var (p, on) = Acceptance.Measure(Grid(l, item, a, b, off ?? ((_, _) => 0)), item, al, l, before ?? Array.Empty<Inspection>()); return new($"{item} {a}", "R", item, date, a, b, 0) { Points = p, On = on }; }
    [Fact]
    public void Tolerances_and_share_decide()
    {
        var (_, al, l, _) = Calc(Rd()); var i = Insp(l, al, "Base", 100, 190, "2026-01-05", (s, x) => s == 100 && x == 0 ? .013 : .008); Assert.Equal(30, i.Judged().Count); Assert.Equal(1, i.Judged().Count(p => !i.Good(p))); Assert.False(i.Accepted()); Assert.True((i with { Share = 95 }).Accepted()); Assert.True((i with { Up = .013 }).Accepted()); Assert.False((i with { Up = .013, Decision = "Rejected" }).Accepted()); Assert.True((i with { Decision = "Accepted" }).Accepted());
        Assert.Equal(20, (i with { Side = 1 }).Judged().Count); Assert.True((i with { From = 105 }).Accepted()); Assert.Equal(10, i.Gap(), 6); Assert.Equal(60, (i with { To = 250 }).Gap(), 6); Assert.False((i with { From = 300, To = 400 }).Accepted()); Assert.NotNull((i with { Date = "5/1/2026" }).Error()); Assert.NotNull((i with { To = 100 }).Error());
        Assert.Equal("out", Acceptance.PointTable(i, Geo.Sta)[1][^1]); Assert.Contains(Acceptance.Summary(i, Geo.Sta), r => r[1].StartsWith("REJECTED"));
    }
    [Fact]
    public void Thickness_comes_from_the_layer_below()
    {
        var (_, al, l, _) = Calc(Rd()); var low = Insp(l, al, "Base 2", 100, 200, "2026-01-01", (_, _) => .009); var up = Insp(l, al, "Base", 100, 200, "2026-01-05", (_, _) => -.009, new[] { low }); Assert.Equal("Base 2", up.On); Assert.All(up.Judged().Where(p => p.S > 101 && p.S < 199), p => { Assert.Equal(.132, p.Thick!.Value, 3); Assert.Equal(.15, p.DesignThick!.Value, 6); });
        Assert.True(up.Accepted()); Assert.False((up with { Thin = .015 }).Accepted()); Assert.True((up with { Thin = .02 }).Accepted());
        // a layer in between was not measured: the thickness spans both
        var top = Insp(l, al, "Asphalt", 100, 200, "2026-01-09", null, new[] { low }); Assert.Equal("Base 2", top.On); Assert.Equal(.20, top.Judged()[4].DesignThick!.Value, 6);
        Assert.Equal(0, Acceptance.Changed(up, l)!.Value, 6); var moved = Calc(Rd() with { Pvis = new Pvi[] { new(0, 10.02), new(500, 20.02, 200), new(1000, 10.02) } }); Assert.Equal(.02, Acceptance.Changed(up, moved.L)!.Value, 6);
    }
    [Fact]
    public void A_later_inspection_replaces_the_stretch()
    {
        static Inspection I(double a, double b, string d, bool ok, int side = 0) => new("x", "R", "Base", d, a, b, side) { Decision = ok ? "Accepted" : "Rejected" }; var all = new[] { I(0, 100, "2026-01-01", true), I(80, 200, "2026-01-02", true), I(50, 60, "2026-01-03", false, 1), I(300, 400, "2026-02-01", true) };
        Assert.Equal(new[] { (0.0, 200.0), (300.0, 400.0) }, Acceptance.Ranges(all, "R", "Base", -1)); Assert.Equal(new[] { (0.0, 50.0), (60.0, 200.0) }, Acceptance.Ranges(all, "R", "Base", 1, "2026-01-31")); Assert.Empty(Acceptance.Ranges(all, "R", "Base", 1, "2025-12-31"));
    }

    [Fact]
    public void Quantities_of_stretches_add_up_to_the_whole()
    {
        var r = Rd(); var (c, _, _, _) = Calc(r); var all = new[] { (-1e9, 1e9) }; var (n, _, t) = c.Materials(); double Q(string i, int side = 0, string u = "m3", params (double, double)[] g) => Acceptance.Quantity(c, i, u, side, g.Length == 0 ? all : g);
        Assert.Equal(t[n.IndexOf("Asphalt")], Q("Asphalt"), 6); Assert.Equal(t[n.IndexOf("Base")], Q("Base") + Q("Base 2"), 6); Assert.Equal(8 * .05 * 37.5, Q("Asphalt", 0, "m3", (3, 40.5)), 6); Assert.Equal(5 * 37.5, Q("Base", 1, "m2", (3, 40.5)), 6);
        foreach (var i in new[] { "Cut", "Fill" }) { Assert.Equal(i == "Cut" ? c.Cut : c.Fill, Q(i), 6); Assert.Equal(Q(i), Q(i, 1) + Q(i, -1), 6); Assert.Equal(Q(i), Q(i, 0, "m3", (0, 333.3)) + Q(i, 0, "m3", (333.3, 1000)), 6); }
        // ground that falls to the right: the halves differ, their sum does not
        var tilt = Surface.Build(new Pt3[] { new(-100, -100, 5), new(1100, -100, 5), new(1100, 100, 19), new(-100, 100, 19) }, new List<IReadOnlyList<Pt3>>()); var k = Corridor.Build(r, tilt); Assert.True(k.Cut > 100); double R = Acceptance.Quantity(k, "Cut", "m3", 1, all), L = Acceptance.Quantity(k, "Cut", "m3", -1, all); Assert.True(L > R); Assert.Equal(k.Cut, L + R, 6);
    }
    [Fact]
    public void Earthwork_from_a_survey_counts_only_up_to_the_design()
    {
        // level road 3 m below the ground, 10 m wide, slopes 1:1, no pavement
        var one = new Part[] { new("Lane", 5, 0) }; var r = new Road("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, 7), new(1000, 7) }, Section = new() { DitchDepth = 0, CutSlope = 1, FillSlope = 2, Right = one, Left = one } }; var g = Flat(10); var c = Corridor.Build(r, g); var al = Alignment.Of(r); Assert.Equal(39 * 1000, c.Cut, 3);
        // dug 1 m everywhere: 1 m of the trapezoid from the top, where it is 16 to 14 m wide
        var e = Acceptance.Surveyed(c, al, Flat(9)); Assert.Equal(15 * 1000, e.Cut, 3); Assert.Equal(0, e.Fill, 6); Assert.Equal(1000, e.OverCut, 3); // level 9 also cuts into the side slopes: a triangle of half a square metre on each side
        Assert.Equal(0, e.Missing, 6);
        var deep = Acceptance.Surveyed(c, al, Flat(6.5)); Assert.Equal(c.Cut, deep.Cut, 3); Assert.Equal((10 * .5 + 2 * (3.5 * 3.5 - .5 * .5) / 2) * 1000, deep.OverCut, 3); Assert.Equal(0, Acceptance.Surveyed(c, al, g).Cut, 6); var part = Acceptance.Surveyed(c, al, Flat(9, -100, 500)); Assert.InRange(part.Cut, 15 * 499, 15 * 520); Assert.InRange(part.Missing, 480, 520);
        // embankment of 3 m, filled to 1 m: bottom metre between 22 and 18 m wide
        var f = Corridor.Build(r with { Pvis = new Pvi[] { new(0, 13), new(1000, 13) } }, g); var up = Acceptance.Surveyed(f, al, Flat(11)); Assert.Equal(20 * 1000, up.Fill, 3); Assert.Equal(0, up.Cut, 6); Assert.Equal(f.Fill, Acceptance.Surveyed(f, al, new Surface(f.Terrain(true).V, f.Terrain(true).T)).Fill, 0);
    }
    [Fact]
    public void Certificates_follow_each_other()
    {
        var (c, al, l, _) = Calc(Rd()); var w = new[] { new Acceptance.RoadWork("R", c, al, l) }; var ck = new List<Inspection> { Insp(l, al, LayerLevels.Formation, 0, 500, "2026-01-10"), Insp(l, al, "Base", 0, 300, "2026-01-20") }; var rates = new List<PayItem> { new("Base", "m2", 0, 100), new("Asphalt", "t", 2.4, 1500), new("Cut", "m3", 0, 40) }; var none = Array.Empty<Certificate>();
        var (a, n) = Acceptance.Certify(w, ck, rates, none, "2026-01-31", null, ""); Assert.Empty(n); Assert.Equal(1, a.No); CertLine L(Certificate x, string i) => x.Lines.Single(q => q.Item == i); Assert.Equal(3000, L(a, "Base").ToDate, 6); Assert.Equal(10000, L(a, "Base").Design, 6); Assert.Equal(300000, L(a, "Base").Amount(), 4); Assert.Equal(0, L(a, "Asphalt").ToDate); Assert.Equal(8 * .05 * 1000 * 2.4, L(a, "Asphalt").Design, 6); Assert.Equal(Acceptance.Quantity(c, "Cut", "m3", 0, new[] { (0.0, 500.0) }), L(a, "Cut").ToDate, 6);
        ck.Add(Insp(l, al, "Base", 280, 600, "2026-02-10")); ck.Add(Insp(l, al, "Asphalt", 0, 100, "2026-02-20")); rates[0] = rates[0] with { Rate = 110 }; var (b, m) = Acceptance.Certify(w, ck, rates, new[] { a }, "2026-02-28", null, ""); Assert.Single(m); Assert.Contains("rate changed", m[0]); Assert.Equal(3000, L(b, "Base").Previous, 6); Assert.Equal(3000, L(b, "Base").This(), 6); Assert.Equal(300000 + 330000, L(b, "Base").AmountToDate(), 4); Assert.Equal(96, L(b, "Asphalt").This(), 6);
        Assert.Throws<InvalidDataException>(() => Acceptance.Certify(w, ck, rates, new[] { a, b }, "2026-01-31", null, "")); rates[0] = rates[0] with { Unit = "m3" }; Assert.Contains("PAYITEMS", Assert.Throws<InvalidDataException>(() => Acceptance.Certify(w, ck, rates, new[] { a, b }, "2026-03-31", null, "")).Message); rates[0] = rates[0] with { Unit = "m2" };
        ck.Add(ck[1] with { Date = "2026-03-01", From = 0, To = 50, Decision = "Rejected" }); var (d, k) = Acceptance.Certify(w, ck, rates, new[] { a, b }, "2026-03-31", null, ""); Assert.Equal(-500, L(d, "Base").This(), 6); Assert.Contains(k, x => x.Contains("less than"));
        var (g, o) = Acceptance.Certify(Array.Empty<Acceptance.RoadWork>(), ck, rates, new[] { a, b }, "2026-03-31", null, ""); Assert.Equal(b.Lines.Sum(x => x.AmountToDate()), g.Lines.Sum(x => x.AmountToDate()), 4); Assert.Equal(0, g.Lines.Sum(x => x.Amount()), 6); Assert.Contains(o, x => x.Contains("not in the design"));
        var t = Acceptance.CertTable(b); Assert.Equal("Total", t[^1][0]); Assert.Equal(b.Lines.Sum(x => x.Amount()).ToString("0.00", Geo.Inv), t[^1][^2]);
        var p = new Project(); p.Roads.Add(Rd()); p.Checks.AddRange(ck); p.Rates.AddRange(rates); p.Certificates.AddRange(new[] { a, b }); var q = Project.FromJson(p.ToJson()); Assert.Equal(Project.FileVersion, q.Version); Assert.Equal(ck[1].Points, q.Checks[1].Points); Assert.Equal(b.Lines, q.Certificates[1].Lines); Assert.Equal(rates, q.Rates);
        var bad = p.ToJson().Replace("\"Date\":\"2026-01-10\"", "\"Date\":\"soon\""); Assert.Throws<InvalidDataException>(() => Project.FromJson(bad));
    }
    [Fact]
    public void Quantities_are_checked_by_closer_sections_and_by_triangles()
    {
        // a ridge 8 m wide between two sections that are 100 m apart is missed
        var v = new List<Pt3>(); for (int i = -10; i <= 110; i++) foreach (var y in new[] { -60, 0, 60 }) v.Add(new(i * 10, y, i == 25 ? 16 : 12)); var g = Surface.Build(v, new List<IReadOnlyList<Pt3>>()); var r = Rd(100) with { Pvis = new Pvi[] { new(0, 10), new(1000, 10) } }; var c = Corridor.Build(r, g); var q = Acceptance.Check(r, c, g, x => Corridor.Build(x, g)); Assert.Equal(25, q.Step); Assert.Empty(q.Lost);
        var row = q.Rows.Single(x => x.Item == "Cut" && x.From == 200); Assert.True(row.Dense > row.Used * 1.05); var flat = q.Rows.Single(x => x.Item == "Cut" && x.From == 600); Assert.Equal(flat.Used, flat.Dense, 3); var fine = Acceptance.Check(r with { Interval = 5 }, Corridor.Build(r with { Interval = 5 }, g), g, x => Corridor.Build(x, g)); var cut = fine.Total.Single(x => x.Item == "Cut"); Assert.InRange(cut.Used / fine.Tin!.Value.Cut, .995, 1.005); Assert.Equal(c.Cut, q.Total[0].Used, 6);
        var hole = Corridor.Build(r, Flat(12, -100, 450)); var h = Acceptance.Check(r, hole, Flat(12, -100, 450), x => Corridor.Build(x, Flat(12, -100, 450))); Assert.Equal((400.0, 1000.0), h.Lost.Single());
    }
}
