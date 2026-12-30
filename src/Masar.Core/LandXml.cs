using System.Globalization;
using System.Xml;
using System.Xml.Linq;
namespace Masar.Core;

/// <summary>LandXML 1.2, metric. Coordinates are written northing first, as the schema requires.</summary>
public static class LandXml
{
    static readonly XNamespace X = "http://www.landxml.org/schema/LandXML-1.2";
    static string F(double v) => v.ToString("0.000000", Geo.Inv);
    static string P(Pt p) => $"{F(p.Y)} {F(p.X)}";

    public static string Write(Project pr, Surface? eg, IEnumerable<(string Name, Pt3[] V, int[] T)> design)
    {
        var root = new XElement(X + "LandXML", new XAttribute("version", "1.2"), new XAttribute("date", DateTime.Now.ToString("yyyy-MM-dd", Geo.Inv)), new XAttribute("time", DateTime.Now.ToString("HH:mm:ss", Geo.Inv)),
            new XElement(X + "Units", new XElement(X + "Metric", new XAttribute("areaUnit", "squareMeter"), new XAttribute("linearUnit", "meter"), new XAttribute("volumeUnit", "cubicMeter"), new XAttribute("temperatureUnit", "celsius"), new XAttribute("pressureUnit", "milliBars"), new XAttribute("angularUnit", "decimal degrees"), new XAttribute("directionUnit", "decimal degrees"), new XAttribute("diameterUnit", "millimeter"))),
            new XElement(X + "Application", new XAttribute("name", "Masar"), new XAttribute("version", "1.0")));
        if (pr.Points.Count > 0) root.Add(new XElement(X + "CgPoints", pr.Points.Select(p => new XElement(X + "CgPoint", new XAttribute("name", p.Id), p.Desc == "" ? null : new XAttribute("code", p.Desc), p.NoZ ? P(p.P()) : $"{P(p.P())} {F(p.Z)}"))));
        var lots = pr.Entities.OfType<ParcelEnt>().OrderBy(p => p.Number).ToList(); if (lots.Count > 0) root.Add(new XElement(X + "Parcels", lots.Select(p => new XElement(X + "Parcel", new XAttribute("name", p.Title()), new XAttribute("oID", p.Number), p.Note == "" ? null : new XAttribute("desc", p.Note), new XAttribute("area", F(p.Area())), new XElement(X + "Center", P(p.LabelAt?.P() ?? Parcels.Inner(p.Sides()))),
            new XElement(X + "CoordGeom", p.Sides().Select(s => s.Bulge == 0 ? new XElement(X + "Line", new XAttribute("length", F(s.Len())), new XElement(X + "Start", P(s.A)), new XElement(X + "End", P(s.B))) : new XElement(X + "Curve", new XAttribute("rot", s.Bulge > 0 ? "ccw" : "cw"), new XAttribute("crvType", "arc"), new XAttribute("radius", F(s.Radius())), new XAttribute("length", F(s.Len())), new XElement(X + "Start", P(s.A)), new XElement(X + "Center", P(s.Center())), new XElement(X + "End", P(s.B)))))))));
        var surf = new List<(string, Pt3[], int[])>(); if (eg != null) surf.Add(("EG", eg.V, eg.T)); surf.AddRange(design.Where(d => d.T.Length > 0));
        if (surf.Count > 0) root.Add(new XElement(X + "Surfaces", surf.Select(s => new XElement(X + "Surface", new XAttribute("name", s.Item1), new XElement(X + "Definition", new XAttribute("surfType", "TIN"),
            new XElement(X + "Pnts", s.Item2.Select((p, i) => new XElement(X + "P", new XAttribute("id", i + 1), $"{P(p.P())} {F(p.Z)}"))),
            new XElement(X + "Faces", s.Item3.Chunk(3).Select(t => new XElement(X + "F", $"{t[0] + 1} {t[1] + 1} {t[2] + 1}"))))))));
        if (pr.Roads.Count > 0) root.Add(new XElement(X + "Alignments", pr.Roads.Select(Align)));
        if (pr.Networks.Count > 0) root.Add(new XElement(X + "PipeNetworks", new XAttribute("name", "Pipe networks"), pr.Networks.Select(Pipes)));
        var w = new Utf8Writer(); new XDocument(new XDeclaration("1.0", "UTF-8", null), root).Save(w); return w.ToString();
    }
    static XElement Pipes(PipeNetwork n) => new(X + "PipeNetwork", new XAttribute("name", n.Name), new XAttribute("pipeNetType", "storm"),
        new XElement(X + "Structs", n.S.Select(s => new XElement(X + "Struct", new XAttribute("name", s.Name), new XAttribute("desc", s.Kind.ToString()), new XAttribute("elevRim", F(s.Rim)), new XAttribute("elevSump", F(Drainage.Bottom(n, s))), new XElement(X + "Center", P(s.P())),
            s.Kind == StructKind.Junction ? new XElement(X + "Connection") : new XElement(X + "CircStruct", new XAttribute("diameter", F(s.D * 1000))),
            n.P.Where(p => p.To == s.Name).Select(p => Inv(p.Z1, "in", p)), n.P.Where(p => p.From == s.Name).Select(p => Inv(p.Z0, "out", p))))),
        new XElement(X + "Pipes", n.P.Select(p => { double L = Drainage.Len(n, p); return new XElement(X + "Pipe", new XAttribute("name", p.Name), new XAttribute("refStart", p.From), new XAttribute("refEnd", p.To), new XAttribute("length", F(L)), new XAttribute("slope", F((p.Z0 - p.Z1) / L * 100)), new XElement(X + "CircPipe", new XAttribute("diameter", F(p.D * 1000)), new XAttribute("thickness", F(p.Wall * 1000)), new XAttribute("mannings", F(p.N)), string.IsNullOrEmpty(p.Material) ? null : new XAttribute("material", p.Material))); })));
    static XElement Inv(double z, string dir, NetPipe p) => new(X + "Invert", new XAttribute("elev", F(z)), new XAttribute("flowDir", dir), new XAttribute("refPipe", p.Name));
    /// <summary>Pipe networks with round pipes; other shapes are named in the notes.</summary>
    public static (List<PipeNetwork> Networks, List<string> Notes) ReadPipes(string text)
    {
        var r = new List<PipeNetwork>(); var notes = new List<string>(); var root = Root(text); var u = (string?)root.Elements().FirstOrDefault(e => e.Name.LocalName == "Units")?.Elements().FirstOrDefault()?.Attribute("diameterUnit") ?? "millimeter"; double k = u switch { "millimeter" => .001, "centimeter" => .01, "meter" => 1, "kilometer" => 1000, _ => throw new InvalidDataException($"The diameters are in {u}; that unit is not supported.") };
        static XElement? El(XElement e, params string[] n) => e.Elements().FirstOrDefault(x => n.Contains(x.Name.LocalName)); static string S(XElement e, string a) => (string?)e.Attribute(a) ?? ""; static double? V(XElement? e, string a) => double.TryParse((string?)e?.Attribute(a), NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : null;
        foreach (var e in root.Descendants().Where(e => e.Name.LocalName == "PipeNetwork").ToList())
        {
            var name = S(e, "name") is { Length: > 0 } t ? t : $"Network {r.Count + 1}"; var s = new List<NetStruct>(); var p = new List<NetPipe>(); var inv = new Dictionary<(string, string, string), double>(); foreach (var x in e.Descendants().Where(x => x.Name.LocalName == "Struct"))
            {
                var id = S(x, "name"); var c = (El(x, "Center")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); if (id == "" || c.Length < 2 || !double.TryParse(c[0], NumberStyles.Float, Geo.Inv, out var y) || !double.TryParse(c[1], NumberStyles.Float, Geo.Inv, out var ex)) { notes.Add($"{name}: a structure without a name or a place was left out."); continue; } if (s.Any(q => q.Name == id)) { notes.Add($"{name}: there is more than one structure \"{id}\"; the first is kept."); continue; }
                foreach (var i in x.Elements().Where(q => q.Name.LocalName == "Invert")) if (V(i, "elev") is { } z) inv[(id, S(i, "refPipe"), S(i, "flowDir"))] = z; var kind = Enum.TryParse<StructKind>(S(x, "desc"), out var kd) && Enum.IsDefined(kd) ? kd : El(x, "InletStruct") != null ? StructKind.Inlet : El(x, "OutletStruct") != null ? StructKind.Outfall : El(x, "Connection") != null ? StructKind.Junction : StructKind.Manhole;
                double low = x.Elements().Where(q => q.Name.LocalName == "Invert").Select(q => V(q, "elev")).OfType<double>().DefaultIfEmpty(double.NaN).Min(); s.Add(new(id, kind, ex, y, V(x, "elevRim") ?? (double.IsNaN(low) ? 0 : low + 1)) { Auto = false, D = V(El(x, "CircStruct"), "diameter") is { } d && d > 0 ? d * k : 1.2, Sump = V(x, "elevSump") is { } b && b < low ? low - b : 0 }); if (V(x, "elevRim") == null) notes.Add($"{name}: {id} has no rim level.");
            }
            foreach (var x in e.Descendants().Where(x => x.Name.LocalName == "Pipe"))
            {
                string id = S(x, "name"), a = S(x, "refStart"), b = S(x, "refEnd"); var c = El(x, "CircPipe"); string? why = id == "" || p.Any(q => q.Name == id) ? "its name is missing or used twice" : !s.Any(q => q.Name == a) || !s.Any(q => q.Name == b) || a == b ? "its structures are not in the file" : c == null || V(c, "diameter") is not > 0 ? "only round pipes are read" : null; if (why != null) { notes.Add($"{name}: pipe {(id == "" ? "?" : id)} was left out, {why}."); continue; }
                double? At(string n, string dir) => inv.TryGetValue((n, id, dir), out var z) || inv.TryGetValue((n, id, "both"), out z) || inv.TryGetValue((n, id, ""), out z) ? z : null; double? z0 = At(a, "out") ?? At(a, "in"), z1 = At(b, "in") ?? At(b, "out"); NetStruct sa = s.First(q => q.Name == a), sb = s.First(q => q.Name == b); double L = sa.P().Dist(sb.P()); if (L < 1e-6) { notes.Add($"{name}: pipe {id} was left out, it has no length."); continue; } double fall = (V(x, "slope") ?? 0) / 100 * L; if (z0 == null && z1 == null) { notes.Add($"{name}: pipe {id} was left out, it has no invert levels."); continue; } if (z0 == null || z1 == null) notes.Add($"{name}: {id} has an invert at one end only; the other comes from its slope.");
                p.Add(new(id, a, b, V(c, "diameter")!.Value * k, z0 ?? z1!.Value + fall, z1 ?? z0!.Value - fall) { Wall = V(c, "thickness") is { } w && w >= 0 ? w * k : .05, N = V(c, "mannings") is { } m && m > 0 ? m : .013, Material = (string?)c!.Attribute("material") ?? "" });
            }
            if (s.Count == 0) { notes.Add($"{name} has no structures and was not imported."); continue; } var n = new PipeNetwork(name, s.ToArray(), p.ToArray()); if (Drainage.Error(n) is { } bad) { notes.Add($"{name} was not imported: {bad}"); continue; } if (p.Any(q => q.Z1 > q.Z0 + 1e-6)) notes.Add($"{name}: some pipes rise in their own direction (PIPEFLIP turns them)."); r.Add(n);
        }
        return (r, notes);
    }
    sealed class Utf8Writer : StringWriter { public Utf8Writer() : base(Geo.Inv) { } public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8; }

    static XElement Align(Road r)
    {
        var a = Alignment.Of(r); XElement E(string n, Pt p) => new(X + n, P(p));
        var geom = new XElement(X + "CoordGeom", a.Elems.Select(e =>
        {
            Pt s = e.At(0), t = e.At(e.L); double k = e.K0 != 0 ? e.K0 : e.K1; var len = new XAttribute("length", F(e.L)); var rot = new XAttribute("rot", k > 0 ? "ccw" : "cw");
            if (e.Kind == ElemKind.Line) return new XElement(X + "Line", len, E("Start", s), E("End", t));
            if (e.Kind == ElemKind.Arc) return new XElement(X + "Curve", rot, new XAttribute("crvType", "arc"), new XAttribute("radius", F(1 / Math.Abs(k))), len, E("Start", s), E("Center", s + Pt.Polar(e.H0 + Math.PI / 2, 1 / k)), E("End", t));
            string R(double c) => c == 0 ? "INF" : F(1 / Math.Abs(c));
            var pi = Geo.Intersect(s, s + Pt.Polar(e.H0), t, t + Pt.Polar(e.Heading(e.L)), false) ?? s;
            return new XElement(X + "Spiral", len, new XAttribute("radiusStart", R(e.K0)), new XAttribute("radiusEnd", R(e.K1)), rot, new XAttribute("spiType", "clothoid"), E("Start", s), E("PI", pi), E("End", t));
        }));
        var al = new XElement(X + "Alignment", new XAttribute("name", r.Name), new XAttribute("length", F(a.End - a.Start)), new XAttribute("staStart", F(a.Start)), geom, r.Equations.Length == 0 ? null : a.Equations.Select((e, i) => new XElement(X + "StaEquation", new XAttribute("staInternal", F(e.S)), new XAttribute("staBack", F(e.S + (i == 0 ? 0 : a.Equations[i - 1].Ahead - a.Equations[i - 1].S))), new XAttribute("staAhead", F(e.Ahead)))));
        var all = r.Others.Prepend(new(r.ProfileName ?? r.Name + " design", r.Pvis)).Where(p => p.Pvis.Length > 1).ToList();
        if (all.Count > 0) al.Add(new XElement(X + "Profile", all.Select(p => { var v = p.Pvis.OrderBy(q => q.S).ToArray(); return new XElement(X + "ProfAlign", new XAttribute("name", p.Name), v.Select((q, i) => q.L > 0 && i > 0 && i < v.Length - 1
            ? new XElement(X + "ParaCurve", new XAttribute("length", F(q.L)), $"{F(q.S)} {F(q.Z)}") : new XElement(X + "PVI", $"{F(q.S)} {F(q.Z)}"))); })));
        return al;
    }

    /// <summary>Parcels with their lines and arcs.</summary>
    public static (List<ParcelEnt> Parcels, List<string> Notes) ReadParcels(string text)
    {
        var r = new List<ParcelEnt>(); var notes = new List<string>(); double[] N(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : throw new InvalidDataException($"'{t}' is not a number in the LandXML file.")).ToArray(); int no = 0;
        foreach (var e in Root(text).Descendants().Where(e => e.Name.LocalName == "Parcel"))
        {
            var name = (string?)e.Attribute("name") ?? ""; var g = e.Elements().Where(x => x.Name.LocalName == "CoordGeom").ToList(); if (g.Count == 0) continue; no++; try
            {
                var s = new List<Side>(); foreach (var c in g.SelectMany(x => x.Elements()))
                {
                    Pt Q(string n) { var v = N(c.Elements().FirstOrDefault(x => x.Name.LocalName == n)?.Value ?? ""); return v.Length > 1 ? new(v[1], v[0]) : throw new InvalidDataException($"a side has no {n} coordinates"); }
                    switch (c.Name.LocalName)
                    {
                        case "Line": s.Add(new(Q("Start"), Q("End"), 0)); break;
                        case "Curve": { Pt a = Q("Start"), b = Q("End"), o = Q("Center"); bool cw = (string?)c.Attribute("rot") == "cw"; double w = Geo.Norm((cw ? -1 : 1) * ((b - o).Angle() - (a - o).Angle())); s.Add(new(a, b, Math.Tan(w / 4) * (cw ? -1 : 1))); break; }
                        case "IrregularLine": { var v = N(c.Elements().FirstOrDefault(x => x.Name.LocalName is "PntList2D" or "PntList3D") is { } l ? l.Value : ""); int k = c.Elements().Any(x => x.Name.LocalName == "PntList3D") ? 3 : 2; var p = Enumerable.Range(0, v.Length / k).Select(i => new Pt(v[i * k + 1], v[i * k])).Prepend(Q("Start")).Append(Q("End")).ToList(); for (int i = 0; i + 1 < p.Count; i++) if (p[i].Dist(p[i + 1]) > 1e-6) s.Add(new(p[i], p[i + 1], 0)); break; }
                        case "Spiral": throw new InvalidDataException("it has a spiral");
                    }
                }
                s.RemoveAll(x => x.A.Dist(x.B) < 1e-6); if (s.Count < 2) throw new InvalidDataException("it has no outline"); for (int i = 0; i < s.Count; i++) if (s[i].B.Dist(s[(i + 1) % s.Count].A) > .01) throw new InvalidDataException("its sides do not join");
                var made = ParcelEnt.Of(s); if (made.Area() < 1e-6) throw new InvalidDataException("it has no area"); var digits = new string(name.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray()); r.Add(made with { Number = int.TryParse(digits, out var k2) ? k2 : no, Name = name, Note = (string?)e.Attribute("desc") ?? "" });
                if ((string?)e.Attribute("area") is { } wr && double.TryParse(wr, NumberStyles.Float, Geo.Inv, out var A) && Math.Abs(A - made.Area()) > .01 + 1e-6 * A) notes.Add(FormattableString.Invariant($"{name}: the file says {A:0.000} m2 but its sides enclose {made.Area():0.000}."));
            }
            catch (Exception x) when (x is InvalidDataException or FormatException) { notes.Add($"Parcel {name} was not imported: {x.Message}"); }
        }
        return (r, notes);
    }

    /// <summary>Alignments with their design profiles; what cannot be kept exactly is said in the notes.</summary>
    public static (List<Road> Roads, List<string> Notes) ReadRoads(string text)
    {
        var root = Root(text); var roads = new List<Road>(); var notes = new List<string>(); IEnumerable<XElement> K(XElement e, string n) => e.Elements().Where(x => x.Name.LocalName == n); double[] N(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : throw new InvalidDataException($"'{t}' is not a number in the LandXML file.")).ToArray();
        double? D(XElement e, string n) => (string?)e.Attribute(n) is { } s && double.TryParse(s, NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : null; Pt P(XElement e, string n) { var v = N(K(e, n).FirstOrDefault()?.Value ?? ""); return v.Length > 1 ? new(v[1], v[0]) : throw new InvalidDataException($"a {e.Name.LocalName} has no {n} coordinates"); }
        foreach (var a in root.Descendants().Where(e => e.Name.LocalName == "Alignment"))
        {
            var name = (string?)a.Attribute("name") ?? $"Alignment {roads.Count + 1}"; try
            {
                var g = new List<Elem>(); foreach (var e in K(a, "CoordGeom").SelectMany(x => x.Elements()))
                {
                    var kind = e.Name.LocalName; if (kind is not ("Line" or "Curve" or "Spiral" or "IrregularLine")) continue; if (kind == "IrregularLine") throw new InvalidDataException("it has irregular lines"); Pt s = P(e, "Start"), t = P(e, "End"); var chord = s.Dist(t); if (chord < 1e-9) continue; double sg = (string?)e.Attribute("rot") == "cw" ? -1 : 1;
                    if (kind == "Line") g.Add(new(ElemKind.Line, 0, chord, s, (t - s).Angle(), 0, 0));
                    else if (kind == "Curve")
                    {
                        var c = P(e, "Center"); double r = D(e, "radius") ?? s.Dist(c), w = Geo.Norm(sg * ((t - c).Angle() - (s - c).Angle())); if (!(r > 0)) throw new InvalidDataException("a curve has no radius"); g.Add(new(ElemKind.Arc, 0, r * w, s, (s - c).Angle() + sg * Math.PI / 2, sg / r, sg / r));
                    }
                    else
                    {
                        if ((string?)e.Attribute("spiType") is { } y && !y.Equals("clothoid", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"its spirals are of type {y}; only clothoids are supported"); double C(string n) => (string?)e.Attribute(n) is { } v && !v.StartsWith("INF", StringComparison.OrdinalIgnoreCase) && D(e, n) is { } r && r != 0 ? sg / Math.Abs(r) : 0; double l = D(e, "length") ?? throw new InvalidDataException("a spiral has no length"), k0 = C("radiusStart"), k1 = C("radiusEnd");
                        // the start heading follows from the chord, whatever is written for the spiral's PI
                        var z = new Elem(ElemKind.Spiral, 0, l, new(0, 0), 0, k0, k1).At(l); g.Add(new(ElemKind.Spiral, 0, l, s, (t - s).Angle() - z.Angle(), k0, k1));
                    }
                }
                if (g.Count == 0) throw new InvalidDataException("it has no geometry"); var (pis, said) = Route.FromElems(g); notes.AddRange(said.Select(x => $"{name}: {x}")); double st = D(a, "staStart") ?? 0; var eq = new List<StaEq>(); foreach (var e in K(a, "StaEquation"))
                {
                    double? ah = D(e, "staAhead"), bk = D(e, "staBack"), at = D(e, "staInternal") ?? (bk is { } b1 ? eq.Count == 0 ? b1 : eq[^1].S + b1 - eq[^1].Ahead : null); if ((string?)e.Attribute("staIncrement") == "decreasing" || ah == null || at == null) { notes.Add($"{name}: a station equation was left out ({((string?)e.Attribute("staIncrement") == "decreasing" ? "stations that decrease are not supported" : "it is incomplete")})."); continue; } eq.Add(new(at.Value, ah.Value));
                }
                eq = eq.OrderBy(e => e.S).ToList(); if (StationsWrong() is { } no) { notes.Add($"{name}: the station equations were left out. {no}"); eq.Clear(); } string? StationsWrong() => eq.Count == 0 ? null : Alignment.Wrong(eq.ToArray(), st, new Alignment(pis, st).End);
                if (K(a, "Superelevation").Any()) notes.Add($"{name}: superelevation was left out."); var pr = new List<NamedProfile>(); foreach (var p in K(a, "Profile").SelectMany(x => K(x, "ProfAlign")))
                {
                    var v = new List<Pvi>(); foreach (var e in p.Elements())
                    {
                        var q = N(e.Value); if (q.Length < 2) continue; var n = e.Name.LocalName; double l = D(e, "length") ?? 0; if (n == "UnsymParaCurve") { l = 2 * Math.Min(D(e, "lengthIn") ?? 0, D(e, "lengthOut") ?? 0); notes.Add($"{name}: the unequal vertical curve at {Geo.Sta(q[0])} became an equal one of {l.ToString("0.##", Geo.Inv)} m."); } else if (n == "CircCurve") notes.Add($"{name}: the circular vertical curve at {Geo.Sta(q[0])} became a parabola."); else if (n is not ("PVI" or "ParaCurve")) continue; v.Add(new(q[0], q[1], Math.Max(0, l)));
                    }
                    if (v.Count > 1) pr.Add(new((string?)p.Attribute("name") ?? $"Profile {pr.Count + 1}", v.OrderBy(q => q.S).ToArray()));
                }
                roads.Add(new Road(name, pis) { Start = st, Equations = eq.ToArray(), Pvis = pr.Count > 0 ? pr[0].Pvis : Array.Empty<Pvi>(), ProfileName = pr.Count > 0 ? pr[0].Name : null, Others = pr.Skip(1).ToArray() });
            }
            catch (Exception e) when (e is InvalidDataException or FormatException) { notes.Add($"{name} was not imported: {e.Message}"); }
        }
        return (roads, notes);
    }
    static XElement Root(string text)
    {
        using var rd = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); var root = XDocument.Load(rd).Root!; if (root.Name.LocalName != "LandXML") throw new InvalidDataException("This is not a LandXML file.");
        if (root.Elements().FirstOrDefault(e => e.Name.LocalName == "Units")?.Elements().FirstOrDefault()?.Name.LocalName == "Imperial") throw new InvalidDataException("The LandXML file uses imperial units; only metric files are supported."); return root;
    }

    public static (List<SurveyPoint> Points, MeshData? Surface, string? Name) Read(string text)
    {
        var root = Root(text);
        IEnumerable<XElement> D(XElement e, string n) => e.Descendants().Where(x => x.Name.LocalName == n);
        double[] N(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(t => double.TryParse(t, NumberStyles.Float, Geo.Inv, out var v) && double.IsFinite(v) ? v : throw new InvalidDataException($"'{t}' is not a number in the LandXML file.")).ToArray();
        var pts = new List<SurveyPoint>();
        foreach (var c in D(root, "CgPoint")) { if (c.Value.Trim().Length == 0) continue; var n = N(c.Value); if (n.Length >= 2) pts.Add(new((string?)c.Attribute("name") ?? (pts.Count + 1).ToString(), n[0], n[1], n.Length > 2 ? n[2] : 0, (string?)c.Attribute("code") ?? (string?)c.Attribute("desc") ?? "") { NoZ = n.Length == 2 }); }
        var s = D(root, "Surface").FirstOrDefault(x => D(x, "F").Any()); if (s == null) return (pts, null, null);
        var v = new List<Pt3>(); var id = new Dictionary<string, int>();
        foreach (var p in D(s, "P")) { var n = N(p.Value); if (n.Length < 3) continue; id[(string?)p.Attribute("id") ?? (v.Count + 1).ToString()] = v.Count; v.Add(new(n[1], n[0], n[2])); }
        var f = new List<int>();
        foreach (var t in D(s, "F"))
        {
            if ((string?)t.Attribute("i") == "1") continue; // invisible face
            var k = t.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); if (k.Length < 3) continue;
            for (int j = 0; j < 3; j++) f.Add(id.TryGetValue(k[j], out var i) ? i : throw new InvalidDataException($"Surface face refers to missing point {k[j]}."));
        }
        // keep only referenced vertices so unused points do not distort extents
        var map = new Dictionary<int, int>(); var vv = new List<Pt3>();
        for (int i = 0; i < f.Count; i++) { if (!map.TryGetValue(f[i], out var m)) { map[f[i]] = m = vv.Count; vv.Add(v[f[i]]); } f[i] = m; }
        return f.Count == 0 ? (pts, null, null) : (pts, new(vv.ToArray(), f.ToArray()), (string?)s.Attribute("name"));
    }
}
