using Masar.Core;
namespace Masar.App;

/// <summary>Brings the files of other programs into a project and describes objects in words; shared by the Windows program and the one for phones.</summary>
public static class Reading
{
    /// <summary>The size that the drawing has for each unit, and which line fits what the file says.</summary>
    public static ((string Text, double K)[] Lines, int Said) Sizes(DwgFile file, DxfReader.Result r)
    {
        var b = Box.Of(r.Entities.Take(200000).Select(e => e.Bounds()).Where(x => !x.IsEmpty()).SelectMany(x => new Pt[] { new(x.X0, x.Y0), new(x.X1, x.Y1) }).Concat(r.Points.Select(q => new Pt(q.P.X, q.P.Y))).Concat(r.Cogo.Select(q => new Pt(q.E, q.N)))); double w = b.X1 - b.X0, h = b.Y1 - b.Y0;
        var u = new (string N, double K)[] { ("Metres", 1), ("Centimetres", .01), ("Millimetres", .001), ("Feet", .3048), ("Inches", .0254) }; int said = Array.FindIndex(u, x => x.K == file.Metres); if (said < 0 && file.Metres is { } own) { u = u.Append((N: "US survey feet", K: own)).ToArray(); said = u.Length - 1; } // US survey feet differ from feet by 0.4 m at northing 190,000 if (said < 0 || Math.Max(w, h) * u[said].K < 5) said = 0;
        return (u.Select(x => ($"{x.N}: {Ui.N(w * x.K, 2)} x {Ui.N(h * x.K, 2)} m", x.K)).ToArray(), said);
    }
    /// <summary>Adds what was read from a DWG or DXF. Returns how many objects and plain points came, whether those are survey points, and how many points got new numbers.</summary>
    public static (int Draw, int Plain, bool HasZ, int Renumbered) Into(Doc doc, DxfReader.Result r, IEnumerable<Picture> pics, string src)
    {
        var rest = r.Points.Where((_, i) => !r.Own.ContainsKey(i)).ToList(); var draw = r.Drawing().ToList(); bool hasZ = rest.Any(q => q.P.Z != 0); int renumbered = 0;
        doc.Edit("Import " + src, p =>
        {
            foreach (var l in r.Layers) if (p.Layers.All(x => x.Name != l.Name)) p.Layers.Add(l); var to = Pictures.Merge(p, pics); p.Entities.AddRange(draw.Select(to));
            foreach (var l in r.Sheets) { var n = l.Name; for (int i = 2; p.Layouts.Any(q => q.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); i++) n = $"{l.Name} ({i})"; p.Layouts.Add(l with { Name = n, Notes = l.Notes.Select(to).ToArray() }); }
            renumbered = r.AddCogo(p) + r.AddOwn(p); if (hasZ) { long id = long.Parse(NextId(p)); p.Points.AddRange(rest.Select(q => new SurveyPoint((id++).ToString(), q.P.Y, q.P.X, q.P.Z, src) { On = q.Layer == "0" ? null : q.Layer })); } else p.Entities.AddRange(rest.Select(q => new PointEnt(new(q.P.X, q.P.Y)) { Layer = q.Layer }));
        });
        return (draw.Count, rest.Count, hasZ, renumbered);
    }
    /// <summary>The first free point number after all others.</summary>
    public static string NextId(Project p) => (p.Points.Select(q => long.TryParse(q.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString();
    public const string ParcelLayer = "C-PARCEL", ParcelColor = "#E8B878";
    /// <summary>Adds points, surface, alignments, parcels and pipes from LandXML.</summary>
    public static (List<SurveyPoint> Pts, MeshData? M, string? Name, List<Road> Roads, List<ParcelEnt> Lots, List<PipeNetwork> Nets, List<string> Notes) Xml(Doc doc, string text, double lotMm)
    {
        var (pts, m, n) = LandXml.Read(text); var (roads, notes) = LandXml.ReadRoads(text); var (lots, lotNotes) = LandXml.ReadParcels(text); notes.AddRange(lotNotes); var (nets, netNotes) = LandXml.ReadPipes(text); notes.AddRange(netNotes);
        if (pts.Count + roads.Count + lots.Count + nets.Count == 0 && m == null) throw new InvalidDataException("The file has no points, TIN surface or alignment that can be read." + (notes.Count > 0 ? " " + string.Join(" ", notes) : ""));
        string Free(string q) { var u = q; for (int i = 2; doc.P.Roads.Any(r => r.Name.Equals(u, StringComparison.OrdinalIgnoreCase)); i++) u = $"{q} {i}"; return u; }
        roads = roads.Select((r, i) => r with { Name = roads.Take(i).Any(q => q.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) ? Free($"{r.Name} ({i + 1})") : Free(r.Name) }).ToList();
        doc.Edit("Import LandXML", p =>
        {
            foreach (var q in nets) { var nm = q.Name; for (int i = 2; p.Networks.Any(x => x.Name.Equals(nm, StringComparison.OrdinalIgnoreCase)); i++) nm = $"{q.Name} {i}"; p.Networks.Add(q with { Name = nm }); } p.Points.AddRange(pts); p.Roads.AddRange(roads);
            if (lots.Count > 0) { SiteTools.Layer(p, ParcelLayer, ParcelColor); double h = p.Mm(lotMm); p.Entities.AddRange(lots.Select(x => x with { Layer = ParcelLayer, H = h, Paper = lotMm })); } if (m != null) { p.Imported = m; p.SurfaceOn = true; p.Edits.Clear(); }
        }); return (pts, m, n, roads, lots, nets, notes);
    }
    public static string Describe(Entity e)
    {
        string V(Vtx v) => FormattableString.Invariant($"E {v.X:0.000}  N {v.Y:0.000}") + (v.Z is { } z ? FormattableString.Invariant($"  Z {z:0.000}") : ""); return $"{Kind(e)}\nLayer: {e.Layer}\n{(e.Color is { } cl ? $"Colour: {cl}\n" : "")}\n" + e switch
        {
            LineEnt l => FormattableString.Invariant($"{V(l.A)}\n{V(l.B)}\n\nLength: {l.A.P().Dist(l.B.P()):0.000} m\nAzimuth: {Geo.Azimuth((l.B.P() - l.A.P()).Angle())}"),
            PolyEnt p => (p.Name != null ? $"Name: {p.Name}\n" : "") + FormattableString.Invariant($"Role: {p.Role}\nVertices: {p.V.Length}\nLength: {p.Length():0.000} m\n") + (p.Closed ? FormattableString.Invariant($"Area: {Geo.Area(p.V.Select(v => v.P()).ToList()):#,0.000} m²\n") : "") + "\n" + string.Join("\n", p.V.Take(40).Select(V)),
            CircleEnt c => FormattableString.Invariant($"{V(c.C)}\nRadius: {c.R:0.000}\nArea: {Math.PI * c.R * c.R:#,0.000} m²"), ArcEnt a => FormattableString.Invariant($"{V(a.C)}\nRadius: {a.R:0.000}\nLength: {a.R * a.Sweep:0.000} m"), TextEnt t => $"{V(t.P)}\nHeight: {Ui.N(t.H)}\n\n{t.Text}", PointEnt p => V(p.P), HatchEnt h => FormattableString.Invariant($"Loops: {h.Loops.Length}\nArea: {AreaOf(h):#,0.000} m²"), InsertEnt i => FormattableString.Invariant($"Name: {i.Block}\n{V(i.P)}\nScale: {i.S:0.####}{(i.Flip ? " (mirrored)" : "")}\nRotation: {i.Angle * 180 / Math.PI:0.####}°\nObjects: {i.Items.Length}"),
            MTextEnt m => $"{V(m.P)}\nHeight: {Ui.N(m.H)}\n\n{m.Text}", DimEnt d => $"{d.Kind}: {d.Label()}\nText height: {Ui.N(d.H)}", ParcelEnt a => FormattableString.Invariant($"Number: {a.Number}\nName: {a.Name}\nArea: {a.Area():#,0.000} m²\nPerimeter: {a.Perimeter():0.000} m\nSides: {a.V.Length}\nNote: {a.Note}"), ImageEnt i => FormattableString.Invariant($"{i.Picture}\n{V(i.P)}\nWidth: {i.Width():0.###} m\nHeight: {i.Height():0.###} m\nFade: {i.Fade:0}%"), SplineEnt s => $"Points: {s.V.Length}\n\n" + string.Join("\n", s.V.Take(40).Select(V)), _ => ""
        };
    }
    public static string Kind(Entity e) => e switch { LineEnt => "Line", PolyEnt { Role: PolyRole.Breakline } => "Breakline", PolyEnt { Role: PolyRole.Boundary } => "Boundary", PolyEnt { Role: PolyRole.Hole } => "Surface hole", PolyEnt { Name: not null } => "Feature line", ParcelEnt => "Parcel", PolyEnt => "Polyline", CircleEnt => "Circle", ArcEnt => "Arc", PointEnt => "Point", HatchEnt => "Hatch", InsertEnt => "Block", MTextEnt => "Paragraph", DimEnt => "Dimension", SplineEnt => "Spline", ImageEnt => "Picture", _ => "Text" };
    public static double AreaOf(Entity e) => e is HatchEnt h ? Shapes.HatchArea(h.Loops) : e is CircleEnt c ? Math.PI * c.R * c.R : Geo.Area(Shapes.Loop(e));
}
