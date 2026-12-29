using Masar.Core;
namespace Masar.Tests;

public class PictureTests
{
    static ImageEnt Img(double x = 0, double y = 0, double w = 200, double h = 100) => new("a.png", new(x, y), new(w, 0), new(0, h)); static Project Pr(params Entity[] e) => new() { Pictures = { new("a.png", 400, 200) { Data = new byte[] { 0x89, (byte)'P', 1 }, Source = "/x/a.png" }, new("unused.png", 5, 5) }, Entities = e.ToList() };
    static DxfReader.Result Back(Project p, bool sheets = false) => DwgFile.Open(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false, sheets ? _ => new() : null, file: q => ".\\img\\" + q.Name)).Read();

    [Fact]
    public void World_file_places_the_middle_of_the_upper_left_pixel()
    {
        var (p, u, v) = Pictures.World("0.5\r\n0\r\n0\r\n-0.5\r\n1000.25\r\n1999.75\r\n", 400, 200); Assert.Equal(1000, p.X, 9); Assert.Equal(1900, p.Y, 9); Assert.Equal(200, u.X, 9); Assert.Equal(100, v.Y, 9);
        var i = new ImageEnt("a", p, u, v); Assert.Equal(2000, i.At(new(0, 1)).Y, 9); Assert.Throws<InvalidDataException>(() => Pictures.World("1 0 0", 4, 4)); Assert.Throws<InvalidDataException>(() => Pictures.World("1 0 1 0 0 0", 4, 4)); Assert.Contains("p.jgw", Pictures.WorldFiles("p.jpg")); Assert.Contains("p.wld", Pictures.WorldFiles("p.jpg"));
    }
    [Fact]
    public void Turning_mirroring_and_grips_keep_the_shape()
    {
        var r = (ImageEnt)Img().Apply(Xf.Rotate(new(0, 0), Math.PI / 2)); Assert.Equal(0, r.At(new(1, 0)).X, 9); Assert.Equal(200, r.At(new(1, 0)).Y, 9); Assert.Equal(200, r.Width(), 9); var g = (ImageEnt)Img().MoveGrip(2, new(400, 200)); Assert.Equal(400, g.Width(), 9); Assert.Equal(200, g.Height(), 9); Assert.Equal(0, g.P.X, 9);
        var o = (ImageEnt)Img().MoveGrip(0, new(100, 50)); Assert.Equal(100, o.Width(), 9); Assert.Equal(200, o.At(new(1, 1)).X, 9); Assert.Equal(new Pt(10, 20), ((ImageEnt)Img().MoveGrip(4, new(110, 70))).P.P());
        var c = Img().Cut(new Pt[] { new(-50, 25), new(100, 25), new(100, 300), new(-50, 300) }); Assert.Equal(.5 * .75, Math.Abs(Geo.Area(c)), 9); Assert.Empty(Img().Cut(new Pt[] { new(900, 0), new(901, 0), new(901, 1) }));
    }
    [Fact]
    public void Network_paths_in_a_drawing_are_never_opened()
    {
        var asked = new List<string>(); bool Ex(string f) { asked.Add(f); return true; } Assert.Null(Pictures.Find(@"\\evil\share\a.png", null, Ex)); Assert.Empty(asked); Assert.DoesNotContain(@"\\", Pictures.Find(@"\\evil\share\a.png", "/dwg", Ex)!); Assert.All(asked, a => Assert.StartsWith("/dwg", a)); Assert.Null(Pictures.Find("//evil/a.png", null, Ex)); Assert.Null(Pictures.Find("/etc/passwd", "/dwg", Ex));
        asked.Clear(); Pictures.Find(@"..\..\b\a.png", "/dwg", f => { asked.Add(f); return false; }); Assert.DoesNotContain(asked, a => a.Contains("..") && a.StartsWith("/dwg"));
    }
    [Fact]
    public void Only_used_pictures_are_saved_and_older_versions_stay_readable_without_any()
    {
        var p = Pr(Img()); var j = p.ToJson(); Assert.Contains("\"Version\":17", j); var b = Project.FromJson(j); Assert.Equal("a.png", Assert.Single(b.Pictures).Name); Assert.Equal(p.Pictures[0].Data, b.Pictures[0].Data); Assert.Equal(200, ((ImageEnt)b.Entities[0]).Width()); Assert.DoesNotContain("\"Version\":17", Pr().ToJson()); Assert.Equal(2, p.Pictures.Count);
        var q = Pr(); var to = Pictures.Merge(q, new Picture[] { new("A.PNG", 10, 10) { Source = "z" } }); Assert.Equal("A 2.PNG", ((ImageEnt)to(Img())).Picture); Assert.Equal("a.png", ((ImageEnt)Pictures.Merge(q, new[] { q.Pictures[0] with { } })(Img())).Picture); Assert.Equal("photo.png", Pictures.FileName(new("photo", 1, 1) { Data = new byte[] { 0x89, (byte)'P', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } }));
    }
    [Fact]
    public void Picture_goes_into_a_dwg_and_comes_back()
    {
        var i = (ImageEnt)Img(500000, 3000000).Apply(Xf.Rotate(new(500000, 3000000), .3)) with { Fade = 40, Clip = new Pt[] { new(.1, .1), new(.9, .2), new(.5, .8) } }; var r = Back(Pr(i, Img(1, 2))); var l = r.Entities.OfType<ImageEnt>().ToList(); Assert.Equal(2, l.Count); Assert.Equal(".\\img\\a.png", Assert.Single(r.Pictures).Source); Assert.Equal(400, r.Pictures[0].W);
        Assert.Equal(40, l[0].Fade); Assert.Equal(3, l[0].Clip.Length); for (int k = 0; k < 3; k++) Assert.True(l[0].Ring()[k].Dist(i.Ring()[k]) < 1e-6); Assert.Empty(l[1].Clip); Assert.True(l[1].At(new(1, 1)).Dist(new(201, 102)) < 1e-9);
    }
    [Fact]
    public void Layouts_come_back_from_a_dwg_with_windows_scales_and_notes()
    {
        var p = Pr(new LineEnt(new(0, 0), new(100, 50)) { Layer = "Road" }); p.Layers.Add(new("Road")); p.Layers.Add(new("Notes", "#FF0000")); var v = new SheetView(20, 40, 300, 200, new(50, 25), 500) { Twist = .4, Frozen = new[] { "Road" }, Locked = true, Clip = new Pt[] { new(0, 0), new(1, 0), new(.5, 1) } };
        p.Layouts.Add(new("Plan 1", 420, 297, new[] { v, new(330, 40, 60, 50, new(10, 10), 1000) }, new Entity[] { new TextEnt(new(30, 270), 5, 0, "TITLE") { Layer = "Notes" }, Img(350, 250, 40, 20) }, new()));
        var s = Assert.Single(Back(p, true).Sheets); Assert.Equal("Plan 1", s.Name); Assert.Equal(420, s.W, 3); Assert.Equal(297, s.H, 3); Assert.False(s.Title.On); Assert.Equal(2, s.Views.Length); var w = s.Views[0]; Assert.Equal(500, w.Scale, 3); Assert.Equal(3, w.Clip.Length); Assert.True(w.Locked); Assert.Contains("Road", w.Frozen);
        foreach (var q in new Pt[] { new(20, 40), new(320, 40), new(170, 240) }) Assert.True(w.ToWorld(q).Dist(v.ToWorld(q)) < 1e-6); Assert.Contains(s.Notes, e => e is TextEnt { Text: "TITLE", Layer: "Notes" }); Assert.Contains(s.Notes.Flat(), e => e is ImageEnt m && m.At(new(1, 1)).Dist(new(390, 270)) < 1e-6);
    }
    [Fact]
    public void Logo_stands_beside_the_company_name()
    {
        var l = new Layout("S", 420, 297, Array.Empty<SheetView>(), Array.Empty<Entity>(), new("Company") { Logo = "a.png", LogoRatio = 2 }); var i = Assert.Single(Sheets.Frame(l, 1, 1).OfType<ImageEnt>()); Assert.Equal(2, i.Width() / i.Height(), 6); Assert.True(i.At(new(1, 1)).X < 10 + 400 * .24 && i.At(new(1, 1)).Y < 10 + Sheets.Band); var t = Sheets.Frame(l, 1, 1).OfType<TextEnt>().First(x => x.Text == "Company"); Assert.True(t.P.X > i.At(new(1, 0)).X);
        var p = Pr(); p.Layouts.Add(l); Assert.Contains("a.png", Pictures.Used(p));
    }
}
