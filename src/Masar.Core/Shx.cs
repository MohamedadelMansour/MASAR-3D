using System.Text;
namespace Masar.Core;

/// <summary>AutoCAD compiled shape fonts (.shx): "shapes", "unifont" and "bigfont" files, read as pen strokes.</summary>
public sealed class ShxFont
{
    /// <param name="Scale">Size left for the characters that follow; some symbols only change it.</param>
    public sealed record Glyph(IReadOnlyList<Pt[]> Strokes, double Advance, double Scale);
    readonly Dictionary<int, byte[]> code = new(); readonly Dictionary<(int, double, ShxFont?), Glyph> made = new(); readonly List<(int A, int B)> lead = new();
    /// <summary>Capital height in font units.</summary>
    public double Above { get; private set; } = 1;
    public bool Unicode { get; private set; }
    public bool Big { get; private set; }
    public IEnumerable<int> Codes => code.Keys;

    public static ShxFont Read(byte[] d)
    {
        try
        {
            var head = Encoding.ASCII.GetString(d, 0, Math.Min(24, d.Length)); int i = Array.IndexOf(d, (byte)0x1A, 0, Math.Min(64, d.Length)) + 1; if (!head.StartsWith("AutoCAD-86 ") || i == 0) throw new InvalidDataException("This is not a compiled AutoCAD font (.shx).");
            int U() { i += 2; return d[i - 2] | d[i - 1] << 8; } var f = new ShxFont();
            void Put(int n, int at, int len) { if (at + len > d.Length) throw new InvalidDataException("The font file is cut short."); int z = Array.IndexOf(d, (byte)0, at, len); if (z >= 0) f.code[n] = d[(z + 1)..(at + len)]; } // the name comes first
            if (head.Contains("unifont")) { f.Unicode = true; int n = U(); while (n-- > 0 && i + 4 <= d.Length) { int k = U(), len = U(); Put(k, i, len); i += len; } }
            else if (head.Contains("bigfont"))
            {
                f.Big = true; U(); int n = U(), r = U(); while (r-- > 0) f.lead.Add((U(), U()));
                while (n-- > 0 && i + 8 <= d.Length) { int k = U(), len = U(), at = U() | U() << 16; if (len > 0 && at > 0) Put(k, at, len); }
            }
            else if (head.Contains("shapes")) { i += 4; int n = U(); var t = Enumerable.Range(0, n).Select(_ => (K: U(), L: U())).ToList(); foreach (var (k, len) in t) { Put(k, i, len); i += len; } }
            else throw new InvalidDataException("Unknown kind of .shx file.");
            if (!f.code.Remove(0, out var def) || def.Length < 2 || def[0] == 0) throw new InvalidDataException("This .shx holds linetype shapes, not a text font.");
            f.Above = def[0]; return f;
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException) { throw new InvalidDataException("The font file is damaged.", e); }
    }

    public bool Lead(char c) => c <= 255 && lead.Any(r => c >= r.A && c <= r.B);
    /// <summary>One character. A big font may borrow parts from the main font it is used with.</summary>
    public Glyph? Get(int n, double scale = 1, ShxFont? main = null)
    {
        lock (made)
        {
            if (made.TryGetValue((n, scale, main), out var g)) return g; if (!code.ContainsKey(n)) return null;
            var p = new Pen { V = scale }; try { Draw(n, p, 1, 1, 0, main); } catch (IndexOutOfRangeException) { } p.Up(); return made[(n, scale, main)] = new(p.Out, p.X, p.V is > 1e-4 and < 1e4 ? p.V : 1);
        }
    }

