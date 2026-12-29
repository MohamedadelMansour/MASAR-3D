using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>What a .prj file says about coordinates. Metre = length of one unit in metres.</summary>
public sealed record GeoSystem(string Name, bool Degrees, double A, double InvF, double Metre, string Datum)
{
    public static readonly GeoSystem Wgs84 = new("WGS 84 (degrees)", true, 6378137, 298.257223563, 1, "WGS 84");
    public static GeoSystem? Read(string? wkt)
    {
        if (string.IsNullOrWhiteSpace(wkt)) return null; var t = wkt.Trim(); var m = Regex.Match(t, "^\\w+\\s*\\[\\s*\"([^\"]*)\""); if (!m.Success) return null; bool deg = Regex.IsMatch(t, "^GEOG", RegexOptions.IgnoreCase); double D(string s, double d) => double.TryParse(s, NumberStyles.Float, Geo.Inv, out var v) ? v : d;
        var e = Regex.Match(t, "(?:SPHEROID|ELLIPSOID)\\s*\\[\\s*\"[^\"]*\"\\s*,\\s*([\\d.eE+]+)\\s*,\\s*([\\d.eE+]+)", RegexOptions.IgnoreCase); var u = Regex.Matches(t, "(?:LENGTHUNIT|(?<!ANGLE)UNIT)\\s*\\[\\s*\"([^\"]*)\"\\s*,\\s*([\\d.eE+-]+)", RegexOptions.IgnoreCase).Where(x => !Regex.IsMatch(x.Groups[1].Value, "deg|rad|grad|unity", RegexOptions.IgnoreCase)).ToList(); var d = Regex.Match(t, "DATUM\\s*\\[\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase); double inv = D(e.Groups[2].Value, 298.257223563);
        return new(m.Groups[1].Value, deg, D(e.Groups[1].Value, 6378137), inv, !deg && u.Count > 0 && D(u[^1].Groups[2].Value, 1) is > 0 and var k ? k : 1, d.Success ? d.Groups[1].Value : "");
    }
    public bool IsWgs84 => Regex.IsMatch(Datum + Name, "WGS.?(19)?84|World Geodetic System 1984|ITRF|ETRS", RegexOptions.IgnoreCase);
}
/// <summary>Universal Transverse Mercator, by Krueger's series (better than a millimetre within a zone and well beyond it).</summary>
public static class Utm
{
    public static int Zone(double lon) => Math.Clamp((int)Math.Floor((lon + 180) / 6) + 1, 1, 60);
    public static Pt Forward(double lat, double lon, int zone, bool south, double a = 6378137, double invF = 298.257223563)
    {
        double f = invF > 0 ? 1 / invF : 0, n = f / (2 - f), n2 = n * n, n3 = n2 * n, n4 = n2 * n2, A = a / (1 + n) * (1 + n2 / 4 + n4 / 64), e = Math.Sqrt(f * (2 - f)), p = lat * Math.PI / 180, l = Math.IEEERemainder(lon - (zone * 6 - 183), 360) * Math.PI / 180;
        double s = Math.Sin(p), t = Math.Sinh(Math.Atanh(s) - e * Math.Atanh(e * s)), x = Math.Atan2(t, Math.Cos(l)), y = Math.Atanh(Math.Sin(l) / Math.Sqrt(1 + t * t)); var k = new[] { n / 2 - 2 * n2 / 3 + 5 * n3 / 16 + 41 * n4 / 180, 13 * n2 / 48 - 3 * n3 / 5 + 557 * n4 / 1440, 61 * n3 / 240 - 103 * n4 / 140, 49561 * n4 / 161280 };
        double u = x, v = y; for (int i = 0; i < 4; i++) { int j = 2 * (i + 1); u += k[i] * Math.Sin(j * x) * Math.Cosh(j * y); v += k[i] * Math.Cos(j * x) * Math.Sinh(j * y); } return new(500000 + .9996 * A * v, (south ? 1e7 : 0) + .9996 * A * u);
    }
    /// <summary>The text of a .prj file.</summary>
    public static string Prj(int zone, bool south) => string.Create(Geo.Inv, $"PROJCS[\"WGS_1984_UTM_Zone_{zone}{(south ? 'S' : 'N')}\",GEOGCS[\"GCS_WGS_1984\",DATUM[\"D_WGS_1984\",SPHEROID[\"WGS_1984\",6378137.0,298.257223563]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]],PROJECTION[\"Transverse_Mercator\"],PARAMETER[\"False_Easting\",500000.0],PARAMETER[\"False_Northing\",{(south ? "10000000.0" : "0.0")}],PARAMETER[\"Central_Meridian\",{zone * 6 - 183}.0],PARAMETER[\"Scale_Factor\",0.9996],PARAMETER[\"Latitude_Of_Origin\",0.0],UNIT[\"Meter\",1.0]]");
}

public enum ShapeKind { Points, Lines, Areas }
/// <summary>One shape: a point, the parts of a line, or the rings of an area. Row = its values, in the order of the fields.</summary>
public sealed record GisShape(Vtx[][] Parts, string[] Row);
public sealed record GisField(string Name, char Type = 'C', int Length = 0, int Decimals = 0);
public sealed record ShapeSet(ShapeKind Kind, GisField[] Fields, List<GisShape> Shapes, List<string> Notes)
{
    public Box Bounds() => Box.Of(Shapes.SelectMany(s => s.Parts).SelectMany(p => p).Select(v => v.P()));
    public ShapeSet Map(Func<Vtx, Vtx> f) => this with { Shapes = Shapes.Select(s => s with { Parts = s.Parts.Select(p => p.Select(f).ToArray()).ToArray() }).ToList() };
}
/// <summary>ESRI shapefiles: .shp, .shx, .dbf.</summary>
public static class Shapefile
{
    public static ShapeSet Read(byte[] shp, byte[]? dbf, string? cpg)
    {
        try { return Shapes(shp, dbf, cpg); } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException) { throw new InvalidDataException("The shapefile is damaged or incomplete."); }
    }
    static ShapeSet Shapes(byte[] b, byte[]? dbf, string? cpg)
    {
        int Big(int i) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(i, 4)); int I(int i) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i, 4)); double D(int i) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(i, 8)); if (b.Length < 100 || Big(0) != 9994) throw new InvalidDataException("This is not a shapefile (.shp).");
        int type = I(32), basic = type % 10; if (type is not (1 or 3 or 5 or 8 or 11 or 13 or 15 or 18 or 21 or 23 or 25 or 28)) throw new InvalidDataException(type == 31 ? "This shapefile holds 3D multipatches, which are not supported." : "This shapefile holds no shapes that can be read."); var notes = new List<string>(); var (fields, rows, gone) = dbf == null ? (Array.Empty<GisField>(), new List<string[]>(), new HashSet<int>()) : Table(dbf, cpg); if (dbf == null) notes.Add("There is no .dbf file beside it, so the shapes came without their values.");
        var o = new List<GisShape>(); int at = 100, n = 0, empty = 0, bad = 0, lost = 0; bool hasZ = type is 11 or 13 or 15 or 18; Vtx V(int p, int z) { double x = D(p), y = D(p + 8); double? h = z > 0 && D(z) is var q && double.IsFinite(q) && q > -1e30 ? q : null; if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException(); return new(x, y, h); }
        for (; at + 8 <= b.Length; n++)
        {
            long len = Big(at + 4) * 2L; int s = at + 8; if (len < 4 || s + len > b.Length) { bad++; break; } at = (int)(s + len); int t = I(s); if (gone.Contains(n)) { lost++; continue; } if (t == 0) { empty++; continue; } if (t != type) { bad++; continue; }
            var row = n < rows.Count ? rows[n] : fields.Select(_ => "").ToArray(); if (basic == 1) { o.Add(new(new[] { new[] { V(s + 4, hasZ ? s + 20 : 0) } }, row)); continue; }
            if (basic == 8) { int c = Count(I(s + 36), 16, len); for (int i = 0; i < c; i++) o.Add(new(new[] { new[] { V(s + 40 + 16 * i, hasZ ? s + 40 + 16 * c + 16 + 8 * i : 0) } }, row)); continue; }
            int np = Count(I(s + 36), 4, len), nv = Count(I(s + 40), 16, len), p0 = s + 44 + 4 * np, z0 = p0 + 16 * nv + 16; var parts = new List<Vtx[]>(); for (int k = 0; k < np; k++) { int a = I(s + 44 + 4 * k), e = k + 1 < np ? I(s + 48 + 4 * k) : nv; if (a < 0 || e < a || e > nv) throw new ArgumentException(); var v = new List<Vtx>(e - a); for (int i = a; i < e; i++) { var q = V(p0 + 16 * i, hasZ ? z0 + 8 * i : 0); if (v.Count == 0 || v[^1] != q) v.Add(q); } if (basic == 5 && v.Count > 1 && v[0].P() == v[^1].P()) v.RemoveAt(v.Count - 1); if (v.Count >= (basic == 5 ? 3 : 2)) parts.Add(v.ToArray()); }
            if (parts.Count == 0) empty++; else o.Add(new(parts.ToArray(), row));
        }
        if (empty > 0) notes.Add($"{empty} record(s) have no geometry."); if (lost > 0) notes.Add($"{lost} deleted record(s) were left out."); if (bad > 0) notes.Add($"{bad} record(s) are damaged and were left out."); if (dbf != null && rows.Count != n) notes.Add($"The .dbf file has {rows.Count} rows for {n} shapes; it may belong to another file."); return new(basic is 1 or 8 ? ShapeKind.Points : basic == 3 ? ShapeKind.Lines : ShapeKind.Areas, fields, o, notes);
    }
    /// <summary>Area with a sign: plus when it runs anticlockwise.</summary>
    public static double Turn(IReadOnlyList<Vtx> p) { double s = 0; for (int i = 1; i + 1 < p.Count; i++) s += (p[i].P() - p[0].P()).Cross(p[i + 1].P() - p[0].P()); return s / 2; }
    static int Count(int n, int size, long len) => n >= 0 && (long)n * size <= len ? n : throw new ArgumentException();

    static Encoding Page(byte id, string? cpg, byte[] b)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); var c = (cpg ?? "").Trim(); if (Regex.IsMatch(c, "UTF.?8|65001", RegexOptions.IgnoreCase)) return Encoding.UTF8; var m = Regex.Match(c, @"8859[- _]?(\d+)"); try { if (m.Success) return Encoding.GetEncoding(28590 + int.Parse(m.Groups[1].Value)); m = Regex.Match(c, @"\d{3,5}"); if (m.Success) return Encoding.GetEncoding(int.Parse(m.Value)); } catch (Exception e) when (e is ArgumentException or NotSupportedException or OverflowException) { }
        try { new UTF8Encoding(false, true).GetCharCount(b); return Encoding.UTF8; } catch (DecoderFallbackException) { } int p = id switch { 1 => 437, 2 => 850, 3 or 0x57 => 1252, 0xC8 => 1250, 0xC9 => 1251, 0xCA => 1254, 0xCB => 1253, 0x7D => 1255, 0x7E => 1256, _ => 1256 }; return Encoding.GetEncoding(p == 1252 ? 1256 : p); // Arabic files are often marked as Western
    }
    static (GisField[] F, List<string[]> Rows, HashSet<int> Gone) Table(byte[] b, string? cpg)
    {
        if (b.Length < 33) throw new InvalidDataException("The .dbf file is damaged."); int n = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4, 4)), head = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(8, 2)), size = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(10, 2)); var f = new List<(string Name, char T, int L, int Dec, int At)>(); if (size < 1 || head > b.Length) throw new InvalidDataException("The .dbf file is damaged."); var body = b[head..]; var enc = Page(b[29], cpg, body); int x = 1;
        for (int i = 32; i + 32 <= head && b[i] != 13; i += 32) { int e = Array.IndexOf(b, (byte)0, i, 11); var name = enc.GetString(b, i, (e < 0 ? i + 11 : e) - i).Trim(); char t = (char)b[i + 11]; int l = b[i + 16], d = b[i + 17]; if (t == 'C') { l += d << 8; d = 0; } if (x + l > size) break; f.Add((name, t, l, d, x)); x += l; }
        var rows = new List<string[]>(); var gone = new HashSet<int>(); for (int r = 0; r < n && (long)(r + 1) * size <= body.Length; r++) { int s = r * size; if (body[s] == '*') gone.Add(r); rows.Add(f.Select(q => Value(body.AsSpan(s + q.At, q.L), q.T, enc)).ToArray()); } return (f.Select(q => new GisField(q.Name, q.T, q.L, q.Dec)).ToArray(), rows, gone);
    }
    static string Value(ReadOnlySpan<byte> v, char t, Encoding e)
    {
        if (t == 'I' && v.Length == 4) return BinaryPrimitives.ReadInt32LittleEndian(v).ToString(Geo.Inv); if (t == 'O' && v.Length == 8) return BinaryPrimitives.ReadDoubleLittleEndian(v).ToString("R", Geo.Inv); var s = e.GetString(v).TrimEnd('\0').Trim(); if (t is 'N' or 'F') return s.StartsWith('*') ? "" : s.Contains('.') && !s.Contains('e') && !s.Contains('E') ? s.TrimEnd('0').TrimEnd('.') : s; return t == 'D' && s.Length == 8 && s.All(char.IsAsciiDigit) ? $"{s[..4]}-{s[4..6]}-{s[6..]}" : s;
    }

    /// <summary>The files of a shapefile by their endings. Levels are written when every vertex has one.</summary>
    public static List<(string End, byte[] Data)> Write(ShapeSet s, string? prj = null)
    {
        bool z = s.Shapes.Count > 0 && s.Shapes.All(q => q.Parts.All(p => p.All(v => v.Z != null))); int type = (s.Kind == ShapeKind.Points ? 1 : s.Kind == ShapeKind.Lines ? 3 : 5) + (z ? 10 : 0); var shp = new MemoryStream(); var shx = new MemoryStream(); void Big(Stream t, int v) { Span<byte> q = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(q, v); t.Write(q); } void I(Stream t, int v) { Span<byte> q = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(q, v); t.Write(q); } void D(Stream t, double v) { Span<byte> q = stackalloc byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(q, v); t.Write(q); }
        shp.Write(new byte[100]); shx.Write(new byte[100]); int no = 0; foreach (var q in s.Shapes)
        {
            var parts = q.Parts; if (s.Kind == ShapeKind.Areas) parts = parts.Select((p, i) => { var a = Turn(p); var r = (i == 0) == a > 0 ? p.Reverse().ToArray() : p; return r.Append(r[0]).ToArray(); }).ToArray(); // the outside runs clockwise, holes the other way
            var m = new MemoryStream(); I(m, type); var all = parts.SelectMany(p => p).ToList(); if (s.Kind == ShapeKind.Points) { D(m, all[0].X); D(m, all[0].Y); if (z) { D(m, all[0].Z!.Value); D(m, 0); } }
            else { var b = Box.Of(all.Select(v => v.P())); D(m, b.X0); D(m, b.Y0); D(m, b.X1); D(m, b.Y1); I(m, parts.Length); I(m, all.Count); int c = 0; foreach (var p in parts) { I(m, c); c += p.Length; } foreach (var v in all) { D(m, v.X); D(m, v.Y); } if (z) { D(m, all.Min(v => v.Z!.Value)); D(m, all.Max(v => v.Z!.Value)); foreach (var v in all) D(m, v.Z!.Value); } }
            if (shp.Length + m.Length > 2_000_000_000) throw new InvalidDataException("The shapefile would be larger than 2 GB."); Big(shx, (int)(shp.Length / 2)); Big(shx, (int)(m.Length / 2)); Big(shp, ++no); Big(shp, (int)(m.Length / 2)); m.WriteTo(shp);
        }
        foreach (var t in new[] { shp, shx }) { int len = (int)(t.Length / 2); t.Position = 0; Big(t, 9994); t.Position = 24; Big(t, len); I(t, 1000); I(t, type); var b = s.Shapes.Count > 0 ? s.Bounds() : new Box(0, 0, 0, 0); D(t, b.X0); D(t, b.Y0); D(t, b.X1); D(t, b.Y1); if (z) { var h = s.Shapes.SelectMany(q => q.Parts).SelectMany(p => p).Select(v => v.Z!.Value).ToList(); D(t, h.Min()); D(t, h.Max()); } }
        var o = new List<(string, byte[])> { (".shp", shp.ToArray()), (".shx", shx.ToArray()), (".dbf", Dbf(s)), (".cpg", Encoding.ASCII.GetBytes("UTF-8")) }; if (prj != null) o.Add((".prj", Encoding.ASCII.GetBytes(prj))); return o;
    }
    static byte[] Dbf(ShapeSet s)
    {
        var f = s.Fields.Length > 0 ? s.Fields : new[] { new GisField("ID", 'N', 9) }; var rows = s.Fields.Length > 0 ? s.Shapes.Select(q => q.Row).ToList() : s.Shapes.Select((_, i) => new[] { $"{i + 1}" }).ToList(); static byte[] Cut(string v, int n) { var b = Encoding.UTF8.GetBytes(v); if (b.Length <= n) return b; while (n > 0 && (b[n] & 0xC0) == 0x80) n--; return b[..n]; }
        var len = f.Select((q, i) => q.Type == 'N' ? Math.Clamp(rows.Select(r => r[i].Length).Append(q.Length).Max(), 1, 19) : Math.Clamp(rows.Select(r => Encoding.UTF8.GetByteCount(r[i])).Append(1).Max(), 1, 254)).ToArray(); var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(new byte[] { 3, 100, 1, 1 }); w.Write(rows.Count); w.Write((ushort)(33 + 32 * f.Length)); w.Write((ushort)(1 + len.Sum())); w.Write(new byte[20]);
        for (int i = 0; i < f.Length; i++) { var n = new byte[11]; Encoding.ASCII.GetBytes(f[i].Name.Length > 10 ? f[i].Name[..10] : f[i].Name).CopyTo(n, 0); w.Write(n); w.Write((byte)f[i].Type); w.Write(0); w.Write((byte)len[i]); w.Write((byte)f[i].Decimals); w.Write(new byte[14]); } w.Write((byte)13);
        foreach (var r in rows) { w.Write((byte)' '); for (int i = 0; i < f.Length; i++) { var c = new byte[len[i]]; Array.Fill(c, (byte)' '); var v = f[i].Type == 'N' && r[i].Length > len[i] ? Array.Empty<byte>() : Cut(r[i], len[i]); v.CopyTo(c, f[i].Type == 'N' ? len[i] - v.Length : 0); w.Write(c); } } w.Write((byte)26); return m.ToArray();
    }
}

