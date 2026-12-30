#if !ARABIC
namespace Masar.App;
/// <summary>Hooks of the Arabic edition (dotnet publish -p:Arabic=true). In the normal edition every one of them gives back what it gets.</summary>
static class Ar
{
    public const bool On = false;
    public static void Start(Avalonia.Application a) { }
    public static string T(string s) => s;
    public static string Show(string s, bool alone = true) => s;
    public static string In(string s) => s;
    public static bool Rtl(string s) => false;
    public static string Cmd(string s) => s;
    public static string Name(string s) => s;
    public static string Fold(string s) => s;
    public static string Word(string s) => s;
    public static string? Key(IEnumerable<string> keys, string s) => null;
    public static List<string> Keys(IEnumerable<string> keys, string s) => new();
    public static (List<Masar.Core.Suggest.Item> Hits, int Sure) Find(IEnumerable<Masar.Core.Suggest.Item> l, string s) => Masar.Core.Suggest.Find(l, s);
    public const string? Done = null; public const string No = "No", Font = "", Mono = "Consolas, DejaVu Sans Mono, monospace";
    /// <summary>One cell of a table in letters of equal width; under 0 = on the left.</summary>
    public static string Pad(string s, int w, bool tr = true) => w < 0 ? s.PadRight(-w) : s.PadLeft(w);
    public static string Row(string s) => s;
    public static bool Table(string s) => false;
    public static void Ltr(Avalonia.Visual c, bool on = true) { }
    public static void Book(Masar.Core.XSheet[] s) { }
}
#else
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Masar.Core;
namespace Masar.App;

/// <summary>The Arabic edition. The program itself stays as it is: texts are translated where they are shown and typed words where they come in, so files, settings and drawings are the same in both editions.</summary>
static class Ar
{
    public const bool On = true;
    sealed record Pat(string Key, string To, int Weight, string Need, bool Lead, bool Weak) { Regex? full, head; const RegexOptions O = RegexOptions.Singleline | RegexOptions.CultureInvariant; string Rx => Regex.Replace(Regex.Escape(Key).Replace("}", "\\}"), @"\\\{(\d+)\\\}", m => $"(?<a{m.Groups[1].Value}>.+?)"); public Regex Full => full ??= new("^" + Rx + "$", O); public Regex Head => head ??= new("\\G" + (Lead ? new Regex(@"\.\+\?").Replace(Rx, @"(?:(?!, |; |: |\. |\()[^\n])+?", 1) : Rx) + "(?=$|[\\s.,:;)\\]])", O); }
    static readonly Dictionary<string, string> exact = new(StringComparer.Ordinal), toAr = new(), toEn = new(StringComparer.Ordinal), cache = new(StringComparer.Ordinal); static readonly Dictionary<string, string[]> alias = new(); static readonly List<Pat> pats = new();
    static readonly HashSet<string> misses = new(); static readonly string? missFile = Environment.GetEnvironmentVariable("MASAR_AR_MISSES");
    /// <summary>A text block that is filled with lines already translated.</summary>
    public const string Done = "translated";
    static IEnumerable<string[]> Read(string name) { using var r = new StreamReader(typeof(Ar).Assembly.GetManifestResourceStream(name)!, Encoding.UTF8); while (r.ReadLine() is { } l) if (l.Length > 0) yield return l.Split('\t').Select(x => x.Replace("⏎", "\n")).ToArray(); }

