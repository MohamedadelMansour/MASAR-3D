using System.Buffers.Binary;
using System.Globalization;
using System.Text;
namespace Masar.Core;

public struct CloudPoint { public double X, Y, Z; public byte R, G, B, Class; public ushort Light; }
/// <summary>How ground is taken from a cloud. Cell = size of a square that gives one level; Object = widest building or tree; Slope = steepest natural ground (rise per metre).</summary>
public sealed record CloudGround(string Way, double Cell, double Object, double Slope, double Tolerance, int Most)
{
    public const string Classed = "Points classed as ground", Find = "Find the ground (leave out buildings, trees, cars)", All = "All points";
}
public sealed record CloudResult(MeshData Mesh, double Cell, long Used, int Cells, int Low, double Worst, double Rms, double Area);

/// <summary>Laser or photo cloud in LAS or as text. Points are read from the file each time and never held in memory all at once.</summary>
public sealed class PointCloud
{
    public string File { get; } public bool Las { get; } public long Count { get; private set; } public Box Bounds { get; private set; } public double Z0 { get; private set; } public double Z1 { get; private set; } public bool Colour { get; private set; } public bool Light { get; private set; } public long[] Classes { get; } = new long[256]; public string System { get; private set; } = ""; public bool Degrees { get; private set; } public int Skipped { get; private set; } public double Metre { get; private set; } = 1;
    readonly bool northFirst; int format, size; long start, total; double sx, sy, sz, ox, oy, oz; ushort top;
    public PointCloud(string file, bool northFirst = false, CancellationToken stop = default)
    {
        File = file; this.northFirst = northFirst; var h = new byte[375]; int n; using (var f = Open()) n = f.ReadAtLeast(h, h.Length, false); Las = n >= 227 && h[0] == 'L' && h[1] == 'A' && h[2] == 'S' && h[3] == 'F'; if (Las) Header(h, n); else if (Encoding.ASCII.GetString(h, 0, Math.Min(n, 20)).TrimStart().StartsWith("ncols", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("This is an elevation grid, not a cloud. DEM reads it.");
        double x0 = double.MaxValue, y0 = x0, z0 = x0, x1 = double.MinValue, y1 = x1, z1 = x1; long c = 0; bool rgb = false, lit = false; Each((in CloudPoint p) => { c++; x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); z0 = Math.Min(z0, p.Z); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); z1 = Math.Max(z1, p.Z); Classes[p.Class]++; rgb |= (p.R | p.G | p.B) != 0; lit |= p.Light != 0; }, stop);
        if (c == 0) throw new InvalidDataException("No points could be read from the file."); (Count, Bounds, Z0, Z1, Colour, Light) = (c, new(x0, y0, x1, y1), z0, z1, rgb, lit); if (!Las) Degrees = Math.Abs(x0) <= 180 && Math.Abs(x1) <= 180 && Math.Abs(y0) <= 180 && Math.Abs(y1) <= 180 && x1 - x0 < .5 && y1 - y0 < .5 && z1 - z0 > 1 && c > 100;
    }
    FileStream Open() => new(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan);
    void Header(byte[] h, int n)
    {
        ushort U2(int i) => BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(i)); uint U4(int i) => BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(i)); double D(int i) => BinaryPrimitives.ReadDoubleLittleEndian(h.AsSpan(i)); int minor = h[25]; format = h[104]; size = U2(105); start = U4(96); total = U4(107); if ((format & 0xC0) != 0) throw new InvalidDataException("This is a compressed cloud (LAZ). Save it as LAS first, for example with CloudCompare or LAStools (laszip), and open that."); if (format > 10) throw new InvalidDataException($"LAS point format {format} is not known."); if (minor >= 4 && n >= 255 && U2(94) >= 375) { ulong q = BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(247)); if (q > 0) total = (long)Math.Min(q, long.MaxValue); }
        int least = new[] { 20, 28, 26, 34, 57, 63, 30, 36, 38, 59, 67 }[format]; if (size < least || start < U2(94)) throw new InvalidDataException("The LAS file is damaged."); (sx, sy, sz, ox, oy, oz) = (D(131), D(139), D(147), D(155), D(163), D(171)); if (sx == 0 || sy == 0 || sz == 0 || !double.IsFinite(sx + sy + sz + ox + oy + oz)) throw new InvalidDataException("The LAS file is damaged.");
        // the coordinate system stands in the records after the header
        using var f = Open(); f.Position = U2(94); uint count = U4(100); var r = new byte[54]; for (uint i = 0; i < count && i < 1000 && f.Position + 54 <= start; i++)
        {
            f.ReadExactly(r); int id = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(18)), len = BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(20)); if (f.Position + len > f.Length) break; var b = new byte[len]; f.ReadExactly(b); if (Encoding.ASCII.GetString(r, 2, 16).TrimEnd('\0') != "LASF_Projection") continue;
            if (id == 2112 && GeoSystem.Read(Encoding.UTF8.GetString(b).TrimEnd('\0')) is { } g) (System, Degrees, Metre) = (g.Name, g.Degrees, g.Metre); if (id == 34735) for (int k = 8; k + 8 <= len; k += 8) { int key = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(k)), v = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(k + 6)); if (key == 3072 && System == "") System = v is > 32600 and <= 32660 ? $"WGS 84 / UTM zone {v - 32600}N" : v is > 32700 and <= 32760 ? $"WGS 84 / UTM zone {v - 32700}S" : v == 32767 ? "" : $"EPSG {v}"; if (key == 1024 && v == 2) Degrees = true; if (key == 3076 && v is (9002 or 9003)) Metre = v == 9003 ? 1200 / 3937.0 : .3048; }
        }
        // some programs write colours from 0 to 255 instead of 0 to 65535
        int at = Rgb; if (at < 0) return; int seen = 0; f.Position = start; var q1 = new byte[size]; long step = Math.Max(1, total / 20000); for (long i = 0; i < total && seen < 20000; i += step, seen++) { f.Position = start + i * size; if (f.ReadAtLeast(q1, size, false) < size) break; for (int k = 0; k < 3; k++) top = Math.Max(top, BinaryPrimitives.ReadUInt16LittleEndian(q1.AsSpan(at + 2 * k))); }
    }
    int Rgb => format switch { 2 => 20, 3 or 5 => 28, 7 or 8 or 10 => 30, _ => -1 };
    public delegate void Take(in CloudPoint p);
    public void Each(Take take, CancellationToken stop = default)
    {
        if (!Las) { Text(take, stop); return; } using var f = Open(); f.Position = start; int batch = Math.Max(1, (1 << 20) / size); var b = new byte[batch * size]; int rgb = Rgb; bool wide = top > 255, modern = format >= 6; var p = new CloudPoint();
        for (long left = total; left > 0;)
        {
            stop.ThrowIfCancellationRequested(); int want = (int)Math.Min(batch, left), got = f.ReadAtLeast(b.AsSpan(0, want * size), want * size, false) / size; if (got == 0) break; left -= got; for (int i = 0; i < got; i++)
            {
                var r = b.AsSpan(i * size, size); byte c = r[modern ? 16 : 15]; if (modern ? (r[15] & 4) != 0 : (c & 0x80) != 0) continue; // marked as withheld
                p.X = BinaryPrimitives.ReadInt32LittleEndian(r) * sx + ox; p.Y = BinaryPrimitives.ReadInt32LittleEndian(r[4..]) * sy + oy; p.Z = BinaryPrimitives.ReadInt32LittleEndian(r[8..]) * sz + oz; p.Light = BinaryPrimitives.ReadUInt16LittleEndian(r[12..]); p.Class = modern ? c : (byte)(c & 31); if (rgb > 0) { ushort v = BinaryPrimitives.ReadUInt16LittleEndian(r[rgb..]), g = BinaryPrimitives.ReadUInt16LittleEndian(r[(rgb + 2)..]), u = BinaryPrimitives.ReadUInt16LittleEndian(r[(rgb + 4)..]); if (wide) { v >>= 8; g >>= 8; u >>= 8; } p.R = (byte)v; p.G = (byte)g; p.B = (byte)u; } take(p);
            }
        }
    }
    void Text(Take take, CancellationToken stop)
    {
        using var r = new StreamReader(Open()); int bad = 0; long n = 0, good = 0; var p = new CloudPoint(); Span<double> v = stackalloc double[8]; while (r.ReadLine() is { } line)
        {
            if ((++n & 0xFFFF) == 0) stop.ThrowIfCancellationRequested(); int c = 0, i = 0; var s = line.AsSpan(); bool ok = true; while (i < s.Length && c < 8) { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] is ',' or ';')) i++; int a = i; while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not (',' or ';')) i++; if (i == a) break; if (!double.TryParse(s[a..i], NumberStyles.Float, Geo.Inv, out v[c]) || !double.IsFinite(v[c])) { ok = c >= 3; break; } c++; }
            if (!ok || c < 3) { if (s.Trim().Length > 0 && !(c == 1 && ok)) { bad++; if (good == 0 && bad > 1000) throw new InvalidDataException("This is not a text file with three coordinates in every row."); } continue; } good++; (p.X, p.Y, p.Z) = northFirst ? (v[1], v[0], v[2]) : (v[0], v[1], v[2]); int k = c is 6 or 8 ? 3 : c == 7 ? 4 : -1; bool rgb = k > 0 && v[k] is >= 0 and <= 255 && v[k + 1] is >= 0 and <= 255 && v[k + 2] is >= 0 and <= 255 && v[k] % 1 == 0 && v[k + 1] % 1 == 0 && v[k + 2] % 1 == 0; (p.R, p.G, p.B) = rgb ? ((byte)v[k], (byte)v[k + 1], (byte)v[k + 2]) : ((byte)0, (byte)0, (byte)0); take(p);
        }
        Skipped = bad;
    }

    /// <summary>The ground as triangles.</summary>
    public CloudResult Ground(CloudGround o, Action<string>? tell = null, CancellationToken stop = default)
    {
        double s = o.Cell; if (!(s > 0)) throw new InvalidDataException("The cell must be larger than 0."); var b = Bounds; double w = b.X1 - b.X0, h = b.Y1 - b.Y0; s = Math.Max(s, Math.Sqrt(Math.Max(w, s) * Math.Max(h, s) / 1.5e7)); int W = (int)(w / s) + 1, H = (int)(h / s) + 1; if ((long)W * H > 1e8) throw new InvalidDataException("The cloud is too long and thin for this cell. Use a larger one."); bool classed = o.Way == CloudGround.Classed, find = o.Way == CloudGround.Find; int At(in CloudPoint p) => Math.Min(H - 1, (int)((p.Y - b.Y0) / s)) * W + Math.Min(W - 1, (int)((p.X - b.X0) / s)); int low = 0;
        float[]? floor = null; if (find) { tell?.Invoke("Finding the ground..."); floor = new float[W * H]; Array.Fill(floor, float.PositiveInfinity); Each((in CloudPoint p) => { if (p.Class is 7 or 18) return; ref var f = ref floor[At(p)]; f = Math.Min(f, (float)(p.Z - Z0)); }, stop); low = Clean(floor, W, H); Sift(floor, W, H, s, o, stop); }
        tell?.Invoke("Taking levels..."); var x = new float[W * H]; var y = new float[W * H]; var z = new double[W * H]; var c = new int[W * H]; long used = 0; Each((in CloudPoint p) => { if (p.Class is 7 or 18 || classed && p.Class != 2) return; int i = At(p); if (find && !(p.Z - Z0 >= floor![i] - .02 && p.Z - Z0 <= floor[i] + Math.Max(.15, s * o.Slope))) return; x[i] += (float)(p.X - b.X0 - i % W * s); y[i] += (float)(p.Y - b.Y0 - i / W * s); z[i] += p.Z; c[i]++; used++; }, stop);
        var at = new List<int>(); var v = new List<Pt3>(); for (int i = 0; i < c.Length; i++) if (c[i] > 0) { at.Add(i); v.Add(new(b.X0 + i % W * s + x[i] / c[i], b.Y0 + i / W * s + y[i] / c[i], z[i] / c[i])); } if (v.Count < 3) throw new InvalidDataException(classed ? "No points are classed as ground." : "Too few points are left for a surface. Use another cell or way."); x = y = null!; z = null!; var (m, worst, rms) = Thin(v, o, W, H, s, b, tell, stop);
        // no ground where there is none for a long way, but footprints of what was taken out stay covered
        int r = Math.Max(1, (int)Math.Ceiling((find || classed ? Math.Max(o.Object, 3 * s) : Math.Max(3 * s, 5)) / 2 / s)); var full = new float[W * H]; foreach (var i in at) full[i] = 1; int P = W + 2 * r, Q = H + 2 * r; var pad = new float[P * Q]; for (int j = 0; j < H; j++) Array.Copy(full, j * W, pad, (j + r) * P + r, W); Slide(pad, P, Q, r, true); Slide(pad, P, Q, r, false); Slide(pad, P, Q, 1, true); bool On(double px, double py) => pad[Math.Clamp((int)((py - b.Y0) / s) + r, 0, Q - 1) * P + Math.Clamp((int)((px - b.X0) / s) + r, 0, P - 1)] > 0;
        var t = new List<int>(m.T.Length); double area = 0; for (int i = 0; i < m.T.Length; i += 3) { Pt3 p = m.V[m.T[i]], q = m.V[m.T[i + 1]], e = m.V[m.T[i + 2]]; bool ok = On((p.X + q.X + e.X) / 3, (p.Y + q.Y + e.Y) / 3); foreach (var (j, k) in new[] { (p, q), (q, e), (e, p) }) for (int a = 1; ok && a < 4; a++) ok = On(j.X + (k.X - j.X) * a / 4, j.Y + (k.Y - j.Y) * a / 4); if (!ok) continue; t.Add(m.T[i]); t.Add(m.T[i + 1]); t.Add(m.T[i + 2]); area += Math.Abs((q.P() - p.P()).Cross(e.P() - p.P())) / 2; }
        if (t.Count == 0) throw new InvalidDataException("The points are too far apart for this cell. Use a larger one."); var id = new int[m.V.Length]; Array.Fill(id, -1); var keep = new List<Pt3>(); for (int i = 0; i < t.Count; i++) { if (id[t[i]] < 0) { id[t[i]] = keep.Count; keep.Add(m.V[t[i]]); } t[i] = id[t[i]]; } return new(new(keep.ToArray(), t.ToArray()), s, used, v.Count, low, worst, rms, area);
    }
    /// <summary>Takes away single cells that lie far below everything around them: false echoes from under the ground.</summary>
    static int Clean(float[] f, int W, int H)
    {
        var bad = new List<int>(); for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { float v = f[y * W + x]; if (float.IsInfinity(v)) continue; float next = float.PositiveInfinity; int near = 0, deep = 0; for (int j = Math.Max(0, y - 2); j <= Math.Min(H - 1, y + 2); j++) for (int i = Math.Max(0, x - 2); i <= Math.Min(W - 1, x + 2); i++) if ((i != x || j != y) && f[j * W + i] is var q && !float.IsInfinity(q)) { near++; if (q < v + 1) deep++; next = Math.Min(next, q); } if (near >= 5 && deep <= 1) bad.Add(y * W + x); } foreach (var i in bad) f[i] = float.PositiveInfinity; return bad.Count;
    }
    /// <summary>Progressive morphological filter (Zhang and others, 2003): what stands out above the opened surface is not ground.</summary>
    static void Sift(float[] f, int W, int H, double s, CloudGround o, CancellationToken stop)
    {
        var top = (float[])f.Clone(); int was = 0; for (int r = 1; ; r = r * 2) { stop.ThrowIfCancellationRequested(); int most = Math.Max(1, (int)Math.Ceiling(o.Object / 2 / s)); r = Math.Min(r, most); var n = (float[])top.Clone(); Slide(n, W, H, r, false); Slide(n, W, H, r, true); double dh = Math.Min(3, .15 + o.Slope * 2 * (r - was) * s); for (int i = 0; i < f.Length; i++) if (!float.IsInfinity(f[i]) && top[i] - n[i] > dh) f[i] = float.PositiveInfinity; top = n; was = r; if (r == most) break; }
    }
    /// <summary>Largest or smallest value in a square of 2r + 1 cells. Empty cells are +infinity for the smallest and count as nothing for the largest.</summary>
    static void Slide(float[] f, int W, int H, int r, bool max)
    {
        void Line(int from, int step, int n)
        {
            var g = new float[n]; for (int i = 0; i < n; i++) { float v = f[from + i * step]; g[i] = max ? float.IsInfinity(v) ? float.NegativeInfinity : v : v; } var q = new int[n]; int a = 0, z = 0, next = 0; for (int i = 0; i < n; i++) { while (next < n && next <= i + r) { while (z > a && (max ? g[q[z - 1]] <= g[next] : g[q[z - 1]] >= g[next])) z--; q[z++] = next++; } while (q[a] < i - r) a++; float v = g[q[a]]; f[from + i * step] = max && float.IsInfinity(v) ? float.PositiveInfinity : v; }
        }
        Parallel.For(0, H, y => Line(y * W, 1, W)); Parallel.For(0, W, x => Line(x, W, H));
    }
    /// <summary>As few points as hold the surface within the tolerance: starts coarse and adds the worst point of every triangle until none is out.</summary>
    static (MeshData M, double Worst, double Rms) Thin(List<Pt3> v, CloudGround o, int W, int H, double s, Box b, Action<string>? tell, CancellationToken stop)
    {
        int k = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((double)W * H / 4000))); var use = new bool[v.Count]; var first = new Dictionary<long, int>(); for (int i = 0; i < v.Count; i++) if (o.Tolerance <= 0 && v.Count <= o.Most) use[i] = true; else if (first.TryAdd((long)((v[i].Y - b.Y0) / s / k) * (W + 1) + (long)((v[i].X - b.X0) / s / k), i)) use[i] = true;
        var hull = new Dictionary<int, (int Lo, int Hi)>(); for (int i = 0; i < v.Count; i++) { int row = (int)((v[i].Y - b.Y0) / s / Math.Max(1, k / 4)); hull[row] = hull.TryGetValue(row, out var q) ? (v[i].X < v[q.Lo].X ? i : q.Lo, v[i].X > v[q.Hi].X ? i : q.Hi) : (i, i); } foreach (var q in hull.Values) use[q.Lo] = use[q.Hi] = true;
        for (int turn = 0; ; turn++)
        {
            stop.ThrowIfCancellationRequested(); var pts = new List<Pt3>(); for (int i = 0; i < v.Count; i++) if (use[i]) pts.Add(v[i]); var surf = Surface.Build(pts, new List<IReadOnlyList<Pt3>>()); tell?.Invoke($"Building the surface: {pts.Count} points..."); var e = new float[v.Count]; var tri = new int[v.Count]; Parallel.For(0, v.Count, i => { if (use[i]) { tri[i] = -2; return; } int t = surf.Find(v[i].P()); tri[i] = t; e[i] = t < 0 ? 0 : (float)Math.Abs(surf.PlaneZ(t, v[i].P()) - v[i].Z); });
            double worst = 0, sum = 0; var pick = new Dictionary<int, int>(); var cell = new Dictionary<long, int>(); for (int i = 0; i < v.Count; i++) { if (tri[i] == -1) { cell.TryAdd((long)((v[i].Y - b.Y0) / s / k) * (W + 1) + (long)((v[i].X - b.X0) / s / k), i); continue; } worst = Math.Max(worst, e[i]); sum += e[i] * (double)e[i]; if (e[i] > o.Tolerance && (!pick.TryGetValue(tri[i], out var j) || e[i] > e[j])) pick[tri[i]] = i; }
            int room = o.Most - pts.Count; if (turn >= 60 || room <= 0 || pick.Count == 0 && (cell.Count == 0 || turn > 20)) return (new(surf.V, surf.T), worst, Math.Sqrt(sum / v.Count)); foreach (var i in pick.Values.OrderByDescending(i => e[i]).Concat(cell.Values).Take(room)) use[i] = true;
        }
    }

    /// <summary>Picture of the cloud from above: its colours, else its brightness, else heights. Four bytes a pixel (red, green, blue, 255 = seen), top row first.</summary>
    public (byte[] Rgba, int W, int H, double Pixel) FromAbove(double pixel, int longest = 8000, CancellationToken stop = default)
    {
        var b = Bounds; double w = b.X1 - b.X0, h = b.Y1 - b.Y0; pixel = Math.Max(pixel, Math.Max(w, h) / longest); int W = Math.Max(1, (int)Math.Ceiling(w / pixel)), H = Math.Max(1, (int)Math.Ceiling(h / pixel)); var o = new byte[W * H * 4]; var high = new float[W * H]; Array.Fill(high, float.NegativeInfinity); double most = 1; if (!Colour && Light) { var hist = new long[65536]; Each((in CloudPoint p) => hist[p.Light]++, stop); long left = Count / 50; int i = 65535; while (i > 1 && (left -= hist[i]) > 0) i--; most = i; }
        Each((in CloudPoint p) => { if (p.Class is 7 or 18) return; int i = (H - 1 - Math.Min(H - 1, (int)((p.Y - b.Y0) / pixel))) * W + Math.Min(W - 1, (int)((p.X - b.X0) / pixel)); float z = (float)(p.Z - Z0); if (z <= high[i]) return; high[i] = z; i *= 4; o[i + 3] = 255; if (Colour) (o[i], o[i + 1], o[i + 2]) = (p.R, p.G, p.B); else if (Light) o[i] = o[i + 1] = o[i + 2] = (byte)Math.Min(255, 255 * Math.Sqrt(p.Light / most)); else { double t = Z1 > Z0 ? z / (Z1 - Z0) : 0; (o[i], o[i + 1], o[i + 2]) = ((byte)(255 * Math.Clamp(1.5 - Math.Abs(4 * t - 3), 0, 1)), (byte)(255 * Math.Clamp(1.5 - Math.Abs(4 * t - 2), 0, 1)), (byte)(255 * Math.Clamp(1.5 - Math.Abs(4 * t - 1), 0, 1))); } }, stop);
        for (int turn = 0; turn < 2; turn++) { var src = (byte[])o.Clone(); Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { int i = (y * W + x) * 4; if (src[i + 3] != 0) continue; int n = 0, r = 0, g = 0, u = 0; for (int j = Math.Max(0, y - 1); j <= Math.Min(H - 1, y + 1); j++) for (int k = Math.Max(0, x - 1); k <= Math.Min(W - 1, x + 1); k++) { int q = (j * W + k) * 4; if (src[q + 3] == 0) continue; n++; r += src[q]; g += src[q + 1]; u += src[q + 2]; } if (n < 3) continue; o[i] = (byte)(r / n); o[i + 1] = (byte)(g / n); o[i + 2] = (byte)(u / n); o[i + 3] = 255; } }); } return (o, W, H, pixel);
    }
}
