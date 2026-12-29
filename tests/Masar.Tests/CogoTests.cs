using System.Text;
using Masar.Core;
using Xunit;
namespace Masar.Tests;

public class CogoTests
{
    /// <summary>Writes a point object the way Civil 3D does (all data here is made up).</summary>
    sealed class W
    {
        public readonly StringBuilder B = new();
        public W R(ulong v, int n) { for (int i = n - 1; i >= 0; i--) B.Append((v >> i & 1) == 1 ? '1' : '0'); return this; }
        public W Le(ulong v, int n) { for (int i = 0; i < n; i++) R(v >> 8 * i & 255, 8); return this; }
        public W BL(long v) => v == 0 ? R(2, 2) : v < 256 ? R(1, 2).R((ulong)v, 8) : R(0, 2).Le((ulong)v, 4);
        public W BS(int v) => v == 0 ? R(2, 2) : v == 256 ? R(3, 2) : v < 256 ? R(1, 2).R((ulong)v, 8) : R(0, 2).Le((ulong)v, 2);
        public W BD(double v) => v == 0 ? R(2, 2) : v == 1 ? R(1, 2) : R(0, 2).Le(BitConverter.DoubleToUInt64Bits(v), 8);
        public W S(string s) { BS(s.Length); foreach (var c in s) Le(c, 2); return this; }
        public (byte[] D, int End) Done(IEnumerable<string> texts)
        {
            var t = new W(); foreach (var s in texts) t.S(s); B.Append(t.B); int n = t.B.Length; if (n < 0x8000) Le((ulong)n, 2); else Le((ulong)(n >> 15), 2).Le((ulong)(n & 0x7fff | 0x8000), 2); R(1, 1); int end = B.Length;
            while (B.Length % 8 != 0) B.Append('1'); var s2 = B.ToString(); return (Enumerable.Range(0, s2.Length / 8).Select(i => Convert.ToByte(s2.Substring(i * 8, 8), 2)).ToArray(), end);
        }
    }
    const double None = -1e20;
    static readonly CogoPoint[] Pts = { new(3017031, 593829.502, 396096.711, 1000.68, "", "نقطة تحكم"), new(7, 1, 0, 0, "BM 1", "BM"), new(300, 500.25, -20.5, null, "", "TREE"), new(12, 510, 30, 12.5), new(256, 511, 31, 12.5, "BM 2", "TREE") };

    static (byte[] D, int End) Make(CogoPoint[] p, Func<List<string>, List<string>>? harm = null, long version = 1, long wrongKey = 0)
    {
        var w = new W().R(0b0001001000101010010, 19).BL(p.Length); foreach (var q in p) w.BL(version).BD(q.E).BD(q.N).BD(q.Z ?? None).BL(q.Number).BS(0x420);
        var t = new List<string> { "" }; long Id(string s) => 0x80001300 + Array.IndexOf(p.SelectMany(q => new[] { q.Name, q.Desc }).ToArray(), s);
        var noZ = p.Where(q => q.Z == null).ToList(); w.BL(0).BL(noZ.Count); foreach (var q in noZ) w.BL(q.Number); w.BL(0);
        var named = p.Where(q => q.Name != "").ToList(); w.BL(named.Count); foreach (var q in named) { w.BL(q.Number).BL(Id(q.Name)); t.Add(q.Name); } w.BL(named.Count); foreach (var q in named) { w.BL(Id(q.Name)).BL(q.Number); t.Add(q.Name); }
        var desc = p.Where(q => q.Desc != "").ToList(); w.BL(desc.Count); foreach (var q in desc) { w.BL(q.Number + wrongKey).BL(Id(q.Desc)); t.Add(q.Desc); } for (int i = 0; i < 13; i++) w.BL(0);
        return w.Done(harm == null ? t : harm(t));
    }

    [Fact]
    public void Points_with_numbers_elevations_names_and_descriptions()
    {
        var (d, end) = Make(Pts); var r = Cogo.Parse(d, end); Assert.NotNull(r); Assert.True(r!.Value.Texts); Assert.Equal(Pts, r.Value.Points);
        var many = Enumerable.Range(1, 3000).Select(i => new CogoPoint(i, 600000 + i * .37, 2700000 - i, i % 50 + .125, "", "D" + i)).ToArray(); (d, end) = Make(many); Assert.Equal(many, Cogo.Parse(d, end)!.Value.Points); // long texts use the two-word size
    }

    [Fact]
    public void Texts_that_do_not_fit_are_dropped_not_guessed()
    {
        var bare = Pts.Select(p => p with { Name = "", Desc = "" });
        foreach (var bad in new[] { Make(Pts, t => t.Skip(1).ToList()), Make(Pts, t => t.Take(4).ToList()), Make(Pts, t => { t[^1] = "other"; return t; }), Make(Pts, wrongKey: 1) }) { var r = Cogo.Parse(bad.D, bad.End)!.Value; Assert.False(r.Texts); Assert.Equal(bare, r.Points); }
    }

    [Fact]
    public void Unknown_layouts_and_damaged_data_are_refused()
    {
        var v = Make(Pts, version: 2); Assert.Null(Cogo.Parse(v.D, v.End)); var twice = Make(new[] { Pts[0], Pts[0] }); Assert.Null(Cogo.Parse(twice.D, twice.End)); var (d, end) = Make(Pts); Assert.Null(Cogo.Parse(d, 200)); Assert.Null(Cogo.Parse(Array.Empty<byte>(), 0));
        var rnd = new Random(5); for (int i = 0; i < 2000; i++) { var x = (byte[])d.Clone(); x[rnd.Next(x.Length)] ^= (byte)(1 << rnd.Next(8)); Cogo.Parse(x, end); var y = new byte[200]; rnd.NextBytes(y); Assert.Null(Cogo.Parse(y, 1600)); } // never throws, never invents points
    }

    [Fact]
    public void Entity_number()
    {
        foreach (var n in new long[] { 5, 255, 256, 3017031 }) { var w = new W().R(0x0E97C, 20).R(2, 2).BL(n).R(0b0010100, 7); int end = w.B.Length; var (d, _) = w.Done(Array.Empty<string>()); Assert.Equal(n, Cogo.NumberOf(d, end, new[] { 1L, n })); Assert.Null(Cogo.NumberOf(d, end, new[] { 1L })); }
    }

    [Fact]
    public void Points_keep_their_numbers_in_the_project()
    {
        var r = new DxfReader.Result(new(), new(), new(), new()); r.Cogo.AddRange(Pts.Select(p => p with { Layer = "V-NODE" })); var p = new Project(); p.Points.Add(new("7", 5, 5, 5)); Assert.Equal(1, r.AddCogo(p));
        Assert.Equal(new[] { "7", "3017031", "3017032", "300", "12", "256" }, p.Points.Select(q => q.Id)); var a = p.Points[1]; Assert.Equal((396096.711, 593829.502, 1000.68, "V-NODE"), (a.N, a.E, a.Z, a.Layer())); Assert.Equal("BM [BM 1]", p.Points[2].Desc);
        Assert.False(p.Points[3].Ground()); Assert.True(p.Points[4].Ground());
    }
}
