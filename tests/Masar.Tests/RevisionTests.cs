using Masar.Core;
namespace Masar.Tests;

public class RevisionTests
{
    /// <summary>Uneven ground, so that every move shows in the volumes.</summary>
    static Surface Hill(double up = 0) { var p = new List<Pt3>(); for (int i = -10; i <= 60; i++) for (int j = -20; j <= 20; j++) { double x = i * 25, y = j * 20; p.Add(new(x + j % 2, y, 12 + up + 3 * Math.Sin(x / 130) + y * .02)); } return Surface.Build(p, new List<IReadOnlyList<Pt3>>()); }
    static readonly Surface G = Hill();
    static Part[] Side(double w = 4) => new Part[] { new("Lane", w, -2) { Super = true, Layers = new PaveLayer[] { new("Asphalt", .05), new("Base", .2) } }, new("Shoulder", 1, -4) { Layers = new PaveLayer[] { new("Base", .2) } } };
    static Road Rd() => new("R", new Pi[] { new(0, 0), new(1000, 0) }) { Pvis = new Pvi[] { new(0, 10), new(500, 20, 200), new(1000, 10) }, Section = new() { Right = Side(), Left = Side() } };
    static DesignState St(Road r, Surface? g = null, params Junction[] j) { var p = new Project(); p.Roads.Add(r); p.Junctions.AddRange(j); return DesignState.Of(p, g ?? G, "x"); }
    static Compare.Result Run(Road a, Road b, Surface? ga = null, Surface? gb = null, params PayItem[] pay)
    {
        var r = Compare.Run(St(a, ga), a, St(b, gb), b, pay); var ca = Corridor.Build(a, ga ?? G); var cb = Corridor.Build(b, gb ?? G); Assert.Equal(ca.Cut, r.Items[0].Old, 4); Assert.Equal(cb.Cut, r.Items[0].New, 4); Assert.Equal(ca.Fill, r.Items[1].Old, 4); Assert.Equal(cb.Fill, r.Items[1].New, 4);
        for (int i = 0; i < r.Items.Count; i++) { Assert.Equal(r.Items[i].Diff, r.Causes.Sum(c => c.Diff[i]), 4); if (r.Causes.Count > 0) Assert.Equal(r.Items[i].Diff, r.Stretches.Sum(s => s.Sum(i)), 4); } return r;
    }

