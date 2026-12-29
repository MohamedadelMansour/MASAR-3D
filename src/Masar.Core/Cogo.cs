using System.Reflection;
using ACadSharp;
using ACadSharp.IO;
namespace Masar.Core;

/// <summary>A Civil 3D COGO point in drawing units. Z is null when the point has no elevation; Desc is the raw description.</summary>
public sealed record CogoPoint(long Number, double E, double N, double? Z, string Name = "", string Desc = "") { public string Layer { get; init; } = "0"; }

/// <summary>
/// Reads Civil 3D points from a DWG. Autodesk does not publish this format: the layout was worked out from real drawings, so everything is
/// checked while reading, and a drawing that does not fit is reported as unreadable rather than guessed at.
/// All points sit in one object, AECC_POINT_NODE: a count, then for each point a version, E, N, Z, number and flags, then tables keyed by number.
/// </summary>
public static class Cogo
{
    public const string Entity = "AECC_COGO_POINT", Node = "AECC_POINT_NODE";
    const int Max = 5_000_000;

    /// <summary>The bit stream of a DWG object: most significant bit first, with DWG's compressed numbers.</summary>
    sealed class Bits
    {
        readonly byte[] b; public int I; public readonly int End;
        public Bits(byte[] data, int end) { b = data; End = Math.Clamp(end, 0, data.Length * 8); }
        public uint R(int n) { if (I < 0 || I + n > End) throw new InvalidDataException("Object data ended early."); uint v = 0; for (; n > 0; n--, I++) v = v << 1 | (uint)(b[I >> 3] >> 7 - (I & 7) & 1); return v; }
        public ulong Le(int n) { ulong v = 0; for (int i = 0; i < n; i++) v |= (ulong)R(8) << 8 * i; return v; }
        public int BS() => R(2) switch { 0 => (int)Le(2), 1 => (int)R(8), 2 => 0, _ => 256 };
        public long BL() => R(2) switch { 0 => (long)Le(4), 1 => R(8), 2 => 0, _ => throw new InvalidDataException("Bad number.") };
        public double BD() => R(2) switch { 0 => BitConverter.UInt64BitsToDouble(Le(8)), 1 => 1, 2 => 0, _ => throw new InvalidDataException("Bad number.") };
    }

    /// <summary>The texts of an object (2007 format and later), and where they start.</summary>
    static (List<string> T, int Start) Texts(byte[] body, int end)
    {
        var s = new Bits(body, end); var t = new List<string>(); s.I = end - 1; if (s.R(1) == 0) return (t, end - 1);
        int p = end - 17; s.I = p; int size = (int)s.Le(2); if ((size & 0x8000) != 0) { p -= 16; s.I = p; size = size & 0x7fff | (int)s.Le(2) << 15; }
        if (size > p) throw new InvalidDataException("Bad text size."); s.I = p - size;
        while (s.I < p) { int n = s.BS(); if (s.I + 16L * n > p) break; var c = new char[n]; for (int i = 0; i < n; i++) c[i] = (char)s.Le(2); t.Add(new string(c).TrimEnd('\0')); }
        return (t, p - size);
    }

    /// <summary>Points of one AECC_POINT_NODE body; end is the bit where its data ends. Null when the layout is not the known one. Texts is false when names and descriptions exist but could not be tied to the points.</summary>
    public static (List<CogoPoint> Points, bool Texts)? Parse(byte[] body, int end)
    {
        List<string> texts; int limit; try { (texts, limit) = Texts(body, end); } catch (InvalidDataException) { return null; }
        var s = new Bits(body, limit);
        for (int start = 0; start < Math.Min(1024, limit); start++)
        {
            var r = new List<CogoPoint>(); var seen = new HashSet<long>();
            try
            {
                s.I = start; long n = s.BL(); if (n is < 1 or > Max || n * 28 > limit - s.I) continue;
                for (; n > 0; n--)
                {
                    if (s.BL() != 1) throw new InvalidDataException(); double e = s.BD(), y = s.BD(), z = s.BD(); long id = s.BL(); s.BS();
                    if (!(Math.Abs(e) < 1e10 && Math.Abs(y) < 1e10) || id is < 1 or > uint.MaxValue || !seen.Add(id) || !(z < -9e19 && z > -2e20 || Math.Abs(z) < 1e7) || Tiny(e) || Tiny(y) || Tiny(z)) throw new InvalidDataException();
                    r.Add(new(id, e, y, z < -9e19 ? null : z));
                }
            }
            catch (InvalidDataException) { continue; }
            return Describe(s, r, seen, texts) is { } d ? (d, true) : (r, texts.All(t => t == ""));
        }
        return null;
        static bool Tiny(double v) => v != 0 && Math.Abs(v) < 1e-20; // not a coordinate: other data read as a number
    }

