using System.Globalization;
namespace Masar.Core;

/// <summary>Coordinates as they are typed, complete or not: "25", "25&lt;30", "&lt;30", "10,", "10,20", with @ (from the last point) or # (from 0,0) in front.
/// A null part has not been typed yet and follows the cursor.</summary>
public readonly record struct Typed(bool Polar, double? A, double? B, double? Z, Pt? From, bool Pair)
{
    static bool Num(string s, out double v) => double.TryParse(s.Trim().Replace('٫', '.'), NumberStyles.Float, Geo.Inv, out v) && double.IsFinite(v);

    /// <summary>dyn: dynamic input is on, so distance&lt;angle starts at the last point without @, and so does x,y when rel is set.</summary>
    public static Typed? Read(string s, Pt? last, bool dyn = false, bool rel = true)
    {
        s = s.Trim(); if (s.Length == 0) return null; bool at = s[0] == '@', abs = s[0] == '#'; if (at || abs) s = s[1..]; if (at && last == null) return null;
        bool angle = s.Contains('<'), pair = angle || s.Contains(','), polar = angle || !pair && last != null && !abs; var f = s.Split(angle ? '<' : ','); if (f.Length > (angle ? 2 : 3)) return null;
        var n = new double?[3]; for (int i = 0; i < f.Length; i++) { if (f[i].Trim() is "" or "-" or "+" or ".") continue; if (!Num(f[i], out var v)) return null; n[i] = v; }
        Pt? from = abs ? null : !pair ? (polar ? last : null) : at || dyn && (polar || rel) ? last : null; return new(polar, n[0], n[1], n[2], from, pair);
    }
    public bool Full => A != null && B != null;
    public bool Open => A == null && B == null;

    /// <summary>The cursor held to what has been typed so far.</summary>
    public Vtx Place(Vtx c)
    {
        if (Open) return c; var o = From ?? new Pt(0, 0); if (!Polar) return new(A is { } x ? o.X + x : c.X, B is { } y ? o.Y + y : c.Y, Z);
        if (B is not { } deg) { var d = c.P() - o; var l = d.Len(); return l == 0 ? c : Vtx.Of(o + d * (A!.Value / l)); }
        var u = Pt.Polar(deg * Math.PI / 180); return Vtx.Of(o + u * (A ?? (c.P() - o).Dot(u)));
    }
    /// <summary>The point meant by Enter; null when too little has been typed.</summary>
    public Vtx? Point(Vtx cursor)
    {
        if (Full) return Place(cursor); if (!Polar || Open || From is not { } o || cursor.P().Dist(o) == 0) return null; return Place(cursor);
    }
}

/// <summary>Command names offered while one is being typed.</summary>
public static class Suggest
{
    public sealed record Item(string Name, string[] Alias);
    /// <summary>Exact name or alias first, then names and aliases that start with the text, then names that contain it. Sure = how many are safe for Enter to run.</summary>
    public static (List<Item> Hits, int Sure) Find(IEnumerable<Item> all, string s)
    {
        s = s.Trim(); if (s.Length == 0) return (new(), 0); const StringComparison o = StringComparison.OrdinalIgnoreCase; bool Is(string x) => x.Equals(s, o); bool Starts(string x) => x.StartsWith(s, o);
        int Rank(Item i) => Is(i.Name) || i.Alias.Any(Is) ? 0 : Starts(i.Name) ? 1 : i.Alias.Any(Starts) ? 2 : s.Length > 1 && i.Name.Contains(s, o) ? 3 : 4;
        var r = all.Select(i => (i, k: Rank(i))).Where(x => x.k < 4).OrderBy(x => x.k).ToList(); return (r.Select(x => x.i).ToList(), r.Count(x => x.k < 3));
    }
}
