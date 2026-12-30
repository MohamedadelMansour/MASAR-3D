using System.IO.Compression;
using System.Text;
namespace Masar.Core;

/// <summary>Cell format. Fill: 0 none, 1 grey header, 2 red row.</summary>
public readonly record struct XStyle(bool Bold = false, int Size = 10, int Fill = 0, string Align = "", bool Border = false, bool Num = false, bool Wrap = false, bool Top = false);

public sealed class XSheet
{
    public string Name { get; internal set; } public Dictionary<(int R, int C), (object? V, XStyle S)> Cells { get; } = new(); public List<string> Merges { get; } = new(); public Dictionary<int, double> Widths { get; } = new(); public Dictionary<int, double> Heights { get; } = new();
    /// <summary>Row that stays visible and repeats on every printed page; 0 = none.</summary>
    public int HeaderRow { get; set; }
    public XSheet(string name) { var n = string.Concat(name.Select(c => "[]:*?/\\".Contains(c) ? '_' : c)).Trim('\''); Name = n.Length == 0 ? "Sheet" : n.Length > 31 ? n[..31] : n; }
    public void Set(int r, int c, object? v, XStyle s = default) => Cells[(r, c)] = (v, s with { Size = s.Size == 0 ? 10 : s.Size });
    public void Merge(int r0, int c0, int r1, int c1, object? v, XStyle s) { for (int r = r0; r <= r1; r++) for (int c = c0; c <= c1; c++) Set(r, c, r == r0 && c == c0 ? v : null, s); if (r0 != r1 || c0 != c1) Merges.Add($"{Xlsx.Col(c0)}{r0}:{Xlsx.Col(c1)}{r1}"); }
    /// <summary>Plain table: header, centred rows with borders; rows marked bad are red.</summary>
    public static XSheet Table(string name, string[] head, IReadOnlyList<object?[]> rows, Func<int, bool> bad)
    {
        var s = new XSheet(name) { HeaderRow = 1 }; for (int c = 0; c < head.Length; c++) { s.Set(1, c + 1, head[c], new(true, 10, 1, "center", true)); s.Widths[c + 1] = Math.Max(9, head[c].Length * 1.15 + 2); }
        for (int r = 0; r < rows.Count; r++) for (int c = 0; c < head.Length; c++) { var v = c < rows[r].Length ? rows[r][c] : null; s.Set(r + 2, c + 1, v, new(false, 10, bad(r) ? 2 : 0, "center", true, v is double)); var len = v is double d ? d.ToString("0.000", Geo.Inv).Length : v?.ToString()?.Length ?? 0; s.Widths[c + 1] = Math.Max(s.Widths[c + 1], Math.Min(50, len * 1.1 + 2)); }
        return s;
    }
}

