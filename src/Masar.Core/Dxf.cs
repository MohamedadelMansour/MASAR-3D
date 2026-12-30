using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>DXF exchange: writes R12 (opens everywhere), reads common ASCII DXF entities.</summary>
public sealed class DxfWriter : IPlanWriter
{
    readonly StringBuilder b = new(); readonly Dictionary<string, string> names = new(); readonly Dictionary<string, int> colors = new();
    Box ext = Box.Empty;
    static readonly (int, int, int)[] Aci = { (255, 0, 0), (255, 255, 0), (0, 255, 0), (0, 255, 255), (0, 0, 255), (255, 0, 255), (255, 255, 255), (128, 128, 128), (192, 192, 192) };

    string Name(string s)
    {
        if (names.TryGetValue(s, out var n)) return n;
        n = Regex.Replace(s, "[^A-Za-z0-9_$-]", "_").ToUpperInvariant(); if (n.Length is 0 or > 27) n = n.Length == 0 ? "L" : n[..27];
        var u = n; for (int i = 2; names.ContainsValue(u); i++) u = $"{n}_{i}";
        if (!colors.ContainsKey(s)) colors[s] = 7; return names[s] = u;
    }
    public void Layer(string s, string hex) { colors[s] = Color(hex); Name(s); }
    static int Color(string h)
    {
        try
        {
            int r = Convert.ToInt32(h[1..3], 16), g = Convert.ToInt32(h[3..5], 16), l = Convert.ToInt32(h[5..7], 16);
            return Enumerable.Range(0, 9).MinBy(i => Math.Pow(Aci[i].Item1 - r, 2) + Math.Pow(Aci[i].Item2 - g, 2) + Math.Pow(Aci[i].Item3 - l, 2)) + 1;
        }
        catch { return 7; }
    }
    void C(int k, string v) => b.Append(k).Append("\r\n").Append(v).Append("\r\n");
    void D(int k, double v) => C(k, v.ToString("0.0#######", Geo.Inv));
    void P(int k, double x, double y, double z) { D(k, x); D(k + 10, y); D(k + 20, z); ext = ext.Add(new Pt(x, y)); }
    static string Esc(string s) => string.Concat(s.Replace("\r", "").Replace('\n', ' ').Replace("°", "%%d").Select(c => c < 127 ? c.ToString() : $"\\U+{(int)c:X4}"));

