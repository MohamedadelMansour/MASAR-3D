using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using CSMath;
using C = ACadSharp.Entities;
using CLayer = ACadSharp.Tables.Layer;
namespace Masar.Core;

/// <summary>Reads AutoCAD DWG (R14 to 2018 format) through the ACadSharp library. Model space and layouts; blocks, dimensions and tables are broken into plain objects.</summary>
public sealed class DwgFile
{
    readonly CadDocument doc; readonly (List<CogoPoint> Points, bool Texts)? cogo; DwgFile(CadDocument d, (List<CogoPoint>, bool)? c) { doc = d; cogo = c; }
    /// <summary>False when Civil 3D points were read but their names and descriptions could not be.</summary>
    public bool CogoTexts => cogo?.Texts ?? true;
    /// <summary>Length unit written in the file, and its size in metres (null = not stated or not a usual one). Often left at the template's value.</summary>
    public string Unit => doc.Header.InsUnits.ToString();
    public double? Metres => doc.Header.InsUnits switch { UnitsType.Meters => 1, UnitsType.Centimeters => .01, UnitsType.Millimeters => .001, UnitsType.Feet => .3048, UnitsType.Inches => .0254, UnitsType.USSurveyFeet => 1200.0 / 3937, _ => null };

    public static DwgFile Open(byte[] data)
    {
        if (data.Length < 6 || data[0] != 'A' || data[1] != 'C') throw new InvalidDataException("This is not a DWG file.");
        try { using var s = new MemoryStream(data); using var rd = new DwgReader(s, null); rd.Configuration.KeepUnknownEntities = true; var d = rd.Read(); return new(d, Cogo.Read(rd, d)); }
        catch (Exception e) when (e is not OutOfMemoryException) { throw new InvalidDataException($"The DWG could not be read (format {System.Text.Encoding.ASCII.GetString(data, 0, 6)}): {e.Message} Try saving it as DWG 2018 or DXF.", e); }
    }

    /// <summary>Where a block's content goes: plan transform, level = K z + D, and what ByBlock and layer 0 mean inside it.</summary>
    readonly record struct Ctx(Xf M, double K, double D, string? Layer, string? Color, int Depth, bool Dim) { /// <summary>Largest error of flattened curves, in the units they are drawn into.</summary>
        public double Tol { get; init; } = .0005; }
    const int Limit = 3_000_000;

    /// <summary>Everything drawable, with lengths multiplied by scale.</summary>
    public DxfReader.Result Read(double scale = 1)
    {
        var r = new DxfReader.Result(new(), new(), new(), new());
        foreach (var l in doc.Layers) r.Layers.Add(new(l.Name, Hex(l.Color) ?? "#FFFFFF", l.IsOn && !((ACadSharp.Tables.LayerFlags)l.Flags).HasFlag(ACadSharp.Tables.LayerFlags.Frozen)));
        var known = r.Layers.Select(l => l.Name).ToHashSet(); Walk(doc.ModelSpace.Entities, new(new(scale, 0, 0, scale, 0, 0), scale, 0, null, null, 0, false), r);
        if (cogo is { } c) { r.Skipped.Remove(Cogo.Entity); r.Cogo.AddRange(c.Points.Select(q => q with { E = q.E * scale, N = q.N * scale, Z = q.Z * scale })); }
        Paper(r, scale); foreach (var n in r.Entities.Select(e => e.Layer).Concat(r.Sheets.SelectMany(l => l.Notes).Flat().Select(e => e.Layer)).Concat(r.Cogo.Select(q => q.Layer)).Concat(r.Points.Select(p => p.Layer)).Distinct()) if (known.Add(n)) r.Layers.Add(new(n)); return r;
    }

