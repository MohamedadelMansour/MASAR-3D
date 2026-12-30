namespace Masar.Mobile;

/// <summary>What a file is, by its first bytes: programs that send files often change the name or its ending.</summary>
public enum FileKind { Unknown, Masar, Dwg, Dxf, Xml }

/// <summary>Names and contents of files that other programs give.</summary>
public static class Incoming
{
    /// <summary>Only the name itself, without folders: it comes from another program.</summary>
    public static string Safe(string name) { var n = string.Concat(name.Split('/', '\\')[^1].Where(c => !char.IsControl(c) && !":*?\"<>|".Contains(c))).Trim(); if (n.Trim('.') == "") n = "file"; return n.Length > 100 ? n[..60] + n[^40..] : n; }
    public static FileKind KindOf(byte[] b, string name)
    {
        var s = System.Text.Encoding.Latin1.GetString(b).TrimStart('\u00EF', '\u00BB', '\u00BF', ' ', '\r', '\n', '\t'); if (s.StartsWith("AC1") || s.StartsWith("AC2")) return FileKind.Dwg; if (s.StartsWith("AutoCAD Binary DXF")) return FileKind.Dxf; if (s.StartsWith("{")) return FileKind.Masar; if (s.StartsWith("<")) return FileKind.Xml;
        var l = s.Split('\n').Select(x => x.Trim()).ToArray(); return l.Length > 1 && (l[0] == "0" && l[1] == "SECTION" || l[0] == "999") || name.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) ? FileKind.Dxf : FileKind.Unknown;
    }
}
