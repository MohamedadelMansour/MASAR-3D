using Masar.Core;
namespace Masar.Tests;

public class SheetToolsTests
{
    static SheetView V(double x = 20, double y = 30, double w = 200, double h = 100, double s = 500, double twist = 0) => new(x, y, w, h, new(1000, 2000), s) { Twist = twist };
    static Layout L(params SheetView[] v) => new("A", 420, 297, v, Array.Empty<Entity>(), new(Drawing: "Plan", Number: "D-7", Rev: "2"));

    [Fact] public void ClippedWindowKnowsItsShape()
    {
        var v = V() with { Clip = new Pt[] { new(0, 0), new(1, 0), new(0, 1) } }; Assert.True(v.Has(new(40, 40))); Assert.False(v.Has(new(210, 120))); Assert.False(v.Has(new(10, 40)));
        Assert.Equal(new Pt(220, 30), v.Outline()[1]); Assert.Equal(new Pt(20, 130), v.Outline()[2]); Assert.Equal(4, V().Outline().Length);
    }
    [Fact] public void GridCrossesAreAtRoundCoordinates()
    {
        Assert.Equal(50, SheetTools.AutoGrid(1000)); Assert.Equal(50, SheetTools.AutoGrid(500), 9); Assert.Equal(100, SheetTools.AutoGrid(2000)); Assert.Empty(SheetTools.Grid(V()));
        foreach (var t in new[] { 0, .4, -2.2 })
        {
            var v = V(twist: t) with { Grid = 25 }; var g = SheetTools.Grid(v); var mids = g.OfType<LineEnt>().Where(l => Math.Abs(l.A.P().Dist(l.B.P()) - 4) < 1e-6).Select(l => v.ToWorld((l.A.P() + l.B.P()) * .5)).ToList();
            Assert.Contains(mids, m => m.Dist(new(1000, 2000)) < 1e-6); Assert.Contains(g.OfType<TextEnt>(), x => x.Text == "E 1000"); Assert.Contains(g.OfType<TextEnt>(), x => x.Text == "N 2000"); Assert.All(g, e => Assert.True(new Box(19, 29, 221, 131).Grow(1).Has(e.Bounds())));
        }
        var c = V() with { Grid = 25, Clip = new Pt[] { new(0, 0), new(1, 0), new(0, 1) } }; Assert.All(SheetTools.Grid(c).OfType<LineEnt>(), l => Assert.True(Geo.Inside((l.A.P() + l.B.P()) * .5, c.Outline())));
    }
    [Fact] public void ArrangementsFillTheSheetWithoutOverlap()
    {
        var f = new Box(10, 10, 410, 290); foreach (var k in SheetTools.Splits) { var b = SheetTools.Split(f, k, 5); Assert.Equal(k[..3] switch { "One" => 1, "Two" => 2, "Thr" => 3, _ => 4 }, b.Count); Assert.All(b, x => Assert.True(f.Grow(1e-6).Has(x))); for (int i = 0; i < b.Count; i++) for (int j = 0; j < i; j++) Assert.False(b[i].Hits(b[j])); Assert.True(b.Sum(x => (x.X1 - x.X0) * (x.Y1 - x.Y0)) > .96 * 400 * 280); }
        Assert.Throws<InvalidDataException>(() => SheetTools.Split(new(0, 0, 40, 40), "Four", 20));
    }
    [Fact] public void LineUpPutsTheSamePlaceAtTheSameHeight()
    {
        var a = V(); var b = V(230, 60, 150, 80) with { Center = new(1010, 2030) }; var n = SheetTools.LineUp(b, a, true); var p = new Pt(1003, 2004); Assert.Equal(a.ToPaper(p).Y, n.ToPaper(p).Y, 9); Assert.Equal(b.ToPaper(p).X, n.ToPaper(p).X, 9); n = SheetTools.LineUp(b, a, false); Assert.Equal(a.ToPaper(p).X, n.ToPaper(p).X, 9);
    }
    [Fact] public void ThingsMoveCopyAlignAndGo()
    {
        var l = L(V(), V(230)) with { Notes = new Entity[] { new LineEnt(new(5, 5), new(15, 5)), new CircleEnt(new(100, 200), 10) }, Charts = new SheetChart[] { new(10, 150, 80, 60, "R", 0, 100, 500, 50) } };
        var m = SheetTools.Move(l, new Dictionary<int, Pt> { [1] = new(5, -5), [1000] = new(1, 2), [SheetTools.Chart] = new(3, 0) }); Assert.Equal(20, m.Views[0].X); Assert.Equal(235, m.Views[1].X); Assert.Equal(25, m.Views[1].Y); Assert.Equal(7, ((LineEnt)m.Notes[0]).A.Y); Assert.Equal(13, m.Charts[0].X);
        var (c, ids) = SheetTools.Copy(l, new[] { 1001, 0 }, l, new(10, 0)); Assert.Equal(new[] { 2, 1002 }, ids); Assert.Equal(30, c.Views[2].X); Assert.Equal(110, ((CircleEnt)c.Notes[2]).C.X);
        var d = SheetTools.Remove(l, new[] { 0, 1001, SheetTools.Chart }); Assert.Single(d.Views); Assert.Equal(230, d.Views[0].X); Assert.IsType<LineEnt>(Assert.Single(d.Notes)); Assert.Empty(d.Charts);
        var by = SheetTools.InLine(l, new[] { 1000, 1001, 0 }, "Left"); Assert.Equal(0, by[0].X); Assert.Equal(15, by[1000].X); Assert.Equal(-70, by[1001].X, 1);
        var q = L() with { Notes = new Entity[] { new LineEnt(new(0, 0), new(10, 0)), new LineEnt(new(12, 0), new(22, 0)), new LineEnt(new(50, 0), new(60, 0)) } }; var e = SheetTools.InLine(q, new[] { 1002, 1000, 1001 }, "Equal gaps across"); Assert.Equal(13, e[1001].X, 6); Assert.Equal(0, e[1000].X, 6); Assert.Equal(0, e[1002].X, 6);
    }
    [Fact] public void FieldsAreFilledIn()
    {
        var l = L(V()) with { Notes = new Entity[] { new MTextEnt(new(0, 0), 3, 0, "{sheet} of {sheets}, {number} {title} r{rev} {scale} {name}"), SheetTools.Leader(new Pt[] { new(0, 0), new(10, 10) }, 3, "see {sheet}"), new MTextEnt(new(0, 0), 3, 0, "{other}") } }; var w = SheetTools.Written(l, 2, 5).ToList();
        Assert.Equal("2 of 5, D-7 Plan r2 1:500 A", ((MTextEnt)w[0]).Text); Assert.Contains(w[1].Flat().OfType<TextEnt>(), t => t.Text == "see 2"); Assert.Equal("{other}", ((MTextEnt)w[2]).Text);
    }
    [Fact] public void DimensionOverAWindowGivesMetres() { var d = new DimEnt(DimKind.Aligned, new(10, 10), new(60, 10), new(30, 20), 3) { K = .5, Dec = 2 }; Assert.Equal("25.00", d.Label()); Assert.Equal("50.00", (d with { K = 1 }).Label()); }
    [Fact] public void PageIsPlacedAndCut()
    {
        var (b, s) = SheetTools.Place(200, 100, 420, 297, 10, true, 0, 0); Assert.Equal(110, b.X0); Assert.Equal(98.5, b.Y0); Assert.Equal(b, s); (b, s) = SheetTools.Place(500, 100, 420, 297, 10, true, 0, 0); Assert.Equal(-40, b.X0); Assert.Equal(10, s.X0); Assert.Equal(410, s.X1); (b, _) = SheetTools.Place(50, 50, 420, 297, 10, false, 5, 7); Assert.Equal(15, b.X0); Assert.Equal(17, b.Y0);
    }
    [Fact] public void NewThingsAreSavedAndRaiseTheVersion()
    {
        var p = new Project(); p.Layouts.Add(L(V())); Assert.Contains("\"Version\":7", p.ToJson()); p.Layouts[0] = L(V() with { Clip = new Pt[] { new(0, 0), new(1, 0), new(.5, 1) }, Grid = 50 }) with { Notes = new Entity[] { SheetTools.Leader(new Pt[] { new(0, 0), new(10, 10) }, 3, "نص"), new DimEnt(DimKind.Aligned, new(0, 0), new(9, 0), new(4, 4), 3) { K = 2 } } };
        var j = p.ToJson(); Assert.Contains("\"Version\":10", j); var r = Project.FromJson(j).Layouts[0]; Assert.Equal(3, r.Views[0].Clip.Length); Assert.Equal(50, r.Views[0].Grid); Assert.Equal("18.000", ((DimEnt)r.Notes[1]).Label()); Assert.Equal("نص", ((GroupEnt)r.Notes[0]).Items.OfType<MTextEnt>().Single().Text);
        Assert.Throws<InvalidDataException>(() => Project.FromJson(j.Replace("\"Items\":[", "\"Itemz\":[")));
    }
    [Fact] public void ClippedWindowGoesToTheDwg()
    {
        var p = new Project(); p.Entities.Add(new LineEnt(new(990, 1990), new(1010, 2010))); p.Layouts.Add(L(V() with { Clip = new Pt[] { new(0, 0), new(1, 0), new(0, 1) } }) with { Notes = new Entity[] { new MTextEnt(new(20, 280), 4, 0, "{sheet}/{sheets}") } }); var b = DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false, _ => new());
        using var s = new MemoryStream(b); var d = ACadSharp.IO.DwgReader.Read(s); var paper = d.Layouts.First(x => x.IsPaperSpace).AssociatedBlock.Entities; var v = paper.OfType<ACadSharp.Entities.Viewport>().Single(x => x.Boundary != null); Assert.True(v.Status.HasFlag(ACadSharp.Entities.ViewportStatusFlags.NonRectangularClipping)); Assert.Equal(3, ((ACadSharp.Entities.LwPolyline)v.Boundary!).Vertices.Count); Assert.Contains(paper.OfType<ACadSharp.Entities.MText>(), t => t.Value.Contains("1/1"));
    }
}