    string? ink;
    void L(string layer) { C(8, layer); if (ink != null) C(62, Color(ink).ToString()); }
    public void Line(string layer, Pt3 a, Pt3 c) { C(0, "LINE"); L(Name(layer)); P(10, a.X, a.Y, a.Z); P(11, c.X, c.Y, c.Z); }
    public void Poly(string layer, IEnumerable<Pt3> v, bool closed, bool is3d)
    {
        C(0, "POLYLINE"); L(Name(layer)); C(66, "1"); var l = v.ToList(); D(10, 0); D(20, 0); D(30, is3d || l.Count == 0 ? 0 : l[0].Z); C(70, ((closed ? 1 : 0) | (is3d ? 8 : 0)).ToString());
        foreach (var p in l) { C(0, "VERTEX"); L(Name(layer)); P(10, p.X, p.Y, p.Z); if (is3d) C(70, "32"); }
        C(0, "SEQEND"); L(Name(layer));
    }
    public void Text(string layer, Pt p, double h, double ang, string t) => Text(layer, p, h, ang, t, null, 1, 0);
    readonly Dictionary<string, string> fonts = new();
    /// <summary>This old format names fonts only by their file; families with a well known one keep their look, others are written as Arial.</summary>
    static string? File(FontSpec q)
    {
        if (q is { Name: "", Weight: 0, Italic: false }) return null; int i = (q.Bold ? 1 : 0) + (q.Italic ? 2 : 0); string[] f = q.Name.ToLowerInvariant() switch { "*times new roman" => new[] { "times", "timesbd", "timesi", "timesbi" }, "*courier new" => new[] { "cour", "courbd", "couri", "courbi" }, "*calibri" => new[] { "calibri", "calibrib", "calibrii", "calibriz" }, "*verdana" => new[] { "verdana", "verdanab", "verdanai", "verdanaz" }, "*segoe ui" => new[] { "segoeui", "segoeuib", "segoeuii", "segoeuiz" }, "*tahoma" => new[] { "tahoma", "tahomabd", "tahoma", "tahomabd" }, "*consolas" => new[] { "consola", "consolab", "consolai", "consolaz" }, "*arial narrow" => new[] { "arialn", "arialnb", "arialni", "arialnbi" }, _ => new[] { "arial", "arialbd", "ariali", "arialbi" } }; return f[i] == "arial" ? null : f[i] + ".ttf";
    }
    void Text(string layer, Pt p, double h, double ang, string t, string? font, double wf, double slant)
    {
        if (t.Length == 0) return; C(0, "TEXT"); L(Name(layer)); P(10, p.X, p.Y, 0); D(40, h); C(1, Esc(t)); D(50, ang * 180 / Math.PI); if (wf != 1) D(41, wf);
        var q = FontSpec.Of(font); font = q.Family ? File(q) : q.Name; if (q.Italic && !q.Family) slant += FontSpec.Lean; if (slant != 0) D(51, slant * 180 / Math.PI);
        if (font != null) { if (!fonts.TryGetValue(font, out var n)) fonts[font] = n = "FONT" + (fonts.Count + 1); C(7, n); }
    }
    public void Point(string layer, Pt3 p) { C(0, "POINT"); L(Name(layer)); P(10, p.X, p.Y, p.Z); }
    public void Face(string layer, Pt3 p, Pt3 q, Pt3 r) { C(0, "3DFACE"); L(Name(layer)); P(10, p.X, p.Y, p.Z); P(11, q.X, q.Y, q.Z); P(12, r.X, r.Y, r.Z); P(13, r.X, r.Y, r.Z); }
    public void Solid(string layer, Pt[] q) { C(0, "SOLID"); L(Name(layer)); P(10, q[0].X, q[0].Y, 0); P(11, q[1].X, q[1].Y, 0); P(12, q[3].X, q[3].Y, 0); P(13, q[2].X, q[2].Y, 0); }
    public void Add(Entity e)
    {
        ink = e.Color;
        switch (e)
        {
            case LineEnt l: Line(l.Layer, new(l.A.X, l.A.Y, l.A.Z ?? 0), new(l.B.X, l.B.Y, l.B.Z ?? 0)); break;
            case PolyEnt p: Poly(p.Layer, p.V.Select(v => new Pt3(v.X, v.Y, v.Z ?? 0)), p.Closed, p.V.Any(v => v.Z != null)); break;
            case CircleEnt c: C(0, "CIRCLE"); L(Name(c.Layer)); P(10, c.C.X, c.C.Y, c.C.Z ?? 0); D(40, c.R); break;
            case ArcEnt a:
                C(0, "ARC"); L(Name(a.Layer)); P(10, a.C.X, a.C.Y, a.C.Z ?? 0); D(40, a.R);
                D(50, Geo.Norm(a.Start) * 180 / Math.PI); D(51, Geo.Norm(a.Start + a.Sweep) * 180 / Math.PI); break;
            case TextEnt t: Text(t.Layer, t.P.P(), t.H, t.Angle, t.Text, t.Font, t.Wf, t.Slant); break;
            case PointEnt p: Point(p.Layer, new(p.P.X, p.P.Y, p.P.Z ?? 0)); break;
            case SplineEnt s: Poly(s.Layer, s.Path(.001).Select(q => new Pt3(q.X, q.Y, 0)), false, false); break;
            case Compound c: foreach (var x in c.Parts()) Add(x); break;
            case ImageEnt i: { var q = i.Ring(); for (int k = 0; k < q.Length; k++) { Pt a = q[k], b = q[(k + 1) % q.Length]; Line(i.Layer, new(a.X, a.Y, 0), new(b.X, b.Y, 0)); } break; } // the format has no pictures
            case HatchEnt h: foreach (var (a, b) in h.Lines()) Line(h.Layer, new(a.X, a.Y, 0), new(b.X, b.Y, 0)); if (h.Gap <= 0) foreach (var q in h.Quads()) Solid(h.Layer, q); break;
        }
        ink = null;
    }
    public string Finish()
    {
        var body = b.ToString(); b.Clear(); if (ext.IsEmpty()) ext = new(0, 0, 1, 1); Name("0");
        C(0, "SECTION"); C(2, "HEADER"); C(9, "$ACADVER"); C(1, "AC1009");
        C(9, "$EXTMIN"); D(10, ext.X0); D(20, ext.Y0); D(30, 0); C(9, "$EXTMAX"); D(10, ext.X1); D(20, ext.Y1); D(30, 0); C(0, "ENDSEC");
        C(0, "SECTION"); C(2, "TABLES");
        C(0, "TABLE"); C(2, "LTYPE"); C(70, "1"); C(0, "LTYPE"); C(2, "CONTINUOUS"); C(70, "0"); C(3, "Solid line"); C(72, "65"); C(73, "0"); D(40, 0); C(0, "ENDTAB");
        C(0, "TABLE"); C(2, "LAYER"); C(70, names.Count.ToString());
        foreach (var (k, n) in names) { C(0, "LAYER"); C(2, n); C(70, "0"); C(62, colors[k].ToString()); C(6, "CONTINUOUS"); }
        C(0, "ENDTAB");
        C(0, "TABLE"); C(2, "STYLE"); C(70, (fonts.Count + 1).ToString());
        foreach (var (f, n) in fonts.Prepend(new("arial.ttf", "STANDARD"))) { var q = f.Split(','); C(0, "STYLE"); C(2, n); C(70, "0"); D(40, 0); D(41, 1); D(50, 0); C(71, "0"); D(42, 0.2); C(3, Esc(q[0])); C(4, q.Length > 1 ? Esc(q[1]) : ""); }
        C(0, "ENDTAB");
        C(0, "ENDSEC"); C(0, "SECTION"); C(2, "ENTITIES");
        return b.ToString() + body + "0\r\nENDSEC\r\n0\r\nEOF\r\n";
    }
}

