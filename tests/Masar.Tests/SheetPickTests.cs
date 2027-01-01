using Masar.Core;
namespace Masar.Tests;
public class SheetPickTests
{
    static Layout L() => new("A", 420, 297, new[] { new SheetView(10, 40, 400, 240, new(0, 0), 500) }, new Entity[] { new LineEnt(new(50, 50), new(90, 90)), new MTextEnt(new(200, 200), 3.5, 0, "note"), new PolyEnt(Area.Rect(new(5, 5), new(415, 292)).Select(p => Vtx.Of(p)).ToArray(), true) }, new()) { Charts = new[] { new SheetChart(100, 100, 80, 60, "R", 0, 100, 1000, 100) } };
    static int[] Box(double x0, double y0, double x1, double y1) => SheetTools.InBox(L(), new(x0, y0), new(x1, y1)).Order().ToArray();
    [Fact] public void ABoxToTheRightTakesWhatIsWhollyInside()
    {
        Assert.Equal(new[] { 1000 }, Box(45, 45, 95, 95)); Assert.Empty(Box(45, 45, 80, 95)); Assert.Equal(new[] { 0, 1000, 1001, 1002, SheetTools.Chart }, Box(0, 0, 420, 297)); Assert.Equal(new[] { SheetTools.Chart }, Box(95, 95, 185, 165));
    }
    [Fact] public void ABoxToTheLeftTakesWhatItTouchesButNotWhatIsAroundIt()
    {
        Assert.Equal(new[] { 1000 }, Box(80, 95, 45, 45)); Assert.Empty(Box(85, 60, 75, 52)); /* beside the slope of the line, inside the window and the frame */
        Assert.Equal(new[] { SheetTools.Chart }, Box(120, 120, 95, 95)); Assert.Empty(Box(150, 150, 110, 110)); Assert.Equal(new[] { 0, 1002 }, Box(20, 60, 2, 50));
    }
    [Fact] public void APlainSheetIsPaperWithOneWindow()
    {
        var l = Sheets.Plain("P", 420, 297, new Core.Box(0, 0, 200, 100)); var v = Assert.Single(l.Views); Assert.False(l.Title.On || v.North || v.Bar || l.Margin > 0); Assert.Single(Sheets.Frame(l, 1, 1)); /* only the border of the window */
        Assert.True(v.X > 5 && v.Y > 5 && v.X + v.W < 415 && v.Y + v.H < 292); Assert.Equal(new Pt(100, 50), v.Center); Assert.Contains(v.Scale, Sheets.Scales);
        var p = new Project(); p.Layouts.Add(l); var q = Assert.Single(Project.FromJson(p.ToJson()).Layouts); Assert.Equal(0, q.Margin); Assert.False(q.Title.On);
    }
    [Fact] public void AFrameOfThousandsOfLinesIsNotTakenForProfiles()
    {
        var l = L() with { Notes = Enumerable.Range(0, 2500).Select(i => (Entity)new LineEnt(new(20 + i * .1, 50), new(20 + i * .1, 60))).ToArray() }; var all = SheetTools.Ids(l).ToList(); Assert.Equal(2502, all.Distinct().Count()); Assert.All(all, i => Assert.True(SheetTools.Has(l, i)));
        Assert.Equal(2500, SheetTools.InBox(l, new(15, 45), new(300, 65)).Count()); var n = SheetTools.Remove(l, new[] { 1000 + 1200, SheetTools.Chart }); Assert.Equal(2499, n.Notes.Length); Assert.Empty(n.Charts); Assert.DoesNotContain(l.Notes[1200], n.Notes);
        var m = SheetTools.Move(l, new Dictionary<int, Pt> { [1000 + 1500] = new(0, 5) }); Assert.Equal(55, m.Notes[1500].Bounds().Y0, 6); Assert.Equal(l.Charts[0], m.Charts[0]);
    }
}
