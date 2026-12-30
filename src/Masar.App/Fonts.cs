using System.Buffers.Binary;
using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;
using Masar.Core;
namespace Masar.App;

/// <summary>Finds and draws the fonts named in drawings: TrueType/OpenType files, AutoCAD .shx files, and installed families.</summary>
public static class Fonts
{
    /// <summary>Fonts the person adds are copied here.</summary>
    public static readonly string Own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Masar", "Fonts");
    static readonly string[] True = { ".ttf", ".otf", ".ttc" };
    public static bool Usable(string f) => Path.GetExtension(f).ToLowerInvariant() is ".shx" or ".ttf" or ".otf" or ".ttc";
    /// <summary>Folder of the drawing last opened; its fonts often travel with it.</summary>
    static string? near; static Dictionary<string, string>? index; static readonly object gate = new();
    public static void Near(string? folder) { if (near != folder) { near = folder; Reset(); } }
    public static void Reset() { lock (gate) { index = null; looks.Clear(); wide.Clear(); strokes.Clear(); } }

    static IEnumerable<string> Folders()
    {
        yield return Own; yield return Path.Combine(AppContext.BaseDirectory, "Fonts"); if (near != null) yield return near;
        string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f); var win = F(Environment.SpecialFolder.Fonts); if (win != "") yield return win; if (OperatingSystem.IsAndroid()) yield return "/system/fonts"; yield return Path.Combine(F(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
        IEnumerable<string> In(string root, string find) { try { return root != "" && Directory.Exists(root) ? Directory.GetDirectories(root, find).OrderByDescending(x => x).ToList() : Array.Empty<string>(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); } }
        foreach (var a in In(Path.Combine(F(Environment.SpecialFolder.ProgramFiles), "Autodesk"), "*")) yield return Path.Combine(a, "Fonts");
        foreach (var a in In(Path.Combine(F(Environment.SpecialFolder.ApplicationData), "Autodesk"), "*")) foreach (var v in In(a, "R*")) foreach (var l in In(v, "*")) yield return Path.Combine(l, "Support");
    }
    /// <summary>Every font file that can be found, by lower-case name; earlier folders win.</summary>
    public static Dictionary<string, string> Index()
    {
        lock (gate)
        {
            if (index != null) return index; var r = new Dictionary<string, string>();
            foreach (var d in Folders()) try { if (Directory.Exists(d)) foreach (var f in Directory.EnumerateFiles(d)) if (Usable(f)) r.TryAdd(Path.GetFileName(f).ToLowerInvariant(), f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return index = r;
        }
    }

    sealed class Look { public ShxFont? Shx, Big; public Typeface Face; public double Cap = .7246, Fat, Lean, Line; public List<string> Missing = new(); }
    static readonly ConcurrentDictionary<string, Look> looks = new(); static readonly ConcurrentDictionary<(string, string?), double> wide = new(); static readonly ConcurrentDictionary<(string, string, double, double), Geometry?> strokes = new();
    static readonly Typeface Plain = new("Arial, Liberation Sans, Segoe UI, DejaVu Sans, Inter"); static readonly Look Default = new() { Face = Ui.Face };

    static Look Of(string? spec) => spec == null ? Default : looks.GetOrAdd(spec, Find);
    static Look Find(string spec)
    {
        var l = new Look { Face = Plain }; bool Family(string name, bool b, bool i) { try { var t = new Typeface(new FontFamily(name), i ? FontStyle.Italic : FontStyle.Normal, b ? FontWeight.Bold : FontWeight.Normal); if (!FontManager.Current.TryGetGlyphTypeface(t, out var g) || !g.FamilyName.Equals(name, StringComparison.OrdinalIgnoreCase)) return false; l.Face = t; return true; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; } }
        var q = FontSpec.Of(spec); l.Line = FontSpec.Stroke(q.Weight); if (q.Italic && !q.Family) l.Lean = FontSpec.Lean; var style = q.Italic ? FontStyle.Italic : FontStyle.Normal; var weight = q.Bold ? FontWeight.Bold : FontWeight.Normal; l.Face = new(Plain.FontFamily, style, weight);
        // medium and heavy are drawn with an edge around the letters, because most fonts have only normal and bold
        l.Fat = q.Weight switch { 1 => .045, 3 => .08, _ => 0 };
        if (q.Name == "") l.Face = new(Ui.Face.FontFamily, style, weight);
        else if (q.Family) { if (!Family(q.Name[1..], q.Bold, q.Italic)) l.Missing.Add(q.Name[1..]); }
        else foreach (var (name, k) in q.Name.Split(',').Select((n, k) => (n, k)))
        {
            Index().TryGetValue(name.ToLowerInvariant(), out var file); var stem = Path.GetFileNameWithoutExtension(name);
            try
            {
                if (name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)) { if (file == null) l.Missing.Add(name); else { var f = ShxFont.Read(File.ReadAllBytes(file)); if (k == 1) l.Big = f; else l.Shx = f; } }
                else if (file != null && Files.Load(file) is { } t) { l.Face = t; if (q.Bold) l.Fat += .09; } else if (!Family(stem, q.Bold, q.Italic)) l.Missing.Add(name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { l.Missing.Add($"{name} ({e.Message.TrimEnd('.')})"); }
        }
        if (FontManager.Current.TryGetGlyphTypeface(l.Face, out var gt)) l.Cap = Cap(gt); return l;
    }
    /// <summary>Height of a capital over the type size: AutoCAD's text height is the capital's height.</summary>
    static double Cap(IGlyphTypeface g)
    {
        double em = g.Metrics.DesignEmHeight; if (em > 0 && g.TryGetTable(0x4F532F32, out var t) && t.Length >= 90 && BinaryPrimitives.ReadUInt16BigEndian(t) >= 2 && BinaryPrimitives.ReadInt16BigEndian(t.AsSpan(88)) / em is > .3 and < 1.2 and var c) return c;
        return em > 0 && g.TryGetGlyph('H', out var h) && g.TryGetGlyphMetrics(h, out var m) && Math.Abs(m.Height) / em is > .3 and < 1.2 and var q ? q : .7;
    }
    public static IEnumerable<string> Missing(IEnumerable<string?> specs) => specs.Where(s => s != null).Distinct().SelectMany(s => Of(s).Missing).Distinct(StringComparer.OrdinalIgnoreCase);

    // as in AutoCAD, a line runs from the left even when it starts in Arabic; the Arabic words themselves still read from the right
    static FormattedText Ft(string s, Look l, double size, IBrush b) => new(s, Geo.Inv, FlowDirection.LeftToRight, l.Face, size, b);
    /// <summary>Text width for a height of 1, width factor not included.</summary>
    public static double Width(string s, string? font)
    {
        if (wide.Count > 200000) wide.Clear();
        return wide.GetOrAdd((s, font), k => { var l = Of(k.Item2); if (l.Shx != null && ShxFont.Text(k.Item1, l.Shx, l.Big) is { } t) return t.Width; return Ft(k.Item1, l, 100, Brushes.White).WidthIncludingTrailingWhitespace / 100 / l.Cap; });
    }
    /// <summary>Draws the text with its baseline start at a screen point; scale is pixels per metre.</summary>
    public static void Draw(DrawingContext c, TextEnt t, Point at, double scale, IBrush b)
    {
        double h = t.H * scale; if (h < 2.2 || h > 2900) return; var l = Of(t.Font); var turn = Matrix.CreateRotation(-t.Angle) * Matrix.CreateTranslation(at.X, at.Y);
        if (l.Shx != null)
        {
            if (strokes.Count > 50000) strokes.Clear();
            var g = strokes.GetOrAdd((t.Text, t.Font!, t.Wf, t.Slant), _ =>
            {
                if (ShxFont.Text(t.Text, l.Shx, l.Big) is not { } r) return null; var s = new StreamGeometry(); double lean = Math.Tan(t.Slant + l.Lean); Point P(Pt p) => new((p.X + p.Y * lean) * t.Wf, -p.Y);
                using (var x = s.Open()) foreach (var p in r.Strokes) { x.BeginFigure(P(p[0]), false); for (int i = 1; i < p.Length; i++) x.LineTo(P(p[i])); x.EndFigure(false); } return s;
            });
            if (g != null) { using (c.PushTransform(Matrix.CreateScale(h, h) * turn)) c.DrawGeometry(null, new Pen(b, Math.Max(1.2 / h, l.Line), null, PenLineCap.Round, PenLineJoin.Round), g); return; }
        }
        double tilt = t.Slant + l.Lean; if (t.Wf != 1 || tilt != 0) turn = new Matrix(t.Wf, 0, -Math.Tan(tilt) * t.Wf, 1, 0, 0) * turn;
        if (l.Fat > 0)
        {
            if (strokes.Count > 50000) strokes.Clear(); var g = strokes.GetOrAdd((t.Text, t.Font!, 0, 0), _ => { var x = Ft(t.Text, l, 100 / l.Cap, b); return x.BuildGeometry(new(0, -x.Baseline)); });
            if (g != null) { using (c.PushTransform(Matrix.CreateScale(h / 100, h / 100) * turn)) c.DrawGeometry(b, new Pen(b, l.Fat * 100, null, PenLineCap.Round, PenLineJoin.Round), g); return; }
        }
        var f = Ft(t.Text, l, h / l.Cap, b); using (c.PushTransform(turn)) c.DrawText(f, new(0, -f.Baseline));
    }

    /// <summary>A text placed by its upper left corner. Without a font of its own it is drawn as all texts of the program are.</summary>
    public readonly struct Placed
    {
        readonly FormattedText? f; readonly TextEnt? t; readonly IBrush b; public readonly double Width, Height;
        public Placed(string s, double size, string? font, IBrush b, bool own = false)
        {
            this.b = b; f = null; t = null; if (font == null) { f = own ? Ui.Own(s, size, b) : Ui.Ft(s, size, b); Width = f.Width; Height = f.Height; return; }
            if (!own) s = Ar.Show(s, false); double h = size / 1.38; t = new TextEnt(default, h, 0, s) { Font = font }; Width = Fonts.Width(s, font) * h; Height = 1.66 * h;
        }
        public void Draw(DrawingContext c, Point at) { if (f != null) c.DrawText(f, at); else Fonts.Draw(c, t!, new(at.X, at.Y + Height / 2 + t!.H / 2), 1, b); }
    }

    /// <summary>Font files loaded without installing them, one made-up family per file.</summary>
    sealed class Files : FontCollectionBase
    {
        static readonly Files all = new(); static bool on; IFontManagerImpl? make; readonly ConcurrentDictionary<string, IGlyphTypeface?> face = new(); readonly List<FontFamily> none = new();
        public override Uri Key { get; } = new("fonts:masar", UriKind.Absolute);
        public override int Count => none.Count;
        public override FontFamily this[int i] => none[i];
        public override IEnumerator<FontFamily> GetEnumerator() => none.GetEnumerator();
        public override void Initialize(IFontManagerImpl m) => make = m;
        public override bool TryGetGlyphTypeface(string family, FontStyle style, FontWeight weight, FontStretch stretch, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IGlyphTypeface? g) => face.TryGetValue(family, out g) && g != null;
        // public at run time but hidden from the reference assembly; the Avalonia version is pinned
        static readonly System.Reflection.MethodInfo FromStream = typeof(IFontManagerImpl).GetMethod("TryCreateGlyphTypeface", new[] { typeof(Stream), typeof(FontSimulations), typeof(IGlyphTypeface).MakeByRefType() })!;
        public static Typeface? Load(string file)
        {
            lock (all) if (!on) { FontManager.Current.AddFontCollection(all); on = true; }
            var id = "f" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(file + File.GetLastWriteTimeUtc(file).Ticks)))[..16];
            var g = all.face.GetOrAdd(id, _ => { using var s = new MemoryStream(File.ReadAllBytes(file)); var a = new object?[] { s, FontSimulations.None, null }; return FromStream.Invoke(all.make, a) is true ? (IGlyphTypeface?)a[2] : null; });
            return g == null ? null : new Typeface(new FontFamily("fonts:masar#" + id));
        }
    }
}
