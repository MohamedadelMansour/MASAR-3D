using Avalonia;
namespace Masar.Mobile;

/// <summary>Turns fingers on the screen into moves of the picture: one finger slides it, two also enlarge it, a short touch is a tap.</summary>
public sealed class Fingers
{
    /// <summary>A finger that moved less than this is still a tap.</summary>
    public const double Still = 10; const ulong Short = 500;
    readonly Dictionary<int, Point> at = new(); Point first; ulong since; bool moved;
    public int Count => at.Count;
    /// <summary>What the picture did since the last call of <see cref="Clear"/>: a point p is now at p * By + To.</summary>
    public (double By, Point To) Total { get; private set; } = (1, default);
    public void Clear() => Total = (1, default);
    public void Down(int id, Point p, ulong time) { if (at.Count == 0) { first = p; since = time; moved = false; } else moved = true; at[id] = p; }
    /// <summary>Where the picture went by this move; null = nowhere.</summary>
    public (Point From, Point To, double By)? Move(int id, Point p)
    {
        if (!at.ContainsKey(id)) return null; if (!moved) { if (Len(p - first) < Still) return null; moved = true; } // the way up to here counts too: a busy phone reports a quick drag as one step
        var (c0, d0) = Middle(); at[id] = p; var (c1, d1) = Middle(); double by = d0 > 20 && d1 > 20 ? d1 / d0 : 1; Total = (Total.By * by, new(c1.X + (Total.To.X - c0.X) * by, c1.Y + (Total.To.Y - c0.Y) * by)); return (c0, c1, by);
    }
    /// <summary>The place of a tap, when this finger ends one.</summary>
    public Point? Up(int id, Point p, ulong time) { if (!at.Remove(id) || at.Count > 0 || moved || time - since > Short) return null; return first; }
    /// <summary>The system took the fingers away (a call, a gesture of the phone).</summary>
    public void Lost(int id) { at.Remove(id); moved = true; }
    (Point C, double D) Middle() { var p = at.Values.Take(2).ToArray(); return p.Length < 2 ? (p[0], 0) : ((p[0] + p[1]) / 2, Len(p[1] - p[0])); }
    static double Len(Point p) => Math.Sqrt(p.X * p.X + p.Y * p.Y);
}
