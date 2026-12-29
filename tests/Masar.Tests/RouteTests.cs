using Masar.Core;
namespace Masar.Tests;

public class RouteTests
{
    static void Same(Alignment a, Alignment b, double tol = 1e-4) { Assert.Empty(b.Errors); Assert.Equal(a.End - a.Start, b.End - b.Start, 3); for (double s = 0; s <= a.End - a.Start; s += 7.3) Assert.True(a.At(a.Start + s).P.Dist(b.At(b.Start + s).P) < tol, $"at {s}"); }
    static void Smooth(Alignment a) { for (int i = 1; i < a.Elems.Count; i++) { var e = a.Elems[i - 1]; Assert.True(e.At(e.L).Dist(a.Elems[i].P0) < 1e-5); Assert.Equal(0, Geo.Wrap(e.Heading(e.L) - a.Elems[i].H0), 8); } }
    static readonly Pi[] P = { new(330000, 3325000), new(330300, 3325060, 200, 40) { LsOut = 70 }, new(330560, 3325300, 250, 60), new(330900, 3325310) };

    [Theory, InlineData(1), InlineData(-1)]
    public void Unequal_spirals_close(int side)
    {
        var end = new Pt(400, 0) + Pt.Polar(side * .8, 400); var pi = new Pi[] { new(0, 0), new(400, 0, 250, 30) { LsOut = 90 }, new(end.X, end.Y) }; var a = new Alignment(pi, 0); Smooth(a); Assert.True(a.At(a.End).P.Dist(end) < 1e-5);
        Assert.Equal(new[] { 30.0, 90 }, a.Elems.Where(e => e.Kind == ElemKind.Spiral).Select(e => e.L)); Assert.Equal(250 * (.8 - 120 / 500.0), a.Elems.Single(e => e.Kind == ElemKind.Arc).L, 6);
        var b = a.Bends.Single(); Assert.Equal(400 - b.T1, a.Elems[0].L, 6); Assert.Equal(400 - b.T2, a.Elems[^1].L, 6); Assert.Equal(b.E, new Pt(400, 0).Dist(a.At(a.Project(new(400, 0)).S).P), 5); Assert.Equal(new[] { "BP", "TS", "SC", "CS", "ST", "EP" }, Route.Points(a).Select(x => x.Code));
    }
    [Fact]
    public void Simple_curve_table_matches_the_formulas()
    {
        double d = Math.PI / 3; var a = new Alignment(new Pi[] { new(0, 0), new(500, 0, 300), new(500 + 500 * Math.Cos(d), 500 * Math.Sin(d)) }, 1000); var b = a.Bends.Single(); Assert.Equal(300 * Math.Tan(d / 2), b.T1, 9); Assert.Equal(300 * (1 / Math.Cos(d / 2) - 1), b.E, 9); Assert.Equal(1500 - b.T1, b.S0, 9); Assert.Equal(100 * Math.PI, b.S1 - b.S0, 9);
        var t = Route.CurveTable(a)[0]; Assert.Equal("60°00'00\" L", t[3]); Assert.Equal("1+326.79", t[11]); Assert.Equal(3, Route.ElemTable(a).Count);
    }
    [Fact]
    public void Elements_give_back_the_same_alignment() { var a = new Alignment(P, 0); var (q, n) = Route.FromElems(a.Elems); Assert.Empty(n); Assert.Equal(4, q.Length); Assert.Equal(70, q[1].Out(), 9); Same(a, new(q, 0)); }