/// <summary>Writes .xlsx workbooks directly, so Excel does not have to be installed.</summary>
public static class Xlsx
{
    public static string Col(int c) { var s = ""; for (; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s; return s; }
    static string E(string s) => System.Security.SecurityElement.Escape(string.Concat(s.Where(c => c >= ' ' && c < 0xFFFE || c is '\n' or '\t')))!;
    /// <summary>The same sheets as plain text: a tab between the columns, and the name of each sheet above it when there are several. A column of whole numbers is written without decimals.</summary>
    public static string Text(params XSheet[] sheets)
    {
        static bool IsNum(object? v) => v is double or int or long && double.IsFinite(Convert.ToDouble(v)); var b = new StringBuilder();
        foreach (var sh in sheets)
        {
            if (b.Length > 0) b.Append("\r\n"); if (sheets.Length > 1) b.Append($"[{sh.Name}]\r\n"); if (sh.Cells.Count == 0) continue; var whole = sh.Cells.Where(k => IsNum(k.Value.V)).GroupBy(k => k.Key.C).Where(g => g.All(k => Convert.ToDouble(k.Value.V) % 1 == 0)).Select(g => g.Key).ToHashSet();
            string V(int c, object? v, XStyle st) => IsNum(v) ? Convert.ToDouble(v).ToString(whole.Contains(c) ? "0" : st.Num ? "0.000" : "0.######", Geo.Inv) : (v?.ToString() ?? "").Replace("\r", "").Replace('\n', ' ').Replace('\t', ' ');
            int last = sh.Cells.Keys.Max(k => k.R), n = sh.Cells.Keys.Max(k => k.C); for (int r = 1; r <= last; r++) { b.Append(string.Join('\t', Enumerable.Range(1, n).Select(c => sh.Cells.TryGetValue((r, c), out var x) ? V(c, x.V, x.S) : "")).TrimEnd('\t')).Append("\r\n"); }
        }
        return b.ToString();
    }
    public static byte[] Write(params XSheet[] sheets)
    {
        if (sheets.Length == 0) sheets = new[] { new XSheet("Sheet") };
        // Excel refuses a workbook whose sheet names repeat, which sanitising and the 31-letter cut can easily cause
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var sh in sheets) if (!used.Add(sh.Name)) { for (int i = 2; ; i++) { var tail = $" ({i})"; var n = (sh.Name.Length + tail.Length > 31 ? sh.Name[..(31 - tail.Length)] : sh.Name) + tail; if (used.Add(n)) { sh.Name = n; break; } } }
        var styles = new List<XStyle> { new(Size: 10) }; int S(XStyle s) { int i = styles.IndexOf(s); if (i < 0) { i = styles.Count; styles.Add(s); } return i; }
        var body = sheets.Select(sh =>
        {
            var b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr><sheetViews><sheetView workbookViewId=\"0\"");
            b.Append(sh == sheets[0] ? " tabSelected=\"1\"" : "").Append('>'); if (sh.HeaderRow > 0) b.Append($"<pane ySplit=\"{sh.HeaderRow}\" topLeftCell=\"A{sh.HeaderRow + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>"); b.Append("</sheetView></sheetViews>");
            if (sh.Widths.Count > 0) { b.Append("<cols>"); foreach (var (c, w) in sh.Widths.OrderBy(k => k.Key)) b.Append(Geo.Inv, $"<col min=\"{c}\" max=\"{c}\" width=\"{w:0.##}\" customWidth=\"1\"/>"); b.Append("</cols>"); }
            b.Append("<sheetData>");
            foreach (var row in sh.Cells.GroupBy(k => k.Key.R).OrderBy(g => g.Key))
            {
                b.Append($"<row r=\"{row.Key}\"").Append(sh.Heights.TryGetValue(row.Key, out var ht) ? string.Create(Geo.Inv, $" ht=\"{ht:0.##}\" customHeight=\"1\"") : "").Append('>');
                foreach (var ((r, c), (v, st)) in row.OrderBy(k => k.Key.C))
                {
                    var at = $"<c r=\"{Col(c)}{r}\" s=\"{S(st)}\"";
                    if (v is double or int or long && double.IsFinite(Convert.ToDouble(v))) b.Append(at).Append("><v>").Append(Convert.ToDouble(v).ToString("R", Geo.Inv)).Append("</v></c>");
                    else if (v?.ToString() is { Length: > 0 } t) b.Append(at).Append(" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(E(t)).Append("</t></is></c>"); else b.Append(at).Append("/>");
                }
                b.Append("</row>");
            }
            b.Append("</sheetData>"); if (sh.Merges.Count > 0) b.Append($"<mergeCells count=\"{sh.Merges.Count}\">").Append(string.Concat(sh.Merges.Select(m => $"<mergeCell ref=\"{m}\"/>"))).Append("</mergeCells>");
            b.Append("<printOptions horizontalCentered=\"1\"/><pageMargins left=\"0.5\" right=\"0.5\" top=\"0.6\" bottom=\"0.7\" header=\"0.3\" footer=\"0.3\"/>").Append($"<pageSetup paperSize=\"9\" orientation=\"{(sh.Widths.Values.Sum() > 110 ? "landscape" : "portrait")}\" fitToWidth=\"1\" fitToHeight=\"0\"/><headerFooter><oddFooter>&amp;CPage &amp;P of &amp;N</oddFooter></headerFooter></worksheet>");
            return b.ToString();
        }).ToList();
        string Sty()
        {
            var f = styles.Select(s => (s.Bold, s.Size, Red: s.Fill == 2)).Distinct().ToList(); var b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"0.000\"/></numFmts>");
            b.Append($"<fonts count=\"{f.Count}\">"); foreach (var x in f) b.Append("<font>").Append(x.Bold ? "<b/>" : "").Append($"<sz val=\"{x.Size}\"/>").Append(x.Red ? "<color rgb=\"FF9C0006\"/>" : "").Append("<name val=\"Arial\"/></font>"); b.Append("</fonts>");
            b.Append("<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>"); foreach (var c in new[] { "FFD9D9D9", "FFFFC7CE" }) b.Append($"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"{c}\"/></patternFill></fill>"); b.Append("</fills>");
            b.Append("<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            b.Append($"<cellXfs count=\"{styles.Count}\">");
            foreach (var s in styles) b.Append($"<xf numFmtId=\"{(s.Num ? 164 : 0)}\" fontId=\"{f.IndexOf((s.Bold, s.Size, s.Fill == 2))}\" fillId=\"{(s.Fill == 0 ? 0 : s.Fill + 1)}\" borderId=\"{(s.Border ? 1 : 0)}\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"{(s.Top ? "top" : "center")}\"").Append(s.Align.Length > 0 ? $" horizontal=\"{s.Align}\"" : "").Append(s.Wrap ? " wrapText=\"1\"" : "").Append("/></xf>");
            return b.Append("</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>").ToString();
        }
        const string head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pk = "http://schemas.openxmlformats.org/package/2006/";
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Put(string n, string s) { using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write(s); } int k = sheets.Length; var ids = Enumerable.Range(1, k).ToList();
            Put("[Content_Types].xml", head + $"<Types xmlns=\"{pk}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" + string.Concat(ids.Select(i => $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>")) + "</Types>");
            Put("_rels/.rels", head + $"<Relationships xmlns=\"{pk}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            var titles = string.Concat(sheets.Select((s, i) => s.HeaderRow > 0 ? $"<definedName name=\"_xlnm.Print_Titles\" localSheetId=\"{i}\">'{E(s.Name.Replace("'", "''"))}'!${s.HeaderRow}:${s.HeaderRow}</definedName>" : ""));
            Put("xl/workbook.xml", head + $"<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"{rel}\"><sheets>" + string.Concat(ids.Select(i => $"<sheet name=\"{E(sheets[i - 1].Name)}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>")) + "</sheets>" + (titles == "" ? "" : $"<definedNames>{titles}</definedNames>") + "</workbook>");
            Put("xl/_rels/workbook.xml.rels", head + $"<Relationships xmlns=\"{pk}relationships\">" + string.Concat(ids.Select(i => $"<Relationship Id=\"rId{i}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>")) + $"<Relationship Id=\"rId{k + 1}\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
            for (int i = 0; i < k; i++) Put($"xl/worksheets/sheet{i + 1}.xml", body[i]); Put("xl/styles.xml", Sty());
        }
        return ms.ToArray();
    }
}
