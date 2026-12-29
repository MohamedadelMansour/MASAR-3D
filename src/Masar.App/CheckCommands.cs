using Masar.Core;
namespace Masar.App;

/// <summary>Checks of the design: utilities that cross, and slopes, water and pipe cover along a road.</summary>
public sealed partial class MainWindow
{
    void RegisterChecks()
    {
        cmd.Add("NETCLASH", "CREATEINTERFERENCECHECK INTERFERENCECHECK NETCROSSINGS", async () =>
        {
            Need(doc.P.Networks.Count > 0, "There is no pipe network yet (PIPENETWORK)."); int own = doc.P.Clearances.Count; var r = await Ask("Pipes that cross or lie too near", "All networks are checked against each other and in themselves, between outer faces. " + (own > 0 ? $"{own} pair(s) have distances of their own (NETCLEARANCE); these are for all the others." : "NETCLEARANCE gives a pair of networks its own distances.") + "\nTake the distances from the owners of the utilities.", N("NC_GAP", "Upright distance (m)", "0.3"), N("NC_SIDE", "Sideways between networks (m, 0 = not checked)", "0"), O("NC_MARK", "Mark them in the drawing", "Yes", "No")); double v = Num(r[0], "Upright distance", 0), h = Num(r[1], "Sideways distance", 0);
            var q = doc.Clash(v, h); Say($"{q.Cross.Count} crossing(s), {q.Cross.Count(c => !c.Good)} of them not good; {q.Side.Count} pair(s) side by side too near; {q.Other.Count} other part(s) too near."); if (q.Cross.Count + q.Side.Count + q.Other.Count == 0) return; if (r[2] == "Yes") { var z = await H(); Linked("Crossing marks", L_("net-clashmarks", "", S(z), S(v), S(h))); } await ShowTable("Utilities", L_("net-clash", "", S(v), S(h)));
        });
        cmd.Add("NETCLEARANCE", "CLEARANCES", async () =>
        {
            var names = doc.P.Networks.Select(n => n.Name).ToList(); Need(names.Count > 0, "There is no pipe network yet (PIPENETWORK)."); var l = doc.P.Clearances; string W(Clearance c) => $"{c.A}; {c.B}; {Ui.N(c.V)}; {Ui.N(c.H)}; {(c.Top == "" ? "-" : c.Top)}"; string text = string.Join("\n", l.Select(W)); if (text == "" && names.Count > 1) text = string.Join("\n", names.SelectMany((a, i) => names.Skip(i + 1).Select(b => $"{a}; {b}; 0.3; 0; -"))); await Until("Distances between networks", async () =>
            {
                if (await Dlg.Memo(this, "Network; network; upright m; sideways m; which one above (- = either)", text) is not { } t) return true; text = t; var o = new List<Clearance>(); foreach (var x in t.Split('\n').Where(x => x.Trim() != "")) { var f = x.Split(';').Select(q => q.Trim()).ToArray(); Need(f.Length == 5, $"\"{x.Trim()}\": write five values with ; between them."); foreach (var n in f.Take(2)) Need(names.Contains(n) || l.Any(c => c.A == n || c.B == n), $"\"{n}\" is not a network. There are: {string.Join(", ", names)}."); var c = new Clearance(f[0], f[1], Num(f[2], $"{f[0]} and {f[1]}, upright", 0), Num(f[3], $"{f[0]} and {f[1]}, sideways", 0), f[4] is "-" or "" ? "" : f[4]); Need(c.Error() == null, c.Error() ?? ""); Need(o.All(q => !q.Of(c.A, c.B)), $"{c.A} and {c.B} are there twice."); o.Add(c); }
                doc.Edit("Distances between networks", p => { p.Clearances.Clear(); p.Clearances.AddRange(o); }); Say($"{o.Count} pair(s) stored."); return true;
            });
        });
        cmd.Add("DESIGNCHECK", "CHECKDESIGN", async () =>
        {
            var k = Al(); var r = await Ask($"Check of {k.Road.Name}", "Radii, vertical curves and grades; places where water stands or gets too deep; cover of the pipes under the road.\nThe values below are only usual ones: take them from the specification of the project.", N("DC_FLAT", "Least slope, along and across together (%)", "0.5"), N("DC_RAIN", "Rain (mm/h)", "50"), N("DC_TEX", "Texture depth of the surface (mm)", "0.5"), N("DC_FILM", "Deepest water allowed (mm)", "2.5"), N("DC_TOP", "Pipe cover below the surface (m)", "1"), N("DC_BED", "Pipe cover below the pavement (m)", "0.3"), O("DC_MARK", "Mark them in the drawing", "No", "Yes")); for (int i = 0; i < 6; i++) Num(r[i], new[] { "Least slope", "Rain", "Texture depth", "Deepest water", "Cover below the surface", "Cover below the pavement" }[i], 0); var a = r.Take(6).Select(x => S(D(x))).ToArray();
            Say("Working..."); var q = await Task.Run(doc.CheckOf(k.Road, a)); if (q.Note != "") Say("Warning: " + q.Note); Say($"{k.Road.Name}: {q.Shape.Count} remark(s) on the geometry, {q.Flat.Count} flat stretch(es), {q.Wet.Count} stretch(es) with too much water, {q.Shallow.Count} of {q.Cover.Count} pipe(s) without enough cover."); if (r[6] == "Yes" && q.Flat.Count + q.Wet.Count + q.Shallow.Count > 0) { var h = await H(); Linked("Check marks", L_("road-designmarks", k.Road.Name, a.Prepend(S(h)).ToArray())); }
            await ShowTable($"{k.Road.Name}: design check", L_("road-design", k.Road.Name, a));
        });
        foreach (var (c, t) in new[] { ("NETCLASH", "Crossings of utilities with levels and distances, and parts too near"), ("NETCLEARANCE", "Distances asked for between two networks, and which one lies above"), ("DESIGNCHECK", "Curves and grades, flat places, depth of water and pipe cover along the road") }) cmd.Tips[c] = t;
    }
}