    sealed class Pen
    {
        public double X, Y, V = 1; public bool Down = true; public readonly List<Pt[]> Out = new(); List<Pt> cur = new(); public readonly Stack<(double, double)> Kept = new(); public int Steps;
        public void To(double x, double y) { if (++Steps > 200000) throw new IndexOutOfRangeException(); if (Down) { if (cur.Count == 0) cur.Add(new(X, Y)); cur.Add(new(x, y)); } else Up(); X = x; Y = y; }
        public void Up() { if (cur.Count > 1) Out.Add(cur.ToArray()); cur = new(); }
    }
    static readonly double[] Dx = { 1, 1, 1, .5, 0, -.5, -1, -1, -1, -1, -1, -.5, 0, .5, 1, 1 }, Dy = { 0, .5, 1, 1, 1, 1, 1, .5, 0, -.5, -1, -1, -1, -1, -1, -.5 };

    void Draw(int n, Pen p, double sx, double sy, int depth, ShxFont? main)
    {
        if (depth > 16 || !code.TryGetValue(n, out var d)) return; int i = 0; bool skip = false; p.Down = true;
        int B() => d[i++]; int I() => (sbyte)d[i++];
        void Move(double x, double y) => p.To(p.X + x * p.V * sx, p.Y + y * p.V * sy);
        // arc starting at the pen, angles in radians
        void Arc(double r, double a, double w) { int k = Math.Max(2, (int)Math.Ceiling(Math.Abs(w) / (Math.PI / 12))); double ox = p.X - r * p.V * sx * Math.Cos(a), oy = p.Y - r * p.V * sy * Math.Sin(a); for (int j = 1; j <= k; j++) { var t = a + w * j / k; p.To(ox + r * p.V * sx * Math.Cos(t), oy + r * p.V * sy * Math.Sin(t)); } }
        void Bulge(double x, double y, int b)
        {
            double c = Math.Sqrt(x * x + y * y); if (b == 0 || c == 0) { Move(x, y); return; }
            double w = 4 * Math.Atan(b / 127.0), r = c / 2 / Math.Sin(Math.Abs(w) / 2); Arc(r, Math.Atan2(y, x) - w / 2 - Math.Sign(w) * Math.PI / 2, w);
        }
        while (i < d.Length)
        {
            int c = B(); bool now = !skip; skip = false;
            switch (c)
            {
                case 0: return;
                case 1: if (now) p.Down = true; break;
                case 2: if (now) { p.Down = false; p.Up(); } break;
                case 3: { var k = B(); if (now && k > 0) p.V /= k; break; }
                case 4: { var k = B(); if (now) p.V *= k; break; }
                case 5: if (now) p.Kept.Push((p.X, p.Y)); break;
                case 6: if (now && p.Kept.Count > 0) { p.Up(); (p.X, p.Y) = p.Kept.Pop(); } break;
                case 7:
                    {
                        if (Unicode) { int a = B(), b = B(); int le = a | b << 8, be = a << 8 | b; if (now) Sub(code.ContainsKey(le) ? le : be, sx, sy); break; }
                        int s = B(); if (!Big || s != 0) { if (now) Sub(s, sx, sy); break; }
                        s = B() << 8; s |= B(); int ox = I(), oy = I(), w = B(), h = B(); if (!now) break; // part of a character, placed in a box
                        double kx = p.X, ky = p.Y; bool dn = p.Down; p.Up(); p.X += ox * p.V * sx; p.Y += oy * p.V * sy; Sub(s, sx * w / Above, sy * h / Above); p.Up(); (p.X, p.Y, p.Down) = (kx, ky, dn); break;
                    }
                case 8: { int x = I(), y = I(); if (now) Move(x, y); break; }
                case 9: while (true) { int x = I(), y = I(); if (x == 0 && y == 0) break; if (now) Move(x, y); } break;
                case 10: { int r = B(), o = B(); if (!now) break; int s = o >> 4 & 7, k = o & 15; if (k is 0 or > 8) k = 8; Arc(r, s * Math.PI / 4, ((o & 128) != 0 ? -k : k) * Math.PI / 4); break; }
                case 11:
                    {
                        int a = B(), z = B(), r = B() << 8 | B(), o = B(); if (!now) break; int s = o >> 4 & 7, k = o & 15, dir = (o & 128) != 0 ? -1 : 1; if (k is 0 or > 8) k = 8; const double q = Math.PI / 4 / 256;
                        double w = (z == 0 ? k * 256 : (k - 1) * 256 + z) - a; Arc(r, s * Math.PI / 4 + dir * a * q, dir * w * q); break;
                    }
                case 12: { int x = I(), y = I(), b = I(); if (now) Bulge(x, y, b); break; }
                case 13: while (true) { int x = I(), y = I(); if (x == 0 && y == 0) break; int b = I(); if (now) Bulge(x, y, b); } break;
                case 14: skip = true; break; // the next code is for vertical text only
                default: if (now && c > 15) Move(Dx[c & 15] * (c >> 4), Dy[c & 15] * (c >> 4)); break;
            }
        }
        void Sub(int s, double x, double y)
        {
            if (code.ContainsKey(s)) { if (s != n) Draw(s, p, x, y, depth + 1, main); }
            else if (main != null && main != this) { double k = Above / main.Above; main.Draw(s, p, x * k, y * k, depth + 1, null); }
        }
    }

