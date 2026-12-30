using System.Text;
using Avalonia;
using Masar.App;
using Masar.Mobile;
using Xunit;
namespace Masar.Tests;

public class PhoneTests
{
    [Fact] public void OneFingerSlidesTwoEnlargeAroundTheirMiddle()
    {
        var f = new Fingers(); f.Down(1, new(100, 100), 0); Assert.Null(f.Move(1, new(104, 103))); var m = f.Move(1, new(150, 130))!.Value; Assert.Equal(new Point(100, 100), m.From); Assert.Equal(new Point(150, 130), m.To); Assert.Equal(1, m.By); f.Clear();
        f.Down(2, new(250, 130), 100); Point p = new(170, 90), q = p; void Step(int id, Point to) { var x = f.Move(id, to)!.Value; q = new(x.To.X + (q.X - x.From.X) * x.By, x.To.Y + (q.Y - x.From.Y) * x.By); } Step(2, new(300, 140)); Step(1, new(90, 100)); Step(2, new(360, 210));
        var t = f.Total; Assert.Equal(q.X, p.X * t.By + t.To.X, 6); Assert.Equal(q.Y, p.Y * t.By + t.To.Y, 6); Assert.Equal(Math.Sqrt(270 * 270 + 110 * 110) / 100, t.By, 6);
        Assert.Null(f.Up(1, new(90, 100), 200)); Assert.Null(f.Up(2, new(360, 210), 210)); Assert.Equal(0, f.Count);
    }
    [Fact] public void OnlyAShortStillTouchIsATap()
    {
        var f = new Fingers(); f.Down(1, new(50, 60), 1000); f.Move(1, new(53, 62)); Assert.Equal(new Point(50, 60), f.Up(1, new(53, 62), 1100)); f.Down(1, new(50, 60), 2000); Assert.Null(f.Up(1, new(50, 60), 2900)); f.Down(1, new(50, 60), 3000); f.Lost(1); Assert.Null(f.Up(1, new(50, 60), 3010));
        f.Down(1, new(5, 6), 4000); f.Down(2, new(80, 6), 4010); f.Up(2, new(80, 6), 4050); Assert.Null(f.Up(1, new(5, 6), 4060));
    }
    [Theory] [InlineData("AC1032\0\0", "a.bin", FileKind.Dwg)] [InlineData("  0\r\nSECTION\r\n", "x", FileKind.Dxf)] [InlineData("999\nmade by\n0\nSECTION", "x.txt", FileKind.Dxf)] [InlineData("\u00EF\u00BB\u00BF{\"Version\":5", "p", FileKind.Masar)] [InlineData("<?xml version", "p.dwg", FileKind.Xml)] [InlineData("hello", "a.dwg", FileKind.Unknown)] [InlineData("", "a.dwg", FileKind.Unknown)]
    public void FilesAreKnownByTheirBeginning(string s, string name, FileKind k) => Assert.Equal(k, Incoming.KindOf(Encoding.Latin1.GetBytes(s), name));
    [Theory] [InlineData("../../x/plan.dwg", "plan.dwg")] [InlineData("..\\..\\a.masar", "a.masar")] [InlineData("..", "file")] [InlineData("a:b?.dxf", "ab.dxf")] [InlineData("طريق 1.dwg", "طريق 1.dwg")] [InlineData("", "file")]
    public void NamesFromOtherProgramsCannotLeaveTheFolder(string s, string want) { Assert.Equal(want, Incoming.Safe(s)); Assert.True(Incoming.Safe(new string('x', 300) + ".dwg") is { Length: <= 100 } l && l.EndsWith(".dwg")); }
}
