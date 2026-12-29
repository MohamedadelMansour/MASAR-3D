using System.Text.RegularExpressions;
namespace Masar.Core;

/// <summary>Conditions of a point group; empty ones are ignored. Members are worked out from them each time, so new and changed points join by themselves.</summary>
public sealed record GroupRule(string Numbers = "", string Desc = "", string Layer = "", double? ZMin = null, double? ZMax = null, bool Any = false, string NotNumbers = "", string NotDesc = "")
{
    public bool HasInclude => Numbers.Trim() != "" || Desc.Trim() != "" || Layer.Trim() != "" || ZMin != null || ZMax != null;

    static string[] Parts(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    /// <summary>Numbers and ranges: 1-20, 35, A7.</summary>
    static Func<SurveyPoint, bool> ByNumber(string s)
    {
        var one = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var range = new List<(long A, long B)>();
        foreach (var t in Parts(s)) if (Regex.Match(t, @"^(\d{1,18})\s*-\s*(\d{1,18})$") is { Success: true } m) { long a = long.Parse(m.Groups[1].Value), b = long.Parse(m.Groups[2].Value); if (a > b) throw new InvalidDataException($"The range {t} runs backwards."); range.Add((a, b)); } else one.Add(t);
        return p => one.Contains(p.Id) || range.Count > 0 && long.TryParse(p.Id, System.Globalization.NumberStyles.None, Geo.Inv, out var n) && range.Any(r => n >= r.A && n <= r.B);
    }
    /// <summary>A list of numbers without the given ones; ranges are split around them.</summary>
    public static string Less(string s, IReadOnlySet<string> ids)
    {
        var o = new List<string>(); foreach (var t in Parts(s))
        {
            if (Regex.Match(t, @"^(\d{1,18})\s*-\s*(\d{1,18})$") is not { Success: true } m) { if (!ids.Any(i => i.Equals(t, StringComparison.OrdinalIgnoreCase))) o.Add(t); continue; }
            long a = long.Parse(m.Groups[1].Value), b = long.Parse(m.Groups[2].Value); void Put(long x, long y) { if (x == y) o.Add($"{x}"); else if (x < y) o.Add($"{x}-{y}"); } foreach (var n in ids.Select(i => long.TryParse(i, System.Globalization.NumberStyles.None, Geo.Inv, out var v) ? v : -1).Where(v => v >= a && v <= b).Distinct().Order().ToList()) { Put(a, n - 1); a = n + 1; } Put(a, b);
        }
        return string.Join(", ", o);
    }
    /// <summary>Texts separated by commas; * is any text and ? is one character, capitals do not matter.</summary>
    public static Func<string, bool> ByText(string s) { var r = Parts(s).Select(t => new Regex("^" + Regex.Escape(t).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)).ToList(); return t => r.Any(x => x.IsMatch(t)); }

    /// <summary>Test for one point; throws when a condition cannot be understood.</summary>
    public Func<SurveyPoint, (bool In, bool Out)> Test()
    {
        if (ZMin > ZMax) throw new InvalidDataException("The lowest elevation is above the highest.");
        var inc = new List<Func<SurveyPoint, bool>>(); var exc = new List<Func<SurveyPoint, bool>>();
        if (Numbers.Trim() != "") inc.Add(ByNumber(Numbers)); if (Desc.Trim() != "") { var f = ByText(Desc); inc.Add(p => f(p.Desc)); } if (Layer.Trim() != "") { var f = ByText(Layer); inc.Add(p => f(p.Layer())); }
        if (ZMin != null || ZMax != null) inc.Add(p => p.Level() is { } z && z >= (ZMin ?? double.MinValue) - 1e-6 && z <= (ZMax ?? double.MaxValue) + 1e-6);
        if (NotNumbers.Trim() != "") exc.Add(ByNumber(NotNumbers)); if (NotDesc.Trim() != "") { var f = ByText(NotDesc); exc.Add(p => f(p.Desc)); }
        return p => (inc.Count > 0 && (Any ? inc.Any(f => f(p)) : inc.All(f => f(p))), exc.Any(f => f(p)));
    }
}

/// <summary>A named set of points: picked numbers plus the points that meet the rule, less its exclusions. The first group in the list that holds a point decides how it is shown.</summary>
public sealed record PointGroup(string Name, string[] Ids)
{
    public const string All = "_All Points";
    public GroupRule? Rule { get; init; }
    /// <summary>Own colour of the points as #RRGGBB; null = colour of their layer.</summary>
    public string? Color { get; init; }
    public bool Hidden { get; init; }
    public string? Note { get; init; }
    /// <summary>Sign of the points: one of <see cref="Markers"/>; null = plus.</summary>
    public string? Marker { get; init; }
    /// <summary>Size of the sign on the screen; 0 = the usual 5.</summary>
    public double Size { get; init; }
    /// <summary>What labels say, from the letters N number, Z elevation, D description, L layer; empty = no label, null = number and elevation.</summary>
    public string? Label { get; init; }
    public static readonly string[] Markers = { "Plus", "Cross", "Circle", "Square", "Triangle", "Dot", "None" };
    public bool Styled() => Note != null || Marker != null || Size > 0 || Label != null;
    /// <summary>The point as this group labels it.</summary>
    public SurveyPoint Dress(SurveyPoint p) => Label == null ? p : p with { Says = string.Join("  ", Label.Select(c => c switch { 'N' => p.Id, 'Z' => p.Level() is { } z ? z.ToString("0.00", Geo.Inv) : "", 'D' => p.Desc, 'L' => p.Layer(), _ => "" }).Where(x => x != "")) };
    /// <summary>Points picked into the group; numbers excluded before are let in again.</summary>
    public PointGroup With(IEnumerable<string> ids) { var l = ids.ToHashSet(); return this with { Ids = Ids.Concat(l).Distinct().OrderBy(x => x, SiteTools.ById).ToArray(), Rule = Rule == null ? null : Tidy(Rule with { NotNumbers = GroupRule.Less(Rule.NotNumbers, l) }) }; }
    /// <summary>Points taken out: picked ones leave the list, those that the rule brings in are excluded by number.</summary>
    public PointGroup Without(IReadOnlyCollection<SurveyPoint> pts) { var ids = pts.Select(q => q.Id).ToHashSet(); var n = this with { Ids = Ids.Where(i => !ids.Contains(i)).ToArray() }; if (n.Rule == null) return n; var still = n.Members(pts).Select(q => q.Id).OrderBy(x => x, SiteTools.ById).ToList(); return still.Count == 0 ? n : n with { Rule = n.Rule with { NotNumbers = string.Join(", ", new[] { n.Rule.NotNumbers }.Where(x => x != "").Concat(still)) } }; }
    static GroupRule? Tidy(GroupRule r) => r == new GroupRule() ? null : r;
    public List<SurveyPoint> Members(IEnumerable<SurveyPoint> pts)
    {
        var ids = Ids.ToHashSet(); if (Rule == null) return pts.Where(p => ids.Contains(p.Id)).ToList(); var t = Rule.Test(); return pts.Where(p => { var (i, o) = t(p); return !o && (i || ids.Contains(p.Id)); }).ToList();
    }
}

/// <summary>Which objects a selection area takes. Areas are closed outlines except the fence, which is an open line.</summary>
public static class Area
{
    public static Pt[] Rect(Pt a, Pt b) => new Pt[] { new(a.X, a.Y), new(b.X, a.Y), new(b.X, b.Y), new(a.X, b.Y) };
    static bool Cuts(IReadOnlyList<Pt> path, IReadOnlyList<Pt> a, bool closed)
    {
        var all = Box.Of(a); for (int i = 0; i + 1 < path.Count; i++) { if (!Box.Of(new[] { path[i], path[i + 1] }).Hits(all)) continue; for (int k = 0; k < a.Count - (closed ? 0 : 1); k++) if (Geo.Intersect(path[i], path[i + 1], a[k], a[(k + 1) % a.Count]) != null) return true; }
        return false;
    }
    /// <summary>Window: the whole object is inside.</summary>
    public static bool Inside(Entity e, IReadOnlyList<Pt> a) { if (e is Compound c) return c.Parts().Count > 0 && c.Parts().All(x => Inside(x, a)); if (a.Count < 3 || !Box.Of(a).Hits(e.Bounds())) return false; if (e is PointEnt q) return Geo.Inside(q.P.P(), a); var p = Outline(e); return p.Count > 0 && p.All(l => l.All(x => Geo.Inside(x, a))) && !p.Any(l => Cuts(l, a, true)); }
    /// <summary>Crossing: any part is inside or on the edge. Filled objects and texts also count when the area lies within them.</summary>
    public static bool Touches(Entity e, IReadOnlyList<Pt> a) { if (e is Compound c) return c.Parts().Any(x => Touches(x, a)); if (a.Count < 3 || !Box.Of(a).Hits(e.Bounds())) return false; if (e is PointEnt q) return Geo.Inside(q.P.P(), a); var p = Outline(e); return p.Any(l => l.Any(x => Geo.Inside(x, a))) || p.Any(l => Cuts(l, a, true)) || e is TextEnt or HatchEnt && e.DistTo(a[0]) <= 1e-9; }
    public static bool Fence(Entity e, IReadOnlyList<Pt> a) => e is Compound c ? c.Parts().Any(x => Fence(x, a)) : a.Count > 1 && Box.Of(a).Hits(e.Bounds()) && Outline(e).Any(l => Cuts(l, a, false));
    /// <summary>One path per loop, so that nothing is taken for an edge between two loops.</summary>
    static List<IReadOnlyList<Pt>> Outline(Entity e) => e is HatchEnt h ? h.Loops.Select(l => (IReadOnlyList<Pt>)l.Append(l[0]).ToList()).ToList() : new() { e.Path(.01) };
}