    int Code(char c)
    {
        int Pick(params int[] k) => k.FirstOrDefault(code.ContainsKey, -1);
        int special = c switch { '°' => Unicode ? 0xB0 : 127, '±' => Unicode ? 0xB1 : 128, 'Ø' or '⌀' or '∅' => Unicode ? 0x2205 : 129, _ => 0 };
        if (special > 0 && Pick(special, c, c == '°' ? 127 : c == '±' ? 128 : 129) is >= 0 and var s) return s; if (Unicode || c < 128) return Pick(c);
        var b = Encoding.GetEncoding(c is >= '\u0600' and <= '\u06FF' ? 1256 : 1252).GetBytes(new[] { c }); return b[0] == '?' ? -1 : Pick(b[0]);
    }
    static ShxFont() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The text as strokes for a height of 1, or null when the fonts lack one of the characters.</summary>
    public static (List<Pt[]> Strokes, double Width)? Text(string s, ShxFont main, ShxFont? big)
    {
        var r = new List<Pt[]>(); double x = 0, size = 1; var v = Arabic.Has(s) ? Arabic.Visual(s) : s;
        for (int i = 0; i < v.Length; i++)
        {
            Glyph? g = null; double k = 1 / main.Above;
            if (big != null && i + 1 < v.Length && big.Lead(v[i]) && v[i + 1] <= 255 && (g = big.Get(v[i] << 8 | v[i + 1], size, main)) != null) { k = 1 / big.Above; i++; }
            if (g == null) { int n = main.Code(v[i]); if (n < 0) n = main.Code(Arabic.Base(v[i])); g = n < 0 ? null : main.Get(n, size); }
            if (g == null) { if (char.IsControl(v[i])) continue; if (v[i] is ' ' or '\u00A0') { x += .6 * size; continue; } return null; }
            foreach (var p in g.Strokes) r.Add(p.Select(q => new Pt(x + q.X * k, q.Y * k)).ToArray()); x += g.Advance * k; size = g.Scale;
        }
        return (r, x);
    }
}

