using Masar.App;
using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class StyleTests
{
    static SurveyPoint P(string id = "7", double z = 12.345, string desc = "TREE") => new(id, 200, 100, z, desc);
    static int V(Project p) => int.Parse(System.Text.RegularExpressions.Regex.Match(p.ToJson(), "\"Version\":(\\d+)").Groups[1].Value);

    [Fact]
    public void Fields_are_filled_and_empty_lines_are_left_out()
    {
        Assert.Equal("7", PointLook.Say("<Number>", P())); Assert.Equal("Z=12.345 TREE", PointLook.Say("Z=<elevation:3> < Description >", P())); Assert.Equal("E 100.0", PointLook.Say("E <Easting:1>", P())); Assert.Equal("200.000", PointLook.Say("<Northing>", P())); Assert.Equal("0", PointLook.Say("<Layer>", P()));
        Assert.Null(PointLook.Say("Z = <Elevation:2>", P() with { NoZ = true })); Assert.Null(PointLook.Say("<Description>", P(desc: ""))); Assert.Equal("only words", PointLook.Say("only words", P())); Assert.Null(PointLook.Say("  ", P()));
        Assert.Null(PointLook.Error("<Number> a < b <Elevation:1>")); Assert.Contains("<Elev>", PointLook.Error("Z <Elev>"));
        var full = PointLook.Labels()[0]; Assert.Equal(new[] { "7", "12.35", "TREE" }, PointLook.Label(full, P(), .5)!.Lines.Select(l => l.S)); Assert.Equal(new[] { "7", "TREE" }, PointLook.Label(full, P() with { NoZ = true }, .5)!.Lines.Select(l => l.S)); Assert.Null(PointLook.Label(new("x", Array.Empty<LabelLine>()), P(), .5));
    }

    [Theory, InlineData(0), InlineData(1.1)]
    public void Labels_stand_where_the_style_says_and_grow_with_the_scale(double angle)
    {
        foreach (var place in PointLook.Places)
        {
            var s = new PointLabelStyle("s", new LabelLine[] { new("<Number>", 3), new("<Description>", 2) }) { Place = place, Gap = 1, Angle = angle }; var l = PointLook.Label(s, P(), .5)!; Assert.Equal(1.5 + 1 + .6, l.H, 9); Pt o = new(l.Usual.Dx, l.Usual.Dy), u = Pt.Polar(angle), n = new(-u.Y, u.X); double x0 = o.Dot(u), y0 = o.Dot(n), x1 = x0 + l.W, y1 = y0 + l.H;
            if (place.StartsWith("Right")) Assert.Equal(.5, x0, 9); else if (place.StartsWith("Left")) Assert.Equal(-.5, x1, 9); else Assert.Equal(0, x0 + x1, 9); if (place.EndsWith("bove")) Assert.Equal(.5, y0, 9); else if (place.EndsWith("elow")) Assert.Equal(-.5, y1, 9); else Assert.Equal(0, y0 + y1, 9);
            Assert.True(l.Lines[0].Y > l.Lines[1].Y); Assert.Equal(0, l.Lines[1].Y, 9); Assert.All(l.Lines, q => Assert.InRange(q.X + TextEnt.Wide(q.S, null) * q.H, 0, l.W + 1e-9)); var twice = PointLook.Label(s, P(), 1)!; Assert.Equal(2 * l.W, twice.W, 9); Assert.Equal(2 * l.H, twice.H, 9); Assert.Equal(2 * l.Usual.Dx, twice.Usual.Dx, 9);
        }
    }

    [Fact]
    public void Another_scale_resizes_what_is_sized_on_paper_and_nothing_else()
    {
        var d = new Doc(); d.Edit("a", p =>
        {
            p.Entities.Add(new TextEnt(new(0, 0), 1.25, 0, "a") { Paper = 2.5 }); p.Entities.Add(new TextEnt(new(0, 0), 3, 0, "fixed")); p.Entities.Add(new MTextEnt(new(0, 0), 1, 0, "b", 10) { Paper = 2 }); p.Entities.Add(new DimEnt(DimKind.Aligned, new(0, 0), new(9, 0), new(4, 2), 1) { Paper = 2 });
            p.Entities.Add(new ParcelEnt(new Vtx[] { new(0, 0), new(9, 0), new(9, 9) }, new double[3]) { H = 1, Paper = 2 }); p.Points.Add(P() with { Label = new(1, 2, .3) });
        });
        d.SetScale(1000); var e = d.P.Entities; Assert.Equal(new double?[] { 2.5, 3, 2, 2, 2 }, e.Select(Annotation.Height)); Assert.Equal(20, ((MTextEnt)e[2]).Width); Assert.Equal(new LabelPos(2, 4, .3), d.P.Points[0].Label); d.SetScale(500); Assert.Equal(new double?[] { 1.25, 3, 1, 1, 1 }, e.Zip(d.P.Entities, (_, b) => Annotation.Height(b))); Assert.Equal(new LabelPos(1, 2, .3), d.P.Points[0].Label);
        // scaling an object keeps both heights in step; a copy at another scale is fitted
        var t = (TextEnt)d.P.Entities[0].Apply(new Xf(2, 0, 0, 2, 0, 0)); Assert.Equal((2.5, 5d), (t.H, t.Paper)); Assert.Equal(5, Annotation.Height(Annotation.Fit(t, 1000))); Assert.Throws<InvalidDataException>(() => d.SetScale(0)); Assert.Equal(500, d.P.Scale); Assert.Null(Annotation.Follow(t, 500, false).Paper); Assert.Equal(6, Annotation.Follow(e[1], 500, true).Paper);
        var j = Project.FromJson(d.P.ToJson()); Assert.Equal(2.5, j.Entities[0].Paper); Assert.Null(j.Entities[1].Paper); Assert.Equal(18, V(d.P));
    }

    [Fact]
    public void Older_projects_keep_their_look()
    {
        // as version 0.28 wrote it: a fixed height of 1.25 m, a group with its own sign and words
        const string old = """{"Version":13,"LabelH":1.25,"Points":[{"Id":"1","N":1,"E":2,"Z":3,"Desc":"TREE"}],"Layers":[],"Entities":[],"Roads":[],"Groups":[{"Name":"A","Ids":["1"],"Marker":"Circle","Size":9,"Label":"ZD"},{"Name":"B","Ids":[],"Label":""},{"Name":"C","Ids":[],"Label":"DZ"}],"Layouts":[{"Name":"S","W":420,"H":297,"Views":[{"X":1,"Y":1,"W":100,"H":100,"Center":{"X":0,"Y":0},"Scale":250}],"Notes":[],"Title":{}}]}""";
        var p = Project.FromJson(old); Assert.Equal(250, p.Scale); var one = PointLook.Label(p, null); Assert.Equal("Number and elevation", one.Name); Assert.Equal(1.25, PointLook.Label(one, p.Points[0], p.Mm(1))!.Lines[0].H, 6); Assert.Equal("1  3.00", PointLook.Label(one, p.Points[0], 1)!.Lines[0].S);
        Assert.Equal("Circle", PointLook.Point(p, p.Groups[0]).Marker); Assert.Equal(3.6, PointLook.Point(p, p.Groups[0]).Size, 6); Assert.Equal("3.00  TREE", PointLook.Label(PointLook.Label(p, p.Groups[0]), p.Points[0], 1)!.Lines[0].S); Assert.Empty(PointLook.Label(p, p.Groups[1]).Lines); Assert.Equal("TREE  3.00", PointLook.Label(PointLook.Label(p, p.Groups[2]), p.Points[0], 1)!.Lines[0].S);
        var again = Project.FromJson(p.ToJson()); Assert.Equal(250, again.Scale); Assert.Equal(p.PointStyles, again.PointStyles); Assert.Equal(p.Groups.Select(g => (g.Style, g.LabelStyle)), again.Groups.Select(g => (g.Style, g.LabelStyle))); Assert.Equal(18, V(p)); Assert.True(V(new Project()) < 18);
        Assert.Throws<InvalidDataException>(() => Project.FromJson("""{"Version":18,"PaperScale":500,"Points":[],"Layers":[],"Entities":[],"Roads":[],"LabelStyles":[{"Name":"x"}]}"""));
    }

    [Fact]
    public void Signs_blocks_and_coloured_lines_go_out_and_do_not_come_back_as_objects()
    {
        var p = new Project(); p.Points.Add(P()); p.Blocks.Add(new("BM", new Entity[] { new LineEnt(new(-4, 0), new(4, 0)), new LineEnt(new(0, -1), new(0, 1)) })); p.Link(); p.PointStyles[0] = p.PointStyles[0] with { Block = "BM", Around = "Square", Size = 4, Color = "#FF0000" }; p.LabelStyles[0] = p.LabelStyles[0] with { Frame = true, Lines = new LabelLine[] { new("<Number>", 2, "#00FFFF"), new("<Elevation:3>", 3) } };
        var b = PointLook.Symbol(p, p.PointStyles[0], new(100, 200), 2)!.Bounds(); Assert.Equal(1.2, b.X1 - b.X0, 6); Assert.Equal(100, (b.X0 + b.X1) / 2, 6);
        var r = DwgFile.Open(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false)).Read(); var n = new Project(); n.Entities.AddRange(r.Drawing()); r.AddOwn(n); Assert.Empty(n.Entities); Assert.Equal(p.Points, n.Points); var x = Export.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false); Assert.Contains("12.345", x); Assert.Contains("C-POINT-SIGNS", x);
        Assert.Equal(PointLook.Standard, PointLook.Point(p, new PointGroup("g", Array.Empty<string>()) { Style = "gone" }).Name); foreach (var m in PointLook.Markers) foreach (var a in PointLook.Rings) Assert.Equal(m == "None" && a == "None", PointLook.Shape(new("s") { Marker = m, Around = a }).Count == 0);
    }

    [Fact]
    public void Labels_of_several_lines_are_arranged_without_touching()
    {
        var pts = Enumerable.Range(0, 40).Select(i => new SurveyPoint($"{i}", i / 8 * 3.0, i % 8 * 4.0, i, i % 3 == 0 ? "" : "WALL")).ToList(); var s = PointLook.Labels()[0]; var f = pts.Select(p => PointLook.Label(s, p, .25)).ToList(); f[5] = null; var o = Labels.Arrange(pts, Enumerable.Range(0, 40).ToList(), .5, i => f[i], LabelMode.Keep); Assert.Equal(0, o.Touching); Assert.False(o.Pos.ContainsKey(5));
        var box = Enumerable.Range(0, 40).Where(i => i != 5).Select(i => PointLook.Box(pts[i] with { Label = o.Pos.GetValueOrDefault(i) }, f[i]!).Corners()).ToList(); for (int i = 0; i < box.Count; i++) for (int j = i + 1; j < box.Count; j++) { var (a, b) = (Box.Of(box[i]), Box.Of(box[j])); Assert.False(a.X0 < b.X1 - 1e-6 && b.X0 < a.X1 - 1e-6 && a.Y0 < b.Y1 - 1e-6 && b.Y0 < a.Y1 - 1e-6, $"{i} {j}"); }
    }
}

