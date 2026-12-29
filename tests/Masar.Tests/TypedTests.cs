using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class TypedTests
{
    static readonly Pt Last = new(100, 200); static readonly Vtx Cur = new(110, 210);
    static (double, double)? P(string s, bool dyn, bool rel = true, bool noLast = false) => Typed.Read(s, noLast ? null : Last, dyn, rel)?.Point(Cur) is { } v ? (Math.Round(v.X, 6), Math.Round(v.Y, 6)) : null;

    [Fact]
    public void Complete_values()
    {
        Assert.Equal((10, 20), P("10,20", false)); Assert.Equal((110, 220), P("10,20", true)); Assert.Equal((10, 20), P("10,20", true, false)); Assert.Equal((10, 20), P("#10,20", true)); Assert.Equal((110, 220), P("@10,20", false)); Assert.Equal((10, 20), P("10,20", true, true, true));
        Assert.Equal((0, 5), P("5<90", false)); Assert.Equal((100, 205), P("5<90", true)); Assert.Equal((100, 205), P("5<90", true, false)); Assert.Equal((100, 205), P("@5<90", false)); Assert.Equal((0, 5), P("#5<90", true));
        var d = Math.Round(5 / Math.Sqrt(2), 6); Assert.Equal((100 + d, 200 + d), P("5", false)); Assert.Equal((100 - d, 200 - d), P("-5", true)); Assert.Equal(7.5, Typed.Read("1,2,7.5", null)!.Value.Point(Cur)!.Value.Z);
        foreach (var s in new[] { "", "@", "x", "10,", ",", "1,2,3,4", "1<2<3", "1,x", "<", "10<x", "nan", "1,inf" }) Assert.Null(P(s, true)); foreach (var s in new[] { "10", "@1,2", "@5<9" }) Assert.Null(P(s, true, true, true));
    }

    [Fact]
    public void Partial_values_hold_the_cursor()
    {
        Vtx H(string s) => Typed.Read(s, Last, true)!.Value.Place(Cur); void Near(double x, double y, Vtx v) { Assert.Equal(x, v.X, 6); Assert.Equal(y, v.Y, 6); }
        Near(105, 210, H("5,")); Near(110, 205, H(",5")); Near(110, 200, H("<0")); Near(100, 210, H("<90")); Near(110, 210, H("<")); var d = 20 / Math.Sqrt(2); Near(100 + d, 200 + d, H("20<")); Assert.Equal((100, 210), P("<90", true)); Near(100, 200, Typed.Read("5", Last, true)!.Value.Place(Vtx.Of(Last)));
    }

    [Fact]
    public void Command_suggestions()
    {
        var all = new Suggest.Item[] { new("LINE", new[] { "L" }), new("PLINE", new[] { "PL" }), new("COPY", new[] { "CO" }), new("MOVE", new[] { "M" }), new("MOFF", new string[0]), new("COLCMP", new string[0]), new("ERASE", new[] { "E" }), new("DELROAD", new string[0]) };
        string F(string s) { var (h, n) = Suggest.Find(all, s); return string.Join(",", h.Select(x => x.Name)) + ":" + n; }
        Assert.Equal("LINE:1", F("l")); Assert.Equal("LINE,PLINE:1", F("li")); Assert.Equal("COPY,COLCMP:2", F("CO")); Assert.Equal("MOVE,MOFF:2", F("m")); Assert.Equal("DELROAD:0", F("road")); Assert.Equal(":0", F("zz")); Assert.Equal(":0", F(" "));
    }
}
