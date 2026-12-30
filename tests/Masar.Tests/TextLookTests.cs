using Masar.App;
using Masar.Core;
namespace Masar.Tests;

public class TextLookTests
{
    static LookChange[] C(string k, string? f = null, int? w = null, bool? i = null, double? mm = null) => new[] { new LookChange(k, f, w, i, mm) };
    [Fact] public void FontSpecKeepsWhatWasWritten()
    {
        foreach (var s in new[] { null, "arial.ttf", "simplex.shx,special.shx", "*Arial", "*Arial|b", "*Arial|b|i", "*|b", "simplex.shx|h", "*Arial|m|i" }) Assert.Equal(s, FontSpec.Of(s).Text());
        Assert.Null(FontSpec.Of("").Text()); Assert.Equal("*Tahoma|b", new LookChange("x", "*Tahoma").On("arial.ttf|b")); Assert.Equal("arial.ttf|h", new LookChange("x", Weight: 3).On("arial.ttf"));
    }
    [Fact] public void NothingChangedLooksAsBefore()
    {
        var p = new Project(); p.Entities.Add(new TextEnt(new(0, 0), 1, 0, "a")); Assert.Contains("\"Version\":2", p.ToJson()); Assert.Empty(TextLooks.Apply(p, C(TextLooks.Text))); Assert.Empty(p.Texts); Assert.Null(((TextEnt)p.Entities[0]).Font);
    }
    [Fact] public void ChangesOnlyItsKindAndOnlyWhatWasGiven()
    {
        var p = new Project { PaperScale = 1000 }; p.Entities.AddRange(new Entity[] { new TextEnt(new(0, 0), 1, 0, "a") { Font = "arial.ttf" }, new MTextEnt(new(0, 0), 1, 0, "b", 10), new DimEnt(DimKind.Aligned, new(0, 0), new(5, 0), new(0, 1), .5), new TextEnt(new(0, 0), 1, 0, "z") { Layer = "C-TOPO-TEXT" }, new TextEnt(new(0, 0), 1, 0, "linked") { Link = 4 } });
        p.Layouts.Add(new("S", 420, 297, Array.Empty<SheetView>(), new Entity[] { new MTextEnt(new(9, 9), 3, 0, "n") }, new()));
        TextLooks.Apply(p, C(TextLooks.Text, w: 2, mm: 3)); var t = (TextEnt)p.Entities[0]; Assert.Equal("arial.ttf|b", t.Font); Assert.Equal(3, t.H, 9); Assert.Equal(3, t.Paper); var m = (MTextEnt)p.Entities[1]; Assert.Equal("*|b", m.Font); Assert.Equal(30, m.Width, 9);
        Assert.Null(((DimEnt)p.Entities[2]).Font); Assert.Null(((TextEnt)p.Entities[3]).Font); Assert.Null(((TextEnt)p.Entities[4]).Font); Assert.Equal(3, ((MTextEnt)p.Layouts[0].Notes[0]).H); Assert.Equal("*|b", ((MTextEnt)p.Layouts[0].Notes[0]).Font);
        TextLooks.Apply(p, C(TextLooks.Dims, "*Tahoma")); Assert.Equal("*Tahoma", Assert.Single(((DimEnt)p.Entities[2]).Parts().OfType<TextEnt>()).Font);
        TextLooks.Apply(p, C(TextLooks.Text, "", 0, false, -1)); Assert.DoesNotContain(p.Texts, x => x.Kind == TextLooks.Text); Assert.Null(((TextEnt)p.Entities[0]).Font); Assert.Equal(3, ((TextEnt)p.Entities[0]).H, 9);
        Assert.Throws<InvalidDataException>(() => TextLooks.Apply(p, C(TextLooks.Title, mm: 9)));
    }
    [Fact] public void SavedWithTheProjectAndCopiedForUndo()
    {
        var p = new Project(); var was = p.Snapshot(); TextLooks.Apply(p, C(TextLooks.Stations, "*Arial", 3, true, 4)); TextLooks.Apply(p, C(TextLooks.Points, "simplex.shx", mm: 5)); TextLooks.Apply(p, C(TextLooks.Contours, mm: 2.2)); Assert.Empty(was.Texts); var js = p.ToJson(); Assert.Contains("\"Version\":19", js); var q = Project.FromJson(js);
        Assert.Equal("*Arial|h|i", TextLooks.Of(q, TextLooks.Stations).Font); Assert.Equal(4, TextLooks.Mm(q, TextLooks.Stations)); Assert.All(q.LabelStyles, s => Assert.Equal("simplex.shx", s.Font)); Assert.All(q.LabelStyles.SelectMany(s => s.Lines), l => Assert.Equal(5, l.Height)); Assert.Equal(2.2, q.ContourMm);
        Assert.Throws<InvalidDataException>(() => Project.FromJson(js.Replace("\"Mm\":4", "\"Mm\":-4"))); Assert.Throws<InvalidDataException>(() => Project.FromJson(js.Replace("\"Kind\":\"Stations\"", "\"Kind\":null")));
    }
    static Project Road() { var p = new Project(); p.Roads.Add(new Road("R", new Pi[] { new(0, 0), new(200, 0, 60), new(300, 150) })); return p; }
    [Fact] public void ExportsWriteTheLook()
    {
        var p = Road(); var plain = Export.Plan(p, null, new[] { (p.Roads[0], (Corridor?)null) }, false); TextLooks.Apply(p, C(TextLooks.Stations, "simplex.shx", 2, mm: 5)); var dxf = Export.Plan(p, null, new[] { (p.Roads[0], (Corridor?)null) }, false); Assert.DoesNotContain("simplex.shx", plain); Assert.Contains("simplex.shx", dxf);
        var t = DxfReader.Read(dxf).Entities.OfType<TextEnt>().Where(x => x.Layer == "C-STATIONS").ToList(); Assert.NotEmpty(t); Assert.All(t, x => { Assert.Equal("simplex.shx", x.Font); Assert.Equal(2.5, x.H, 6); });
        TextLooks.Apply(p, C(TextLooks.Curves, "*Tahoma", 3)); var w = new DwgSave(); Export.Plan(w, p, null, new[] { (p.Roads[0], (Corridor?)null) }, false); var d = DwgFile.Open(w.Finish()).Read().Entities.OfType<TextEnt>().ToList();
        Assert.All(d.Where(x => x.Layer == "C-ALIGNMENT-POINTS"), x => Assert.Equal("*Tahoma|b", x.Font)); Assert.All(d.Where(x => x.Layer == "C-STATIONS"), x => Assert.Equal("simplex.shx", x.Font)); Assert.Contains(d, x => x.Layer == "C-ALIGNMENT-POINTS");
    }
    [Fact] public void ResultsAreWrittenAgainAndUndoBringsTheOldLookBack()
    {
        var d = new Doc(); d.Edit("road", p => p.Roads.Add(Road().Roads[0])); var l = new Link(0, "road-station", "R", new[] { "1" }) { At = new(60, 20), Area = new Pt[] { new(50, 0) }, Paper = 2 }; d.Edit("label", p => Linker.Add(p, l, d.Make(l))); List<TextEnt> T() => d.P.Entities.Where(e => e.Link != null).OfType<TextEnt>().ToList(); var h = T().Max(t => t.H);
        Assert.Equal(0, d.SetLooks(C(TextLooks.Labels, "*Arial", 2, mm: 4))); Assert.All(T(), t => Assert.Equal("*Arial|b", t.Font)); Assert.Equal(2 * h, T().Max(t => t.H), 6); Assert.Null(d.P.Links[0].Stale); d.Undo(); Assert.All(T(), t => Assert.Null(t.Font)); Assert.Equal(h, T().Max(t => t.H), 6);
    }
    [Fact] public void TitleBlockTakesTheFontAndSize()
    {
        var l = new Layout("S", 420, 297, Array.Empty<SheetView>(), Array.Empty<Entity>(), new("Company", "Project")); var a = Sheets.Frame(l, 1, 1).OfType<TextEnt>().ToList(); var b = Sheets.Frame(l, 1, 1, new(TextLooks.Title) { Font = "*Arial|b", Mm = 3 }).OfType<TextEnt>().ToList();
        Assert.Equal(a.Count, b.Count); Assert.All(a, t => Assert.Null(t.Font)); Assert.All(b, t => Assert.Equal("*Arial|b", t.Font)); Assert.Equal(a.Max(t => t.H) * 1.2, b.Max(t => t.H), 9); Assert.Equal(1.0, TextEnt.Wide("a", null) / TextEnt.Wide("a", null));
    }
    [Fact] public void DwgKeepsTheTitleFontAndWeightOfDimensions()
    {
        var p = new Project(); p.Entities.Add(new DimEnt(DimKind.Aligned, new(0, 0), new(5, 0), new(0, 1), .5)); p.Entities.Add(new ParcelEnt(new Vtx[] { new(0, 0), new(9, 0), new(9, 9) }, new double[3])); p.Layouts.Add(new("S", 420, 297, Array.Empty<SheetView>(), Array.Empty<Entity>(), new("Company", "Project")));
        TextLooks.Apply(p, new LookChange[] { new(TextLooks.Title, "*Tahoma", 2), new(TextLooks.Dims, "*Verdana", 3, true), new(TextLooks.Parcels, "", 2) }); var r = DwgFile.Open(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false)).Read();
        var t = r.Entities.Flat().OfType<TextEnt>().ToList(); Assert.Contains(t, x => x.Text == "5.000" && x.Font == "*Verdana|b|i"); Assert.Contains(t, x => x.Text.StartsWith("Parcel") && x.Font == "*Arial|b"); using var ms = new MemoryStream(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false, _ => new())); using var raw = new ACadSharp.IO.DwgReader(ms); Assert.Contains("Tahoma Bold", raw.Read().TextStyles.Select(x => x.Name));
    }
}
