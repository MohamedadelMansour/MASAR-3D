using System.Text;
using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class DwgFontTests
{
    static void Near(double a, double b, double t = 1e-6) => Assert.True(Math.Abs(a - b) <= t, $"{a} <> {b}");
    static readonly (Road, Corridor?)[] NoRoads = Array.Empty<(Road, Corridor?)>();

    [Fact]
    public void Dwg_saved_and_read_again_is_the_same_drawing()
    {
        const double X = 635971, Y = 2719422; var p = new Project(); p.Layers.Add(new("أساسات", "#12AB34", false));
        var arc = DxfReader.Poly(new() { (X, Y, 0, 0), (X + 10, Y, 0, .5), (X + 10, Y + 10, 0, -1), (X, Y + 10, 0, 0) }, true, 1)!;
        p.Entities.AddRange(new Entity[] { new LineEnt(new(X, Y, 1), new(X + 1, Y, 2)) { Layer = "أساسات" }, arc, new PolyEnt(new Vtx[] { new(X, Y, 1), new(X + 1, Y, 2), new(X + 2, Y, 5) }), new CircleEnt(new(X, Y), 3) { Color = "#FF0000" }, new ArcEnt(new(X, Y), 3, 6, 1),
            new TextEnt(new(X, Y), 2, 1, "منسوب 90° ±5") { Font = "simplex.shx,special.shx", Wf = .8, Slant = .2 }, new TextEnt(new(X, Y), 2, 0, "B") { Font = "*Arial Narrow|b" }, new HatchEnt(new[] { new Pt[] { new(X, Y), new(X + 9, Y), new(X + 9, Y + 9), new(X, Y + 9) }, new Pt[] { new(X + 2, Y + 2), new(X + 4, Y + 2), new(X + 4, Y + 4) } }, .5, .7, true), new HatchEnt(new[] { new Pt[] { new(X, Y), new(X + 9, Y), new(X + 9, Y + 9) } }, 0) });
        var d = DwgSave.Plan(p, null, NoRoads, false); Assert.Equal("AC1027", Encoding.ASCII.GetString(d, 0, 6)); var f = DwgFile.Open(d); Assert.Equal(1, f.Metres); var r = f.Read(); Assert.Empty(r.Skipped); Assert.Equal(p.Entities.Count, r.Entities.Count);
        Assert.Equal(new Layer("أساسات", "#12AB34", false), r.Layers.Single(l => l.Name == "أساسات")); Assert.Equal(2, r.Layers.Count); Assert.Equal("أساسات", r.Entities[0].Layer); Near(((LineEnt)r.Entities[0]).B.Z!.Value, 2); Assert.Equal("#FF0000", r.Entities[3].Color);
        var a = (PolyEnt)r.Entities[1]; Assert.True(a.Closed); Assert.Equal(4, a.Corners().Count()); Assert.All(((PolyEnt)arc).V, v => Near(a.V.Min(q => q.P().Dist(v.P())), 0, 1e-5)); Near(((PolyEnt)r.Entities[2]).V[2].Z!.Value, 5);
        var t = (TextEnt)r.Entities[5]; Assert.Equal(("منسوب 90° ±5", "simplex.shx,special.shx"), (t.Text, t.Font!)); Near(t.Wf, .8); Near(t.Slant, .2); Near(t.Angle, 1); Assert.Equal("*Arial Narrow|b", ((TextEnt)r.Entities[6]).Font);
        var h = (HatchEnt)r.Entities[7]; Near(h.Gap, .5); Near(h.Angle, .7); Assert.True(h.Cross); Assert.Equal(2, h.Loops.Length); Assert.Equal(0, ((HatchEnt)r.Entities[8]).Gap);
        var x = DxfReader.Read(Export.Plan(p, null, NoRoads, false)).Entities.OfType<TextEnt>().First(); Assert.Equal("simplex.shx,special.shx", x.Font); Near(x.Wf, .8); Near(x.Slant, .2);
        var j = (TextEnt)Project.FromJson(p.ToJson()).Entities[5]; Assert.Equal(p.Entities[5], j); Assert.Equal(1, ((TextEnt)Project.FromJson(new Project { Entities = { new TextEnt(new(0, 0), 1, 0, "a") } }.ToJson().Replace(",\"Wf\":1", "")).Entities[0]).Wf);
    }
    [Fact]
    public void Dwg_holds_points_surface_and_road()
    {
        var p = Demo.Create(); var s = p.BuildSurface(); var road = p.Roads[0]; var n = DwgFile.Open(DwgSave.Plan(p, s, new[] { (road, (Corridor?)null) }, true)).Read();
        Assert.True(n.Points.Count == p.Points.Count && n.Layers.Any(l => l.Name == "C-CONTOUR-MAJOR") && n.Entities.Count(e => e.Layer == "C-TIN") == s.T.Length / 3 && n.Entities.Any(e => e.Layer == "C-ALIGNMENT")); Near(n.Points[0].P.Z, p.Points[0].Z, 1e-9);
    }

    static byte[] U(int v) => new[] { (byte)v, (byte)(v >> 8) };
    static byte[] Shapes(params (int N, byte[] C)[] g) { var t = g.Prepend((0, new byte[] { (byte)'T', 0, 20, 5, 0, 0 })).Select(x => (x.Item1, D: x.Item1 == 0 ? x.Item2 : x.Item2.Prepend((byte)0).ToArray())).ToList(); return Encoding.ASCII.GetBytes("AutoCAD-86 shapes 1.0\r\n\x1a").Concat(U(0)).Concat(U(g[^1].N)).Concat(U(t.Count)).Concat(t.SelectMany(x => U(x.Item1).Concat(U(x.D.Length)))).Concat(t.SelectMany(x => x.D)).ToArray(); }
    static byte[] Big(params (int N, byte[] C)[] g)
    {
        var t = g.Prepend((0, new byte[] { (byte)'S', 0, 20, 5, 0, 0 })).Select(x => (x.Item1, D: x.Item1 == 0 ? x.Item2 : x.Item2.Prepend((byte)0).ToArray())).ToList(); var h = Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1a").Concat(U(8)).Concat(U(t.Count)).Concat(U(1)).Concat(U(126)).Concat(U(126)).ToList(); int at = h.Count + 8 * t.Count;
        foreach (var x in t) { h.AddRange(U(x.Item1).Concat(U(x.D.Length)).Concat(U(at)).Concat(U(0))); at += x.D.Length; } return h.Concat(t.SelectMany(x => x.D)).ToArray();
    }
    [Fact]
    public void Shx_strokes_arcs_and_big_font_symbols()
    {
        // I: a stem 20 high, then 10 to the right with the pen up. O: a full circle of radius 5.
        var main = ShxFont.Read(Shapes((73, new byte[] { 8, 0, 20, 2, 8, 10, 236, 0 }), (79, new byte[] { 10, 5, 0, 2, 8, 10, 0, 0 }))); var i = ShxFont.Text("II", main, null)!.Value; Assert.Equal(2, i.Strokes.Count); Near(i.Width, 1); Near(i.Strokes[1][0].X, .5); Near(i.Strokes[1][1].Y, 1);
        var o = ShxFont.Text("O", main, null)!.Value.Strokes.Single(); Near(o.Min(q => q.X), -.5, 1e-9); Near(o[0].Dist(o[^1]), 0, 1e-9); Assert.Null(ShxFont.Text("IX", main, null));
        // ~a borrows I from the main font at half size; ~b halves everything after it
        var big = ShxFont.Read(Big((0x7E61, new byte[] { 3, 2, 7, 73, 4, 2, 0 }), (0x7E62, new byte[] { 3, 2, 0 }))); var a = ShxFont.Text("~aI", main, big)!.Value; Near(a.Strokes[0][1].Y, .5); Near(a.Strokes[1][1].Y, 1); Near(a.Width, .75); Near(ShxFont.Text("~bII", main, big)!.Value.Width, .5);
        Assert.Throws<InvalidDataException>(() => ShxFont.Read(new byte[] { 1, 2, 3 })); var cut = Shapes((73, new byte[] { 8, 0, 20, 0 })); Assert.Throws<InvalidDataException>(() => ShxFont.Read(cut[..^3]));
    }
    [Theory]
    [InlineData("مبنى", "\uFEF0\uFEE8\uFE92\uFEE3")] [InlineData("بلا", "\uFEFC\uFE91")] [InlineData("رقم 12", "12 \uFEE2\uFED7\uFEAD")] [InlineData("A (دار)", "A (\uFEAD\uFE8D\uFEA9)")]
    public void Arabic_is_joined_and_ordered_for_stroke_fonts(string s, string want) => Assert.Equal(want, Arabic.Visual(s));
}
