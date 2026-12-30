using Masar.Core; using Xunit;
public class PointExportTests
{
    static readonly SurveyPoint[] P = { new("10", 100.12345, 200, 5, "TREE"), new("2", 101, 201, 6, "BM, old"), new("3", 102, 202, 0, "TREE") { NoZ = true } };
    [Fact] public void Groups_GoToOneFileWithoutRepeats_OrToAFileEach()
    {
        var a = ("Trees", new PointGroup("Trees", Array.Empty<string>()) { Rule = new GroupRule { Desc = "TREE" } }.Members(P)); var b = ("A/B*", new PointGroup("A/B*", new[] { "3", "2" }).Members(P)); var parts = new[] { a, b, ("a_b_", new List<SurveyPoint> { P[1] }), ("Empty", new List<SurveyPoint>()) };
        var one = Assert.Single(PointFile.Files(P, new[] { a, b }, false)); Assert.Equal(P, one.Points); Assert.Equal(new[] { "10", "3" }, Assert.Single(PointFile.Files(P, new[] { a }, false)).Points.Select(q => q.Id));
        var each = PointFile.Files(P, parts, true); Assert.Equal(new[] { "Trees", "A_B_", "a_b_ (2)" }, each.Select(x => x.Name)); Assert.Equal(new[] { 2, 2, 1 }, each.Select(x => x.Points.Count));
    }
    [Theory] [InlineData("PNEZD", ",")] [InlineData("PENZD", "\t")]
    public void Text_ReadsBackTheSame(string format, string sep)
    {
        var (r, bad) = PointFile.Read(SiteTools.PointText(P, format, sep, 4), format); Assert.Empty(bad); Assert.Equal(new[] { "2", "3", "10" }, r.Select(q => q.Id)); Assert.True(r[1].NoZ); Assert.Equal(100.1235, r[2].N, 4); Assert.Equal(200, r[2].E); if (sep == "\t") Assert.Equal("BM, old", r[0].Desc);
    }
}
