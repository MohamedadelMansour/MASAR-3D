using Masar.App;
using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class LabelKindTests
{
    static PointLabelStyle S(string text, double h = 2, string place = "Right") => new("s", new[] { new LabelLine(text, h) }) { Place = place, Gap = 1 };
    static Road Rd(params Pi[] v) => new("R", v) { Pvis = new Pvi[] { new(0, 10), new(400, 14) } };
    static List<TextEnt> Dxf(Project p) => DxfReader.Read(Export.Plan(p, null, p.Roads.Select(r => (r, (Corridor?)null)), false)).Entities.OfType<TextEnt>().ToList();
    static Pt Mid(TextEnt t) => t.P.P() + Pt.Polar(t.Angle) * (TextEnt.Wide(t.Text, t.Font) * t.H / 2) + Pt.Polar(t.Angle + Math.PI / 2) * (t.H / 2);

    [Fact] public void EveryKindHasAGoodUsualStyleAndWorkingFields()
    {
        foreach (var k in LabelKinds.All)
        {
            Assert.Null(PointLook.Error(k.Usual, t => LabelKinds.Error(k, t))); var l = LabelKinds.Put(k.Usual, new(5, 5), .3, .5, f => LabelKinds.Example(k, f)); Assert.NotNull(l); Assert.All(l!.L.Lines, x => Assert.DoesNotContain("<", x.S)); foreach (var f in k.Fields) Assert.NotNull(LabelKinds.Say(f.Token, x => LabelKinds.Example(k, x)));
            Assert.Equal(k.Id, LabelKinds.Kind(k.Id).Id); Assert.Contains(TextLooks.Kinds, x => x.Id == k.Look);
        }
        Assert.NotNull(LabelKinds.Error(LabelKinds.Kind(LabelKinds.Station), "<Slope>")); Assert.Equal("A 1,250.50 m", LabelKinds.Say("A <Area:2> m", _ => new Big(1250.5))); Assert.Equal("7.5", LabelKinds.Say("<x>", _ => 7.5)); Assert.Null(LabelKinds.Say("k <x>", _ => null)); Assert.Null(LabelKinds.Say("k <x>", _ => double.NaN));
    }
    [Theory] [InlineData(false)] [InlineData(true)] public void LabelsStayOutsideAndUprightInEveryDirection(bool level)
    {
        for (int i = 0; i < 36; i++) foreach (var view in new[] { 0, .7 })
            {
                double d = i * Math.PI / 18 + .01; var l = LabelKinds.Put(S("0+100.00") with { Level = level }, new(100, 50), d, .5, _ => null, view)!; double a = l.At.Angle + view; Assert.True(Math.Cos(a) > -1e-6, $"{d} {a}"); var c = l.At.Corners(); var mid = (c[0] + c[2]) * .5 - new Pt(100, 50); if (level) { Assert.Equal(0, Math.Sin(a), 6); Assert.True(Math.Cos(d + view) * (mid.X * Math.Cos(view) - mid.Y * Math.Sin(view)) > 0); }
                else { Assert.Equal(.5 + l.L.W / 2, mid.Dot(Pt.Polar(d)), 6); Assert.Equal(0, mid.Cross(Pt.Polar(d)), 6); }
            }
    }
    [Fact] public void StationLabelsNeverRunBackOverTheRoad()
    {
        foreach (var v in new[] { new Pi(300, 0), new Pi(-300, 0), new Pi(-200, -200), new Pi(0, -300), new Pi(200, -200) })
        {
            var p = new Project(); p.Roads.Add(Rd(new(0, 0), v)); var u = v.P() * (1 / v.P().Len()); double Side(TextEnt t) => u.Cross(Mid(t));
            void Check(string layer, int sign) { var t = Dxf(p).Where(x => x.Layer == layer).ToList(); Assert.NotEmpty(t); Assert.All(t, x => { var end = x.P.P() + Pt.Polar(x.Angle) * (TextEnt.Wide(x.Text, x.Font) * x.H); Assert.True(sign * Side(x) > 0 && sign * u.Cross(x.P.P()) > 0 && sign * u.Cross(end) > 0, $"{v} {x}"); }); }
            Check("C-STATIONS", -1); Check("C-ALIGNMENT-POINTS", 1); p.KindStyles.Add(new(LabelKinds.Station, S("STA <Station>"))); p.KindStyles.Add(new(LabelKinds.Curve, S("<Code>\n<Station>"))); Check("C-STATIONS", -1); Check("C-ALIGNMENT-POINTS", 1);
        }
    }
    [Fact] public void ExportsWriteTheStyles()
    {
        var p = new Project(); p.Roads.Add(Rd(new(0, 0), new(200, 0, 100), new(300, 150))); Assert.DoesNotContain(Dxf(p), t => t.Text.StartsWith("PI")); foreach (var (k, t) in new[] { (LabelKinds.Station, "<Station> D <Design:2>"), (LabelKinds.Pi, "PI <Number> R <Radius:1>"), (LabelKinds.Road, "<Name> L <Length:1>") }) p.KindStyles.Add(new(k, S(t, 3) with { Font = "*Tahoma|b" }));
        var d = DwgFile.Open(DwgSave.Plan(p, null, p.Roads.Select(r => (r, (Corridor?)null)), false)).Read().Entities.Flat().OfType<TextEnt>().ToList(); foreach (var s in new[] { "0+000.00 D 10.00", "PI 2 R 100.0", "R L" }) Assert.Contains(d, t => t.Text.StartsWith(s) && t.Font == "*Tahoma|b" && Math.Abs(t.H - 3 * p.Mm(1)) < 1e-6);
    }
    [Fact] public void FilesKeepTheStylesAndLabelPropertiesChangeThem()
    {
        var p = new Project(); Assert.DoesNotContain("\"Version\":21", p.ToJson()); p.KindStyles.Add(new(LabelKinds.Station, S("<Station>") with { Font = "*Arial" })); p.KindStyles.Add(new("later", S("x"))); Assert.Contains("\"Version\":21", p.ToJson()); var q = Project.FromJson(p.ToJson()); Assert.Equal(LabelKinds.Station, Assert.Single(q.KindStyles).Kind); Assert.Equal(p.KindStyles[0].Style.Lines, q.KindStyles[0].Style.Lines);
        TextLooks.Apply(q, new[] { new LookChange(TextLooks.Stations, Weight: 2, Mm: 4) }); var s = LabelKinds.Of(q, LabelKinds.Station)!; Assert.Equal("*Arial|b", s.Font); Assert.Equal(4, s.Lines[0].Height); q.KindStyles.Add(new(LabelKinds.Station, S("y"))); Assert.Throws<InvalidDataException>(() => Project.FromJson(q.ToJson()));
        TextLooks.Apply(p, new[] { new LookChange(TextLooks.Labels, "*Tahoma") }); p.KindStyles.Add(new(LabelKinds.Spot, S("<Elevation:2>"))); Assert.Equal("*Tahoma", LabelKinds.Of(p, LabelKinds.Spot)!.Font); Assert.Null(LabelKinds.Of(p, LabelKinds.Slope));
    }
    [Fact] public void ParcelsFollowTheStyleAndTheScale()
    {
        var d = new Doc(); var lot = new ParcelEnt(new Vtx[] { new(0, 0), new(80, 0), new(80, 60), new(0, 60) }, new double[4]) { Number = 5, H = 1, Paper = 2 }; d.Edit("lot", p => p.Entities.Add(lot)); List<TextEnt> T() => ((ParcelEnt)d.P.Entities[0]).Parts().OfType<TextEnt>().ToList(); var old = T().Select(t => t.Text).ToList();
        d.SetStyles(new Dictionary<string, PointLabelStyle?> { [LabelKinds.Parcel] = S("No <Number>\n<Feddan:3> F", 3, "Centre") }); Assert.Equal(new[] { "No 5", "1.143 F" }, T().Select(t => t.Text)); Assert.All(T(), t => Assert.Equal(1.5, t.H, 6)); Assert.Equal("No 5", Project.FromJson(d.P.ToJson()).Entities.OfType<ParcelEnt>().Single().Parts().OfType<TextEnt>().First().Text);
        d.SetScale(1000); Assert.All(T(), t => Assert.Equal(3, t.H, 6)); d.Undo(); d.Undo(); Assert.Equal(old, T().Select(t => t.Text)); d.Redo(); Assert.Equal("No 5", T()[0].Text); d.SetStyles(new Dictionary<string, PointLabelStyle?> { [LabelKinds.Parcel] = null }); Assert.Equal(old, T().Select(t => t.Text));
    }
    [Fact] public void ResultsAreWrittenAgainInTheirStyle()
    {
        var d = new Doc(); d.Edit("road", p => { p.Roads.Add(Rd(new(0, 0), new(100, 0))); p.Networks.Add(StormTests.Net()); }); void Add(Link l) => d.Edit("l", p => Linker.Add(p, l, d.Make(l))); Add(new Link(0, "road-station", "R", new[] { "1" }) { At = new(40, 20), Area = new Pt[] { new(50, 5) }, Paper = 2 }); Add(new Link(0, "net-draw", "N", new[] { "1" }) { Paper = 2 }); int id = d.P.Links[0].Id;
        List<TextEnt> T() => d.P.Entities.Where(e => e.Link != null).Flat().OfType<TextEnt>().ToList(); int n = T().Count; Assert.Contains(T(), t => t.Text == "OFF 5.000 L"); Assert.Equal(0, d.SetStyles(new Dictionary<string, PointLabelStyle?> { [LabelKinds.Offset] = S("<Station>\nZ <Design:2> <Side>", 3), [LabelKinds.Pipe] = S("<Name>: <From>-<To>", 2, "Above") }));
        Assert.Contains(T(), t => t.Text == "Z 10.50 L" && Math.Abs(t.H - 1.5) < 1e-9 && Mid(t).X < 40); Assert.Contains(T(), t => t.Text == "P1: A-B" && t.P.Y > 0); Assert.Contains(T(), t => t.Text == "RIM 12.00"); Assert.All(d.P.Links, l => Assert.Null(l.Stale)); d.Undo(); Assert.Equal(n, T().Count); Assert.Contains(T(), t => t.Text == "OFF 5.000 L");
    }
}
