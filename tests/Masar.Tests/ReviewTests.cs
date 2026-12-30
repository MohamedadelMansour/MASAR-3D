using Masar.Core;
using Xunit;
namespace Masar.Tests;

/// <summary>Regressions found in the 0.30.4 review: damaged or Arabic-locale input must be reported, never silently shifted, dropped or crashed on.</summary>
public class ReviewTests
{
    [Fact]
    public void LandXml_keeps_points_without_elevation()
    {
        var p = new Project();
        p.Points.Add(new("1", 2765432.5, 512345.25, 100.5, "GL"));
        p.Points.Add(new("2", 2765440, 512350, 0, "MH") { NoZ = true });
        var (pts, _, _) = LandXml.Read(LandXml.Write(p, null, Array.Empty<(string, Pt3[], int[])>()));
        Assert.Equal(2, pts.Count);
        Assert.False(pts[0].NoZ); Assert.Equal(100.5, pts[0].Z, 6);
        Assert.True(pts[1].NoZ); Assert.Equal(2765440, pts[1].N, 6); Assert.Equal(512350, pts[1].E, 6);
    }

    [Fact]
    public void LandXml_rejects_nan_and_words_instead_of_importing_them()
    {
        const string head = "<LandXML xmlns=\"http://www.landxml.org/schema/LandXML-1.2\"><CgPoints><CgPoint name=\"1\">";
        const string tail = "</CgPoint></CgPoints></LandXML>";
        Assert.Throws<InvalidDataException>(() => LandXml.Read(head + "NaN 512345 100" + tail));
        Assert.Throws<InvalidDataException>(() => LandXml.Read(head + "abc 512345 100" + tail));
    }

    [Fact]
    public void PointFile_semicolon_decimal_comma_reads_the_same_coordinates()
    {
        var (pts, bad) = PointFile.Read("1;2765432,5;512345,25;100,5;GL\n", "PNEZD");
        Assert.Empty(bad); var q = Assert.Single(pts);
        Assert.Equal(2765432.5, q.N, 6); Assert.Equal(512345.25, q.E, 6); Assert.Equal(100.5, q.Z, 6);
    }

    [Fact]
    public void PointFile_decimal_comma_with_comma_separator_is_reported_not_shifted()
    {
        var (pts, bad) = PointFile.Read("1,2765432,5,512345,2,100,5,GL\n2,2765440,512350,101,MH\n", "PNEZD");
        var q = Assert.Single(pts); Assert.Equal("2", q.Id);
        Assert.Single(bad);
    }

    [Fact]
    public void PointFile_first_bad_row_is_reported_but_a_header_is_not()
    {
        var (pts, bad) = PointFile.Read("1,oops,512345,100,GL\n2,2765440,512350,101,MH\n", "PNEZD");
        Assert.Single(pts); Assert.Single(bad);
        var (pts2, bad2) = PointFile.Read("Point,Northing,Easting,Elevation,Description\n2,2765440,512350,101,MH\n", "PNEZD");
        Assert.Single(pts2); Assert.Empty(bad2);
    }

    [Fact]
    public void PointFile_arabic_digits_read_as_numbers()
    {
        var (pts, bad) = PointFile.Read("1,٢٧٦٥٤٣٢٫٥,512345.25,100.5,GL\n", "PNEZD");
        Assert.Empty(bad); Assert.Equal(2765432.5, Assert.Single(pts).N, 6);
    }

    [Theory]
    [InlineData("1,100,200,5,TREE\n2,101,201,6,BM\n", "PNEZ")] [InlineData("1,100,200,5,\n2,101,201,6,\n", "PNEZ")] [InlineData("1,100,200,5,12,3\n2,101,201,6,BM\n", "PNEZD")] [InlineData("100,200,5,7,8\n101,201,6,7,8\n", "NEZ")] [InlineData("رقم,شمال,شرق,منسوب,وصف\n1,100,200,5,A\n2,101,201,6,B\n", "PNEZD")]
    public void PointFile_more_columns_than_the_order_still_read(string text, string format)
    {
        var (pts, bad) = PointFile.Read(text, format); Assert.Empty(bad); Assert.Equal(new[] { (100.0, 200.0, 5.0), (101, 201, 6) }, pts.Select(q => (q.N, q.E, q.Z)));
    }

