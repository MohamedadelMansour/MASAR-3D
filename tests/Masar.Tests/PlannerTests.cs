using ACadSharp.IO;
using Masar.Core;
namespace Masar.Tests;
public class PlannerTests
{
    static (Project P, Planner.Source R, Surface S, Corridor C) Site()
    {
        var p = Demo.Create(); var s = p.BuildSurface(); var r = p.Roads[0]; var al = new Alignment(r.Pis, r.Start); var pr = new Profile(r.Pvis); var c = Corridor.Build(r, s); var g = new List<(double, double)>(); for (var x = al.Start; x <= al.End; x += 5) if (s.ElevationAt(al.At(x).P) is { } z) g.Add((x, z)); return (p, new(r, al, pr, new[] { new ProfileSheet.Line("Ground", null, g) }, Array.Empty<ProfMark>(), c.Counted()), s, c);
    }
    static SheetSet Set(SheetKind k, double scale = 1000, double v = 0) => new("PP", "Road 1", k, 0, 1e9, scale, v, 841, 594);
    static (List<Layout> Sheets, List<string> Notes) Make(SheetSet s, Planner.Source r, params Layout[] old) => Planner.Build(s, r, new("Co"), old, _ => false);

    [Theory, InlineData(1000, true), InlineData(500, true), InlineData(500, false), InlineData(250, true)]
    public void Sheets_cover_the_road_and_every_part_is_inside_its_window(double scale, bool along)
    {
        var (_, r, _, _) = Site(); var (l, notes) = Make(Set(SheetKind.PlanProfile, scale) with { Along = along }, r); Assert.Empty(notes); Assert.Equal(r.Al.Start, l[0].Charts[0].From); Assert.Equal(r.Al.End, l[^1].Charts[0].To, 6); if (scale < 1000) Assert.True(l.Count > 1);
        for (int i = 0; i < l.Count; i++)
        {
            var (v, c) = (l[i].Views[0], l[i].Charts[0]); if (i > 0) { Assert.Equal(l[i - 1].Charts[0].To, c.From); Assert.Equal(0, c.From % 10, 6); }
            for (var s = c.From; s <= c.To; s += 2) foreach (var d in new[] { -20.0, 0, 20 }) Assert.True(v.Has(v.ToPaper(r.Al.At(s, d))), $"{i}: {s} {d}");
            var a = v.ToPaper(r.Al.At(c.From).P); var b = v.ToPaper(r.Al.At(c.To).P); if (along) { Assert.Equal(a.Y, b.Y, 3); Assert.True(b.X > a.X); } else Assert.Equal(0, v.Twist); Assert.Equal((i > 0 ? 1 : 0) + (i < l.Count - 1 ? 1 : 0), v.Matches.Length);
            foreach (var m in v.Matches) { Assert.Contains(l, x => x.Name == m.See); Assert.True(v.Has(v.ToPaper(m.At))); } foreach (var e in Planner.Matches(v)) if (e is LineEnt q) Assert.True(q.Bounds().X0 >= v.X - .01 && q.Bounds().Y1 <= v.Y + v.H + .01 && q.Bounds().Y0 >= v.Y - .01);
            var z = Box.Empty; foreach (var e in Charts.Profile(c, r.Al, r.Pr, r.Lines, r.Marks)) z = z.Add(e.Bounds()); Assert.True(z.X0 >= c.X - .1 && z.X1 <= c.X + c.W + .6 && z.Y0 >= c.Y - .1 && z.Y1 <= c.Y + c.H + .1, $"{z} {c}"); Assert.True(v.Y >= c.Y + c.H);
        }
    }
    [Fact]
    public void Profile_on_a_sheet_is_at_its_scale()
    {
        var (_, r, _, _) = Site(); var (l, _) = Make(Set(SheetKind.PlanProfile), r); var c = l[0].Charts[0]; var d = Charts.Profile(c, r.Al, r.Pr, r.Lines, r.Marks).OfType<PolyEnt>().Single(e => e.Layer == "P-DESIGN"); var (a, b) = (d.V[0], d.V[^1]); Assert.Equal((c.To - c.From) * 1000 / c.Scale, b.X - a.X, 6); Assert.Equal((r.Pr.ZAt(c.To)! - r.Pr.ZAt(c.From)!).Value * 1000 / c.VScale, b.Y - a.Y, 6);
    }
    [Fact]
    public void Too_steep_a_vertical_scale_is_refused_with_one_that_fits()
    {
        var (_, r, _, _) = Site(); var e = Assert.Throws<InvalidDataException>(() => Make(Set(SheetKind.PlanProfile, 1000, 10), r)); var v = double.Parse(System.Text.RegularExpressions.Regex.Match(e.Message, @"Use 1:(\d+)").Groups[1].Value); Make(Set(SheetKind.PlanProfile, 1000, v), r); Assert.Throws<InvalidDataException>(() => Make(Set(SheetKind.PlanProfile) with { Side = 5000 }, r));
    }
    [Fact]
    public void Given_match_lines_are_used_and_texts_survive_an_update()
    {
        var (_, r, _, _) = Site(); var s = Set(SheetKind.Plan, 500) with { Breaks = new double[] { 200, 317.5, 5000 } }; var (l, notes) = Make(s, r); Assert.Equal(3, l.Count); Assert.NotEmpty(notes); Assert.Equal(317.5, l[1].Views[0].Matches[1].S); Assert.Contains("0+317.50", l[2].Title.Drawing);
        l[0] = l[0] with { Name = "First", Notes = new Entity[] { new TextEnt(new(5, 5), 3, 0, "x") }, Title = l[0].Title with { Checked = "Me", Drawing = "Own" } }; var (n, _) = Make(s with { Breaks = new double[] { 250 } }, r, l.ToArray()); Assert.Equal(2, n.Count); Assert.Equal(("First", "Me", "Own"), (n[0].Name, n[0].Title.Checked, n[0].Title.Drawing)); Assert.Single(n[0].Notes); Assert.Contains("0+250", n[1].Title.Drawing); Assert.Equal("First", n[1].Views[0].Matches[0].See);
    }
    [Fact]
    public void Sections_fill_the_sheets_without_touching()
    {
        var (_, r, _, c) = Site(); var (l, _) = Make(Set(SheetKind.Sections, 200), r); Assert.Equal(r.Sections.Select(x => x.S), l.SelectMany(x => x.Charts).Select(x => x.From));
        foreach (var p in l) { var f = Sheets.Free(p); var b = p.Charts.Select(q => { var z = Box.Empty; foreach (var e in Charts.Section(q, c)) z = z.Add(e.Bounds()); Assert.True(z.X0 >= q.X - .1 && z.X1 <= q.X + q.W + .1 && z.Y0 >= q.Y - .1 && z.Y1 <= q.Y + q.H + .1, $"{z} {q}"); Assert.True(q.X >= f.X0 && q.Y >= f.Y0 && q.X + q.W <= f.X1 + .01 && q.Y + q.H <= f.Y1 + .01, $"{q}"); return q; }).ToList(); for (int i = 0; i < b.Count; i++) for (int j = 0; j < i; j++) Assert.True(b[i].X >= b[j].X + b[j].W - .01 || b[j].X >= b[i].X + b[i].W - .01 || b[i].Y >= b[j].Y + b[j].H - .01 || b[j].Y >= b[i].Y + b[i].H - .01); }
        var t = Assert.Single(Charts.Section(l[0].Charts[0] with { From = 12345 }, c)); Assert.Contains("No section", ((TextEnt)t).Text);
    }
    [Fact]
    public void Sheets_are_saved_and_old_files_still_open()
    {
        var (p, r, _, _) = Site(); var s = Set(SheetKind.PlanProfile, 500); s = s with { Stamp = Planner.Stamp(s, r) }; var (l, _) = Make(s, r); p.Sets.Add(s); p.Layouts.AddRange(l); var j = p.ToJson(); var q = Project.FromJson(j); Assert.Equal(l.Select(x => x.Views[0].Center), q.Layouts.Select(x => x.Views[0].Center)); Assert.Equal(l[1].Views[0].Matches, q.Layouts[1].Views[0].Matches); Assert.Equal(l[0].Charts, q.Layouts[0].Charts); Assert.Equal(s.Stamp, q.Sets[0].Stamp);
        Assert.NotEqual(s.Stamp, Planner.Stamp(s, r with { Road = r.Road with { Pis = r.Road.Pis.Reverse().ToArray() } })); Assert.Empty(Project.FromJson(Demo.Create().ToJson()).Sets);
    }
    [Fact]
    public void Dwg_has_the_sheets_as_layouts_with_viewports()
    {
        var (p, r, s, c) = Site(); p.Layouts.AddRange(Make(Set(SheetKind.PlanProfile, 500), r).Sheets); p.Layouts.AddRange(Planner.Build(Set(SheetKind.Sections, 200) with { Name = "XS" }, r, new(), Array.Empty<Layout>(), _ => false).Sheets); p.Layouts[0] = p.Layouts[0] with { Views = new[] { p.Layouts[0].Views[0] with { Contours = false, Locked = true } } };
        var b = DwgSave.Plan(p, s, new[] { (r.Road, (Corridor?)c) }, false, q => q.Section ? Charts.Section(q, c) : Charts.Profile(q, r.Al, r.Pr, r.Lines, r.Marks)); using var m = new MemoryStream(b); var d = DwgReader.Read(m); var o = d.Layouts.Where(l => l.IsPaperSpace).OrderBy(l => l.TabOrder).ToList(); Assert.Equal(p.Layouts.Select(l => l.Name), o.Select(l => l.Name));
        for (int i = 0; i < o.Count; i++)
        {
            Assert.Equal((841.0, 594.0), (o[i].PaperWidth, o[i].PaperHeight)); var vp = o[i].AssociatedBlock.Entities.OfType<ACadSharp.Entities.Viewport>().ToList(); Assert.Equal(1 + p.Layouts[i].Views.Length, vp.Count); if (p.Layouts[i].Views.Length == 0) continue; var v = p.Layouts[i].Views[0]; var w = vp[1]; Assert.Equal(1, vp[0].Id);
            // the drawing point at a paper corner, worked out from the stored viewport alone
            var paper = new Pt(v.X + 7, v.Y + 9); double k = w.ViewHeight / w.Height, dx = (paper.X - w.Center.X) * k + w.ViewCenter.X, dy = (paper.Y - w.Center.Y) * k + w.ViewCenter.Y, t = -w.TwistAngle; var at = new Pt(w.ViewTarget.X + dx * Math.Cos(t) - dy * Math.Sin(t), w.ViewTarget.Y + dx * Math.Sin(t) + dy * Math.Cos(t)); Assert.True(at.Dist(v.ToWorld(paper)) < 1e-6);
        }
        Assert.Contains(o[0].AssociatedBlock.Entities.OfType<ACadSharp.Entities.Viewport>().Last().FrozenLayers, x => x.Name == "C-CONTOUR-MAJOR"); Assert.Contains(o[0].AssociatedBlock.Entities, e => e.Layer.Name == "P-DESIGN");
    }
}
