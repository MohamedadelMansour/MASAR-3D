using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using CSMath;
using C = ACadSharp.Entities;
using CLayer = ACadSharp.Tables.Layer;
namespace Masar.Core;

/// <summary>What the exports draw into: a DXF text or a DWG file.</summary>
public interface IPlanWriter
{
    void Layer(string name, string hex);
    void Line(string layer, Pt3 a, Pt3 b);
    void Poly(string layer, IEnumerable<Pt3> v, bool closed, bool is3d);
    void Text(string layer, Pt p, double h, double ang, string t);
    void Point(string layer, Pt3 p);
    void Face(string layer, Pt3 p, Pt3 q, Pt3 r);
    /// <summary>A survey point; formats that can, keep its number and description with it.</summary>
    void Survey(string layer, SurveyPoint q) => Point(layer, q.P3());
    /// <summary>What is drawn next is the label of this point; null ends it.</summary>
    void LabelOf(string? id) { }
    void Add(Entity e);
}

/// <summary>Writes AutoCAD DWG, 2013 format (AutoCAD 2013 and later), units metres.</summary>
public sealed class DwgSave : IPlanWriter
{
    readonly CadDocument doc = new(ACadVersion.AC1027); readonly Dictionary<string, CLayer> layers = new(); readonly Dictionary<string, TextStyle> styles = new(); Box ext = Box.Empty;
    /// <summary>Objects written so far.</summary>
    public int Count { get; private set; } int vertices;

    /// <summary>The whole plan as DWG bytes, read back once to be sure the file is complete before anything on disk is replaced.</summary>
    public static byte[] Plan(Project p, Surface? s, IEnumerable<(Road R, Corridor? C)> roads, bool faces, Func<SheetChart, List<Entity>>? charts = null, IEnumerable<(string Layer, IReadOnlyList<Pt3> V)>? more = null, Func<Picture, string>? file = null, double cross = 0)
    {
        var (d, count, corners, sheets) = Written(p, s, roads, faces, charts, more, file, cross);
        try { using var m = new MemoryStream(d); var back = DwgReader.Read(m); int n = 0, m3 = 0; void Tally(IEnumerable<C.Entity> l) { foreach (var e in l) if (e is C.Polyline3D q) m3 += q.Vertices.Count; } foreach (var e in back.ModelSpace.Entities) n++; foreach (var b in back.BlockRecords) Tally(b.Entities); if (n != count) throw new InvalidDataException($"{count} objects were written but {n} came back"); if (m3 != corners) throw new InvalidDataException($"{corners} corners of 3D lines were written but {m3} came back"); foreach (var (name, k) in sheets) if (back.Layouts.FirstOrDefault(l => l.Name == name)?.AssociatedBlock?.Entities.Count() != k) throw new InvalidDataException($"the layout \"{name}\" did not come back complete"); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new InvalidDataException("The DWG did not pass its own check, so nothing was saved: " + e.Message, e); }
        return d;
    }

    /// <summary>On its own, so that the drawing in memory is gone before the file is read back: with long roads each of the two takes gigabytes.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static (byte[] D, int Count, int Corners, List<(string Name, int Count)> Sheets) Written(Project p, Surface? s, IEnumerable<(Road R, Corridor? C)> roads, bool faces, Func<SheetChart, List<Entity>>? charts, IEnumerable<(string Layer, IReadOnlyList<Pt3> V)>? more, Func<Picture, string>? file, double cross)
    {
        var w = new DwgSave { all = p, file = file ?? (q => q.Source ?? Pictures.FileName(q)) }; foreach (var l in p.Layers) { var y = w.Of(l.Name); y.Color = Ink(l.Color); y.IsOn = l.Visible; if (l.Locked) y.Flags |= ACadSharp.Tables.LayerFlags.Locked; }
        Export.Plan(w, p, s, roads, faces, more, cross); if (charts != null && p.Layouts.Count > 0) w.Paper(p, charts); return (w.Finish(), w.Count, w.vertices, w.sheets);
    }

