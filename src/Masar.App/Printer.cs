using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;
namespace Masar.App;

/// <summary>A page ready to be drawn: size in millimetres and a drawing in the same unit, from the top left corner.</summary>
public sealed record PlotPage(double W, double H, Action<SKCanvas> Draw);

/// <summary>Paper size offered by a printer driver, upright, in millimetres.</summary>
public sealed record PrintPaper(short Id, string Name, double W, double H);

/// <summary>Printers and plotters of Windows. Pages are sent as pictures in bands, so that any driver can take them.</summary>
[SupportedOSPlatform("windows")]
public static class Printer
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Info5 { public string Name, Port; public uint Attributes, T1, T2; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DocInfo { public int Size; public string Name; public string? Output, Type; public int Kind; }
    [StructLayout(LayoutKind.Sequential)] struct Bmi { public int Size, W, H; public short Planes, Bits; public int Compression, Image, Px, Py, Used, Important; }
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "EnumPrintersW")] static extern bool EnumPrinters(int flags, string? name, int level, IntPtr buf, int size, out int need, out int count);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetDefaultPrinterW")] static extern bool GetDefaultPrinter([Out] char[]? name, ref int size);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "DeviceCapabilitiesW")] static extern int DeviceCapabilities(string device, string? port, short what, IntPtr output, IntPtr mode);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenPrinterW")] static extern bool OpenPrinter(string name, out IntPtr h, IntPtr defaults);
    [DllImport("winspool.drv", SetLastError = true)] static extern bool ClosePrinter(IntPtr h);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "DocumentPropertiesW")] static extern int DocumentProperties(IntPtr window, IntPtr printer, string device, byte[]? output, byte[]? input, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateDCW")] static extern IntPtr CreateDC(string? driver, string device, string? port, byte[] mode);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int index);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "StartDocW")] static extern int StartDoc(IntPtr dc, ref DocInfo info);
    [DllImport("gdi32.dll", SetLastError = true)] static extern int StartPage(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern int EndPage(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern int EndDoc(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int AbortDoc(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll", SetLastError = true)] static extern int StretchDIBits(IntPtr dc, int x, int y, int w, int h, int sx, int sy, int sw, int sh, IntPtr bits, ref Bmi info, int use, int op);
    const int Cancelled = 1223;

    static List<Info5> Found()
    {
        EnumPrinters(6, null, 5, IntPtr.Zero, 0, out int need, out _); var r = new List<Info5>(); if (need <= 0) return r; var b = Marshal.AllocHGlobal(need);
        try { if (EnumPrinters(6, null, 5, b, need, out _, out int n)) for (int i = 0; i < n; i++) r.Add(Marshal.PtrToStructure<Info5>(b + i * Marshal.SizeOf<Info5>())); return r; } finally { Marshal.FreeHGlobal(b); }
    }
    /// <summary>Installed printers, the default one first.</summary>
    public static List<string> Names()
    {
        int n = 0; GetDefaultPrinter(null, ref n); var first = ""; if (n > 0) { var b = new char[n]; if (GetDefaultPrinter(b, ref n)) first = new string(b).TrimEnd('\0'); } return Found().Select(p => p.Name).OrderBy(p => p != first).ThenBy(p => p).ToList();
    }
    static T Caps<T>(string name, short what, int each, Func<IntPtr, int, T> read, T none)
    {
        var port = Found().FirstOrDefault(p => p.Name == name).Port; int n = DeviceCapabilities(name, port, what, IntPtr.Zero, IntPtr.Zero); if (n <= 0) return none; var b = Marshal.AllocHGlobal(n * each + 8); try { n = Math.Min(n, DeviceCapabilities(name, port, what, b, IntPtr.Zero)); return n <= 0 ? none : read(b, n); } finally { Marshal.FreeHGlobal(b); }
    }
    /// <summary>Paper sizes the driver offers, upright, in millimetres.</summary>
    public static List<PrintPaper> Papers(string name)
    {
        var id = Caps(name, 2, 2, (b, n) => Enumerable.Range(0, n).Select(i => Marshal.ReadInt16(b, i * 2)).ToArray(), Array.Empty<short>()); var size = Caps(name, 3, 8, (b, n) => Enumerable.Range(0, n).Select(i => (W: Marshal.ReadInt32(b, i * 8) / 10.0, H: Marshal.ReadInt32(b, i * 8 + 4) / 10.0)).ToArray(), Array.Empty<(double, double)>()); var text = Caps(name, 16, 128, (b, n) => Enumerable.Range(0, n).Select(i => (Marshal.PtrToStringUni(b + i * 128, 64) ?? "").Split('\0')[0]).ToArray(), Array.Empty<string>());
        return Enumerable.Range(0, Math.Min(id.Length, Math.Min(size.Length, text.Length))).Where(i => size[i].Item1 > 20 && size[i].Item2 > 20 && text[i] != "").Select(i => new PrintPaper(id[i], text[i], size[i].Item1, size[i].Item2)).GroupBy(p => p.Name).Select(g => g.First()).ToList();
    }
    /// <summary>Settings of the driver; ask shows its own dialog. Null when that dialog was cancelled.</summary>
    public static byte[]? Mode(string name, byte[]? now, IntPtr window, bool ask)
    {
        if (!OpenPrinter(name, out var h, IntPtr.Zero)) throw new IOException($"The printer \"{name}\" cannot be opened: {new Win32Exception().Message}");
        try { int n = DocumentProperties(window, h, name, null, null, 0); if (n < 156) throw new IOException($"The driver of \"{name}\" gave no settings."); var b = new byte[n]; int r = DocumentProperties(window, h, name, b, now is { } o && o.Length == n ? o : null, 2 | (now is { } q && q.Length == n ? 8 : 0) | (ask ? 4 : 0)); if (r < 0) throw new IOException($"The driver of \"{name}\" gave no settings."); return ask && r != 1 ? null : b; } finally { ClosePrinter(h); }
    }
    static void Put(byte[] m, int at, short v) => BitConverter.TryWriteBytes(m.AsSpan(at, 2), v);
    /// <summary>Prints the pages, all of one size. Returns a warning when the driver took another paper, or null.</summary>
    public static string? Print(string name, string title, IReadOnlyList<PlotPage> pages, PrintPaper? paper, int copies, bool mono, int quality, byte[]? mode)
    {
        double W = pages[0].W, H = pages[0].H; var m = (byte[])(mode ?? Mode(name, null, IntPtr.Zero, false)!).Clone(); int fields = BitConverter.ToInt32(m, 72) | 1 | 2 | 0x100 | 0x800; bool wide = W > H; if (paper is { } q && q.W > q.H) wide = !wide;
        Put(m, 76, (short)(wide ? 2 : 1)); Put(m, 86, (short)Math.Clamp(copies, 1, 99)); Put(m, 92, (short)(mono ? 1 : 2)); if (paper != null) { Put(m, 78, paper.Id); fields &= ~(4 | 8); } else { Put(m, 78, 256); Put(m, 80, (short)Math.Min(Math.Round(Math.Max(W, H) * 10), short.MaxValue)); Put(m, 82, (short)Math.Min(Math.Round(Math.Min(W, H) * 10), short.MaxValue)); fields |= 4 | 8; } BitConverter.TryWriteBytes(m.AsSpan(72, 4), fields); m = Mode(name, m, IntPtr.Zero, false)!; // the driver puts its own private part in order
        var dc = CreateDC(null, name, null, m); if (dc == IntPtr.Zero) throw new IOException($"The printer \"{name}\" cannot be used: {new Win32Exception().Message}"); bool open = false;
        try
        {
            double dx = GetDeviceCaps(dc, 88) / 25.4, dy = GetDeviceCaps(dc, 90) / 25.4; int wide_ = GetDeviceCaps(dc, 8), high = GetDeviceCaps(dc, 10), ox = GetDeviceCaps(dc, 112), oy = GetDeviceCaps(dc, 113); double pw = GetDeviceCaps(dc, 110) / dx, ph = GetDeviceCaps(dc, 111) / dy; if (wide_ < 1 || high < 1 || dx <= 0 || dy <= 0) throw new IOException($"The printer \"{name}\" did not give its page size."); var info = new DocInfo { Size = Marshal.SizeOf<DocInfo>(), Name = title };
            if (StartDoc(dc, ref info) <= 0) { var e = Marshal.GetLastWin32Error(); if (e is Cancelled or 0) throw new OperationCanceledException(); throw new IOException("The printer did not start: " + new Win32Exception(e).Message); } open = true; SetStretchBltMode(dc, 3);
            int n = Math.Max(1, (int)Math.Round(GetDeviceCaps(dc, 88) / (double)quality)); int bw = (wide_ + n - 1) / n; const int tall = 400; using var bmp = new SKBitmap(new SKImageInfo(bw, tall, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(bmp);
            foreach (var p in pages)
            {
                if (StartPage(dc) <= 0) throw new IOException("The printer refused a page: " + new Win32Exception().Message);
                for (int y = 0; y < high; y += tall * n)
                {
                    c.ResetMatrix(); c.Clear(SKColors.White); c.Translate(0, -(float)(y / n)); c.Scale((float)(1.0 / n)); c.Translate(-ox, -oy); c.Scale((float)dx, (float)dy); p.Draw(c); c.Flush();
                    var bi = new Bmi { Size = 40, W = bw, H = -tall, Planes = 1, Bits = 32 }; if (StretchDIBits(dc, 0, y, bw * n, tall * n, 0, 0, bw, tall, bmp.GetPixels(), ref bi, 0, 0x00CC0020) is 0 or -1) throw new IOException("The printer refused the drawing: " + new Win32Exception().Message);
                }
                if (EndPage(dc) <= 0) throw new IOException("The printer refused a page: " + new Win32Exception().Message);
            }
            open = false; if (EndDoc(dc) <= 0) throw new IOException("The printer did not finish: " + new Win32Exception().Message);
            return Math.Abs(pw - W) > 4 || Math.Abs(ph - H) > 4 ? FormattableString.Invariant($"The printer used paper of {pw:0} x {ph:0} mm, not {W:0} x {H:0}: part of the drawing may be missing.") : null;
        }
        finally { if (open) AbortDoc(dc); DeleteDC(dc); }
    }
}