    [Fact]
    public void Objects_in_any_order_become_one_alignment()
    {
        // line, 90° arc R100 left, reverse arc R50 right 90°, line; the last pieces drawn backwards
        var o = new Entity[] { new LineEnt(new(0, 0), new(100, 0)), new LineEnt(new(400, 150), new(250, 150)), new ArcEnt(new(100, 100), 100, -Math.PI / 2, Math.PI / 2), new ArcEnt(new(250, 100), 50, Math.PI / 2, Math.PI / 2) };
        var (p, n) = Route.FromObjects(o); Assert.Empty(n); var a = new Alignment(p, 0); Assert.Empty(a.Errors); Assert.Equal(100 + 50 * Math.PI + 25 * Math.PI + 150, a.End, 4); Assert.True(a.At(a.End).P.Dist(new(400, 150)) < 1e-6); Assert.True(a.At(100 + 50 * Math.PI).P.Dist(new(200, 100)) < 1e-6); Assert.Equal("PRC", Route.Points(a)[2].Code);
        Assert.Throws<InvalidDataException>(() => Route.FromObjects(o.Append(new LineEnt(new(900, 0), new(950, 0))).ToArray())); Assert.Throws<InvalidDataException>(() => Route.FromObjects(o.Append(new LineEnt(new(100, 0), new(100, -50))).ToArray()));
    }
    [Fact]
    public void Curve_at_the_start_half_circle_and_kink()
    {
        var (p, n) = Route.FromObjects(new Entity[] { new ArcEnt(new(0, 0), 80, 0, Math.PI), new LineEnt(new(-80, 0), new(-80, -200)) }); Assert.Empty(n); var a = new Alignment(p, 0); Assert.Empty(a.Errors); Assert.Equal(80 * Math.PI + 200, a.End, 4); Assert.True(a.At(40 * Math.PI).P.Dist(new(0, 80)) < 1e-6);
        (p, n) = Route.FromObjects(new Entity[] { new LineEnt(new(-300, 0), new(80, 0)), new ArcEnt(new(0, 0), 80, 0, 1) }); Assert.Single(n); a = new(p, 0); Assert.Empty(a.Errors); Assert.Equal(380 + 80, a.End, 4);
    }
    [Fact]
    public void Parallel_keeps_the_distance()
    {
        var pi = new Pi[] { new(0, 0), new(300, 0, 100), new(500, 200, 150), new(900, 200) }; var a = new Alignment(pi, 0); foreach (var off in new[] { 12.0, -12 }) { var b = new Alignment(Route.Parallel(pi, off), 0); Assert.Empty(b.Errors); Smooth(b); for (double s = 1; s < b.End; s += 11) Assert.Equal(off, a.Project(b.At(s).P).Off, 6); }
        Assert.Throws<InvalidDataException>(() => Route.Parallel(P, 5)); Assert.Throws<InvalidDataException>(() => Route.Parallel(pi, -100));
    }
    [Fact]
    public void Reversing_twice_changes_nothing_and_points_stay()
    {
        var r = new Road("R", P) { Start = 100, Pvis = new Pvi[] { new(100, 5), new(300, 9, 60), new(700, 4) }, Offsets = new[] { new OffsetLine("E", 5) { From = 150, Widths = new[] { new Widening(200, 260, 2, 10, 30) } } }, Marks = new[] { new ProfMark("m", 250, 3, 4) } };
        var a = new Alignment(r.Pis, 100); var q = Route.Reverse(r); var b = new Alignment(q.Pis, q.Start); double sum = a.Start + a.End; for (double s = 105; s < a.End; s += 37) { Assert.True(a.At(s, 3).Dist(b.At(sum - s, -3)) < 1e-6); if (new Profile(r.Pvis).ZAt(s) is { } z) Assert.Equal(z, new Profile(q.Pvis).ZAt(sum - s)!.Value, 9); if (s > 150) Assert.True(a.At(s, r.Offsets[0].At(s)).Dist(b.At(sum - s, q.Offsets[0].At(sum - s))) < 1e-6); }
        var t = Route.Reverse(q); for (int i = 0; i < P.Length; i++) { Assert.Equal(P[i].P(), t.Pis[i].P()); Assert.Equal(P[i].Out(), t.Pis[i].Out()); } Assert.Equal(200, t.Offsets[0].Widths[0].S0, 6); Assert.Equal(30, t.Offsets[0].Widths[0].Out, 6);
    }
    [Fact]
    public void Offset_line_and_widening()
    {
        var o = new OffsetLine("R", 3.5) { Widths = new[] { new Widening(100, 200, 1.5, 20, 40), new Widening(190, 300, 1) } }; Assert.Equal(3.5, o.At(70)); Assert.Equal(4.25, o.At(90), 9); Assert.Equal(5, o.At(150)); Assert.Equal(5, o.At(195)); Assert.Equal(4.625, o.At(210), 9); Assert.Equal(-5, (o with { Off = -3.5 }).At(150));
        var a = new Alignment(P, 0); var path = Route.OffsetPath(a, o); for (int i = 0; i + 1 < path.Count; i++) { var m = (path[i] + path[i + 1]) * .5; var (s, off) = a.Project(m); if (Math.Abs(s - 300) > .01) Assert.True(Math.Abs(o.At(s) - off) < .02, $"at {s}"); }
        foreach (var x in new[] { 3.5, 4.5 }) Assert.Contains(path, q => q.Dist(a.At(300, x)) < 1e-4);
        Assert.False(Route.Folds(a, o)); Assert.True(Route.Folds(a, new("x", 260)) || Route.Folds(a, new("x", -260)));
        var w = Route.OnCurves(a, r => Route.ExtraWidth(r, 2, 6.1, 60), 220, 15); var only = Assert.Single(w); Assert.False(only.Right); Assert.Equal(200, only.R, 6); Assert.Equal(2 * 6.1 * 6.1 / 400 + 60 / (9.5 * Math.Sqrt(200)), only.W.W, 3); Assert.Equal(40, only.W.In, 6); Assert.Equal(70, only.W.Out, 6);
    }
    [Fact]
    public void Crossing_of_two_alignments_is_exact()
    {
        var a = new Alignment(new Pi[] { new(0, 0), new(400, 0, 150), new(400, 400) }, 0); var b = new Alignment(new Pi[] { new(200, -100), new(500, 200) }, 1000); var x = Route.Crossings(a, b); Assert.NotEmpty(x); foreach (var (s, t) in x) Assert.True(a.At(s).P.Dist(b.At(t).P) < 1e-6); Assert.Empty(Route.Crossings(a, new(new Pi[] { new(0, 50), new(100, 60) }, 0))); Assert.Empty(Route.Crossings(a, new(new Pi[] { new(0, 1e-6), new(400, -1e-6, 150), new(400, 400) }, 0)));
    }
    [Theory, InlineData("1+250.5", 1250.5), InlineData("0+000", 0.0), InlineData("-0+020", -20.0), InlineData("750", 750.0), InlineData("1+2+3", null), InlineData("a", null), InlineData("", null)]
    public void Station_text(string s, double? v) => Assert.Equal(v, Route.Station(s));