    static readonly string[] Aci = { "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF", "#FFFFFF" };
    static Color Ink(string hex)
    {
        int i = Array.FindIndex(Aci, a => a.Equals(hex, StringComparison.OrdinalIgnoreCase)); if (i >= 0) return new((short)(i + 1)); // white is colour 7, which prints black
        return hex.Length == 7 && int.TryParse(hex[1..], System.Globalization.NumberStyles.HexNumber, null, out var v) ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v) : new(7);
    }
    CLayer Of(string name)
    {
        if (layers.TryGetValue(name, out var l)) return l; var n = string.Concat(name.Select(c => c < ' ' || "<>/\\\":;?*|,=`".Contains(c) ? '_' : c)).Trim(); if (n == "") n = "_"; if (n.Length > 250) n = n[..250];
        var u = n; for (int i = 2; layers.Values.Any(x => x.Name.Equals(u, StringComparison.OrdinalIgnoreCase)); i++) u = $"{n}_{i}";
        if (!doc.Layers.TryGetValue(u, out l)) { doc.Layers.Add(l = new CLayer(u)); if (planned.TryGetValue(name, out var hex)) l.Color = Ink(hex); } return layers[name] = l;
    }
    TextStyle Style(string? font)
    {
        var f = font ?? "arial.ttf"; if (styles.TryGetValue(f, out var s)) return s; string name;
        if (f[0] == '*')
        {
            // a style knows only normal and bold; medium is written as normal and heavy as bold
            var q = FontSpec.Of(f); name = q.Name == "" ? "Arial" : q.Name[1..]; int flags = (q.Italic ? 0x1000000 : 0) | (q.Bold ? 0x2000000 : 0) | 34; s = New(name + (q.Bold ? " Bold" : "") + (q.Italic ? " Italic" : "")); s.Filename = "";
            if (!doc.AppIds.TryGetValue("ACAD", out var app)) doc.AppIds.Add(app = new AppId("ACAD")); s.ExtendedData.Add(app, new ACadSharp.XData.ExtendedDataRecord[] { new ACadSharp.XData.ExtendedDataString(name), new ACadSharp.XData.ExtendedDataInteger32(flags) });
        }
        else { var p = FontSpec.Of(f).Name.Split(','); s = New(System.IO.Path.GetFileNameWithoutExtension(p[0])); s.Filename = p[0]; if (p.Length > 1) s.BigFontFilename = p[1]; }
        TextStyle New(string n) { n = string.Concat(n.Select(c => char.IsLetterOrDigit(c) || " _-".Contains(c) ? c : '_')); if (n == "") n = "FONT"; var u = n; for (int i = 2; doc.TextStyles.Contains(u); i++) u = $"{n}_{i}"; var t = new TextStyle(u); doc.TextStyles.Add(t); return t; }
        return styles[f] = s;
    }
    string? ink; string[]? mark; AppId App(string name) { if (!doc.AppIds.TryGetValue(name, out var a)) doc.AppIds.Add(a = new AppId(name)); return a; }
    public void Survey(string layer, SurveyPoint q) { mark = OwnData.Of(q); Point(layer, q.P3()); mark = null; }
    public void LabelOf(string? id) => mark = id == null ? null : new[] { "LABEL", id };
    void Put(string layer, C.Entity e) { e.Layer = Of(layer); if (ink != null) e.Color = Ink(ink); if (mark != null) e.ExtendedData.Add(App(OwnData.App), mark.Select(s => (ACadSharp.XData.ExtendedDataRecord)new ACadSharp.XData.ExtendedDataString(s)).ToArray()); (into ?? doc.ModelSpace).Entities.Add(e); if (into == null) Count++; }
    /// <summary>The block being written; null = the drawing itself.</summary>
    BlockRecord? into; readonly Dictionary<string, BlockRecord> blocks = new(StringComparer.OrdinalIgnoreCase);
    XYZ V(double x, double y, double z = 0) { if (into == null) ext = ext.Add(new Pt(x, y)); return new(x, y, z); }
    XYZ V(Pt3 p) => V(p.X, p.Y, p.Z);

    readonly Dictionary<string, string> planned = new();
    /// <summary>Layers of the exports themselves are made only when something is drawn on them.</summary>
    public void Layer(string name, string hex) => planned[name] = hex;
    public void Line(string layer, Pt3 a, Pt3 b) => Put(layer, new C.Line { StartPoint = V(a), EndPoint = V(b) });
    public void Point(string layer, Pt3 p) => Put(layer, new C.Point { Location = V(p) });
    public void Face(string layer, Pt3 p, Pt3 q, Pt3 r) => Put(layer, new C.Face3D { FirstCorner = V(p), SecondCorner = V(q), ThirdCorner = V(r), FourthCorner = V(r) });
    public void Text(string layer, Pt p, double h, double ang, string t) => Text(layer, new TextEnt(Vtx.Of(p), h, ang, t));
    /// <summary>The letters of an .shx font are lines, so their weight is that of the line.</summary>
    static LineWeightType Thick(FontSpec q) => !q.Shx ? LineWeightType.ByLayer : q.Weight switch { 1 => LineWeightType.W25, 2 => LineWeightType.W40, 3 => LineWeightType.W53, _ => LineWeightType.ByLayer };
    void Text(string layer, TextEnt t)
    {
        if (t.Text.Length == 0 || t.H <= 0) return; var q = FontSpec.Of(t.Font); var at = V(t.P.X, t.P.Y, t.P.Z ?? 0);
        Put(layer, new C.TextEntity { LineWeight = Thick(q), InsertPoint = at, AlignmentPoint = at, Height = t.H, Rotation = t.Angle, WidthFactor = t.Wf, ObliqueAngle = t.Slant + (q.Italic && !q.Family ? FontSpec.Lean : 0), Style = Style(t.Font), Value = t.Text.Replace("\r", "").Replace('\n', ' ').Replace("°", "%%d").Replace("±", "%%p").Replace("Ø", "%%c") });
    }
    public void Poly(string layer, IEnumerable<Pt3> v, bool closed, bool is3d) => Poly(layer, v.ToList(), null, closed);
    void Poly(string layer, List<Pt3> v, int[]? soft, bool closed)
    {
        if (v.Count < 2) return;
        if (v.Any(p => Math.Abs(p.Z - v[0].Z) > 1e-9)) 
        {
            // the library copies the layer for every vertex it is given, so the vertices get the layer themselves here
            var y = Of(layer); var q = new C.Polyline3D { MatchVerticesEntityProperties = false }; foreach (var p in v) q.Vertices.Add(new C.Vertex3D(V(p)) { Layer = y }); q.IsClosed = closed; vertices += v.Count; Put(layer, q); return;
        }
        var l = new C.LwPolyline { Elevation = v[0].Z, IsClosed = closed }; foreach (var (p, b) in Arcs(v, soft, closed)) { V(p); l.Vertices.Add(new C.LwPolyline.Vertex(p.X, p.Y) { Bulge = b }); } Put(layer, l);
    }
    /// <summary>Turns runs of in-between vertices that lie on one circle back into arc segments.</summary>
    internal static IEnumerable<(Pt3 P, double Bulge)> Arcs(List<Pt3> v, int[]? soft, bool closed)
    {
        var s = soft?.ToHashSet() ?? new(); int n = v.Count;
        for (int i = 0; i < n; )
        {
            int j = i + 1; while (j < n && s.Contains(j)) j++; double b = 0;
            if (j - i > 1 && (j < n || closed))
            {
                Pt a = v[i].P(), m = v[(i + j) / 2].P(), c = v[j % n].P(); double cross = (m.X - a.X) * (c.Y - a.Y) - (m.Y - a.Y) * (c.X - a.X), chord = a.Dist(c);
                if (chord > 1e-9 && Math.Abs(cross) > 1e-12)
                {
                    double A = (m - a).Dot(m - a), B = (c - a).Dot(c - a); var o = a + new Pt((c.Y - a.Y) * A - (m.Y - a.Y) * B, (m.X - a.X) * B - (c.X - a.X) * A) * (1 / (2 * cross)); double r = o.Dist(a), w = Geo.Norm((c - o).Angle() - (a - o).Angle()); if (cross < 0) w -= 2 * Math.PI;
                    if (Enumerable.Range(i, j - i).All(k => Math.Abs(v[k].P().Dist(o) - r) < 1e-5 + 1e-7 * r)) b = Math.Tan(w / 4);
                }
            }
            if (b != 0) { yield return (v[i], b); i = j; } else for (; i < j; i++) yield return (v[i], 0);
        }
    }
    Project? all; Func<Picture, string> file = q => q.Name; readonly Dictionary<string, ACadSharp.Objects.ImageDefinition> images = new(StringComparer.OrdinalIgnoreCase);
    void Image(ImageEnt i)
    {
        if (all?.Picture(i.Picture) is not { } q) { Poly(i.Layer, i.Ring().Select(p => new Pt3(p.X, p.Y, 0)).ToList(), null, true); return; }
        if (!images.TryGetValue(q.Name, out var d)) images[q.Name] = d = new() { Name = $"MASAR_{images.Count + 1}", FileName = file(q), Size = new(q.W, q.H), DefaultSize = new(1, 1), IsLoaded = true };
        foreach (var p in i.Ring()) if (into == null) V(p.X, p.Y); bool cut = i.Clip.Length > 2; var o = new C.RasterImage(d) { InsertPoint = V(i.P.X, i.P.Y, i.P.Z ?? 0), UVector = new(i.U.X / q.W, i.U.Y / q.W, 0), VVector = new(i.V.X / q.H, i.V.Y / q.H, 0), Size = new(q.W, q.H), Fade = (byte)Math.Clamp(i.Fade, 0, 100), Brightness = 50, Contrast = 50, ShowImage = true, ClippingState = cut };
        o.ClipBoundaryVertices.Clear(); XY Px(Pt f) => new(f.X * q.W - .5, (1 - f.Y) * q.H - .5); if (cut) { foreach (var f in i.Clip.Append(i.Clip[0])) o.ClipBoundaryVertices.Add(Px(f)); } else { o.ClipBoundaryVertices.Add(new(-.5, -.5)); o.ClipBoundaryVertices.Add(new(q.W - .5, q.H - .5)); } Put(i.Layer, o);
    }
    public void Add(Entity e)
    {
        ink = e.Color;
        switch (e)
        {
            case LineEnt l: Line(l.Layer, new(l.A.X, l.A.Y, l.A.Z ?? 0), new(l.B.X, l.B.Y, l.B.Z ?? 0)); break;
            case PolyEnt p: Poly(p.Layer, p.V.Select(v => new Pt3(v.X, v.Y, v.Z ?? 0)).ToList(), p.Soft, p.Closed); break;
            case CircleEnt c: { V(c.C.X - c.R, c.C.Y - c.R); V(c.C.X + c.R, c.C.Y + c.R); Put(c.Layer, new C.Circle { Center = V(c.C.X, c.C.Y, c.C.Z ?? 0), Radius = c.R }); break; }
            case ArcEnt a: Put(a.Layer, new C.Arc { Center = V(a.C.X, a.C.Y, a.C.Z ?? 0), Radius = a.R, StartAngle = Geo.Norm(a.Start), EndAngle = Geo.Norm(a.Start + a.Sweep) }); break;
            case TextEnt t: Text(t.Layer, t); break;
            case ImageEnt i: Image(i); break;
            case InsertEnt i:
                {
                    if (!blocks.TryGetValue(i.Block, out var b))
                    {
                        var n = string.Concat(i.Block.Select(c => c < ' ' || "<>/\\\":;?*|,=`".Contains(c) ? '_' : c)); var u = n; for (int k = 2; doc.BlockRecords.Contains(u); k++) u = $"{n}_{k}"; blocks[i.Block] = b = new BlockRecord(u); doc.BlockRecords.Add(b);
                        var (was, col) = (into, ink); into = b; foreach (var x in i.Items) Add(x); (into, ink) = (was, col);
                    }
                    foreach (var q in i.Parts()) if (into == null && q.Bounds() is var z && !z.IsEmpty()) ext = ext.Add(z); Put(i.Layer, new C.Insert(b) { InsertPoint = V(i.P.X, i.P.Y, i.P.Z ?? 0), XScale = i.S, YScale = i.Flip ? -i.S : i.S, ZScale = i.S, Rotation = Geo.Norm(i.Angle) }); break;
                }
            case MTextEnt m:
                {
                    // the lines are written as they are broken here, so no other program breaks them differently
                    Put(m.Layer, new C.MText(string.Join("\\P", m.Lines().Select(l => l.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}").Replace("°", "%%d").Replace("±", "%%p").Replace("Ø", "%%c")))) { LineWeight = Thick(FontSpec.Of(m.Font)), InsertPoint = V(m.P.X, m.P.Y, m.P.Z ?? 0), Height = m.H, AlignmentPoint = new(Math.Cos(m.Angle), Math.Sin(m.Angle), 0), AttachmentPoint = C.AttachmentPointType.TopLeft, LineSpacingStyle = C.LineSpacingStyleType.AtLeast, Style = Style(m.Font) }); break;
                }
            case SplineEnt s:
                {
                    var z = s.Beziers(); if (z.Count == 0) break; var c = new C.Spline { Degree = 3 }; c.ControlPoints.Add(V(z[0][0].X, z[0][0].Y)); double t = 0; for (int k = 0; k < 4; k++) c.Knots.Add(0);
                    foreach (var q in z) { foreach (var x in q.Skip(1)) c.ControlPoints.Add(V(x.X, x.Y)); t += q[0].Dist(q[3]); for (int k = 0; k < 3; k++) c.Knots.Add(t); } c.Knots.Add(t); Put(s.Layer, c); break;
                }
            case Compound c: foreach (var x in c.Parts()) Add(x); break;
            case PointEnt p: Point(p.Layer, new(p.P.X, p.P.Y, p.P.Z ?? 0)); break;
            case HatchEnt h:
                {
                    var x = new C.Hatch { IsSolid = h.Gap <= 0, Style = C.HatchStyleType.Normal, PatternScale = 1, Normal = XYZ.AxisZ }; x.Pattern = h.Gap <= 0 ? C.HatchPattern.Solid : new C.HatchPattern("MASAR") { Description = "", Lines = (h.Cross ? new[] { h.Angle, h.Angle + Math.PI / 2 } : new[] { h.Angle }).Select(a => new C.HatchPattern.Line { Angle = a, BasePoint = new(0, 0), Offset = new(-Math.Sin(a) * h.Gap, Math.Cos(a) * h.Gap), DashLengths = new() }).ToList() };
                    x.PatternType = h.Gap <= 0 ? C.HatchPatternType.SolidFill : C.HatchPatternType.Custom;
                    foreach (var l in h.Loops) { var b = new C.Hatch.BoundaryPath { Flags = C.BoundaryPathFlags.External | C.BoundaryPathFlags.Polyline }; b.Edges.Add(new C.Hatch.BoundaryPath.Polyline(l.Select(p => V(p.X, p.Y)), true)); x.Paths.Add(b); }
                    x.SeedPoints.Add(new(h.Loops[0][0].X, h.Loops[0][0].Y)); Put(h.Layer, x); break;
                }
        }
        ink = null;
    }
    readonly List<(string Name, int Count)> sheets = new();
    static readonly (string N, double A, double B)[] Iso = { ("A4", 210, 297), ("A3", 297, 420), ("A2", 420, 594), ("A1", 594, 841), ("A0", 841, 1189) };
    /// <summary>The sheets as paper space layouts in millimetres, with real viewports.</summary>
    void Paper(Project p, Func<SheetChart, List<Entity>> charts)
    {
        foreach (var (n, c) in ProfileSheet.Layers.Concat(SectionSheet.Layers)) if (!planned.ContainsKey(n)) planned[n] = c; foreach (var n in new[] { "SHEET-FRAME", "SHEET-TEXT" }) planned[n] = "#FFFFFF"; var windows = Of("SHEET-VIEWPORT"); windows.PlotFlag = false; int tab = 1; var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Model" };
        var first = doc.Layouts.First(l => l.IsPaperSpace); // every drawing has one already; it becomes the first sheet
        foreach (var s in p.Layouts)
        {
            var n = string.Concat(s.Name.Select(c => c < ' ' || "<>/\\\":;?*|,=`".Contains(c) ? '_' : c)).Trim(); if (n == "") n = "Sheet"; if (n.Length > 240) n = n[..240]; var u = n; for (int i = 2; !used.Add(u); i++) u = $"{n}_{i}";
            var y = tab == 1 ? first : new ACadSharp.Objects.Layout(u, $"*Paper_Space{tab - 2}"); y.TabOrder = tab; if (tab == 1) { if (y.Name != u) y.Name = u; } else doc.Layouts.Add(y); tab++; bool land = s.W > s.H; double a = Math.Min(s.W, s.H), b = Math.Max(s.W, s.H); var iso = Iso.FirstOrDefault(q => Math.Abs(q.A - a) < .6 && Math.Abs(q.B - b) < .6);
            y.PaperUnits = ACadSharp.Objects.PlotPaperUnits.Millimeters; y.PaperWidth = land ? b : a; y.PaperHeight = land ? a : b; y.PaperRotation = ACadSharp.Objects.PlotRotation.NoRotation; y.PaperSize = iso.N == null ? "" : string.Create(Geo.Inv, $"ISO_full_bleed_{iso.N}_({y.PaperWidth:0.00}_x_{y.PaperHeight:0.00}_MM)"); y.SystemPrinterName = iso.N == null ? "none_device" : "DWG To PDF.pc3"; y.UnprintableMargin = new(0, 0, 0, 0); y.PlotType = ACadSharp.Objects.PlotType.LayoutInformation; y.NumeratorScale = y.DenominatorScale = y.StandardScale = 1; y.ScaledFit = ACadSharp.Objects.ScaledType._16; y.Flags = ACadSharp.Objects.PlotFlags.UseStandardScale | ACadSharp.Objects.PlotFlags.PlotPlotStyles | ACadSharp.Objects.PlotFlags.PrintLineweights | ACadSharp.Objects.PlotFlags.DrawViewportsFirst; y.PlotOriginX = y.PlotOriginY = 0; y.MinLimits = new(0, 0); y.MaxLimits = new(s.W, s.H); y.MinExtents = new(0, 0, 0); y.MaxExtents = new(s.W, s.H, 0);
            into = y.AssociatedBlock; y.UpdatePaperViewport(); if (into.Entities.OfType<C.Viewport>().FirstOrDefault() is { } paper) { paper.Center = new(s.W / 2, s.H / 2, 0); paper.Width = s.W * 1.1; paper.Height = s.H * 1.1; paper.ViewCenter = new(s.W / 2, s.H / 2); paper.ViewHeight = s.H * 1.1; }
            foreach (var e in Sheets.Frame(s, tab - 1, p.Layouts.Count, TextLooks.Of(p, TextLooks.Title))) Add(e with { Layer = "SHEET-FRAME" }); foreach (var e in SheetTools.Written(s, tab - 1, p.Layouts.Count)) if (p.Layers.All(y => y.Visible || y.Name != e.Layer || y.Name == "0")) Add(e.Layer == "0" ? e with { Layer = "SHEET-TEXT" } : e); foreach (var e in s.Charts.SelectMany(charts)) Add(e);
            foreach (var v in s.Views)
            {
                var w = new C.Viewport { Center = new(v.X + v.W / 2, v.Y + v.H / 2, 0), Width = v.W, Height = v.H, ViewDirection = XYZ.AxisZ, ViewTarget = new(v.Center.X, v.Center.Y, 0), ViewCenter = new(0, 0), ViewHeight = v.H * v.Scale / 1000, TwistAngle = v.Twist, LensLength = 50, Layer = windows, Status = C.ViewportStatusFlags.CurrentlyAlwaysEnabled | C.ViewportStatusFlags.FastZoom | (v.Locked ? C.ViewportStatusFlags.ViewportZoomLocking : 0) };
                foreach (var x in layers.Where(q => v.Frozen.Contains(q.Key) || !v.Points && q.Key.StartsWith("C-POINT") || !v.Contours && q.Key.StartsWith("C-CONTOUR") || !v.Tin && q.Key == "C-TIN" || v.Frozen.Contains("(roads)") && (q.Key.StartsWith("C-ALIGNMENT") || q.Key is "C-STATIONS" or "C-INTERSECTION" or "C-CORRIDOR" or "C-SAMPLE")).Select(q => q.Value).ToList()) w.FrozenLayers.Add(x); into.Entities.Add(w);
                if (v.Clip.Length > 2) { var edge = new C.LwPolyline(v.Outline().Select(q => new C.LwPolyline.Vertex(new CSMath.XY(q.X, q.Y)))) { IsClosed = true, Layer = windows }; into.Entities.Add(edge); w.Boundary = edge; w.Status |= C.ViewportStatusFlags.NonRectangularClipping; }
            }
            sheets.Add((u, into.Entities.Count())); into = null;
        }
    }
    public byte[] Finish()
    {
        if (ext.IsEmpty()) ext = new(0, 0, 100, 100); var h = doc.Header; h.InsUnits = UnitsType.Meters; h.MeasurementUnits = ACadSharp.Header.MeasurementUnits.Metric; h.LinearUnitPrecision = 3; h.LineTypeScale = 1;
        h.ModelSpaceExtMin = new(ext.X0, ext.Y0, 0); h.ModelSpaceExtMax = new(ext.X1, ext.Y1, 0);
        // open with the drawing in view, even at survey coordinates
        if (doc.VPorts.TryGetValue("*Active", out var v)) { v.Center = new((ext.X0 + ext.X1) / 2, (ext.Y0 + ext.Y1) / 2); v.AspectRatio = 1.8; v.ViewHeight = Math.Max(1e-3, Math.Max(ext.Y1 - ext.Y0, (ext.X1 - ext.X0) / 1.8) * 1.08); }
        // the library's table style fails AutoCAD's AUDIT; AutoCAD makes its own when there is none
        doc.RootDictionary?.Remove(ACadSharp.Objects.CadDictionary.AcadTableStyle); if (doc.RootDictionary != null && doc.RootDictionary.TryGetEntry(ACadSharp.Objects.CadDictionary.VariableDictionary, out ACadSharp.Objects.CadDictionary vars)) vars.Remove(ACadSharp.Objects.DictionaryVariable.CurrentTableStyle);
        using var s = new MemoryStream(); using (var w = new DwgWriter(s, doc)) { w.Configuration.CloseStream = false; w.Write(); } return s.ToArray();
    }
}

/// <summary>What Masar keeps with its own points and labels in a DWG, as extended data that AutoCAD leaves alone.</summary>
static class OwnData
{
    public const string App = "MASAR";
    public static string[] Of(SurveyPoint q) { var j = System.Text.Json.JsonSerializer.Serialize(q, Project.Compact); return Enumerable.Range(0, (j.Length + 199) / 200).Select(i => j.Substring(i * 200, Math.Min(200, j.Length - i * 200))).Prepend("POINT").ToArray(); }
    public static string[]? Read(ACadSharp.CadObject e) => e.ExtendedData.Where(k => k.Key.Name.Equals(App, StringComparison.OrdinalIgnoreCase)).Select(k => k.Value.Records.OfType<ACadSharp.XData.ExtendedDataString>().Select(s => s.Value).ToArray()).FirstOrDefault(s => s.Length > 1);
    public static SurveyPoint? Point(string[]? s) { if (s?[0] != "POINT") return null; try { var q = System.Text.Json.JsonSerializer.Deserialize<SurveyPoint>(string.Concat(s.Skip(1)), Project.Compact); return string.IsNullOrEmpty(q.Id) ? null : q with { Desc = q.Desc ?? "" }; } catch (System.Text.Json.JsonException) { return null; } }
}