    /// <summary>The layouts as sheets in millimetres: what is drawn on them becomes notes, their viewports become windows. Layers that are off or do not plot are left out.</summary>
    void Paper(DxfReader.Result r, double metres)
    {
        foreach (var l in doc.Layouts.Where(l => l.IsPaperSpace && l.AssociatedBlock != null).OrderBy(l => l.TabOrder))
        {
            var all = l.AssociatedBlock.Entities.ToList(); var first = all.OfType<C.Viewport>().FirstOrDefault(v => v.RepresentsPaper); var views = all.OfType<C.Viewport>().Where(v => !ReferenceEquals(v, first)).ToList(); var draw = all.Where(e => e is not C.Viewport && Plots(e.Layer)).ToList(); if (draw.Count + views.Count == 0) continue;
            double mm = l.PaperUnits == ACadSharp.Objects.PlotPaperUnits.Inches ? 25.4 : 1, w = l.PaperWidth, h = l.PaperHeight; bool side = l.PaperRotation is ACadSharp.Objects.PlotRotation.Degrees90 or ACadSharp.Objects.PlotRotation.Degrees270; if (side) (w, h) = (h, w); bool fit = l.ScaledFit == ACadSharp.Objects.ScaledType.ScaledToFit; double f = l.NumeratorScale > 0 && l.DenominatorScale > 0 && !fit ? mm * l.NumeratorScale / l.DenominatorScale : mm;
            Box Ink(double k) { var t = new DxfReader.Result(new(), new(), new(), new()); Walk(draw, new(new(k, 0, 0, k, 0, 0), 0, 0, null, null, 0, false) { Tol = .02 }, t); var b = Box.Empty; foreach (var q in t.Entities.Select(e => e.Bounds()).Where(b => !b.IsEmpty())) b = b.Add(q); foreach (var v in views) b = b.Add(new Pt((v.Center.X - v.Width / 2) * k, (v.Center.Y - v.Height / 2) * k)).Add(new Pt((v.Center.X + v.Width / 2) * k, (v.Center.Y + v.Height / 2) * k)); return b; }
            Pt by; double lw = (l.MaxLimits.X - l.MinLimits.X) * f, lh = (l.MaxLimits.Y - l.MinLimits.Y) * f;
            if (!(w > 1 && h > 1)) { var b = Ink(f); if (b.IsEmpty()) continue; b = b.Grow(5); (w, h) = (b.X1 - b.X0, b.Y1 - b.Y0); by = new(-b.X0, -b.Y0); r.Notes.Add($"Layout {l.Name} names no paper; its sheet is as large as what is drawn on it."); }
            else
            {
                var g = l.UnprintableMargin; var (ml, mb, mr, mt) = l.PaperRotation switch { ACadSharp.Objects.PlotRotation.Degrees90 => (g.Bottom, g.Right, g.Top, g.Left), ACadSharp.Objects.PlotRotation.Degrees180 => (g.Right, g.Top, g.Left, g.Bottom), ACadSharp.Objects.PlotRotation.Degrees270 => (g.Top, g.Left, g.Bottom, g.Right), _ => (g.Left, g.Bottom, g.Right, g.Top) };
                Box? area = l.PlotType switch { ACadSharp.Objects.PlotType.Window => new(Math.Min(l.WindowLowerLeftX, l.WindowUpperLeftX), Math.Min(l.WindowLowerLeftY, l.WindowUpperLeftY), Math.Max(l.WindowLowerLeftX, l.WindowUpperLeftX), Math.Max(l.WindowLowerLeftY, l.WindowUpperLeftY)), ACadSharp.Objects.PlotType.DrawingExtents => Ink(1), _ => null };
                if (area is { } a && a.X1 - a.X0 > 1e-9 && a.Y1 - a.Y0 > 1e-9) { double pw = w - ml - mr, ph = h - mb - mt, aw = a.X1 - a.X0, ah = a.Y1 - a.Y0; if (fit) f = Math.Min(pw / aw, ph / ah); bool mid = l.Flags.HasFlag(ACadSharp.Objects.PlotFlags.PlotCentered); by = new Pt(ml + (mid ? (pw - aw * f) / 2 : l.PlotOriginX), mb + (mid ? (ph - ah * f) / 2 : l.PlotOriginY)) - new Pt(a.X0, a.Y0) * f; }
                else if (Math.Abs(lw - w) < .01 * w && Math.Abs(lh - h) < .01 * h) by = new(-l.MinLimits.X * f, -l.MinLimits.Y * f); // the limits of a layout are the edges of its paper
                else by = new(ml + l.PlotOriginX, mb + l.PlotOriginY);
            }
            var notes = new List<Entity>(); var x = new Ctx(new(f, 0, 0, f, by.X, by.Y), 0, 0, null, null, 0, false) { Tol = .02 }; DxfReader.Result Part(IEnumerable<C.Entity> e) { var t = new DxfReader.Result(new(), new(), new(), r.Skipped); t.Pictures.AddRange(r.Pictures); Walk(e, x, t); foreach (var q in t.Pictures.Skip(r.Pictures.Count).ToList()) r.Pictures.Add(q); r.Notes.AddRange(t.Notes); return t; }
            foreach (var e in draw) { var t = Part(new[] { e }); var made = t.Entities.Where(q => Plots(q.Layer)).Concat(t.Points.Select(q => (Entity)new PointEnt(new(q.P.X, q.P.Y)) { Layer = q.Layer })).ToList(); if (e is C.Insert && made.Count > 1) notes.Add(new GroupEnt(made.ToArray())); else notes.AddRange(made); }
            var win = new List<SheetView>(); foreach (var v in views)
            {
                if (v.Status.HasFlag(C.ViewportStatusFlags.ViewportOff) || !(v.Width > 0 && v.Height > 0 && v.ViewHeight > 0)) continue; var d = v.ViewDirection; if (!(d.Z > 0) || Math.Abs(d.X) + Math.Abs(d.Y) > 1e-6 * Math.Abs(d.Z)) { r.Notes.Add($"Layout {l.Name}: a viewport that does not look from above is left out."); continue; }
                double W = v.Width * f, H = v.Height * f; var c = new Pt(v.Center.X, v.Center.Y) * f + by; double cs = Math.Cos(v.TwistAngle), sn = Math.Sin(v.TwistAngle); var q = new Pt(v.ViewCenter.X, v.ViewCenter.Y); var at = (new Pt(v.ViewTarget.X, v.ViewTarget.Y) + new Pt(q.X * cs + q.Y * sn, q.Y * cs - q.X * sn)) * metres;
                var view = new SheetView(c.X - W / 2, c.Y - H / 2, W, H, at, v.ViewHeight * metres * 1000 / H) { Twist = v.TwistAngle, Frozen = v.FrozenLayers.Select(y => y.Name).Distinct().ToArray(), Border = v.Boundary == null && Plots(v.Layer), Locked = v.Status.HasFlag(C.ViewportStatusFlags.ViewportZoomLocking) };
                if (v.Boundary is { } edge && Part(new[] { edge }).Entities.FirstOrDefault() is { } ring) { var p = ring.Path(.1).ToList(); if (p.Count > 1 && p[0].Dist(p[^1]) < 1e-6) p.RemoveAt(p.Count - 1); if (p.Count > 2 && p.Count < 5000) { var b = Box.Of(p); view = view with { Center = view.ToWorld(new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2)), X = b.X0, Y = b.Y0, W = b.X1 - b.X0, H = b.Y1 - b.Y0, Clip = p.Select(z => new Pt((z.X - b.X0) / (b.X1 - b.X0), (z.Y - b.Y0) / (b.Y1 - b.Y0))).ToArray() }; } }
                win.Add(view);
            }
            if (notes.Count + win.Count > 0) r.Sheets.Add(new Layout(l.Name, w, h, win.ToArray(), notes.ToArray(), new TitleBlock { On = false }) { Margin = 0 });
        }
    }
    bool Plots(CLayer? y) => y == null || y.PlotFlag && y.IsOn && !((ACadSharp.Tables.LayerFlags)y.Flags).HasFlag(ACadSharp.Tables.LayerFlags.Frozen); bool Plots(string n) => !doc.Layers.TryGetValue(n, out var y) || Plots(y);

    static string? Hex(Color c) => c.IsByLayer || c.IsByBlock ? null : !c.IsTrueColor && c.Index == 7 ? "#FFFFFF" : $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    static Xf Mul(Xf a, Xf b) => new(a.A * b.A + a.C * b.B, a.B * b.A + a.D * b.B, a.A * b.C + a.C * b.D, a.B * b.C + a.D * b.D, a.A * b.E + a.C * b.F + a.E, a.B * b.E + a.D * b.F + a.F);
    static readonly System.Text.RegularExpressions.Regex Lead = new(@"^(\{|\\[ACcFfHQTWp][^;]*;|\\[LlOoKk])+"), Code = new(@"\\([FfHQW])([^;]*);");
    static double Good(double w) => w is > .01 and < 100 ? w : 1;
    /// <summary>Font of a text style: its file, with the big font after a comma, or the TrueType family kept in the extended data.</summary>
    static string? Font(TextStyle? s)
    {
        if (s == null) return null; static string Name(string? f) => System.IO.Path.GetFileName((f ?? "").Trim().Replace('\\', '/'));
        var (f, b) = (Name(s.Filename), Name(s.BigFontFilename)); if (f == "") { var own = s.ExtendedData.Where(k => k.Key.Name.Equals("ACAD", StringComparison.OrdinalIgnoreCase)).SelectMany(k => k.Value.Records).ToList(); var fam = own.OfType<ACadSharp.XData.ExtendedDataString>().FirstOrDefault()?.Value; int fl = own.OfType<ACadSharp.XData.ExtendedDataInteger32>().FirstOrDefault()?.Value ?? 0; if (string.IsNullOrWhiteSpace(fam)) return b == "" ? null : "txt.shx," + b; return "*" + fam + (s.TrueType.HasFlag(FontFlags.Bold) || (fl & 0x2000000) != 0 ? "|b" : "") + (s.TrueType.HasFlag(FontFlags.Italic) || (fl & 0x1000000) != 0 ? "|i" : ""); }
        if (!f.Contains('.')) f += ".shx"; return b == "" ? f : f + "," + (b.Contains('.') ? b : b + ".shx");
    }
    static Pt P(XYZ p) => new(p.X, p.Y);
    static double Len(XYZ v) => Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
    /// <summary>Cubic spline through fit points (stored tangents are derivatives in the same parameter), as AutoCAD draws a spline that is stored by its fit points only.</summary>
    static IEnumerable<XYZ> Through(IReadOnlyList<XYZ> pts, XYZ t0, XYZ t1, bool closed, C.KnotParametrization kp)
    {
        var p = pts.Where((q, i) => i == 0 || Len(q - pts[i - 1]) > 1e-12).ToList(); if (closed && p.Count > 2 && Len(p[0] - p[^1]) > 1e-12) p.Add(p[0]); int n = p.Count - 1; if (n < 1) return p; if (n > 20000) return p;
        var h = Enumerable.Range(0, n).Select(i => Len(p[i + 1] - p[i])).Select(l => kp == C.KnotParametrization.Uniform ? 1 : kp == C.KnotParametrization.SquareRoot ? Math.Sqrt(l) : l).ToArray(); double[] a = new double[n + 1], b = new double[n + 1], c = new double[n + 1]; var d = new XYZ[n + 1]; // unknowns: derivatives at the points
        void End(int i, XYZ t, bool first) { var k = first ? 0 : n - 1; if (Len(t) > 1e-9) { b[i] = 1; d[i] = t; } else { b[i] = 2; if (first) c[i] = 1; else a[i] = 1; d[i] = (p[k + 1] - p[k]) * (3 / h[k]); } }
        End(0, t0, true); End(n, t1, false); for (int i = 1; i < n; i++) { a[i] = h[i]; b[i] = 2 * (h[i - 1] + h[i]); c[i] = h[i - 1]; d[i] = (p[i] - p[i - 1]) * (3 * h[i] / h[i - 1]) + (p[i + 1] - p[i]) * (3 * h[i - 1] / h[i]); }
        for (int i = 1; i <= n; i++) { var w = a[i] / b[i - 1]; b[i] -= w * c[i - 1]; d[i] = d[i] - d[i - 1] * w; } d[n] = d[n] * (1 / b[n]); for (int i = n - 1; i >= 0; i--) d[i] = (d[i] - d[i + 1] * c[i]) * (1 / b[i]);
        int m = Math.Clamp(480 / n, 16, 96); var r = new List<XYZ> { p[0] }; for (int i = 0; i < n; i++) for (int j = 1; j <= m; j++) { double u = (double)j / m, u2 = u * u, u3 = u2 * u; r.Add(p[i] * (2 * u3 - 3 * u2 + 1) + d[i] * ((u3 - 2 * u2 + u) * h[i]) + p[i + 1] * (3 * u2 - 2 * u3) + d[i + 1] * ((u3 - u2) * h[i])); } return r;
    }
    static void Skip(DxfReader.Result r, string what) => r.Skipped[what] = r.Skipped.GetValueOrDefault(what) + 1;

    static void Walk(IEnumerable<C.Entity> list, Ctx x, DxfReader.Result r)
    {
        double k = x.M.Scale(); if (k < 1e-12) return; double tol = x.Tol / k; // drawing units inside the block
        bool even = Math.Abs(x.M.A * x.M.C + x.M.B * x.M.D) < 1e-9 * k * k && Math.Abs(Math.Sqrt(x.M.A * x.M.A + x.M.B * x.M.B) - k) < 1e-6 * k;
        foreach (var e in list)
        {
            if (e.IsInvisible || e is C.AttributeDefinition || x.Dim && e is C.Point) continue; if (r.Entities.Count > Limit) throw new InvalidDataException($"The drawing breaks into more than {Limit:N0} objects.");
            string layer = e.Layer?.Name ?? "0"; if (layer == "0" && x.Layer != null) layer = x.Layer; var color = e.Color.IsByBlock ? x.Color : Hex(e.Color);
            string? tag = x.Depth == 0 && e.ExtendedData.Any() && OwnData.Read(e) is { } own0 && own0[0] == "LABEL" ? own0[1] : null; double? Z(double z) => x.K * z + x.D is var v && v != 0 ? v : null;
            void Put(Entity? n)
            {
                if (n is null or CircleEnt { R: <= 0 } or ArcEnt { R: <= 0 }) return;
                if (!even && (n is CircleEnt || n is ArcEnt)) { var p = n.Path(tol); n = new PolyEnt(p.Select(q => Vtx.Of(q, Lev(n))).ToArray(), false) { Soft = Enumerable.Range(1, p.Count - 2).ToArray() }; } // becomes an ellipse
                r.Entities.Add(n = n.Apply(x.M) with { Layer = layer, Color = color }); if (tag != null) r.Tags[n] = tag;
            }
            static double? Lev(Entity n) => n is CircleEnt c ? c.C.Z : ((ArcEnt)n).C.Z;
            Vtx V(XYZ p) => new(p.X, p.Y, Z(p.Z)); void Path(IEnumerable<XYZ> p, bool closed, bool soft = false) { var v = p.Select(V).ToArray(); if (v.Length > 1) Put(new PolyEnt(v, closed) { Soft = soft && v.Length > 2 ? Enumerable.Range(1, v.Length - 2).ToArray() : null }); }
            // objects drawn on a plane seen from below have mirrored X; other tilted planes are not plan geometry
            bool Flat(XYZ n, out double fx) { fx = n.Z < 0 ? -1 : 1; if (Math.Abs(n.X) < 1e-6 && Math.Abs(n.Y) < 1e-6) return true; Skip(r, "tilted " + e.ObjectName); return false; }
            void Text(string s, XYZ at, double h, double a, double fx, TextStyle? st, double wf, double slant) { s = DxfReader.Un(s).Replace("\r", "").Replace("\n", " ").Trim(); if (s.Length > 0 && h > 0) Put(new TextEnt(new(fx * at.X, at.Y, Z(at.Z)), h, a, s) { Font = Font(st), Wf = Good(wf), Slant = slant }); }
            void Lines(string raw, XYZ at, double h, double a, int col, int row, double wrap, double space, TextStyle? st)
            {
                // formatting codes in front of the text hold for all of it; later changes inside the text are not kept
                var (font, wf, slant) = (Font(st), Good(st?.Width ?? 1), st?.ObliqueAngle ?? 0); foreach (System.Text.RegularExpressions.Match m in Lead.Matches(raw).Take(1)) foreach (System.Text.RegularExpressions.Match q in Code.Matches(m.Value))
                {
                    var v = q.Groups[2].Value; double N(string t) => double.TryParse(t, System.Globalization.NumberStyles.Float, Geo.Inv, out var d) ? d : 0;
                    switch (q.Groups[1].Value) { case "f": { var p = v.Split('|'); if (p[0].Length > 0) font = "*" + p[0] + (p.Contains("b1") ? "|b" : "") + (p.Contains("i1") ? "|i" : ""); break; } case "F": if (v.Length > 0) font = v.Split('|')[0]; break; case "W": wf = Good(N(v.TrimEnd('x'))); break; case "Q": slant = N(v) * Math.PI / 180; break; case "H": { var d = N(v.TrimEnd('x')); if (d > 0) h = v.EndsWith('x') ? h * d : d; break; } }
                }
                if (h <= 0) return; var ls = new List<string>(); double W(string t) => TextEnt.Wide(t, font) * wf * h;
                foreach (var s in DxfReader.Plain(raw).Split("\\P").Select(s => DxfReader.Un(s).Trim())) { var cur = ""; foreach (var w in s.Split(' ')) { if (cur != "" && wrap > 0 && W(cur + " " + w) > wrap * 1.02) { ls.Add(cur); cur = w; } else cur = cur == "" ? w : cur + " " + w; } ls.Add(cur); }
                double step = h * 5 / 3 * (space > 0 ? space : 1), high = h + step * (ls.Count - 1), y = row == 0 ? -h : row == 1 ? high / 2 - h : high - h; Pt u = Pt.Polar(a, 1), n = new(-u.Y, u.X);
                for (int i = 0; i < ls.Count; i++) if (ls[i] != "") { var p = P(at) + u * (-W(ls[i]) * col / 2) + n * (y - i * step); Put(new TextEnt(new(p.X, p.Y, Z(at.Z)), h, a, ls[i]) { Font = font, Wf = wf, Slant = slant }); }
            }
            double fx;
            switch (e)
            {
                case C.Line l: Put(new LineEnt(V(l.StartPoint), V(l.EndPoint))); break;
                case C.Point p: { var q = x.M.Do(P(p.Location)); var z = x.K * p.Location.Z + x.D; if (x.Depth == 0) { if (OwnData.Point(OwnData.Read(p)) is { } own) r.Own[r.Points.Count] = own; r.Points.Add((new(q.X, q.Y, z), layer)); } else Put(new PointEnt(V(p.Location))); break; }
                case C.Arc a when Flat(a.Normal, out fx): { double s = a.StartAngle, t = a.EndAngle; if (fx < 0) (s, t) = (Math.PI - t, Math.PI - s); var w = Geo.Norm(t - s); Put(new ArcEnt(new(fx * a.Center.X, a.Center.Y, Z(fx * a.Center.Z)), a.Radius, Geo.Norm(s), w < 1e-9 ? 2 * Math.PI : w)); break; }
                case C.Arc: break;
                case C.Circle c: if (Flat(c.Normal, out fx)) Put(new CircleEnt(new(fx * c.Center.X, c.Center.Y, Z(fx * c.Center.Z)), c.Radius)); break;
                case C.LwPolyline l: if (Flat(l.Normal, out fx)) Put(DxfReader.Poly(l.Vertices.Select(v => (v.Location.X, v.Location.Y, Z(fx * l.Elevation) ?? 0, v.Bulge)).ToList(), l.IsClosed, fx, tol)); break;
                case C.Polyline2D l: if (Flat(l.Normal, out fx)) Put(DxfReader.Poly(l.Vertices.Where(v => !v.Flags.HasFlag(C.VertexFlags.SplineFrameControlPoint)).Select(v => (v.Location.X, v.Location.Y, Z(fx * l.Elevation) ?? 0, v.Bulge)).ToList(), l.IsClosed, fx, tol)); break;
                case C.Polyline3D l: Path(l.Vertices.Where(v => !v.Flags.HasFlag(C.VertexFlags.SplineFrameControlPoint)).Select(v => v.Location), l.IsClosed); break;
                case C.Ellipse l:
                    {
                        if (!Flat(l.Normal, out fx)) break; XYZ m = l.MajorAxisEndPoint; double R = P(m).Len(), t0 = l.StartParameter, w = l.EndParameter - t0; if (R <= 0) break; if (w <= 1e-9) w += 2 * Math.PI; bool full = w > 2 * Math.PI - 1e-9;
                        int n = Math.Clamp((int)Math.Ceiling(w / Math.Min(Math.PI / 36, 2 * Math.Acos(Math.Max(.5, 1 - tol / R)))), 8, 720); XYZ At(int i) { double t = t0 + w * i / n, c = Math.Cos(t), s = Math.Sin(t) * l.RadiusRatio * fx; return new(l.Center.X + c * m.X - s * m.Y, l.Center.Y + c * m.Y + s * m.X, l.Center.Z); }
                        Path(Enumerable.Range(0, full ? n : n + 1).Select(At), full, true); break;
                    }
                case C.Spline s: if (s.TryPolygonalVertexes(Math.Clamp(Math.Max(s.ControlPoints.Count, s.FitPoints.Count) * 12, 48, 4000), out var sp)) Path(sp, false, true); else if (s.FitPoints.Count > 1) Path(Through(s.FitPoints, s.StartTangent, s.EndTangent, s.IsClosed, s.KnotParametrization), false, true); else Skip(r, "SPLINE"); break;
                case C.AttributeEntity: break; // drawn with their block
                case C.TextEntity t: if (Flat(t.Normal, out fx)) Text(t.Value ?? "", t.InsertPoint, t.Height, fx < 0 ? Math.PI - t.Rotation : t.Rotation, fx, t.Style, t.WidthFactor, t.ObliqueAngle); break;
                case C.MText t: { int at = (int)t.AttachmentPoint - 1; Lines(t.Value ?? "", t.InsertPoint, t.Height, Math.Atan2(t.AlignmentPoint.Y, t.AlignmentPoint.X), at % 3, at / 3, t.RectangleWidth, t.LineSpacing, t.Style); break; }
                case C.Leader l: Path(l.Vertices, false); break;
                case C.MultiLeader m when m.ContextData is { } d:
                    foreach (var root in d.LeaderRoots) foreach (var l in root.Lines) if (l.Points.Count > 0) Path(l.Points.Append(root.ConnectionPoint).Append(root.ConnectionPoint + root.Direction * root.LandingDistance), false);
                    if (d.HasTextContents && d.TextLabel != null) Lines(d.TextLabel, d.TextLocation, d.TextHeight, d.TextRotation, d.TextAttachmentPoint.ToString() switch { "Center" => 1, "Right" => 2, _ => 0 }, 0, d.BoundaryWidth, d.LineSpacingFactor, d.TextStyle);
                    if (d.HasContentsBlock) Skip(r, "MULTILEADER block"); break;
                case C.Solid s: if (Flat(s.Normal, out fx)) Fill(new() { new[] { s.FirstCorner, s.SecondCorner, s.FourthCorner, s.ThirdCorner }.Select(q => new Pt(fx * q.X, q.Y)).Distinct().ToArray() }, 0, 0, false); break;
                case C.Face3D f: Path(new[] { f.FirstCorner, f.SecondCorner, f.ThirdCorner, f.FourthCorner }.Distinct(), true); break;
                case C.Hatch h:
                    {
                        if (!Flat(h.Normal, out fx)) break; var loops = h.Paths.Select(p => p.GetPoints(48).Select(q => new Pt(fx * q.X, q.Y)).ToList()).Select(p => { for (int i = p.Count - 1; i > 0; i--) if (p[i].Dist(p[i - 1]) < 1e-9) p.RemoveAt(i); if (p.Count > 1 && p[0].Dist(p[^1]) < 1e-9) p.RemoveAt(p.Count - 1); return p.ToArray(); }).ToList();
                        if (h.IsSolid) { Fill(loops, 0, 0, false); break; } var ls = h.Pattern?.Lines; double Gap(int i) => Math.Abs(ls![i].Offset.Y * Math.Cos(ls[i].Angle) - ls[i].Offset.X * Math.Sin(ls[i].Angle));
                        bool cross = ls?.Count == 2 && Math.Abs(Math.Cos(ls[0].Angle - ls[1].Angle)) < 1e-6 && Math.Abs(Gap(0) - Gap(1)) < 1e-3 * Gap(0);
                        if ((ls?.Count == 1 || cross) && Gap(0) > 0) Fill(loops, Gap(0), fx < 0 ? Math.PI - ls![0].Angle : ls![0].Angle, cross); else Skip(r, "HATCH " + h.Pattern?.Name); break;
                    }
                case C.Dimension d: if (d.Block is { } db) Walk(db.Entities, x with { Layer = layer, Color = color, Depth = x.Depth + 1, Dim = true }, r); else Skip(r, "DIMENSION"); break;
                case C.Insert i:
                    {
                        if (!Flat(i.Normal, out fx) || i.Block is not { } b) break; if (b.BlockEntity.XRefPath is { Length: > 0 } xr && !b.Entities.Any()) { Skip(r, "XREF " + System.IO.Path.GetFileName(xr.Replace('\\', '/'))); break; }
                        if (x.Depth >= 32) { Skip(r, "INSERT nested too deep"); break; } var o = b.BlockEntity.BasePoint; var turn = Xf.Rotate(new(0, 0), i.Rotation); bool table = i is C.TableEntity;
                        for (int row = 0; row < Math.Max(1, (int)i.RowCount); row++) for (int col = 0; col < Math.Max(1, (int)i.ColumnCount); col++)
                        {
                            var at = P(i.InsertPoint) + turn.Do(new Pt(col * i.ColumnSpacing, row * i.RowSpacing)); var m = Mul(new(fx, 0, 0, 1, 0, 0), Mul(Xf.Move(at), Mul(turn, Mul(new(i.XScale, 0, 0, i.YScale, 0, 0), Xf.Move(P(o) * -1)))));
                            Walk(b.Entities, new(Mul(x.M, m), x.K * i.ZScale * fx, x.D + x.K * fx * (i.InsertPoint.Z - i.ZScale * o.Z), layer, color, x.Depth + 1, false) { Tol = x.Tol }, r); if (table) break;
                        }
                        foreach (var a in i.Attributes) if (!a.Flags.HasFlag(C.AttributeFlags.Hidden) && Flat(a.Normal, out var ax)) { layer = a.Layer?.Name is { } al && al != "0" ? al : layer; color = a.Color.IsByBlock ? color : Hex(a.Color); Text(a.Value ?? "", a.InsertPoint, a.Height, ax < 0 ? Math.PI - a.Rotation : a.Rotation, ax, a.Style, a.WidthFactor, a.ObliqueAngle); }
                        break;
                    }
                case C.RasterImage m when m.Definition is { } df:
                    {
                        int pw = (int)Math.Round(m.Size.X > 0 ? m.Size.X : df.Size.X), ph = (int)Math.Round(m.Size.Y > 0 ? m.Size.Y : df.Size.Y); if (pw < 1 || ph < 1 || string.IsNullOrWhiteSpace(df.FileName)) { Skip(r, "IMAGE without a file"); break; }
                        var pic = r.Pictures.FirstOrDefault(q => q.Source == df.FileName); if (pic == null) { var bn = df.FileName.Replace('\\', '/').Split('/')[^1]; var un = bn; for (int i = 2; r.Pictures.Any(q => q.Name.Equals(un, StringComparison.OrdinalIgnoreCase)); i++) un = $"{i} {bn}"; r.Pictures.Add(pic = new(un, pw, ph) { Source = df.FileName }); }
                        var clip = Array.Empty<Pt>(); if (m.ClippingState && m.ClipBoundaryVertices.Count > 1) { var c = m.ClipBoundaryVertices.Select(q => new Pt((q.X + .5) / pw, 1 - (q.Y + .5) / ph)).ToList(); if (c.Count == 2) c = new() { c[0], new(c[1].X, c[0].Y), c[1], new(c[0].X, c[1].Y) }; if (c[0].Dist(c[^1]) < 1e-9) c.RemoveAt(c.Count - 1); var cb = Box.Of(c); if (c.Count > 2 && (c.Count > 4 || cb.X0 > .001 || cb.Y0 > .001 || cb.X1 < .999 || cb.Y1 < .999)) { if (m.ClipMode == C.ClipMode.Inside) r.Notes.Add($"The picture {pic.Name} has a hole cut into it; it is shown whole."); else clip = c.ToArray(); } }
                        Put(new ImageEnt(pic.Name, V(m.InsertPoint), P(m.UVector) * pw, P(m.VVector) * ph) { Fade = Math.Min((double)m.Fade, 90), Clip = clip }); break;
                    }
                case C.UnknownEntity u: Skip(r, u.DxfClass?.DxfName ?? "UNKNOWN"); break;
                case C.ProxyEntity u: Skip(r, u.DxfClass?.DxfName ?? "PROXY"); break;
                default: Skip(r, e.ObjectName); break;
            }
            void Fill(List<Pt[]> loops, double gap, double angle, bool cross) { loops.RemoveAll(l => l.Length < 3); if (loops.Count > 0) Put(new HatchEnt(loops.ToArray(), gap, angle, cross)); }
        }
    }
}
