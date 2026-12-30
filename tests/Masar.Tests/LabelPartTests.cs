using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class LabelPartTests
{
    static SurveyPoint P(string desc = "TREE") => new("7", 200, 100, 12.345, desc);
    static PointLabelStyle S(params LabelLine[] l) => new("s", l);
    static LabelLine Free(string name, string text, double h = 2) => new(text, h) { Name = name, Anchor = "", AnchorAt = "Middle right", Attach = "Middle left" };
    static double W(string s) => TextEnt.Wide(s, null);
    static (Pt At, PointLabel L) Spot(PointLabelStyle s, int i, double sign = 0, SurveyPoint? of = null) { var p = of ?? P(); var l = PointLook.Label(s, p, .5, sign)!; return (PointLook.Texts(l, PointLook.Box(p, l), s.Font).ElementAt(i).T.P.P() - p.P(), l); }
    static void Near(Pt a, double x, double y) { Assert.Equal(x, a.X, 6); Assert.Equal(y, a.Y, 6); }

    [Fact] public void ATextAnchoredToThePointStartsAtTheEdgeOfItsSign()
    {
        Near(Spot(S(Free("N", "<Number>")), 0, 3).At, 1.5, -.5); Near(Spot(S(Free("N", "<Number>") with { AnchorAt = "Top left", Attach = "Bottom right", Dx = -1, Dy = 2 }), 0, 3).At, -1.5 - .5 - W("7"), 1.5 + 1);
    }
    [Fact] public void ComponentsHangOnEachOtherInAnyOrder()
    {
        var s = S(Free("D", "<Description>") with { Anchor = "N", AnchorAt = "Bottom left", Attach = "Top left", Dy = -1 }, Free("N", "<Number>", 4)); Near(Spot(s, 0, 2).At, 1, -1 - .5 - 1); Near(Spot(s, 1, 2).At, 1, -1);
        var gone = Spot(S(s.Lines[0] with { Text = "<Number>" }, Free("N", "<Description>")), 0, 2, P("")); Near(gone.At, 1, -.5 - 1);
        Assert.Null(PointLook.Error(s)); Assert.True(PointLook.Hangs(s, 0, 1)); Assert.False(PointLook.Hangs(s, 1, 0)); var ring = S(s.Lines[0], s.Lines[1] with { Anchor = "D" }); Assert.Contains("itself", PointLook.Error(ring)); Assert.NotNull(PointLook.Label(ring, P(), .5)); Assert.Contains("not in", PointLook.Error(S(Free("A", "x") with { Anchor = "B" }))); Assert.Contains("Two components", PointLook.Error(S(Free("A", "x"), Free("a", "y"))));
    }
    [Fact] public void RotationRowsAndUnderline()
    {
        var up = Spot(S(Free("N", "<Number>") with { Angle = Math.PI / 2, Attach = "Bottom left" }), 0); Near(up.At, 0, 0); Assert.Equal(1, up.L.W, 6); Assert.Equal(W("7"), up.L.H, 6);
        var two = S(Free("N", "<Number>\n<Description>\n<Layer>x") with { Align = "Right", Underline = true }); var (at, l) = Spot(two, 0); Assert.Equal(3, l.Lines.Length); Assert.Equal(3, l.Rules.Length); Near(at, l.W - W("7"), 2.1 - 1); Assert.Equal(1 + 3.2, l.H, 6); Assert.Equal(W("7"), l.Rules[0].A.Dist(l.Rules[0].B), 6);
    }
    [Fact] public void HiddenComponentsAreNotShownButStillHoldTheOthers()
    {
        var s = S(Free("N", "<Number>") with { Hidden = true }, Free("D", "<Description>") with { Anchor = "N" }); var (at, l) = Spot(s, 0); Assert.Equal("TREE", Assert.Single(l.Lines).S); Near(at, W("7"), -.5); Assert.Null(PointLook.Label(S(new LabelLine("<Number>") { Hidden = true }), P(), .5));
    }
    [Fact] public void AMovedLabelKeepsItsShape()
    {
        var s = S(new("<Number>"), Free("D", "<Description>")) with { Angle = .4 }; var p = P(); var l = PointLook.Label(s, p, .5)!; Pt[] T(SurveyPoint q) => PointLook.Texts(l, PointLook.Box(q, l), null).Select(t => t.T.P.P()).ToArray(); var a = T(p); var b = T(p with { Label = l.Usual with { Dx = l.Usual.Dx + 5, Dy = l.Usual.Dy - 3 } }); for (int i = 0; i < 2; i++) Near(b[i] - a[i], 5, -3);
    }
    [Fact] public void FilesDrawingsAndLabelPropertiesKeepThem()
    {
        var p = new Project(); p.Points.Add(P()); int V() => int.Parse(System.Text.RegularExpressions.Regex.Match(p.ToJson(), "\"Version\":(\\d+)").Groups[1].Value); Assert.True(V() < 20); var s = S(Free("N", "<Number>") with { Font = "*Arial|b", Underline = true, Color = "#FF0000" }, new("<Description>")); p.LabelStyles.Add(s); p.LabelStyle = "s"; Assert.Equal(20, V());
        Assert.Equal(s.Lines, Project.FromJson(p.ToJson()).LabelStyles[^1].Lines); Assert.Throws<InvalidDataException>(() => Project.FromJson(p.ToJson().Replace("\"Dx\":0", "\"Dx\":1e300")));
        var r = DwgFile.Open(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false)).Read(); var e = r.Entities.Flat().Where(x => x.Layer == "C-POINT-LABELS").ToList(); Assert.Contains(e, x => x is TextEnt { Text: "7", Font: "*Arial|b" } && x.Color == "#FF0000"); Assert.Contains(e, x => x is LineEnt && x.Color == "#FF0000"); Assert.Contains("C-POINT-LABELS", Export.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false));
        TextLooks.Apply(p, new[] { new LookChange(TextLooks.Points, "*Tahoma") }); Assert.Equal("*Tahoma|b", p.LabelStyles[^1].Lines[0].Font); Assert.Null(p.LabelStyles[^1].Lines[1].Font);
    }
}
