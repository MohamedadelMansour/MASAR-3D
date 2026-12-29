using Masar.Core;
namespace Masar.Tests;

public class ClipTests
{
    [Fact]
    public void Copy_goes_to_another_project_with_its_layers_and_blocks()
    {
        var a = new Project(); a.Layers.Add(new("Walls", "#FF5555") { Locked = true }); a.Blocks.Add(new("In", new Entity[] { new CircleEnt(new(0, 0), 1) })); a.Blocks.Add(new("Out", new Entity[] { new InsertEnt("In", new(2, 0)) })); a.Blocks.Add(new("Other", new Entity[] { new CircleEnt(new(0, 0), 9) }));
        a.Entities.Add(new LineEnt(new(10, 20), new(30, 40)) { Layer = "Walls" }); a.Entities.Add(new InsertEnt("Out", new(50, 60))); a.Link();
        var c = Clip.Of(a, a.Entities, Array.Empty<SurveyPoint>()); Assert.Equal(10, c.Base.X, 9); Assert.Equal(20, c.Base.Y, 9);
        var b = new Project(); var r = c.Into(b, new(100, 0)); Assert.Equal(2, b.Entities.Count); Assert.Equal(new[] { "In", "Out" }, b.Blocks.Select(x => x.Name).OrderBy(x => x));
        var l = Assert.IsType<LineEnt>(b.Entities[0]); Assert.Equal(110, l.A.X, 9); Assert.Equal("Walls", l.Layer); Assert.False(b.Layers.Single(x => x.Name == "Walls").Locked); Assert.NotEmpty(((InsertEnt)b.Entities[1]).Items); Assert.Equal(2, r.E.Count);
    }
    [Fact]
    public void Survey_points_keep_free_numbers_and_never_repeat_one()
    {
        var a = new Project(); a.Points.Add(new("1", 5, 5, 7)); a.Points.Add(new("8", 6, 6, 7)); var b = new Project(); b.Points.Add(new("1", 0, 0, 0)); b.Points.Add(new("3", 0, 0, 0));
        var c = Clip.Of(a, Array.Empty<Entity>(), a.Points); var r = c.Into(b, new(10, 20)); Assert.Equal(1, r.Renumbered); Assert.Equal(new[] { "1", "3", "9", "8" }, b.Points.Select(p => p.Id)); Assert.Equal((15.0, 25.0, 7.0), (b.Points[2].E, b.Points[2].N, b.Points[2].Z));
        c.Into(b, new(0, 0)); Assert.Equal(b.Points.Count, b.Points.Select(p => p.Id).Distinct().Count());
    }
    [Fact]
    public void Pasted_boundary_does_not_become_a_second_surface_boundary()
    {
        var a = new Project(); var sq = new Vtx[] { new(0, 0), new(9, 0), new(9, 9) }; a.Entities.Add(new PolyEnt(sq, true, PolyRole.Boundary)); a.Entities.Add(new PolyEnt(sq, false, PolyRole.Breakline));
        Clip.Of(a, a.Entities, Array.Empty<SurveyPoint>()).Into(a, new(20, 0)); Assert.Equal(new[] { PolyRole.Boundary, PolyRole.Breakline, PolyRole.None, PolyRole.Breakline }, a.Entities.Cast<PolyEnt>().Select(p => p.Role));
    }
    [Fact]
    public void Empty_copy_is_refused() => Assert.Throws<InvalidDataException>(() => Clip.Of(new(), Array.Empty<Entity>(), Array.Empty<SurveyPoint>()));
}