public class LongRoadTests
{
    [Fact]
    public void An_outline_with_an_index_answers_as_the_plain_test_does()
    {
        var r = new Random(5); foreach (var tall in new[] { false, true })
        {
            var o = new List<Pt>(); for (int i = 0; i < 300; i++) o.Add(new(i * 2, 10 + r.NextDouble() * 5)); for (int i = 299; i >= 0; i--) o.Add(new(i * 2, -5 + r.NextDouble() * 5)); if (tall) o = o.Select(p => new Pt(p.Y, p.X)).ToList(); var q = new Ring(o); int n = 0;
            for (int i = 0; i < 20000; i++) { var p = new Pt(r.NextDouble() * 640 - 20, r.NextDouble() * 30 - 10); if (tall) p = new(p.Y, p.X); var a = Geo.Inside(p, o); if (a) n++; Assert.Equal(a, q.Has(p)); } Assert.InRange(n, 5000, 15000);
        }
    }

    [Fact]
    public void Sections_every_metre_agree_with_sections_every_five_metres_and_stay_in_order()
    {
        var pis = Enumerable.Range(0, 9).Select(i => new Pi(i * 300, i is 0 or 8 ? 0 : i % 2 * 120 - 60) { R = i is 0 or 8 || i == 4 ? 0 : 150, Ls = i % 3 == 1 ? 30 : 0 }).ToArray(); var al = new Alignment(pis, 0); double G(double x, double y) => 100 + 3 * Math.Sin(x / 90) + y * .02; var v = new List<Pt3>(); for (double x = -60; x <= 2460; x += 20) for (double y = -160; y <= 160; y += 20) v.Add(new(x, y, G(x, y)));
        var eg = Surface.Build(v, Array.Empty<IReadOnlyList<Pt3>>()); var road = new Road("R", pis) { Pvis = new Pvi[] { new(0, 100), new(1200, 101, 200), new(al.End, 100) }, Regions = new Region[] { new(700, 760, "") } }; Corridor At(double d) => Corridor.Build(road with { Interval = d }, eg); var one = At(1); var five = At(5);
        for (int i = 1; i < one.Sections.Count; i++) { Assert.True(one.Sections[i].S >= one.Sections[i - 1].S); Assert.True(one.Sections[i].Run >= one.Sections[i - 1].Run); } Assert.Equal(1, one.Sections[^1].Run); Assert.InRange(one.Cut / five.Cut, .99, 1.01); Assert.InRange(one.Fill / five.Fill, .99, 1.01);
        var by = one.Sections.GroupBy(x => Math.Round(x.S, 4)).ToDictionary(g => g.Key, g => g.ToList()); int same = 0; foreach (var g in five.Sections.GroupBy(x => Math.Round(x.S, 4))) { var m = by[g.Key]; Assert.Equal(g.Count(), m.Count); foreach (var (p, q) in g.Zip(m)) { Assert.Equal(p.Cut, q.Cut, 9); Assert.Equal(p.TopWorld, q.TopWorld); same++; } } Assert.True(same > 400);
        for (double s = 0; s <= al.End; s += 7.3) foreach (var x in new[] { -30.0, 0, 12 }) Assert.True(al.Line(s)(x).Dist(al.Across(s, x)) < 1e-9);
    }