/// <summary>How shapes become objects. Level, Label and Layer are names of fields or null.</summary>
public sealed record GisWay(bool Special, string? Level, string? Label, string? LayerField, string Layer, double TextHeight, string? Number = null);
/// <summary>Between shapefiles and the project.</summary>
public static class Gis
{
    public static string? Guess(IEnumerable<string> names, string pattern) => names.FirstOrDefault(n => Regex.IsMatch(n, pattern, RegexOptions.IgnoreCase));
    public const string LevelNames = "^(z|elev.*|level|lvl|contour|height|rl|alt.*|منسوب.*)$", LabelNames = "^(name|label|id|no|number|code|desc.*|اسم.*|رقم.*)$", TextNames = "^(desc.*|name|label|code|remark.*|وصف.*|اسم.*)$", NumberNames = "^(id|no|number|num|point.*|pt.*|رقم.*)$";
    static string Clean(string n) { var s = Regex.Replace(n, "[<>/\\\\\":;?*|,=`\\x00-\\x1f]", "_").Trim(); return s.Length == 0 ? "0" : s.Length > 80 ? s[..80] : s; }
    /// <summary>Points: survey points (Special) or point objects. Lines: polylines. Areas: parcels (Special) or closed polylines.</summary>
    public static (List<SurveyPoint> Points, List<Entity> Entities, List<string> Notes) Objects(ShapeSet s, GisWay w, int nextParcel)
    {
        int At(string? n) => n == null ? -1 : Array.FindIndex(s.Fields, f => f.Name == n); int lv = At(w.Level), lb = At(w.Label), ly = At(w.LayerField), nr = At(w.Number), noLevel = 0, holes = 0; var pts = new List<SurveyPoint>(); var o = new List<Entity>(); var notes = new List<string>(); bool flat = lv < 0 && s.Shapes.Count > 0 && s.Shapes.All(q => q.Parts.All(p => p.All(v => v.Z == 0))) && s.Kind != ShapeKind.Areas; if (flat) notes.Add("Every level in the file is 0, so they were taken as unknown.");
        foreach (var q in s.Shapes)
        {
            double? z = null; if (lv >= 0) { if (double.TryParse(q.Row[lv].Replace(',', '.'), NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v)) z = v; else noLevel++; } var label = lb < 0 ? "" : q.Row[lb]; var layer = ly < 0 || q.Row[ly] == "" ? w.Layer : Clean(q.Row[ly]); Vtx V(Vtx a) => a with { Z = lv >= 0 ? z : flat ? null : a.Z }; void Text(Pt at, string t) { if (w.TextHeight > 0 && t != "") o.Add(new TextEnt(Vtx.Of(at), w.TextHeight, 0, t) { Layer = layer }); }
            if (s.Kind == ShapeKind.Points) { var a = V(q.Parts[0][0]); if (w.Special) pts.Add(new(nr < 0 ? "" : q.Row[nr], a.Y, a.X, a.Z ?? 0, label) { On = layer == "0" ? null : layer, NoZ = a.Z == null }); else { o.Add(new PointEnt(a) { Layer = layer }); Text(a.P(), label); } }
            else if (s.Kind == ShapeKind.Lines) foreach (var p in q.Parts) { bool shut = p.Length > 3 && p[0].P() == p[^1].P(); var v = (shut ? p[..^1] : p).Select(V).ToArray(); o.Add(new PolyEnt(v, shut) { Layer = layer }); var i = (v.Length - 1) / 2; Text((v[i].P() + v[Math.Min(i + 1, v.Length - 1)].P()) * .5, label); }
            else foreach (var p in q.Parts)
            {
                bool hole = q.Parts.Length > 1 && Shapefile.Turn(p) > 0; if (w.Special && hole) { holes++; continue; } var c = p.Select(v => v.P()).ToList();
                if (w.Special) { var sides = c.Select((a, i) => new Side(a, c[(i + 1) % c.Count], 0)).Where(x => x.A != x.B).ToList(); if (sides.Count < 3 || Math.Abs(Shapefile.Turn(p)) < 1e-6) { notes.Add("An area without size was left out."); continue; } o.Add(ParcelEnt.Of(sides) with { Number = nextParcel++, Name = label, H = w.TextHeight, Layer = layer }); }
                else { o.Add(new PolyEnt(p.Select(V).ToArray(), true) { Layer = layer }); if (!hole) Text(Parcels.Inner(c.Select((a, i) => new Side(a, c[(i + 1) % c.Count], 0)).ToList()), label); }
            }
        }
        if (noLevel > 0) notes.Add($"{noLevel} shape(s) have no number in \"{w.Level}\" and came without a level."); if (holes > 0) notes.Add($"{holes} hole(s) were left out: a parcel here has one outline, so its area is too large by the hole."); return (pts, o, notes);
    }

