namespace Masar.Core;

public static class Demo
{
    /// <summary>Synthetic hilly site in UTM-sized coordinates with one road. Not real survey data.</summary>
    public static Project Create()
    {
        const double E0 = 330000, N0 = 3325000; var p = new Project(); var rnd = new Random(7);
        double Z(double x, double y) => 62 + 9 * Math.Sin(x / 170) * Math.Cos(y / 140) + 5 * Math.Sin((x + y) / 95) + x * 0.006;
        int id = 1;
        for (int i = 0; i <= 45; i++) for (int j = 0; j <= 25; j++)
            {
                double x = i * 20 + (rnd.NextDouble() - .5) * 11, y = j * 20 + (rnd.NextDouble() - .5) * 11;
                p.Points.Add(new((id++).ToString(), Math.Round(N0 + y, 3), Math.Round(E0 + x, 3), Math.Round(Z(x, y), 3), "GL"));
            }
        p.SurfaceOn = true; p.MaxEdge = 45; p.Layers.Add(new("Boundary", "#00C8FF"));
        var r = new Road("Road 1", new Pi[] { new(E0 + 40, N0 + 90), new(E0 + 310, N0 + 170, 200, 40), new(E0 + 560, N0 + 390, 250, 40), new(E0 + 860, N0 + 420) });
        p.Roads.Add(r with { Pvis = Export.SuggestProfile(new Alignment(r.Pis, 0), p.BuildSurface(), 220, r.Speed) });
        return p;
    }
}