    /// <summary>After the points: three lists of numbers, names by number, numbers by name, descriptions by number. Each text has an id, the same for equal texts.</summary>
    static List<CogoPoint>? Describe(Bits s, List<CogoPoint> pts, HashSet<long> known, List<string> texts)
    {
        try
        {
            if (texts.Count == 0 || texts[0] != "") return null; int next = 1; var ids = new Dictionary<long, string>();
            int Count() { long n = s.BL(); return n <= pts.Count ? (int)n : throw new InvalidDataException(); }
            long Num() { long n = s.BL(); return known.Contains(n) ? n : throw new InvalidDataException(); }
            string Text() { long id = s.BL(); if (next >= texts.Count) throw new InvalidDataException(); var t = texts[next++]; if (!ids.TryAdd(id, t) && ids[id] != t) throw new InvalidDataException(); return t; }
            Dictionary<long, string> Map(bool textFirst) { var m = new Dictionary<long, string>(); for (int n = Count(); n > 0; n--) { string t = ""; long k; if (textFirst) { t = Text(); k = Num(); } else { k = Num(); t = Text(); } if (!m.TryAdd(k, t)) throw new InvalidDataException(); } return m; }
            for (int i = 0; i < 3; i++) for (int n = Count(); n > 0; n--) Num();
            var name = Map(false); var back = Map(true); if (name.Count != back.Count || name.Any(k => back.GetValueOrDefault(k.Key) != k.Value)) return null; var desc = Map(false);
            return pts.Select(p => p with { Name = name.GetValueOrDefault(p.Number, ""), Desc = desc.GetValueOrDefault(p.Number, "") }).ToList();
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>Number of the point a COGO entity shows: the last value of its own data, 7 bits before the end.</summary>
    public static long? NumberOf(byte[] body, int end, ICollection<long> known)
    {
        var s = new Bits(body, end);
        foreach (var len in new[] { 34, 10 }) { int at = end - 7 - len; if (at < 0) continue; s.I = at; if (s.R(2) != (len == 34 ? 0u : 1u)) continue; s.I = at; if (s.BL() is var v && known.Contains(v)) return v; }
        return null;
    }

    /// <summary>Raw data of the custom objects with the given class names, through ACadSharp's private readers because it has no public way to it.</summary>
    static List<(ulong Handle, string Name, byte[] Body, int End)> Raw(DwgReader rd, CadDocument doc, params string[] names)
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        object Call(string n, params object[] a) => (typeof(DwgReader).GetMethods(F).SingleOrDefault(m => m.Name == n && m.GetParameters().Length == a.Length) ?? throw new MissingMethodException(n)).Invoke(rd, a)!;
        var cls = doc.Classes.Where(c => names.Contains(c.DxfName)).ToDictionary(c => (int)c.ClassNumber, c => c.DxfName); var map = (Dictionary<ulong, long>)Call("readHandles"); var sec = Call("getSectionStream", "AcDb:AcDbObjects");
        var st = (Stream)sec.GetType().GetProperty("Stream", F)!.GetValue(sec)!; st.Position = 0; var all = new byte[st.Length]; st.ReadExactly(all);
        bool y2010 = doc.Header.Version >= ACadVersion.AC1024; var r = new List<(ulong, string, byte[], int)>();
        foreach (var (h, off) in map)
        {
            if (off <= 0 || off >= all.Length - 8) continue; int i = (int)off; int Word() { int w = all[i] | all[i + 1] << 8; i += 2; return w; }
            int w0 = Word(), size = w0 & 0x7fff; if ((w0 & 0x8000) != 0) size |= (Word() & 0x7fff) << 15; long hs = 0;
            if (y2010) { byte b; int sh = 0; do { b = all[i++]; hs |= (long)(b & 0x7f) << sh; sh += 7; } while ((b & 0x80) != 0 && sh < 35 && i < all.Length); }
            if (size < 8 || i + size > all.Length) continue; var s = new Bits(all.AsSpan(i, 8).ToArray(), 64);
            int type = y2010 ? s.R(2) switch { 0 => (int)s.R(8), 1 => (int)s.R(8) + 0x1f0, _ => (int)s.Le(2) } : s.BS(); if (!cls.TryGetValue(type, out var name)) continue;
            long end = y2010 ? size * 8L - hs : (long)s.Le(4); if (end is < 32 || end > size * 8L) continue; r.Add((h, name, all.AsSpan(i, size).ToArray(), (int)end));
        }
        return r;
    }

    /// <summary>All points of the drawing. Null when it has points that could not be read.</summary>
    public static (List<CogoPoint> Points, bool Texts)? Read(DwgReader rd, CadDocument doc)
    {
        if (doc.Classes.All(c => c.DxfName != Node)) return doc.Classes.Any(c => c.DxfName == Entity) ? null : (new(), true);
        try
        {
            var raw = Raw(rd, doc, Node, Entity); var all = new Dictionary<long, CogoPoint>(); bool texts = true, shown = raw.Any(o => o.Name == Entity);
            foreach (var o in raw.Where(o => o.Name == Node)) if (Parse(o.Body, o.End) is { } p) { texts &= p.Texts; foreach (var q in p.Points) all.TryAdd(q.Number, q); }
            if (all.Count == 0) return shown ? null : (new(), true); if (!shown) return null; // no entity agrees with what was found
            var layer = doc.ModelSpace.Entities.OfType<ACadSharp.Entities.UnknownEntity>().Where(e => e.Layer != null).ToDictionary(e => e.Handle, e => e.Layer.Name); var on = new Dictionary<long, string>();
            foreach (var o in raw.Where(o => o.Name == Entity)) { if (NumberOf(o.Body, o.End, all.Keys) is not { } n) return null; if (layer.TryGetValue(o.Handle, out var l)) on.TryAdd(n, l); } // every entity must point to a point that was read
            return (all.Values.Select(p => p with { Layer = on.GetValueOrDefault(p.Number, "0") }).OrderBy(p => p.Number).ToList(), texts);
        }
        catch (Exception e) when (e is TargetInvocationException or MissingMethodException or InvalidDataException or InvalidCastException or NullReferenceException or IOException or IndexOutOfRangeException or ArgumentException) { return null; }
    }
}
