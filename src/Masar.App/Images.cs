using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Masar.Core;
using SkiaSharp;
using APoint = Avalonia.Point;
namespace Masar.App;

/// <summary>Reads pictures once and draws them. Large ones are kept at a size the screen and the paper can use.</summary>
static class Images
{
    const long Most = 40_000_000, Refuse = 400_000_000; sealed class Kept { public Bitmap? B; public string? Error; public Dictionary<int, Bitmap> Less = new(); }
    static readonly ConditionalWeakTable<Picture, Kept> kept = new(); static readonly object gate = new();
    /// <summary>Size in pixels of a picture file; says why when it is none.</summary>
    public static (int W, int H) Size(byte[] data) { using var c = SKCodec.Create(new SKMemoryStream(data)) ?? throw new InvalidDataException("This is not a picture that can be read (PNG, JPG, BMP, GIF, WebP)."); return (c.Info.Width, c.Info.Height); }
    public static string? Error(Picture p) => Of(p).Error;
    public static void Again(Picture p) { lock (gate) kept.Remove(p); }
    static Kept Of(Picture p) { lock (gate) { if (kept.TryGetValue(p, out var k)) return k; k = Load(p); kept.Add(p, k); return k; } }
    static Kept Load(Picture p)
    {
        try
        {
            if (p.Data == null && (p.Source == null || Pictures.Remote(p.Source))) return new() { Error = p.Source == null ? "it has no file" : "it lies on the network by its path alone; attach it again to keep it" }; if (p.Data == null && !File.Exists(p.Source)) return new() { Error = "the file was not found: " + p.Source };
            using var c = SKCodec.Create(new SKMemoryStream(p.Data ?? File.ReadAllBytes(p.Source!))) ?? throw new InvalidDataException("it is not a picture that can be read"); long n = (long)c.Info.Width * c.Info.Height; var size = new SKSizeI(c.Info.Width, c.Info.Height); if (n > Most) size = c.GetScaledDimensions((float)Math.Sqrt((double)Most / n)); if ((long)size.Width * size.Height > Refuse) throw new InvalidDataException($"it is too large ({c.Info.Width} x {c.Info.Height} pixels)");
            bool solid = c.Info.AlphaType == SKAlphaType.Opaque; using var b = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, solid ? SKAlphaType.Opaque : SKAlphaType.Premul)); var r = c.GetPixels(b.Info, b.GetPixels()); if (r is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException($"it is damaged ({r})");
            var use = b; SKBitmap? small = null; if ((long)b.Width * b.Height > Most) { double k = Math.Sqrt((double)Most / b.Width / b.Height); use = small = b.Resize(b.Info.WithSize((int)(b.Width * k), (int)(b.Height * k)), SKFilterQuality.Medium) ?? b; }
            var o = new Bitmap(PixelFormat.Bgra8888, solid ? AlphaFormat.Opaque : AlphaFormat.Premul, use.GetPixels(), new PixelSize(use.Width, use.Height), new Vector(96, 96), use.RowBytes); small?.Dispose(); return new() { B = o };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OutOfMemoryException) { return new() { Error = e is OutOfMemoryException ? "there is not enough memory for it" : e.Message }; }
    }
    /// <summary>Draws a picture. S turns drawing into screen points, dense = pixels per screen unit, frame = its edge (null = none).</summary>
    public static void Draw(DrawingContext c, Project p, ImageEnt i, Func<Pt, APoint> S, double dense, IPen? frame)
    {
        var ring = i.Ring(); StreamGeometry Edge() { var g = new StreamGeometry(); using var x = g.Open(); x.BeginFigure(S(ring[0]), true); foreach (var q in ring.Skip(1)) x.LineTo(S(q)); x.EndFigure(true); return g; }
        var k = p.Picture(i.Picture) is { } pic ? Of(pic) : null; if (k?.B is not { } b)
        {
            var pen = frame ?? new Pen(Brushes.Gray, 1); c.DrawGeometry(null, pen, Edge()); APoint s = S(ring[0]), t = S(ring[ring.Length / 2]); c.DrawLine(pen, s, t); var ft = Ui.Ft($"{i.Picture} (not found)", 11, pen.Brush ?? Brushes.Gray); if (Math.Abs(t.X - s.X) > ft.Width) c.DrawText(ft, new(Math.Min(s.X, t.X) + 4, Math.Max(s.Y, t.Y) - 18)); return;
        }
        APoint top = S(i.At(new(0, 1))), right = S(i.At(new(1, 1))), low = S(i.At(new(0, 0))); double w = Math.Sqrt(Math.Pow(right.X - top.X, 2) + Math.Pow(right.Y - top.Y, 2)) * dense, h = Math.Sqrt(Math.Pow(low.X - top.X, 2) + Math.Pow(low.Y - top.Y, 2)) * dense; if (w < .5 || h < .5) return;
        // half sizes keep a small drawing of a large picture clean, and a PDF small
        int n = 0; for (double q = Math.Min(b.PixelSize.Width / w, b.PixelSize.Height / h); q >= 2 && n < 12 && b.PixelSize.Width >> n + 1 > 0 && b.PixelSize.Height >> n + 1 > 0; q /= 2) n++; var use = b; if (n > 0) lock (gate) { if (!k.Less.TryGetValue(n, out var z)) k.Less[n] = z = b.CreateScaledBitmap(new(Math.Max(1, b.PixelSize.Width >> n), Math.Max(1, b.PixelSize.Height >> n)), BitmapInterpolationMode.HighQuality); use = z; }
        double pw = use.Size.Width, ph = use.Size.Height; var m = new Matrix((right.X - top.X) / pw, (right.Y - top.Y) / pw, (low.X - top.X) / ph, (low.Y - top.Y) / ph, top.X, top.Y);
        using (i.Clip.Length > 2 ? c.PushGeometryClip(Edge()) : c.PushOpacity(1)) using (c.PushOpacity(1 - Math.Clamp(i.Fade, 0, 90) / 100)) using (c.PushTransform(m)) using (c.PushRenderOptions(new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality })) c.DrawImage(use, new Rect(0, 0, pw, ph)); if (frame != null) c.DrawGeometry(null, frame, Edge());
    }
}