    static Ar()
    {
        foreach (var l in Read("ar.texts"))
        {
            exact[l[0]] = l[1]; var (_, k, _) = Trim(l[0]); var (_, t, _) = Trim(l[1]); if (k.Length == 0) continue; exact.TryAdd(k, t); if (!Regex.IsMatch(k, @"\{\d+\}")) continue;
            var lit = Regex.Split(k, @"\{\d+\}"); int n = lit.Sum(x => x.Count(char.IsLetterOrDigit)); pats.Add(new(k, t, n * 4 + lit.Sum(x => x.Length), lit.MaxBy(x => x.Length)!, k[0] == '{', n < (k[0] == '{' ? 30 : 10)));
        }
        pats.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        foreach (var l in Read("ar.commands")) { var w = l[1].Split(' '); toAr[l[0]] = w[0]; alias[l[0]] = w[1..]; foreach (var x in w) toEn.TryAdd(Fold(x), l[0]); }
    }
    static bool Arab(char c) => c is >= '\u0600' and <= '\u06FF'; static bool Lat(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    static bool English(string s) { for (int i = 1; i < s.Length; i++) if (Lat(s[i]) && Lat(s[i - 1])) return true; return false; }

    // ---- shown texts
    static (string, string, string) Trim(string s) { int a = 0, b = s.Length; while (a < b && (char.IsWhiteSpace(s[a]) || ".,:;•-(".Contains(s[a]))) a++; while (b > a && (char.IsWhiteSpace(s[b - 1]) || ".,:;".Contains(s[b - 1]))) b--; return (s[..a], s[a..b], s[b..]); }
    static string Marks(string s) => s.Replace(',', '،').Replace(';', '؛');
    public static string T(string s)
    {
        if (s.Length < 2 || !English(s)) return s; lock (cache) if (cache.TryGetValue(s, out var k)) return k;
        var r = Tr(s, 0) ?? s; if (missFile != null && (r == s || Regex.IsMatch(r, "[a-z]{4,}")) && misses.Add(s)) try { File.AppendAllText(missFile, s.Replace("\n", "⏎") + "\n"); } catch { } lock (cache) { if (cache.Count > 6000) cache.Clear(); cache[s] = r; } return r;
    }
    static string? Tr(string s, int deep)
    {
        if (exact.TryGetValue(s, out var e)) return Names(e); if (deep > 6 || !English(s)) return null; var (a, m, z) = Trim(s); string? r = Whole(m, deep, false) ?? Parts(m, deep) ?? Whole(m, deep, true); return r == null ? null : Marks(a) + Names(r) + Marks(z);
    }
    static string Arg(Match m, string g, string src, int deep) { var x = m.Groups[g]; if (!x.Success) return ""; bool quoted = x.Index > 0 && src[x.Index - 1] == '"'; return quoted ? x.Value : Tr(x.Value, deep + 1) ?? x.Value; }
    static string Fill(Pat p, Match m, string src, int deep) => Regex.Replace(p.To, @"\{(\d+)\}", g => Arg(m, "a" + g.Groups[1].Value, src, deep));
    /// <summary>A pattern of a few letters ("{0} to {1}") takes values and known words only, not a piece of a sentence.</summary>
    static bool Fits(Pat p, Match x) => x.Groups.Values.Skip(1).All(g => { var v = g.Value; if (Sentence(v)) return !p.Weak && p.Key.EndsWith("}") && g == x.Groups.Values.Last(); if (!p.Weak || !English(v)) return true; v = Trim(v).Item2; return exact.ContainsKey(v) || v.StartsWith('"') && v.EndsWith('"') || v.Count(c => c == ' ') < (v.Any(char.IsDigit) ? 3 : 1); });
    static bool Sentence(string s) => s.Contains(". ") || s.Contains('\n') || s.Contains("; ");
    static string? Whole(string m, int deep, bool loose)
    {
        if (m.Length == 0) return null; if (exact.TryGetValue(m, out var e)) return e;
        foreach (var p in pats) { if (p.Weight < 8 && !loose || !m.Contains(p.Need, StringComparison.Ordinal)) continue; var x = p.Full.Match(m); if (x.Success && (Fits(p, x) || loose && p.Weight > 50)) return Fill(p, x, m, deep); }
        return null;
    }
    /// <summary>A message put together from known pieces. Nothing is changed when most of it is unknown: it is then somebody's own text.</summary>
    static string? Parts(string m, int deep)
    {
        if (m.Length > 3000) return null; var b = new StringBuilder(); int i = 0, known = 0, all = m.Split(' ', '\n').Where(w => !w.Any(c => char.IsDigit(c) || c is '\\' or '/' or '"' or '_') && !w.Contains(".") || w.EndsWith('.')).Where(w => w != w.ToUpperInvariant()).Sum(w => w.Count(Lat)); var near = pats.Where(p => m.Contains(p.Need, StringComparison.Ordinal)).ToList();
        while (i < m.Length)
        {
            char c = m[i]; if (!char.IsLetterOrDigit(c) && c is not ('"' or '+' or '-' or '*' or '{' or '%' or '<')) { b.Append(c is ',' or ';' ? Marks(c.ToString()) : c.ToString()); i++; continue; }
            string? hit = null; int end = i, w = 0;
            for (int j = m.Length; j > i + 1; j--) if ((j == m.Length || " .,:;)]/\n<".Contains(m[j])) && exact.TryGetValue(m[i..j], out var e) && !(i == 0 && j == m.Length && e == m)) { hit = e; end = j; w = (j - i) * 5; break; }
            foreach (var p in near) { if (p.Weight <= w) break; if (p.Weight < 12 || !m.AsSpan(i).Contains(p.Need, StringComparison.Ordinal)) continue; var x = p.Head.Match(m, i); if (!x.Success || i == 0 && x.Length == m.Length && deep > 4 || !Fits(p, x)) continue; hit = Fill(p, x, m, deep); end = i + x.Length; break; }
            if (hit == null) { end = i + 1; while (end < m.Length && !" .,:;)]/\n<".Contains(m[end])) end++; b.Append(m, i, end - i); if (toAr.ContainsKey(m[i..end].Trim('"'))) known += end - i; } else { known += m[i..end].Count(Lat); b.Append(hit); }
            i = end;
        }
        return known > 0 && known * 2 >= all ? b.ToString() : null;
    }
    static readonly Regex Caps = new(@"(?<![A-Za-z0-9_.-])[A-Z0-9]{2,}(?![A-Za-z0-9_-]|\.[A-Za-z0-9])");
    static string Names(string s) => Caps.Replace(s, m => m.Value is not "ID" and not "UCS" and not "DEM" && toAr.TryGetValue(m.Value, out var a) ? a : m.Value);
    // text of the other direction inside a line keeps its own order: -5.3, 0+250, 1:500, x,y
    static readonly Regex Run = new("[-+@#<>×=]?[A-Za-z0-9\\\\][^\\u0600-\\u06FF\\n()\"\\[\\]]*[A-Za-z0-9%°²³*]|[-+@#<>][A-Za-z0-9]");
    /// <summary>Translated, with the marks that keep numbers and Latin words in their own order.</summary>
    public static string Show(string s, bool alone = true)
    {
        var (a, z) = alone ? ("\u202B", "\u202C") : ("", "");
        if (s.Length < 2 || s.Contains('\u200E') || s.Contains('\u202B')) return s; s = T(s); if (!s.Any(Arab)) return s.All(c => char.IsLetterOrDigit(c) || c == ' ') ? s : string.Join("\n", s.Split('\n').Select(l => l.Length == 0 ? l : "\u200E" + l + "\u200E"));
        return string.Join("\n", s.Split('\n').Select(l => l.Length == 0 ? l : a + Run.Replace(l, m => "\u200E" + m.Value + "\u200E\u200F") + z));
    }

    // one font with both alphabets: a replacement font would change the width after it was measured
    public const string No = "No.", Font = "Segoe UI, Tahoma, DejaVu Sans", Mono = "Cascadia Mono, Courier New, DejaVu Sans Mono";
    /// <summary>One cell of a table in letters of equal width; Arabic keeps its place among the numbers.</summary>
    public static string Pad(string s, int w, bool tr = true) { if (tr) s = T(s); var gap = new string(' ', Math.Max(0, Math.Abs(w) - s.Length)); if (s.Any(Arab)) s = "\u200E" + s + "\u200E"; return w < 0 ? s + gap : gap + s; }
    /// <summary>A finished row: starts with a mark that says it is not to be translated again.</summary>
    public static string Row(string s) => "\u200E" + s;
    public static bool Table(string s) => s.StartsWith('\u200E');
    public static void Ltr(Visual c, bool on = true) => c.FlowDirection = on ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

    /// <summary>True for a translated text, which is laid out from the right.</summary>
    public static bool Rtl(string s) => s.Any(Arab);

    // ---- typed words
    /// <summary>Arabic letters that people write in more than one way count as one.</summary>
    public static string Fold(string s)
    {
        var b = new StringBuilder(); foreach (var c in s) { if (c is >= '\u064B' and <= '\u0652' or 'ـ' or '-' or '_' or ' ' or >= '\u2066' and <= '\u2069' or >= '\u202A' and <= '\u202E' or '\u200E' or '\u200F') continue; b.Append(c switch { 'أ' or 'إ' or 'آ' => 'ا', 'ة' => 'ه', 'ى' => 'ي', 'ؤ' => 'و', 'ئ' => 'ي', _ => char.ToLowerInvariant(c) }); } return b.ToString();
    }
    /// <summary>Digits and signs of the Arabic keyboard.</summary>
    public static string In(string s) { if (!s.Any(c => c is >= '\u0660' and <= '\u0669' or '٫' or '،')) return s; return string.Concat(s.Select(c => c is >= '\u0660' and <= '\u0669' ? (char)('0' + c - '\u0660') : c == '٫' ? '.' : c == '،' ? ',' : c)); }
    public static string Cmd(string s) => s.Any(Arab) && toEn.TryGetValue(Fold(s), out var e) ? e : s;
    public static string Name(string s) => toAr.GetValueOrDefault(s, s);
    public static List<string> Keys(IEnumerable<string> keys, string s) { if (!s.Any(Arab)) return new(); var f = Fold(s); return keys.Where(k => Fold(T(k)).StartsWith(f, StringComparison.Ordinal)).OrderBy(k => Fold(T(k)) == f ? 0 : 1).ToList(); }
    public static string? Key(IEnumerable<string> keys, string s) => Keys(keys, s).FirstOrDefault();
    static readonly Dictionary<string, string> words = new() { ["نافذه"] = "W", ["ن"] = "W", ["تقاطع"] = "C", ["ت"] = "C", ["مضلع"] = "WP", ["مضلعتقاطع"] = "CP", ["سياج"] = "F", ["س"] = "F", ["الكل"] = "ALL", ["ك"] = "ALL", ["الاخير"] = "L", ["السابق"] = "P", ["مجموعه"] = "G", ["ازاله"] = "R", ["اضافه"] = "A", ["تراجع"] = "U", ["؟"] = "?",
        ["طرف"] = "END", ["منتصف"] = "MID", ["مركز"] = "CEN", ["ربع"] = "QUA", ["نقطه"] = "NOD", ["عمودي"] = "PER", ["مماس"] = "TAN", ["اقرب"] = "NEA", ["بدون"] = "NON" };
    public static string Word(string s) => words.GetValueOrDefault(Fold(s), s);
    /// <summary>Commands under their Arabic names, compared without the marks and letter forms; the English names still work.</summary>
    public static (List<Suggest.Item> Hits, int Sure) Find(IEnumerable<Suggest.Item> l, string s)
    {
        var all = l.Select(i => toAr.TryGetValue(i.Name, out var a) ? new Suggest.Item(a, alias[i.Name].Append(i.Name).Concat(i.Alias.Where(x => x.Length < 4)).ToArray()) : i).ToList(); if (!s.Any(Arab)) return Suggest.Find(all, s);
        var back = new Dictionary<Suggest.Item, Suggest.Item>(ReferenceEqualityComparer.Instance); foreach (var i in all) back[new(Fold(i.Name), i.Alias.Select(Fold).ToArray())] = i; var (h, n) = Suggest.Find(back.Keys, Fold(s)); return (h.Select(x => back[x]).ToList(), n);
    }

    // ---- workbooks: headings always, values unless their column holds names or descriptions
    static readonly HashSet<string> own = new() { "Name", "Description", "DESCRIPTION", "Layer", "Note", "Road", "Project", "Remark", "REMARK" };
    public static void Book(XSheet[] sheets)
    {
        foreach (var s in sheets) foreach (var ((r, c), (v, st)) in s.Cells.ToList()) if (v is string t && (st.Bold || !(s.HeaderRow > 0 && s.Cells.TryGetValue((s.HeaderRow, c), out var h) && h.V is string n && (own.Contains(n) || n.StartsWith("الاسم") || n.StartsWith("الوصف") || n.StartsWith("الطبقة") || n.StartsWith("ملاحظة"))))) { var x = T(t); if (x != t) s.Cells[(r, c)] = (x, st); }
    }

    public static void Start(Application a)
    {
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((b, e) => { if (Equals(b.Tag, Done) || b.Text is not { Length: > 1 } t) return; var n = Show(t, false); if (n != t) b.SetCurrentValue(TextBlock.TextProperty, n); });
        Window.TitleProperty.Changed.AddClassHandler<Window>((w, _) => { if (w.Title is { } t && T(t) is var n && n != t) w.SetCurrentValue(Window.TitleProperty, n); });
        a.Resources["ContentControlThemeFontFamily"] = new FontFamily(Font);
        void Flow(Type t, FlowDirection d) => a.Styles.Add(new Style(x => x.Is(t)) { Setters = { new Setter(Visual.FlowDirectionProperty, d) } });
        a.Styles.Add(new Style(x => x.Is<Window>()) { Setters = { new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontFamilyProperty, new FontFamily(Font)) } });
        Flow(typeof(Window), FlowDirection.RightToLeft); foreach (var t in typeof(Ar).Assembly.GetTypes()) if (typeof(Control).IsAssignableFrom(t) && t.GetMethod("Render", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly) != null) Flow(t, FlowDirection.LeftToRight);
        Flow(typeof(MenuFlyoutPresenter), FlowDirection.RightToLeft); Flow(typeof(ContextMenu), FlowDirection.RightToLeft); Flow(typeof(ToolTip), FlowDirection.RightToLeft); Flow(typeof(MenuItem), FlowDirection.RightToLeft);
        a.Styles.Add(new Style(x => x.Is<TextBox>()) { Setters = { new Setter(Visual.FlowDirectionProperty, FlowDirection.LeftToRight), new Setter(TextBox.TextAlignmentProperty, TextAlignment.Right) } });
    }
}
#endif
