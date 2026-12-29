using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Masar.Core;
namespace Masar.App;

/// <summary>Orthographic 3D view with its own depth-buffered rasteriser, so it does not depend on graphics drivers.</summary>
public sealed class View3D : Control
{
    readonly Doc doc; double yaw = -0.6, pitch = 0.75, zoom = 1, ox, oy; public double Exag = 2; Avalonia.Point? last; bool panning; WriteableBitmap? bmp; int[] px = Array.Empty<int>(); float[] zb = Array.Empty<float>();
    sealed record Tri(Pt3 A, Pt3 B, Pt3 C, int Rgb); List<Tri> tris = new(), ground = new(), pipes = new(); bool stale = true; Pt3 mid; double radius = 1;
    public View3D(Doc d) { doc = d; ClipToBounds = true; doc.Changed += () => { stale = true; InvalidateVisual(); }; }

    void Rebuild()
    {
        stale = false; tris = new(); var js = doc.P.Junctions.Select(j => doc.Joined(j).R).OfType<JunctionResult>().ToList(); var gm = doc.P.Gradings.Select(x => doc.Graded(x).R?.Mesh).Concat(js.Select(j => j.Top())).Where(m => m is { T.Length: > 0 }).ToList(); pipes = new(); var eg = doc.Surf; if (eg == null && gm.Count == 0 && doc.P.Networks.Count == 0) return; var tubes = doc.P.Networks.Select(n => Drainage.Mesh(n)).ToList(); var all = (eg?.V ?? Array.Empty<Pt3>()).Concat(gm.SelectMany(m => m!.V)).Concat(eg == null ? tubes.SelectMany(m => m.V) : Array.Empty<Pt3>()).ToList(); if (all.Count == 0) return; double z0 = all.Min(v => v.Z), z1 = Math.Max(z0 + 1e-6, all.Max(v => v.Z)); var g = eg; var b = Box.Of(all.Select(v => v.P())); mid = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2, (z0 + z1) / 2); radius = Math.Max(1, new Pt(b.X1 - b.X0, b.Y1 - b.Y0).Len() / 2);
        foreach (var r in doc.P.Roads) if (doc.Of(r).Cor is { } c && g != null)
            {
                try { g = c.GroundAround(g); } catch (InvalidDataException) { }
                var (v, t, of) = c.MeshNamed();
                for (int i = 0; i < t.Length; i += 3) { Pt3 p = v[t[i]], q = v[t[i + 1]], s = v[t[i + 2]]; var o = of[i / 3]; bool Is(params string[] n) => n.Any(x => o.StartsWith(x, StringComparison.OrdinalIgnoreCase)); Add(p, q, s, Is("Daylight", "Ditch", "Berm") ? 0xB98A54 : Is("Shoulder") ? 0x9A958A : Is("Kerb", "Curb", "Sidewalk", "Median", "Walk") ? 0xC4C8CC : 0x5A6068); }
            }
        var asphalt = js.Select(j => new Surface(j.Pave.V, j.Pave.T)).ToList(); var hard = js.Where(j => j.Shoulder.T.Length > 0).Select(j => { var m = Junctions.Join(new[] { j.Shoulder }); return new Surface(m.V, m.T); }).ToList(); int Tone(Pt3 p, Pt3 q, Pt3 s) { var c = new Pt((p.X + q.X + s.X) / 3, (p.Y + q.Y + s.Y) / 3); return asphalt.Any(a => a.ElevationAt(c) != null) ? 0x5A6068 : hard.Any(a => a.ElevationAt(c) != null) ? 0x9A958A : 0xB98A54; }
        var gs = gm.Select(m => new Surface(m!.V, m.T)).ToList(); foreach (var m in gm) { Surface? was = g; if (g != null) try { var q = Terrain.Paste(new(g.V, g.T), m!); g = new(q.V, q.T); } catch (InvalidDataException) { } if (ReferenceEquals(g, was)) for (int i = 0; i < m!.T.Length; i += 3) Add(m.V[m.T[i]], m.V[m.T[i + 1]], m.V[m.T[i + 2]], Tone(m.V[m.T[i]], m.V[m.T[i + 1]], m.V[m.T[i + 2]])); }
        if (g != null) for (int i = 0; i < g.T.Length; i += 3) { Pt3 p = g.V[g.T[i]], q = g.V[g.T[i + 1]], s = g.V[g.T[i + 2]]; Add(p, q, s, gs.Any(m => m.ElevationAt(new((p.X + q.X + s.X) / 3, (p.Y + q.Y + s.Y) / 3)) != null) ? Tone(p, q, s) : Ramp(((p.Z + q.Z + s.Z) / 3 - z0) / (z1 - z0))); }
        ground = tris; tris = pipes; foreach (var m in tubes) for (int i = 0; i < m.T.Length; i += 3) Add(m.V[m.T[i]], m.V[m.T[i + 1]], m.V[m.T[i + 2]], 0x4DA3FF); tris = ground;
        void Add(Pt3 p, Pt3 q, Pt3 s, int rgb) { Pt3 M(Pt3 a) => new(a.X - mid.X, a.Y - mid.Y, a.Z - mid.Z); tris.Add(new(M(p), M(q), M(s), rgb)); }
    }
    static readonly int[] Stops = { 0x3F7D4E, 0x86A95B, 0xD8C77E, 0xB98A5A, 0xE9E4DC };
    static int Ramp(double t) { t = Math.Clamp(t, 0, 1) * 4; int i = Math.Min(3, (int)t); double f = t - i; int C(int s) => (int)((Stops[i] >> s & 255) * (1 - f) + (Stops[i + 1] >> s & 255) * f); return C(16) << 16 | C(8) << 8 | C(0); }

    public void Reset() { yaw = -0.6; pitch = 0.75; zoom = 1; ox = oy = 0; InvalidateVisual(); }
    public override void Render(DrawingContext c)
    {
        var sc = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1; int w = (int)(Bounds.Width * sc), h = (int)(Bounds.Height * sc); if (w < 4 || h < 4) return; if (stale) Rebuild();
        if (tris.Count + pipes.Count == 0) { c.FillRectangle(Ui.Bg, new(Bounds.Size)); var t = Ui.Ft("Build a ground surface to see it in 3D.", 14, Ui.Dim); c.DrawText(t, new((Bounds.Width - t.Width) / 2, Bounds.Height / 2)); return; }
        if (bmp == null || bmp.PixelSize.Width != w || bmp.PixelSize.Height != h) { bmp?.Dispose(); bmp = new(new(w, h), new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque); px = new int[w * h]; zb = new float[w * h]; }
        for (int y = 0; y < h; y++) { double f = y / (double)h; Array.Fill(px, unchecked((int)0xFF000000) | (int)(20 + 26 * f) << 16 | (int)(26 + 32 * f) << 8 | (int)(34 + 40 * f), y * w, w); }
        Array.Fill(zb, float.MinValue); Draw(w, h, tris); if (pipes.Count > 0) { Array.Fill(zb, float.MinValue); Draw(w, h, pipes); } // pipes show through the ground
        using (var l = bmp.Lock()) for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, l.Address + y * l.RowBytes, w);
        c.DrawImage(bmp, new(0, 0, w, h), new(Bounds.Size)); c.DrawText(Ui.Ft("Drag: orbit    Middle/right drag: pan    Wheel: zoom    Double-click: reset", 11, Ui.Dim), new(12, 10));
    }
    void Draw(int w, int h, List<Tri> list)
    {
        double k = Math.Min(w, h) * .62 / radius * zoom, cy = Math.Cos(yaw), sy = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch), dx = w / 2.0 + ox * w, dy = h / 2.0 + oy * h;
        (double x, double y, double z) V(Pt3 p) { double x = p.X * cy - p.Y * sy, y = p.X * sy + p.Y * cy, z = p.Z * Exag; return (dx + x * k, dy - (y * sp + z * cp) * k, z * sp - y * cp); }
        foreach (var t in list)
        {
            var (ax, ay, az) = V(t.A); var (bx, by, bz) = V(t.B); var (qx, qy, qz) = V(t.C); double area = (bx - ax) * (qy - ay) - (by - ay) * (qx - ax); if (Math.Abs(area) < 1e-9) continue;
            int x0 = (int)Math.Max(0, Math.Ceiling(Math.Min(ax, Math.Min(bx, qx)) - .5)), x1 = (int)Math.Min(w - 1, Math.Floor(Math.Max(ax, Math.Max(bx, qx)) - .5)), y0 = (int)Math.Max(0, Math.Ceiling(Math.Min(ay, Math.Min(by, qy)) - .5)), y1 = (int)Math.Min(h - 1, Math.Floor(Math.Max(ay, Math.Max(by, qy)) - .5)); if (x0 > x1 || y0 > y1) continue;
            double ux = t.B.X - t.A.X, uy = t.B.Y - t.A.Y, uz = (t.B.Z - t.A.Z) * Exag, vx = t.C.X - t.A.X, vy = t.C.Y - t.A.Y, vz = (t.C.Z - t.A.Z) * Exag, nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; if (nz < 0) { nx = -nx; ny = -ny; nz = -nz; }
            double sh = Math.Clamp(.35 + .75 * (-.45 * nx + .45 * ny + .77 * nz) / Math.Sqrt(nx * nx + ny * ny + nz * nz), .2, 1.1); int C(int s) => Math.Min(255, (int)((t.Rgb >> s & 255) * sh)); int col = unchecked((int)0xFF000000) | C(16) << 16 | C(8) << 8 | C(0);
            double e = 1 / area, l1dx = (qy - ay) * e, l1dy = -(qx - ax) * e, l2dx = -(by - ay) * e, l2dy = (bx - ax) * e, zx = l1dx * (bz - az) + l2dx * (qz - az);
            for (int y = y0; y <= y1; y++)
            {
                double py = y + .5 - ay, l1 = (x0 + .5 - ax) * l1dx + py * l1dy, l2 = (x0 + .5 - ax) * l2dx + py * l2dy, z = az + l1 * (bz - az) + l2 * (qz - az); int i = y * w + x0;
                for (int x = x0; x <= x1; x++, i++, l1 += l1dx, l2 += l2dx, z += zx) if (l1 >= -1e-9 && l2 >= -1e-9 && l1 + l2 <= 1 + 1e-9 && z > zb[i]) { zb[i] = (float)z; px[i] = col; }
            }
        }
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { if (e.ClickCount == 2) { Reset(); return; } last = e.GetPosition(this); panning = !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed; e.Pointer.Capture(this); }
    protected override void OnPointerMoved(PointerEventArgs e) { if (last is not { } q) return; var p = e.GetPosition(this); if (panning) { ox += (p.X - q.X) / Bounds.Width; oy += (p.Y - q.Y) / Bounds.Height; } else { yaw += (p.X - q.X) * .008; pitch = Math.Clamp(pitch + (p.Y - q.Y) * .008, .05, Math.PI / 2); } last = p; InvalidateVisual(); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { last = null; e.Pointer.Capture(null); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { zoom = Math.Clamp(zoom * Math.Pow(1.2, e.Delta.Y), .1, 200); InvalidateVisual(); }
}