    [Fact]
    public void A_light_dwg_of_a_corridor_keeps_its_shape_ends_and_sample_lines()
    {
        var pis = new[] { new Pi(0, 0), new Pi(400, 0) { R = 200, Ls = 30 }, new Pi(800, 300) }; var al = new Alignment(pis, 0); var v = new List<Pt3>(); for (double x = -100; x <= 1000; x += 20) for (double y = -150; y <= 450; y += 20) v.Add(new(x, y, 100 + 3 * Math.Sin(x / 90) + y * .02));
        var eg = Surface.Build(v, Array.Empty<IReadOnlyList<Pt3>>()); var road = new Road("R", pis) { Interval = 1, Pvis = new Pvi[] { new(0, 100), new(300, 102, 100), new(al.End, 104) }, Regions = new Region[] { new(500, 540, "") }, Samples = new(37, 20, 20) }; var c = Corridor.Build(road, eg);
        Assert.Same(c.Sections, Export.Crossing(c, 0)); var few = Export.Crossing(c, 10).ToList(); Assert.InRange(few.Count, 60, c.Sections.Count / 4); Assert.All(c.Sections.Where(x => x.Sample), x => Assert.Contains(x, few)); foreach (var g in c.Sections.GroupBy(x => x.Run)) { Assert.Contains(g.First(), few); Assert.Contains(g.Last(), few); Assert.All(few.Where(x => x.Run == g.Key).Zip(few.Where(x => x.Run == g.Key).Skip(1)), z => Assert.True(z.Second.S - z.First.S < 11.1)); }
        int was = 0, now = 0; foreach (var l in Export.FeatureLines(c))
        {
            var q = Export.Straightened(l, 1e-4); was += l.Count; now += q.Count; Assert.Equal(l[0], q[0]); Assert.Equal(l[^1], q[^1]); int k = 0;
            foreach (var p in l) { while (Off(p, q[k], q[k + 1]) > 1.0001e-4) { k++; Assert.True(k < q.Count - 1, "a point is off the shortened line"); } }
        }
        Assert.True(now < was * .8); static double Off(Pt3 p, Pt3 a, Pt3 b) { double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z, t = Math.Clamp(((p.X - a.X) * x + (p.Y - a.Y) * y + (p.Z - a.Z) * z) / (x * x + y * y + z * z), 0, 1); double u = p.X - a.X - t * x, v = p.Y - a.Y - t * y, w = p.Z - a.Z - t * z; return Math.Sqrt(u * u + v * v + w * w); }
        var p0 = new Project(); p0.Roads.Add(road); byte[] D(double e) => DwgSave.Plan(p0, null, new[] { (road, (Corridor?)c) }, false, cross: e); var all = D(0); var light = D(10); Assert.True(light.Length < all.Length / 2);
        using var m = new MemoryStream(all); var back = ACadSharp.IO.DwgReader.Read(m).ModelSpace.Entities.OfType<ACadSharp.Entities.Polyline3D>().ToList(); Assert.True(back.Count >= c.Sections.Count); Assert.All(back, e => { Assert.Equal("C-CORRIDOR", e.Layer.Name); Assert.All(e.Vertices, x => Assert.Equal("C-CORRIDOR", x.Layer.Name)); });
    }