    [Theory]
    [InlineData("1,2765432,5,512345,2\n2,2765440,1,512350,4\n")] [InlineData("1,2765432,5,512345,2,100,5,GL\n2,2765440,512350,3,101,5,GL\n")]
    public void PointFile_decimal_commas_are_never_shifted(string text)
    {
        var (pts, bad) = PointFile.Read(text, "PNEZD"); Assert.Empty(pts); Assert.Equal(2, bad.Count); Assert.Contains("decimal commas", bad[0]);
    }

    [Fact]
    public void Group_numbers_match_in_either_digits()
    {
        var p = new[] { new SurveyPoint("٤٥", 1, 2, 3), new SurveyPoint("46", 1, 2, 3), new SurveyPoint("50", 1, 2, 3) }; int N(string s) => new PointGroup("g", Array.Empty<string>()) { Rule = new GroupRule(s) }.Members(p).Count;
        Assert.Equal(1, N("٤٥")); Assert.Equal(1, N("45")); Assert.Equal(2, N("٤٥-٤٦")); Assert.Equal(2, N("45-46"));
    }

    [Fact]
    public void Direction_arabic_digits_do_not_throw()
    {
        Assert.Equal(Survey.Direction("45"), Survey.Direction("٤٥"));
        Assert.Null(Survey.Direction("not a direction"));
    }

    [Fact]
    public void Project_null_elements_are_a_damaged_file_not_a_crash()
    {
        Assert.Throws<InvalidDataException>(() => Project.FromJson("{\"Version\":18,\"Roads\":[null]}"));
        Assert.Throws<InvalidDataException>(() => Project.FromJson("{\"Version\":18,\"Layers\":[null]}"));
        Assert.Throws<InvalidDataException>(() => Project.FromJson("{\"Version\":18,\"Points\":[{\"Id\":null,\"N\":1,\"E\":2,\"Z\":3,\"Desc\":\"\"}]}"));
        Assert.Throws<InvalidDataException>(() => Project.FromJson("{\"Version\":18,\"Groups\":[null]}"));
    }

    [Fact]
    public void Ticks_and_station_step_always_finish()
    {
        var a = new Alignment(new[] { new Pi(0, 0), new Pi(100, 0) }, 0);
        Assert.Empty(a.Ticks(0, 0, 100)); Assert.Empty(a.Ticks(-20, 0, 100));
        Assert.Equal(100, Export.StationStep(double.PositiveInfinity));
        Assert.True(Export.StationStep(500) > 0);
    }

    [Fact]
    public void Alignment_without_elements_reports_its_error()
    {
        var a = new Alignment(new[] { new Pi(0, 0) }, 0);
        Assert.Throws<InvalidDataException>(() => a.At(0));
    }

    [Fact]
    public void Xlsx_duplicate_sheet_names_still_open()
    {
        var bytes = Xlsx.Write(new XSheet("Road 1/2"), new XSheet("Road 1:2"), new XSheet(new string('x', 40)), new XSheet(new string('x', 40)));
        using var z = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        var xml = new StreamReader(z.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd();
        var names = System.Text.RegularExpressions.Regex.Matches(xml, "name=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, n => Assert.True(n.Length <= 31));
    }

    [Fact]
    public void Xlsx_short_table_row_is_padded()
    {
        var s = XSheet.Table("T", new[] { "A", "B", "C" }, new[] { new object?[] { 1.0 } }, _ => false);
        Assert.NotEmpty(Xlsx.Write(s));
        Assert.NotEmpty(Xlsx.Write());
    }
}
