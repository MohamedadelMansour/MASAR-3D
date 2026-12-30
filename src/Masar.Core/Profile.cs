namespace Masar.Core;

/// <summary>Vertical PI with symmetric parabolic curve of length L.</summary>
public readonly record struct Pvi(double S, double Z, double L = 0);

public sealed record VCurve(int Index, double Bvc, double Evc, double G1, double G2, double K, bool Crest, double? ExtremeS, double? ExtremeZ);

public sealed class Profile
{
    public Pvi[] V { get; }
    public List<string> Errors { get; } = new();
    public List<VCurve> Curves { get; } = new();
    public Profile(IEnumerable<Pvi> pvis)
    {
        V = pvis.OrderBy(p => p.S).ToArray();
        for (int i = 1; i < V.Length; i++) if (V[i].S - V[i - 1].S < 1e-6) { Errors.Add($"Two PVIs share station {Geo.Sta(V[i].S)}."); V = V.Where((_, k) => k == 0 || V[k].S - V[k - 1].S >= 1e-6).ToArray(); break; }
        if (V.Length < 2) { Errors.Add("A design profile needs at least two PVIs."); return; }
        for (int i = 1; i < V.Length - 1; i++)
        {
            if (V[i].L <= 0) continue;
            double g1 = G(i - 1), g2 = G(i), A = g2 - g1; if (Math.Abs(A) < 1e-9) continue;
            double b = V[i].S - V[i].L / 2, e = V[i].S + V[i].L / 2;
            double? xs = null, xz = null; var x = -g1 * V[i].L / A;
            if (x > 0 && x < V[i].L) { xs = b + x; xz = V[i].Z - g1 * V[i].L / 2 + g1 * x + A / (2 * V[i].L) * x * x; }
            Curves.Add(new(i, b, e, g1, g2, V[i].L / Math.Abs(A * 100), A < 0, xs, xz));
        }
        for (int i = 0; i < V.Length - 1; i++)
        {
            double a = V[i].S + (i > 0 ? V[i].L / 2 : 0), b = V[i + 1].S - (i + 1 < V.Length - 1 ? V[i + 1].L / 2 : 0);
            if (a > b + 1e-6) Errors.Add($"Vertical curves overlap between PVI {i + 1} and PVI {i + 2}.");
        }
    }
    double G(int i) => (V[i + 1].Z - V[i].Z) / (V[i + 1].S - V[i].S);
    public bool Valid => Errors.Count == 0;
    public double Start => V.Length > 0 ? V[0].S : double.NaN; public double End => V.Length > 0 ? V[^1].S : double.NaN;

    public double? ZAt(double s) => Eval(s)?.Z;
    public double? GradeAt(double s) => Eval(s)?.G;
    (double Z, double G)? Eval(double s)
    {
        if (V.Length < 2 || s < Start - 1e-6 || s > End + 1e-6) return null;
        // valid curves stand in order and do not overlap
        int lo = 0; if (Errors.Count == 0) { int hi = Curves.Count; while (lo < hi) { int m = (lo + hi) / 2; if (Curves[m].Evc < s) lo = m + 1; else hi = m; } }
        for (int j = lo; j < Curves.Count && (Errors.Count > 0 || Curves[j].Bvc <= s); j++) if (Curves[j] is var c && s >= c.Bvc && s <= c.Evc)
            {
                double x = s - c.Bvc, L = c.Evc - c.Bvc, r = (c.G2 - c.G1) / L; var p = V[c.Index];
                return (p.Z - c.G1 * L / 2 + c.G1 * x + r * x * x / 2, c.G1 + r * x);
            }
        int i = 0, top = V.Length - 2; while (i < top) { int m = (i + top) / 2; if (s > V[m + 1].S) i = m + 1; else top = m; }
        return (V[i].Z + G(i) * (s - V[i].S), G(i));
    }
}

/// <summary>Limits from AASHTO Green Book metric tables (stopping sight distance, emax 8%).</summary>
public static class DesignCheck
{
    static readonly int[] Vd = { 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130 };
    static readonly double[] Crest = { 1, 2, 4, 7, 11, 17, 26, 39, 52, 74, 95, 124 };
    static readonly double[] Sag = { 3, 6, 9, 13, 18, 23, 30, 38, 45, 55, 63, 73 };
    static readonly double[] F = { .35, .28, .23, .19, .17, .15, .14, .13, .12, .11, .09, .08 };
    static int Row(double v) { int i = 0; while (i < Vd.Length - 1 && Vd[i] < v) i++; return i; }
    public static double MinRadius(double v) => v * v / (127 * (0.08 + F[Row(v)]));
    public static double MinK(double v, bool crest) => (crest ? Crest : Sag)[Row(v)];

    public static List<string> Run(Road r)
    {
        var o = new List<string>(); var rm = MinRadius(r.Speed);
        for (int i = 1; i < r.Pis.Length - 1; i++)
        {
            if (r.Pis[i].R > 0 && r.Pis[i].R < rm) o.Add($"PI {i + 1}: R = {r.Pis[i].R:0.#} m is below the {rm:0} m minimum for {r.Speed:0} km/h (e = 8%).");
            if (r.Pis[i].R <= 0) o.Add($"PI {i + 1}: angle point without a curve.");
        }
        var p = new Profile(r.Pvis); if (p.V.Length < 2) return o;
        foreach (var c in p.Curves)
        {
            var k = MinK(r.Speed, c.Crest);
            if (c.K < k) o.Add($"PVI {c.Index + 1}: {(c.Crest ? "crest" : "sag")} K = {c.K:0.0} is below the minimum {k:0} for {r.Speed:0} km/h.");
        }
        for (int i = 1; i < p.V.Length; i++)
        {
            var g = (p.V[i].Z - p.V[i - 1].Z) / (p.V[i].S - p.V[i - 1].S) * 100;
            if (Math.Abs(g) > r.MaxGrade) o.Add($"PVI {i}-{i + 1}: grade {g:0.00}% exceeds {r.MaxGrade:0.##}%.");
        }
        return o;
    }
}