    [Fact]
    public void Fit_finds_the_grades_the_ground_was_made_from()
    {
        double Z(double s) => s < 300 ? 100 + .03 * s : s < 700 ? 109 - .02 * (s - 300) : 101 + .01 * (s - 700); var g = Enumerable.Range(0, 1001).Select(i => ((double)i, Z(i))).ToList(); var v = Grade.Fit(g, new double[] { 0, 300, 700, 1000 }, false); foreach (var p in v) Assert.Equal(Z(p.S), p.Z, 2);
        var noisy = g.Select(p => (p.Item1, p.Item2 + (((int)p.Item1 & 1) == 0 ? .5 : -.5))).ToList(); foreach (var p in Grade.Fit(noisy, new double[] { 0, 300, 700, 1000 }, false)) Assert.True(Math.Abs(Z(p.S) - p.Z) < .1);
        var held = Grade.Fit(noisy, new double[] { 0, 300, 700, 1000 }, true); Assert.Equal(noisy[0].Item2, held[0].Z, 2);
        var gap = g.Select(p => p.Item1 is > 400 and < 600 ? (p.Item1, double.NaN) : p).ToList(); foreach (var p in Grade.Fit(gap, new double[] { 0, 300, 450, 550, 700, 1000 }, false)) Assert.True(Math.Abs(Z(p.S) - p.Z) < .02);
    }
    [Fact]
    public void Minimum_curves_reach_K_and_never_overlap()
    {
        var src = new Pvi[] { new(0, 100), new(400, 116), new(900, 101), new(1000, 104), new(1500, 90) }; var (v, bad) = Grade.MinCurves(src, 60, true); var p = new Profile(v); Assert.Empty(p.Errors); foreach (var c in p.Curves.Where(c => c.Index == 1)) Assert.True(c.K >= DesignCheck.MinK(60, c.Crest)); Assert.Equal(p.Curves.Count(c => c.K < DesignCheck.MinK(60, c.Crest) - 1e-9), bad); Assert.Equal(3, p.Curves.Count);
    }
    [Fact]
    public void Profile_file_and_table()
    {
        var (v, bad) = Grade.File("Station,Level,L\n0+000,100\n0+300,109,80\nx,y\n0+600,103,0\n"); Assert.Single(bad); Assert.Equal(new Pvi[] { new(0, 100), new(300, 109, 80), new(600, 103) }, v); var t = Grade.Table(new(v)); Assert.Equal("3.000", t[1][3]); Assert.Equal("-2.000", t[1][4]); Assert.Equal("Crest", t[1][5]); Assert.Equal("16.00", t[1][7]); Assert.Equal("0+260.00", t[1][9]); Assert.Equal("107.800", t[1][10]); Assert.Equal("0+308.00", t[1][13]); Assert.All(t, r => Assert.Equal(Grade.Head.Length, r.Length));
    }
    [Fact]
    public void Profile_of_another_alignment_seen_from_this_one()
    {
        var a = new Alignment(new Pi[] { new(0, 0), new(1000, 0) }, 0); var b = new Alignment(new Pi[] { new(800, 10), new(200, 10) }, 0); var l = Grade.Onto(a, b, new(new Pvi[] { new(0, 50), new(600, 56) }), 20); Assert.All(l, q => Assert.Equal(50 + (800 - q.S) * .01, q.Z, 6)); Assert.Equal(200, l.Min(q => q.S), 6); Assert.Empty(Grade.Onto(a, b, new(new Pvi[] { new(0, 50), new(600, 56) }), 5));
    }
    [Fact]
    public void Sheet_draws_true_levels()
    {
        var a = new Alignment(new Pi[] { new(0, 0), new(500, 0) }, 0); var pr = new Profile(new Pvi[] { new(0, 20), new(250, 25, 100), new(500, 20) }); var g = new ProfileSheet.Line("Ground", null, new() { (0, 18), (200, 24), (500, 19) });
        var e = ProfileSheet.Draw("R", a, pr, new[] { g }, new[] { new ProfMark("Pipe", 120, 21) }, new(1000, 2000), new(10, 2.5, 50, 5) { From = 100, To = 400, Datum = 10 });
        var gl = Assert.Single(e.OfType<PolyEnt>(), p => p.Layer == "P-GROUND"); Assert.Equal(new[] { new Vtx(1000, 2000 + 11 * 10), new(1100, 2140), new(1300, 2000 + 10 * (24 - 5 / 3.0 * 2 - 10)) }.Select(v => (Math.Round(v.X, 6), Math.Round(v.Y, 6))), gl.V.Select(v => (Math.Round(v.X, 6), Math.Round(v.Y, 6))));
        var t = e.OfType<TextEnt>().Select(x => x.Text).ToList(); Assert.Contains("0+100.00", t); Assert.Contains("0+400.00", t); Assert.Contains("22.00", t); Assert.Contains("+2.00%", t); Assert.Contains(t, x => x.StartsWith("Pipe")); Assert.DoesNotContain("0+450.00", t);
    }
    [Fact]
    public void Xml_round_trip_keeps_alignments_and_profiles()
    {
        var p = new Project(); var r = new Road("Main", P) { Start = 250, Pvis = new Pvi[] { new(250, 10), new(500, 14, 80), new(900, 11) }, Others = new[] { new NamedProfile("Alt", new Pvi[] { new(250, 9), new(900, 12) }) } }; p.Roads.Add(r); var c = new Road("Compound", new Pi[] { new(0, 0), new(0, 0) }); var (cp, _) = Route.FromObjects(new Entity[] { new LineEnt(new(0, 0), new(100, 0)), new ArcEnt(new(100, 200), 200, -Math.PI / 2, .5), new ArcEnt(new Pt(100, 200) is var o ? Vtx.Of(o + Pt.Polar(-Math.PI / 2 + .5, 100)) : default, 100, -Math.PI / 2 + .5, .7) }); p.Roads.Add(c with { Pis = cp });
        var (q, notes) = LandXml.ReadRoads(LandXml.Write(p, null, Array.Empty<(string, Pt3[], int[])>())); Assert.Empty(notes); Assert.Equal(2, q.Count); Assert.Equal(250, q[0].Start); Assert.Equal(80, q[0].Pvis[1].L); Assert.Equal("Alt", q[0].Others.Single().Name); for (int i = 0; i < 2; i++) Same(new(p.Roads[i].Pis, p.Roads[i].Start), new(q[i].Pis, q[i].Start), 2e-3);
    }
    [Fact]
    public void Xml_with_rounded_numbers_and_unsupported_parts()
    {
        // written by hand in the form Civil 3D exports: northing first, spiral PI, station equation, unequal vertical curve
        const string x = """
<LandXML xmlns="http://www.landxml.org/schema/LandXML-1.2" version="1.2"><Units><Metric linearUnit="meter" areaUnit="squareMeter" volumeUnit="cubicMeter"/></Units><Alignments name="">
<Alignment name="A" length="257.08" staStart="1000."><CoordGeom><Line><Start>0. 0.</Start><End>0. 100.</End></Line><Curve rot="ccw" crvType="arc" radius="100."><Start>0. 100.</Start><Center>100. 100.</Center><End>100. 200.</End></Curve></CoordGeom>
<StaEquation staAhead="0" staInternal="1100" desc=""/><Superelevation staStart="1000" staEnd="1100"/><Profile name="p"><ProfSurf name="EG"><PntList2D>1000 5 1100 6</PntList2D></ProfSurf><ProfAlign name="FG"><PVI>1000. 10.</PVI><UnsymParaCurve lengthIn="20." lengthOut="40.">1100. 12.</UnsymParaCurve><PVI>1250. 9.</PVI></ProfAlign></Profile></Alignment>
<Alignment name="B" staStart="0."><CoordGeom><Spiral length="50" radiusStart="INF" radiusEnd="100" rot="cw" spiType="biquadratic"><Start>0 0</Start><PI>0 30</PI><End>-4 50</End></Spiral></CoordGeom></Alignment></Alignments></LandXML>
""";
        var (r, n) = LandXml.ReadRoads(x); var a = Assert.Single(r); Assert.Equal(1000 + 100 + 50 * Math.PI, new Alignment(a.Pis, a.Start).End, 6); Assert.Equal(40, a.Pvis[1].L); Assert.Equal(new[] { new StaEq(1100, 0) }, a.Equations); Assert.Equal(3, n.Count); Assert.Contains(n, s => s.Contains("superelevation")); Assert.Contains(n, s => s.Contains("biquadratic"));
    }
    [Fact]
    public void Project_file_keeps_the_new_parts_and_stays_old_without_them()
    {
        var p = new Project(); p.Roads.Add(new Road("R", new Pi[] { new(0, 0), new(9, 9) })); Assert.Contains("\"Version\":2", p.ToJson()); p.Roads[0] = p.Roads[0] with { Pis = P, Offsets = new[] { new OffsetLine("E", 5) { To = 90, Widths = new[] { new Widening(1, 2, 3, 4, 5) } } }, Grounds = new[] { new GroundRef("X", 4) }, Marks = new[] { new ProfMark("m", 1, 2, 3) }, Shown = new[] { "Q" } };
        var s = p.ToJson(); Assert.Contains("\"Version\":5", s); var r = Project.FromJson(s).Roads[0]; Assert.Equal(70, r.Pis[1].LsOut); Assert.Null(r.Pis[2].LsOut); Assert.Equal(new Widening(1, 2, 3, 4, 5), r.Offsets[0].Widths[0]); Assert.Equal(90, r.Offsets[0].To); Assert.Equal("X", r.Grounds[0].Surface); Assert.Equal(p.Roads[0].Marks[0], r.Marks[0]); Assert.Equal("Q", r.Shown[0]);
    }
}