/// <summary>Joined letter shapes and left-to-right drawing order for stroke fonts, which know neither.</summary>
public static class Arabic
{
    static readonly Dictionary<char, (int At, int N)> form = new(); static readonly Dictionary<char, char> back = new();
    static Arabic()
    {
        int at = 0xFE80; foreach (var (from, counts) in new[] { ('\u0621', "12222424"), ('\u0629', "2"), ('\u062A', "44444"), ('\u062F', "2222"), ('\u0633', "44444444"), ('\u0641', "4444444"), ('\u0648', "224") })
            for (int i = 0; i < counts.Length; i++) { int n = counts[i] - '0'; form[(char)(from + i)] = (at, n); for (int j = 0; j < n; j++) back[(char)(at + j)] = (char)(from + i); at += n; }
    }
    public static bool Is(char c) => c is >= '\u0600' and <= '\u06FF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFE';
    static bool Letter(char c) => Is(c) && c is not (>= '\u0660' and <= '\u0669' or >= '\u06F0' and <= '\u06F9' or '\u060C' or '\u066B' or '\u066C');
    public static bool Has(string s) => s.Any(Is);
    /// <summary>True when the first real letter is Arabic, so the line reads from the right.</summary>
    public static bool FromRight(string s) => s.FirstOrDefault(c => Letter(c) || char.IsLetter(c)) is var c && c != 0 && Letter(c);
    /// <summary>The plain letter behind a joined shape.</summary>
    public static char Base(char c) => back.GetValueOrDefault(c, c);
    static bool Mark(char c) => c is >= '\u064B' and <= '\u065F' or '\u0670';

    public static string Shape(string s)
    {
        var t = s.Where(c => !Mark(c)).ToArray(); var r = new StringBuilder(); bool Next(int i) => i < t.Length && (t[i] == '\u0640' || form.TryGetValue(t[i], out var f) && f.N > 1); bool Gives(int i) => i >= 0 && (t[i] == '\u0640' || form.TryGetValue(t[i], out var f) && f.N == 4);
        for (int i = 0; i < t.Length; i++)
        {
            if (!form.TryGetValue(t[i], out var f)) { r.Append(t[i]); continue; } bool before = Gives(i - 1) && f.N > 1;
            if (t[i] == '\u0644' && i + 1 < t.Length && "\u0622\u0623\u0625\u0627".IndexOf(t[i + 1]) is >= 0 and var la) { r.Append((char)(0xFEF5 + 2 * la + (before ? 1 : 0))); i++; continue; }
            bool after = f.N == 4 && Next(i + 1); r.Append((char)(f.At + (before && after ? 3 : after ? 2 : before ? 1 : 0)));
        }
        return r.ToString();
    }
    public static string Visual(string s)
    {
        var t = Shape(s).ToCharArray(); int b = FromRight(s) ? 1 : 0, n = t.Length; var lv = new int[n]; bool arab = b == 1; // 1 = right to left, even = left to right
        for (int i = 0; i < n; i++) if (Letter(t[i])) { arab = true; lv[i] = 1; } else if (char.IsLetter(t[i])) { arab = false; lv[i] = b == 1 ? 2 : 0; } else if (char.IsDigit(t[i]) || i > 0 && i + 1 < n && char.IsDigit(t[i - 1]) && char.IsDigit(t[i + 1]) && ".,/:-\u066B\u066C".Contains(t[i])) lv[i] = arab ? 3 : b == 1 ? 2 : 0; else lv[i] = -1;
        for (int i = 0; i < n; i++) if (lv[i] < 0) { int j = i; while (j < n && lv[j] < 0) j++; bool L(int k) => k >= 0 && k < n ? lv[k] % 2 == 1 : b == 1; bool x = L(i - 1), y = L(j); int g = x == y ? (x ? 1 : b == 1 ? 2 : 0) : b; while (i < j) lv[i++] = g; i--; }
        for (int i = 0; i < n; i++) if (lv[i] == 3) lv[i] = 2;
        for (int k = lv.DefaultIfEmpty(0).Max(); k > 0; k--) for (int i = 0; i < n; i++) if (lv[i] >= k) { int j = i; while (j < n && lv[j] >= k) j++; Array.Reverse(t, i, j - i); Array.Reverse(lv, i, j - i); i = j; }
        for (int i = 0; i < n; i++) if (lv[i] == 1) t[i] = t[i] switch { '(' => ')', ')' => '(', '[' => ']', ']' => '[', '<' => '>', '>' => '<', var c => c };
        return new(t);
    }
}