    [Fact]
    public void A_sign_is_one_object_in_the_dwg()
    {
        foreach (var k in new[] { "Plus", "Cross", "Circle", "Square", "Triangle" })
        {
            var p = new Project(); p.Points.Add(new("1", 100, 200, 5, "A")); p.PointStyles.Add(new("T") { Marker = k }); p.PointStyle = "T"; p.LabelStyle = "No label"; using var m = new MemoryStream(DwgSave.Plan(p, null, Array.Empty<(Road, Corridor?)>(), false));
            var e = Assert.Single(ACadSharp.IO.DwgReader.Read(m).ModelSpace.Entities, x => x.Layer.Name == "C-POINT-SIGNS"); var l = Assert.IsType<ACadSharp.Entities.LwPolyline>(e); Assert.Equal(k is not ("Plus" or "Cross"), l.IsClosed); Assert.InRange(l.Vertices.Max(v => v.Location.X) + l.Vertices.Min(v => v.Location.X), 399.99, 400.01);
        }
    }
}
public class FileTests
{
    static readonly System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
    /// <summary>Fails when a field is added to the Doc and nobody thought of files that are open beside it.</summary>
    [Fact] public void EveryFieldOfAFileIsParkedOrRenewed()
    {
        var d = new Masar.App.Doc(); var same = new[] { "Changed", "SelChanged", "Notice", "GetView", "SetView", "meshes", "<Auto>k__BackingField" };
        d.Edit("a", p => { p.Entities.Add(new LineEnt(new(0, 0), new(10, 0))); p.Points.Add(new("1", 5, 5, 1, "x")); }); d.Pick(d.P.Entities, d.P.Points, false); d.Current = "0"; d.Font = "f"; d.Remember(d.Sel, d.SelPts);
        var fields = typeof(Masar.App.Doc).GetFields(All).Where(f => !same.Contains(f.Name)).ToList(); var was = fields.ToDictionary(f => f.Name, f => f.GetValue(d)); var file = d.Leave(); d.Renew();
        Assert.True(d.Blank); Assert.Empty(d.Sel); Assert.Null(d.Undo()); Assert.False(d.UndoPick()); foreach (var f in fields) if (was[f.Name] is { } v && !f.FieldType.IsValueType && v is not string) Assert.False(ReferenceEquals(v, f.GetValue(d)), f.Name + " is shared by two files");
        d.Edit("b", p => p.Entities.Add(new CircleEnt(new(0, 0), 5))); var other = d.Leave(); d.Enter(file); foreach (var f in fields) Assert.True(Equals(was[f.Name], f.GetValue(d)), f.Name + " did not come back");
        Assert.True(file.Path == null && file.Dirty); Assert.Single(d.Sel); Assert.True(d.UndoPick()); Assert.Equal("a", d.Undo()); Assert.Empty(d.P.Entities); Assert.Equal("a", d.Redo()); Assert.IsType<LineEnt>(d.P.Entities[0]);
        d.Leave(); d.Enter(other); Assert.IsType<CircleEnt>(Assert.Single(d.P.Entities)); Assert.Throws<InvalidOperationException>(() => d.Enter(other));
    }
    [Fact] public void ADrawingThatWasOnlyReadHasNothingToSave()
    {
        var d = new Masar.App.Doc(); d.Edit("Import", p => p.Entities.Add(new LineEnt(new(0, 0), new(1, 0)))); Assert.True(d.Dirty); d.JustRead(); Assert.False(d.Dirty); Assert.False(d.Blank); Assert.Null(d.Undo()); Assert.Single(d.P.Entities);
        d.Edit("x", p => p.Entities.Clear()); Assert.True(d.Dirty);
    }
}