    static GisField C(string n) => new(n); static GisField F(string n, int d = 3) => new(n, 'N', 12, d); static GisField I(string n) => new(n, 'N', 9); static string R(double v, int d = 3) => v.ToString("F" + d, Geo.Inv);
    static ShapeSet Set(ShapeKind k, GisField[] f, IEnumerable<GisShape> s) => new(k, f, s.ToList(), new());
    public static ShapeSet Points(IEnumerable<SurveyPoint> p) { var l = p.ToList(); bool z = l.All(q => !q.NoZ); return Set(ShapeKind.Points, new[] { C("POINT"), F("EAST"), F("NORTH"), F("ELEV"), C("DESCR"), C("LAYER") }, l.Select(q => new GisShape(new[] { new[] { new Vtx(q.E, q.N, z ? q.Z : null) } }, new[] { q.Id, R(q.E), R(q.N), q.NoZ ? "" : R(q.Z), q.Desc, q.On ?? "0" }))); }
    static Vtx[] Bent(Entity e, bool shut) { if (e is PolyEnt p) return p.V; var v = e.Path(.005).Select(q => Vtx.Of(q)).ToArray(); return shut && v.Length > 1 && v[0].P().Dist(v[^1].P()) < 1e-6 ? v[..^1] : v; }
    static bool Shut(Entity e) => e is CircleEnt or PolyEnt { Closed: true };
    public static bool IsLine(Entity e) => e is LineEnt or ArcEnt or CircleEnt or PolyEnt { V.Length: > 1 }; public static bool IsArea(Entity e) => e is CircleEnt or PolyEnt { Closed: true, V.Length: > 2 };
    public static ShapeSet Lines(IEnumerable<Entity> e) => Set(ShapeKind.Lines, new[] { C("LAYER"), C("NAME"), F("LENGTH") }, e.Where(IsLine).Select(x => { var v = x is LineEnt l ? new[] { l.A, l.B } : Bent(x, false); if (Shut(x) && v[0] != v[^1]) v = v.Append(v[0]).ToArray(); return new GisShape(new[] { v }, new[] { x.Layer, (x as PolyEnt)?.Name ?? "", R(v.Zip(v.Skip(1)).Sum(q => q.First.P().Dist(q.Second.P()))) }); }));
    public static ShapeSet Areas(IEnumerable<Entity> e) => Set(ShapeKind.Areas, new[] { C("LAYER"), C("NAME"), F("AREA") }, e.Where(IsArea).Select(x => { var v = Bent(x, true); return new GisShape(new[] { v }, new[] { x.Layer, (x as PolyEnt)?.Name ?? "", R(Math.Abs(Shapefile.Turn(v))) }); }));
    public static ShapeSet Lots(IEnumerable<ParcelEnt> p) => Set(ShapeKind.Areas, new[] { I("NUMBER"), C("NAME"), F("AREA"), F("PERIMETER"), C("NOTE"), C("LAYER") }, p.Select(x => new GisShape(new[] { Parcels.Outline(x.Sides(), .005).Select(q => Vtx.Of(q)).ToArray() }, new[] { $"{x.Number}", x.Name, R(Math.Abs(x.Area())), R(x.Perimeter()), x.Note, x.Layer })));
    public static ShapeSet Contours(IEnumerable<Contour> c, double major) => Set(ShapeKind.Lines, new[] { F("ELEV"), I("MAJOR") }, c.Where(x => x.Path.Count > 1).Select(x => new GisShape(new[] { (x.Closed && x.Path[0] != x.Path[^1] ? x.Path.Append(x.Path[0]) : x.Path).Select(q => Vtx.Of(q, x.Z)).ToArray() }, new[] { R(x.Z), major > 0 && Math.Abs(x.Z / major - Math.Round(x.Z / major)) < 1e-6 ? "1" : "0" })));
    public static ShapeSet Pipes(IEnumerable<PipeNetwork> n) => Set(ShapeKind.Lines, new[] { C("NETWORK"), C("NAME"), C("FROM"), C("TO"), F("DIA_MM", 0), F("INV_FROM"), F("INV_TO"), F("LENGTH"), F("SLOPE_PCT"), C("MATERIAL") }, n.SelectMany(q => q.P.Select(p => { var a = q.S.First(s => s.Name == p.From); var b = q.S.First(s => s.Name == p.To); double l = new Pt(a.X, a.Y).Dist(new Pt(b.X, b.Y)); return new GisShape(new[] { new Vtx[] { new(a.X, a.Y, p.Z0), new(b.X, b.Y, p.Z1) } }, new[] { q.Name, p.Name, p.From, p.To, R(p.D * 1000, 0), R(p.Z0), R(p.Z1), R(l), l > 0 ? R((p.Z0 - p.Z1) / l * 100) : "", p.Material }); })));
    public static ShapeSet Structures(IEnumerable<PipeNetwork> n) => Set(ShapeKind.Points, new[] { C("NETWORK"), C("NAME"), C("KIND"), F("RIM"), F("LOWEST_INV"), F("DIA_M") }, n.SelectMany(q => q.S.Select(s => { var i = q.P.Where(p => p.From == s.Name).Select(p => p.Z0).Concat(q.P.Where(p => p.To == s.Name).Select(p => p.Z1)).ToList(); return new GisShape(new[] { new Vtx[] { new(s.X, s.Y, s.Rim) } }, new[] { q.Name, s.Name, s.Kind.ToString(), R(s.Rim), i.Count > 0 ? R(i.Min()) : "", R(s.D) }); })));
    public static ShapeSet Roads(IEnumerable<(string Name, IReadOnlyList<Pt> Path, double Start, double Length)> r) => Set(ShapeKind.Lines, new[] { C("NAME"), F("STA_START"), F("LENGTH") }, r.Select(x => new GisShape(new[] { x.Path.Select(q => Vtx.Of(q)).ToArray() }, new[] { x.Name, R(x.Start), R(x.Length) })));
}
