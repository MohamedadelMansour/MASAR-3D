namespace Masar.Core;

/// <summary>Copied objects with everything they need to be placed in another project.</summary>
public sealed record Clip(Entity[] Entities, SurveyPoint[] Points, BlockDef[] Blocks, Layer[] Layers, Pt Base)
{
    public int Count => Entities.Length + Points.Length;
    /// <summary>Copies from a project; the base is the lower left corner of the objects unless given.</summary>
    public static Clip Of(Project p, IReadOnlyCollection<Entity> e, IReadOnlyCollection<SurveyPoint> q, Pt? at = null)
    {
        if (e.Count + q.Count == 0) throw new InvalidDataException("Nothing to copy."); var used = p.UsedBlocks(e); var on = e.Concat(e.Flat()).Select(x => x.Layer).Concat(q.Select(x => x.Layer())).ToHashSet(); var b = Box.Of(q.Select(x => x.P())); foreach (var x in e) b = b.Add(x.Bounds());
        return new(e.ToArray(), q.ToArray(), p.Blocks.Where(x => used.Contains(x.Name)).ToArray(), p.Layers.Where(l => on.Contains(l.Name)).ToArray(), at ?? new(b.X0, b.Y0));
    }
    /// <summary>Places a copy. Survey points keep their number when it is free, else they get the next one. A pasted surface boundary is a plain polyline, so the surface keeps its own.</summary>
    public (List<Entity> E, List<SurveyPoint> P, int Renumbered) Into(Project p, Pt by)
    {
        foreach (var l in Layers) if (p.Layers.All(x => !x.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase))) p.Layers.Add(l with { Locked = false, Visible = true }); foreach (var b in Blocks) if (p.Block(b.Name) == null) p.Blocks.Add(b);
        string On(string n) => p.Layers.First(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).Name; var m = Xf.Move(by); var e = Entities.Select(x => (x is PolyEnt { Role: PolyRole.Boundary } o ? o with { Role = PolyRole.None } : x).Apply(m) with { Layer = On(x.Layer) }).ToList();
        var used = p.Points.Select(x => x.Id).ToHashSet(); long next = p.Points.Concat(Points).Select(x => long.TryParse(x.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max(); int re = 0; var q = new List<SurveyPoint>(); foreach (var x in Points) { var id = x.Id; if (!used.Add(id)) { id = (++next).ToString(Geo.Inv); used.Add(id); re++; } q.Add(x with { Id = id, E = x.E + by.X, N = x.N + by.Y, On = x.On == null ? null : On(x.On) }); }
        int at = p.Entities.Count; p.Entities.AddRange(e); p.Points.AddRange(q); p.Link(); return (p.Entities.Skip(at).ToList(), q, re);
    }
}
