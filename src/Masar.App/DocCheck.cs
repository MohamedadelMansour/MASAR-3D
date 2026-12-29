using Masar.Core;
namespace Masar.App;

/// <summary>Reports and marks of the checks of utilities and roads.</summary>
public sealed partial class Doc
{
    public Utilities.Report Clash(double v, double h) => Utilities.Run(P.Networks, P.Clearances, v, h);
    /// <summary>All checks of one road. The lists are empty where there is no corridor; Note tells why.</summary>
    public sealed record RoadReport(List<string> Shape, List<Runoff.Flat> Flat, List<Runoff.Wet> Wet, List<Utilities.Cover> Cover, double Top, double Bed, string Note, double Area = 0, bool Bare = false) { public List<Utilities.Cover> Shallow => Cover.Where(c => !Runoff.Good(c, Top, Bed)).ToList(); public int Count => Shape.Count + Flat.Count + Wet.Count + Shallow.Count; }
    /// <summary>Settings: least slope, rain, texture, film, cover below the surface, cover below the pavement.</summary>
    public RoadReport CheckRoad(string road, string[] a) => CheckOf(RoadBy(road), a)();
    (RoadCalc Of, PipeNetwork[] Nets, string Set, RoadReport R)? lastCheck;
    /// <summary>The check as work that no longer needs the document, so that it can run beside the screen. The last result is kept.</summary>
    public Func<RoadReport> CheckOf(Road road, string[] a)
    {
        var k = Of(road); _ = k.Cor; var nets = P.Networks.ToArray(); var set = string.Join("|", a); return () => { if (lastCheck is { } l && ReferenceEquals(l.Of, k) && l.Set == set && l.Nets.SequenceEqual(nets, ReferenceEqualityComparer.Instance)) return l.R; var r = Check(k, nets, a); lastCheck = (k, nets, set, r); return r; };
    }
    static RoadReport Check(RoadCalc k, PipeNetwork[] nets, string[] a)
    {
        var u = new Runoff.Setup(D(a[0]), D(a[1]), D(a[2]), D(a[3])); Need(u.Error() == null, u.Error() ?? ""); double top = D(a[4]), bed = D(a[5]); var shape = k.Al.Errors.Concat(k.Road.Pvis.Length > 0 ? k.Pr.Errors : new()).Concat(k.Checks).ToList(); if (k.Cor is not { } c) return new(shape, new(), new(), new(), top, bed, $"Slopes, water and pipes were NOT checked: {k.CorridorError}");
        shape.AddRange(c.Warnings.Except(shape)); var w = new Runoff(c, k.Pr); Surface S(bool datum) { var m = c.Terrain(datum); return new(m.V, m.T); } return new(shape, w.Flats(u.Flat), w.Films(u), nets.Any(n => n.P.Length > 0) ? Utilities.Under(nets, S(false), S(true), k.Al) : new(), top, bed, w.Area > 0 ? "" : "Slopes and water were NOT checked: the road has no strips.", w.Area, w.Bare);
    }
    void CheckTables(Link l, Action<string, string[], List<string[]>> T)
    {
        var a = l.Args.Skip(3).ToArray(); if (l.Kind == "net-clash") {
            var c = Clash(D(a[0]), D(a[1])); foreach (var (n, h, r) in Utilities.Tables(c)) T(n, h, r); var say = new List<string[]> { new[] { $"{P.Networks.Count} network(s): {c.Cross.Count} crossing(s), {c.Cross.Count(x => !x.Good)} not good; {c.Side.Count} pair(s) side by side too near; {c.Other.Count} other part(s) too near." }, new[] { $"Distances between outer faces: {a[0]} m upright, " + (D(a[1]) > 0 ? $"{a[1]} m sideways" : "sideways not checked") + (P.Clearances.Count > 0 ? ", except:" : ".") } };
            say.AddRange(P.Clearances.Select(x => new[] { $"{x.A} and {x.B}: {x.V.ToString("0.###", Geo.Inv)} m upright, {x.H.ToString("0.###", Geo.Inv)} m sideways{(x.Top == "" ? "" : $", {x.Top} above")}" })); T("Remarks", new[] { "" }, say); return;
        }
        var q = CheckRoad(l.Source, a); var sta = Of(RoadBy(l.Source)).Al.Sta; T("Geometry", new[] { "" }, q.Shape.Select(x => new[] { x }).ToList()); T($"Slope below {a[0]}%", Runoff.FlatHead, Runoff.Table(q.Flat, sta)); T($"Water deeper than {a[3]} mm", Runoff.WetHead, Runoff.Table(q.Wet, sta)); T("Pipes under the road", Runoff.CoverHead, Runoff.Table(q.Cover, sta, q.Top, q.Bed));
        var note = new List<string[]> { new[] { $"{q.Shape.Count} remark(s) on the geometry, {q.Flat.Count} flat stretch(es), {q.Wet.Count} stretch(es) with too much water, {q.Shallow.Count} of {q.Cover.Count} pipe(s) without enough cover." }, new[] { $"{q.Area:0} m2 of pavement were checked for slope and water" + (q.Bare ? "; where the section has no pavement layers its whole top was taken, shoulders included." : ".") }, new[] { $"Rain {a[1]} mm/h, texture depth {a[2]} mm. Depth of water above the texture by Gallaway's formula, on the pavement only." }, new[] { $"Cover asked for: {a[4]} m below the surface, {a[5]} m below the pavement." } }; if (q.Note != "") note.Insert(0, new[] { q.Note }); if (q.Note == "" && P.Junctions.Any(j => j.Main == l.Source || j.Side == l.Source)) note.Add(new[] { "Pavement inside intersections is not checked." }); T("Remarks", new[] { "" }, note);
    }
    /// <summary>Marks. Where nothing is wrong any more a short text takes their place, so that old marks do not stay and later ones can come back.</summary>
    Made CheckMarks(Link l)
    {
        var a = l.Args; double h = D(a[0]); List<Entity> Or(List<Entity> e, Pt at, string layer, string text) { if (e.Count == 0) e.Add(new TextEnt(Vtx.Of(at), h, 0, text) { Layer = layer }); return e; }
        if (l.Kind == "net-clashmarks") { Need(P.Networks.Any(n => n.S.Length > 0), "There is no pipe network."); return new(Or(Utilities.Draw(Clash(D(a[1]), D(a[2])), h), P.Networks.First(n => n.S.Length > 0).S[0].P() + new Pt(2 * h, 2 * h), "C-PIPE-CROSS", "Utilities: no remarks")) { Layers = Utilities.Layers }; }
        var q = CheckRoad(l.Source, a[1..]); Need(q.Note == "", q.Note); var al = Of(RoadBy(l.Source)).Al; return new(Or(Runoff.Draw(q.Flat, q.Wet, q.Shallow, al, h), al.At(al.Start, 0), "C-CHECK-WATER", $"{l.Source}: no remarks")) { Layers = Runoff.Layers };
    }
}