    [Fact]
    public void Nothing_changed_gives_no_cause() { var r = Run(Rd(), Rd(), G, Hill()); Assert.Empty(r.Causes); Assert.Empty(r.Changes); Assert.All(r.Items, i => Assert.Equal(0, i.Diff, 9)); }
    [Fact]
    public void Raised_profile_is_the_only_cause_and_is_told_with_its_amount()
    {
        var a = Rd(); var r = Run(a, a with { Pvis = a.Pvis.Select(p => p with { Z = p.Z + .5 }).ToArray(), Speed = 80 }); Assert.Equal(Compare.Prof, Assert.Single(r.Causes).Name); Assert.True(r.Items[1].Diff > 0 && r.Items[0].Diff < 0); Assert.Equal(0, r.Items[2].Diff, 6); Assert.Contains(r.Changes, c => c.What.Contains("highest rise") && c.New.StartsWith("+0.500 m")); Assert.DoesNotContain(r.Changes, c => c.What.Contains("drop")); Assert.Equal(10, r.Stretches.Count);
    }
    [Fact]
    public void Every_change_together_adds_up_and_each_has_its_own_line()
    {
        var a = Rd() with { Super = new SuperPoint[] { new(300, -2, -2), new(600, -2, -2) }, Regions = new Region[] { new(800, 850, "") }, Offsets = new[] { new OffsetLine("Edge", 6) } };
        var b = a with { Pis = new Pi[] { new(0, 0), new(500, 12, 800), new(1000, 0) }, Pvis = new Pvi[] { new(0, 10), new(480, 19, 200), new(1000, 11) }, Section = a.Section with { Right = Side(4.5), CutSlope = 2 }, Super = new SuperPoint[] { new(300, -2, -2), new(450, 4, -4), new(600, -2, -2) }, Regions = new Region[] { new(780, 850, "") }, Offsets = new[] { new OffsetLine("Edge", 7) }, Interval = 10 };
        var r = Run(a, b, G, Hill(.2)); Assert.Equal(new[] { Compare.Ground_, Compare.Align, Compare.Prof, Compare.Sect, Compare.Reg, Compare.Wide, Compare.Super, Compare.Count }, r.Causes.Select(c => c.Name)); Assert.All(r.Causes[5].Diff, d => Assert.Equal(0, d, 6)); Assert.True(r.Causes[4].Diff[2] < 0);
        Assert.Contains(r.Changes, c => c.Cause == Compare.Sect && c.What == "Main, Right, Lane, W" && c.Old == "4" && c.New == "4.5"); Assert.Contains(r.Changes, c => c.Cause == Compare.Ground_ && c.New.StartsWith("+0.200 m")); Assert.Contains(r.Changes, c => c.Cause == Compare.Reg && c.What == "Region 1, From" && c.New == "780");
        var t = Compare.Tables(new() { r }, "A", "B", 1, Array.Empty<string>()); Assert.All(t, q => Assert.All(q.Rows, w => Assert.Equal(q.Head.Length, w.Length))); Assert.NotEmpty(Compare.Draw(r, 1, 2));
    }
    [Fact]
    public void Road_made_longer_at_its_start_is_not_blamed_on_the_profile()
    {
        // the same line, with 137 m more before the old start: all stations move
        var a = Rd(); var b = a with { Pis = new Pi[] { new(-137, 0), new(1000, 0) }, Pvis = new Pvi[] { new(0, 10 - 137 * .02), new(637, 20, 200), new(1137, 10) } }; var r = Run(a, b); Assert.Equal(new[] { Compare.Align, Compare.Prof }, r.Causes.Select(c => c.Name));
        double all = Math.Abs(r.Causes[0].Diff[0]) + Math.Abs(r.Causes[0].Diff[1]), rest = Math.Abs(r.Causes[1].Diff[0]) + Math.Abs(r.Causes[1].Diff[1]); Assert.True(all > 100 && rest < all * .01, $"{all} {rest}"); Assert.All(r.Stretches.Where(s => s.From >= 200), s => Assert.True(Math.Abs(s.Sum(0)) + Math.Abs(s.Sum(1)) < 40, $"{s.From} {s.Sum(0)} {s.Sum(1)}"));
    }
    [Fact]
    public void Road_led_far_away_in_the_middle_keeps_that_part_in_one_stretch()
    {
        var a = Rd(); var b = a with { Pis = new Pi[] { new(0, 0), new(300, 0), new(500, 200), new(700, 0), new(1000, 0) }, Pvis = new Pvi[] { new(0, 10), new(580, 20, 200), new(1165, 10) } }; var r = Run(a, b); var big = r.Stretches.Single(s => s.To - s.From > 250); Assert.True(big.From <= 400 && big.To >= 800); Assert.Contains(r.Changes, c => c.What.StartsWith("Length without"));
    }
    [Fact]
    public void Same_places_are_found_on_both_alignments()
    {
        var a = Alignment.Of(Rd()); var b = Alignment.Of(Rd() with { Pis = new Pi[] { new(100, 0), new(500, 30, 600), new(1000, 0) }, Start = 50 }); var m = new StationMap(a, b, false); foreach (var t in new[] { 50, 213.3, 480, 901 }) { double s = m.Old(t)!.Value; Assert.Equal(a.Project(b.At(t).P).S, s, 2); Assert.Equal(t, m.New(s), 3); } Assert.Null(m.Old(20)); Assert.InRange(Math.Abs(m.Off), 25, 30); Assert.Equal(-50, m.New(0), 3);
    }
    [Fact]
    public void Change_that_cannot_stand_alone_is_told_with_the_next_one()
    {
        var a = Rd() with { Assemblies = new[] { new NamedAssembly("Old", Rd().Section) }, Regions = new Region[] { new(200, 400, "Old") } }; var b = a with { Assemblies = new[] { new NamedAssembly("New", Rd().Section with { FillSlope = 3 }) }, Regions = new Region[] { new(200, 400, "New") } }; Assert.Equal($"{Compare.Sect} + {Compare.Reg}", Assert.Single(Run(a, b).Causes).Name);
    }
    [Fact]
    public void Rates_give_money_in_the_unit_of_each_item()
    {
        var a = Rd(); var r = Run(a, a with { Section = a.Section with { Right = Side(5), Left = Side(5) } }, null, null, new PayItem("Asphalt", "t", 2.4, 100), new PayItem("Base", "m2", 0, 10)); var i = r.Items.First(x => x.Name == "Asphalt"); Assert.Equal(2 * 1000 * .05 * 2.4, i.Diff, 3); Assert.Equal(i.Diff * 100, i.Money, 3); Assert.Equal(2000, r.Items.First(x => x.Name == "Base").Diff, 3);
    }
    [Fact]
    public void Followed_profile_and_sample_lines_are_seen()
    {
        Part[] L = { new("Lane", 4, -2) { Level = "profile:Edge" } }; var a = Rd() with { Section = Rd().Section with { Right = L }, Others = new[] { new NamedProfile("Edge", new Pvi[] { new(0, 9.9), new(1000, 9.9) }), new NamedProfile("Spare", new Pvi[] { new(0, 1), new(1000, 1) }) } }; Assert.Empty(Run(a, a with { Others = new[] { a.Others[0] } }).Causes);
        Assert.Equal(Compare.Prof, Assert.Single(Run(a, a with { Others = new[] { new NamedProfile("Edge", new Pvi[] { new(0, 9.9), new(1000, 10.9) }) } }).Causes).Name); var r = Run(a, a with { Samples = new(100, 20, 20) }); Assert.Equal(Compare.Count, Assert.Single(r.Causes).Name); Assert.Contains(r.Changes, c => c.What.Contains("Samples") && c.Old == "-");
    }
    [Fact]
    public void New_road_and_road_left_out()
    {
        var a = Rd(); var s = St(a); var n = Compare.Run(s, null, s, a, Array.Empty<PayItem>()); Assert.Equal(0, n.Items[1].Old); Assert.Equal("New road", Assert.Single(n.Causes).Name); Assert.Equal(n.Items[1].New, n.Stretches.Sum(x => x.Sum(1)), 4); var o = Compare.Run(s, a, s, null, Array.Empty<PayItem>()); Assert.Equal(-n.Items[1].New, o.Items[1].Diff, 4); Assert.Contains("no ground", Assert.Throws<InvalidDataException>(() => Compare.Run(DesignState.Of(new() { Roads = { a } }, null, "x"), a, s, a, Array.Empty<PayItem>())).Message);
    }
    [Fact]
    public void Intersection_moved_by_the_other_road_is_a_cause()
    {
        Road S(double x) => new("S", new Pi[] { new(x, 0), new(x, 300) }) { Pvis = new Pvi[] { new(0, 15.9), new(300, 16) }, Section = Rd().Section }; var j = new Junction("J", "R", "S", new(300, 0), new double[] { 10, 10, 10, 10 }); DesignState D(double x) { var p = new Project(); p.Roads.Add(Rd()); p.Roads.Add(S(x)); p.Junctions.Add(j with { At = new(x, 0) }); return DesignState.Of(p, G, "x"); }
        var (a, b) = (D(300), D(340)); Assert.NotEmpty(a.Openings("R")); var r = Compare.Run(a, a.Roads[0], b, b.Roads[0], Array.Empty<PayItem>()); Assert.Equal(Compare.Cross, Assert.Single(r.Causes).Name); Assert.Equal(Corridor.Build(b.Roads[0], G, b.Openings("R")).Fill, r.Items[1].New, 4);
    }
    [Fact]
    public void Intersection_that_cannot_be_made_is_told()
    {
        var p = new Project(); p.Roads.Add(Rd()); p.Roads.Add(new("S", new Pi[] { new(300, 0), new(300, 300) })); p.Junctions.Add(new("J", "R", "S", new(300, 0), new double[] { 10, 10, 10, 10 })); var bad = DesignState.Of(p, G, "Old one"); var r = Compare.Run(bad, p.Roads[0], St(p.Roads[0]), p.Roads[0], Array.Empty<PayItem>()); Assert.StartsWith("Old one: the intersection J cannot be made", Assert.Single(r.Notes)); Assert.Empty(r.Causes);
    }
    [Fact]
    public void Revisions_are_stored_once_per_surface_and_open_again()
    {
        var p = new Project { SurfaceOn = true, SurfaceName = "Survey" }; var lane = Side()[0] with { Level = "surface:Old road" }; p.Surfaces.Add(new("Old road", new(G.V, G.T))); p.Surfaces.Add(new("Unused", new(G.V, G.T))); p.Roads.Add(Rd() with { Section = Rd().Section with { Right = new[] { lane } } }); p.Keep("A", "2026-01-01", "", G); p.Keep("B", "2026-02-01", "n", Hill(1)); p.Keep("C", "2026-03-01", "", Hill(1)); Assert.Equal(2, p.Kept.Count); Assert.Equal("Old road", Assert.Single(p.Revisions[0].Surfaces).Name);
        var q = Project.FromJson(p.ToJson()); Assert.Contains("\"Version\":15", p.ToJson()); q.Forget("A"); Assert.Equal(2, q.Kept.Count); q.Forget("B"); var o = q.Opened(q.Revisions.Single()); var s = DesignState.Of(o, o.BuildSurface(), "C"); Assert.Equal(Hill(1).ElevationAt(new(333, 5))!.Value, s.Ground!.ElevationAt(new(333, 5))!.Value, 9); Assert.Empty(Compare.Run(s, s.Roads[0], DesignState.Of(p, Hill(1), "now"), p.Roads[0], Array.Empty<PayItem>()).Causes);
        q.Forget("C"); Assert.Empty(q.Kept); Assert.DoesNotContain("\"Version\":15", q.ToJson()); Assert.Throws<InvalidDataException>(() => Project.FromJson(p.ToJson().Replace("\"Mesh\":1", "\"Mesh\":7")));
    }
}
