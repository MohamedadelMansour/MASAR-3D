using Masar.Core;
namespace Masar.App;

/// <summary>Tables and drawings of inspections, progress and payment certificates.</summary>
public sealed partial class Doc
{
    /// <summary>The corridor of a road with other section settings, for checking quantities.</summary>
    public Corridor Again(Road r) => Corridor.Build(r, Ground_(), Openings(r), n => TargetSurface(r, n));
    public LayerLevels Levels(string road) { var c = CorBy(road); return Of(RoadBy(road)).Levels(c); }
    public Inspection CheckBy(string n) => P.Checks.FirstOrDefault(c => c.Name == n) ?? throw new InvalidDataException($"The inspection \"{n}\" is not in the project.");
    Certificate CertBy(string n) => P.Certificates.FirstOrDefault(c => $"{c.No}" == n) ?? throw new InvalidDataException($"Certificate {n} is not in the project.");
    Func<double, string> StaOf(string road) => P.Roads.FirstOrDefault(r => r.Name == road) is { } r ? Of(r).Al.Sta : Geo.Sta;
    /// <summary>What became of the design since an inspection; "" = nothing.</summary>
    public string Moved(Inspection i) { if (P.Roads.All(r => r.Name != i.Road)) return "road is gone"; try { return Acceptance.Changed(i, Levels(i.Road)) is not { } d ? "the item is gone in places" : d > .0005 ? $"design changed by up to {F(d * 1000, "0")} mm" : ""; } catch (InvalidDataException) { return "no corridor now"; } }
    void WorkTables(Link l, Action<string, string[], List<string[]>> T)
    {
        switch (l.Kind)
        {
            case "check-table": { var i = CheckBy(l.Source); T($"Inspection {i.Name}", new[] { "", "" }, Acceptance.Summary(i, StaOf(i.Road))); T("Points", Acceptance.PointHead, Acceptance.PointTable(i, StaOf(i.Road))); break; }
            case "road-checks":
                {
                    var q = P.Checks.Where(c => c.Road == l.Source).OrderBy(c => c.Date, StringComparer.Ordinal).ToList(); Need(q.Count > 0, $"{l.Source} has no inspections."); var st = StaOf(l.Source); T("Inspections", new[] { "Name", "Date", "Item", "From", "To", "Side", "Good points", "Highest mm", "Lowest mm", "Result", "Remark" }, q.Select(i => { var j = i.Judged(); return new[] { i.Name, i.Date, i.Item, st(i.From), st(i.To), Acceptance.SideName(i.Side), $"{j.Count(i.Good)} of {j.Count}", j.Count > 0 ? F(j.Max(p => p.Dev()!.Value) * 1000, "0") : "-", j.Count > 0 ? F(j.Min(p => p.Dev()!.Value) * 1000, "0") : "-", i.Accepted() ? "Accepted" : "Rejected", string.Join("; ", new[] { i.Decision != "" ? "by decision" : "", Moved(i), i.Note }.Where(x => x != "")) }; }).ToList());
                    var c = CorBy(l.Source); T("Accepted stretches", new[] { "Item", "Side", "From", "To", "Length m" }, Levels(l.Source).Items.SelectMany(n => new[] { -1, 1 }.SelectMany(s => Acceptance.Ranges(q, l.Source, n, s).Select(g => new[] { n, Acceptance.SideName(s), st(g.A), st(g.B), F(g.B - g.A, "0.00") }))).ToList()); break;
                }
            case "cert-table":
                {
                    var c = CertBy(l.Source); T($"Certificate {c.No}, {c.Date}", Acceptance.CertHead, Acceptance.CertTable(c)); if (c.Lines.Select(x => x.Road).Distinct().Count() > 1) T("By road", Acceptance.CertHead.Prepend("Road").ToArray(), Acceptance.CertRoads(c));
                    T("Accepted stretches", new[] { "Road", "Item", "Side", "From", "To", "Length m" }, c.Ranges.Select(g => new[] { g.Road, g.Item, Acceptance.SideName(g.Side), StaOf(g.Road)(g.From), StaOf(g.Road)(g.To), F(g.To - g.From, "0.00") }).ToList()); var n = new List<string[]> { new[] { "Earthwork from", c.Earth == "" ? "accepted formation level" : $"surveyed surface \"{c.Earth}\"" } }; if (c.Note != "") n.Add(new[] { "Note", c.Note }); T("Remarks", new[] { "", "" }, n); break;
                }
        }
    }
    Made Progress(Link l) { var a = l.Args; var c = CorBy(l.Source); return new(Acceptance.Progress(l.Source, Of(RoadBy(l.Source)).Al, Levels(l.Source), c.Sections[0].S, c.Sections[^1].S, P.Checks, l.At, D(a[0]), D(a[1]))) { Layers = Acceptance.Layers }; }
}