public static class DxfReader
{
    public sealed record Result(List<Entity> Entities, List<Layer> Layers, List<(Pt3 P, string Layer)> Points, Dictionary<string, int> Skipped) { /// <summary>Civil 3D points (DWG only).</summary>
        public List<CogoPoint> Cogo { get; } = new();
        /// <summary>Points written by Masar with their number and description, by index in Points, and the drawn labels of such points.</summary>
        public Dictionary<int, SurveyPoint> Own { get; } = new(); public Dictionary<Entity, string> Tags { get; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>Pictures named by the drawing, its sheets, and what is worth telling about them (DWG only).</summary>
        public List<Picture> Pictures { get; } = new(); public List<Layout> Sheets { get; } = new(); public List<string> Notes { get; } = new();
        /// <summary>Everything except the labels of points that come back as survey points, which draw their own.</summary>
        public IEnumerable<Entity> Drawing() { var ids = Own.Values.Select(q => q.Id).ToHashSet(); return Entities.Where(e => !Tags.TryGetValue(e, out var id) || !ids.Contains(id)); }
        /// <summary>Adds the points written by Masar; position, level and layer are those in the drawing. Returns how many needed a new number.</summary>
        public int AddOwn(Project p)
        {
            if (Own.Count == 0) return 0; var used = p.Points.Select(q => q.Id).ToHashSet(); long next = p.Points.Concat(Own.Values).Select(q => long.TryParse(q.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max(); int changed = 0;
            foreach (var (i, q) in Own.OrderBy(k => k.Key)) { var (at, layer) = Points[i]; var id = q.Id; if (!used.Add(id)) { id = (++next).ToString(Geo.Inv); used.Add(id); changed++; } p.Points.Add(q with { Id = id, E = at.X, N = at.Y, Z = at.Z, NoZ = q.NoZ && at.Z == 0, On = layer == "0" || q.On == null && layer == "C-POINTS" ? null : layer }); }
            return changed;
        }
        /// <summary>Adds the Civil 3D points under their own numbers; returns how many needed a new one because the project already uses it.</summary>
        public int AddCogo(Project p)
        {
            if (Cogo.Count == 0) return 0; var used = p.Points.Select(q => q.Id).ToHashSet(); long next = Math.Max(Cogo.Max(q => q.Number), p.Points.Select(q => long.TryParse(q.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max()); int changed = 0;
            foreach (var q in Cogo) { var id = q.Number.ToString(Geo.Inv); if (!used.Add(id)) { id = (++next).ToString(Geo.Inv); used.Add(id); changed++; } p.Points.Add(new(id, q.N, q.E, q.Z ?? 0, q.Name == "" ? q.Desc : q.Desc == "" ? q.Name : $"{q.Desc} [{q.Name}]") { On = q.Layer == "0" ? null : q.Layer, NoZ = q.Z == null }); }
            return changed;
        } }
    static readonly string[] Pal = { "#FFFFFF", "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0080FF", "#FF00FF", "#FFFFFF", "#808080", "#C0C0C0" };

    public static Result Read(string text)
    {
        if (text.StartsWith("AutoCAD Binary DXF")) throw new InvalidDataException("Binary DXF is not supported; save it as ASCII DXF.");
        var ln = text.Split('\n'); var g = new List<(int k, string v)>(ln.Length / 2);
        for (int i = 0; i + 1 < ln.Length; i += 2)
        {
            if (!int.TryParse(ln[i].Trim(), out var k)) throw new InvalidDataException($"Not a valid ASCII DXF file (line {i + 1}).");
            g.Add((k, ln[i + 1].TrimEnd('\r')));
        }
        var r = new Result(new(), new(), new(), new()); string sec = ""; int p = 0; var style = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (p < g.Count)
        {
            int e = p + 1; while (e < g.Count && g[e].k != 0) e++;
            var o = new Rec(g, p + 1, e); var type = g[p].v.Trim(); p = e;
            if (type == "SECTION") { sec = o.S(2) ?? ""; continue; }
            if (type == "ENDSEC") { sec = ""; continue; }
            if (sec == "TABLES" && type == "LAYER" && o.S(2) is { } name)
            {
                int c = (int)o.D(62, 7); r.Layers.Add(new(Un(name), o.Has(420) ? $"#{(int)o.D(420) & 0xFFFFFF:X6}" : Pal[Math.Abs(c) < Pal.Length ? Math.Abs(c) : 7], c >= 0 && ((int)o.D(70) & 1) == 0)); continue;
            }
            if (sec == "TABLES" && type == "STYLE" && o.S(2) is { } sn)
            {
                static string F(string? s) => s?.Trim().Replace('\\', '/').Split('/')[^1] is { Length: > 0 } f ? f.Contains('.') ? f : f + ".shx" : ""; var (f1, f2) = (F(o.S(3)), F(o.S(4))); if (f1 != "" && ((int)o.D(70) & 1) == 0) style[Un(sn)] = f2 == "" ? f1 : f1 + "," + f2; continue;
            }
            if (sec != "ENTITIES") continue;
            var layer = Un(o.S(8) ?? "0"); Entity? ent = null; double fx = o.D(230, 1) < 0 ? -1 : 1; // mirrored OCS
            switch (type)
            {
                case "LINE": ent = new LineEnt(new(o.D(10), o.D(20), Nz(o.D(30))), new(o.D(11), o.D(21), Nz(o.D(31)))); break;
                case "POINT": r.Points.Add((new(o.D(10), o.D(20), o.D(30)), layer)); if (r.Layers.All(l => l.Name != layer)) r.Layers.Add(new(layer)); break;
                case "CIRCLE": ent = new CircleEnt(new(fx * o.D(10), o.D(20)), o.D(40)); break;
                case "ARC":
                    {
                        double a = o.D(50) * Math.PI / 180, z = o.D(51) * Math.PI / 180; if (fx < 0) (a, z) = (Math.PI - z, Math.PI - a);
                        ent = new ArcEnt(new(fx * o.D(10), o.D(20)), o.D(40), Geo.Norm(a), Geo.Norm(z - a) is var s && s < 1e-9 ? 2 * Math.PI : s); break;
                    }
                case "TEXT": ent = new TextEnt(new(fx * o.D(10), o.D(20)), o.D(40, 1), o.D(50) * Math.PI / 180, Un(o.S(1) ?? "")) { Font = style.GetValueOrDefault(Un(o.S(7) ?? "STANDARD")), Wf = o.D(41, 1) is > .01 and var wf ? wf : 1, Slant = o.D(51) * Math.PI / 180 }; break;
                case "MTEXT":
                    var mt = Plain(string.Concat(o.All(3)) + o.S(1)).Replace("\\P", " ");
                    ent = new TextEnt(new(o.D(10), o.D(20)), o.D(40, 1), o.Has(11) ? Math.Atan2(o.D(21), o.D(11)) : o.D(50) * Math.PI / 180, Un(mt)) { Font = style.GetValueOrDefault(Un(o.S(7) ?? "STANDARD")) }; break;
                case "LWPOLYLINE":
                    {
                        var v = new List<(double x, double y, double z, double b)>(); double el = o.D(38);
                        foreach (var (k, s) in o.Raw()) if (k == 10) v.Add((Num(s), 0, el, 0)); else if (v.Count > 0 && k == 20) v[^1] = v[^1] with { y = Num(s) }; else if (v.Count > 0 && k == 42) v[^1] = v[^1] with { b = Num(s) };
                        ent = Poly(v, ((int)o.D(70) & 1) != 0, fx); break;
                    }
                case "POLYLINE":
                    {
                        var v = new List<(double, double, double, double)>(); int f = (int)o.D(70);
                        while (p < g.Count && g[p].v.Trim() is "VERTEX" or "SEQEND")
                        {
                            int q = p + 1; while (q < g.Count && g[q].k != 0) q++;
                            var x = new Rec(g, p + 1, q); bool end = g[p].v.Trim() == "SEQEND"; p = q; if (end) break;
                            if (((int)x.D(70) & 16) == 0) v.Add((x.D(10), x.D(20), (f & 8) != 0 ? x.D(30) : o.D(30), x.D(42)));
                        }
                        if ((f & 80) != 0) { r.Skipped["POLYLINE MESH"] = r.Skipped.GetValueOrDefault("POLYLINE MESH") + 1; break; }
                        ent = Poly(v, (f & 1) != 0, fx); break;
                    }
                default: r.Skipped[type] = r.Skipped.GetValueOrDefault(type) + 1; break;
            }
            if (ent is CircleEnt { R: <= 0 } or ArcEnt { R: <= 0 }) ent = null;
            if (ent != null) { int ci = (int)o.D(62, 256); r.Entities.Add(ent with { Layer = layer, Color = o.Has(420) ? $"#{(int)o.D(420) & 0xFFFFFF:X6}" : ci > 0 && ci < Pal.Length ? Pal[ci] : null }); if (r.Layers.All(l => l.Name != layer)) r.Layers.Add(new(layer)); }
        }
        return r;
    }

    internal static Entity? Poly(List<(double x, double y, double z, double b)> v, bool closed, double fx, double tol = 0.0005)
    {
        if (v.Count < 2) return null; var o = new List<Vtx>(); var soft = new List<int>(); bool hasZ = v.Any(p => p.z != 0);
        for (int i = 0; i < v.Count; i++)
        {
            var (x, y, z, b) = v[i]; o.Add(new(fx * x, y, hasZ ? z : null)); if (b == 0 || i == v.Count - 1 && !closed) continue;
            var n = v[(i + 1) % v.Count]; Pt a = new(x, y), c = new(n.x, n.y), d = c - a; if (d.Len() < 1e-9) continue;
            double sw = 4 * Math.Atan(b), r = d.Len() / 2 / Math.Sin(sw / 2); var m = (a + c) * 0.5 + new Pt(-d.Y, d.X) * (Math.Cos(sw / 2) * r / d.Len());
            int k = Math.Clamp((int)Math.Ceiling(Math.Abs(sw) / Math.Min(Math.PI / 36, 2 * Math.Acos(Math.Max(0.5, 1 - tol / Math.Abs(r))))), 2, 720); /* within tol of the arc */ double a0 = (a - m).Angle();
            for (int j = 1; j < k; j++) { var q = m + Pt.Polar(a0 + sw * j / k, Math.Abs(r)); soft.Add(o.Count); o.Add(new(fx * q.X, q.Y, hasZ ? z + (n.z - z) * j / k : null)); }
        }
        return new PolyEnt(o.ToArray(), closed) { Soft = soft.Count > 0 ? soft.ToArray() : null };
    }
    static double? Nz(double z) => z == 0 ? null : z;
    static double Num(string s) => double.TryParse(s.Trim(), NumberStyles.Float, Geo.Inv, out var d) && double.IsFinite(d) ? d : throw new InvalidDataException($"Bad number in DXF: {s}");
    /// <summary>MTEXT content without its formatting codes; \P stays as the line break.</summary>
    internal static string Plain(string s) => Bare(s.Replace("\\\\", "\u0001").Replace("\\{", "\u0002").Replace("\\}", "\u0003")).Replace('\u0001', '\\').Replace('\u0002', '{').Replace('\u0003', '}');
    static string Bare(string s) => Regex.Replace(Regex.Replace(Regex.Replace(s, @"\r?\n|\^J", "\\P"), @"\\S([^;]*);", m => " " + Regex.Replace(m.Groups[1].Value, @"\s*[\^#/]\s*", "/").Trim('/')).Replace("\\~", " "), @"\\[ACcFfHhQTWp][^;]*;|[{}]|\\[LlOoKk]", "");
    internal static string Un(string s) => Regex.Replace(s, @"\\U\+([0-9A-Fa-f]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString()).Replace("%%d", "°").Replace("%%D", "°").Replace("%%p", "±").Replace("%%P", "±").Replace("%%c", "Ø").Replace("%%C", "Ø").Replace("%%u", "").Replace("%%U", "").Replace("%%o", "").Replace("%%O", "");
    readonly struct Rec(List<(int k, string v)> g, int a, int b)
    {
        public string? S(int k) { for (int i = a; i < b; i++) if (g[i].k == k) return g[i].v; return null; }
        public double D(int k, double def = 0) => S(k) is { } s ? Num(s) : def;
        public bool Has(int k) => S(k) != null;
        public IEnumerable<string> All(int k) { for (int i = a; i < b; i++) if (g[i].k == k) yield return g[i].v; }
        public IEnumerable<(int, string)> Raw() { for (int i = a; i < b; i++) yield return g[i]; }
    }
}
