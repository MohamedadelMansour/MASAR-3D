using System.Text;
using System.Text.Json;
using Masar.Core;
namespace Masar.App;

/// <summary>What the design helper may ask for: name, description and the JSON schema of its input.</summary>
public sealed record ToolSpec(string Name, string Description, string Schema);
public sealed record ToolCall(string Id, string Name, JsonElement Args);
public sealed record ToolAnswer(string Id, string Name, string Text, bool Error);
public sealed record Reply(string Text, List<ToolCall> Calls);

/// <summary>A language model, on the internet or on this computer. It keeps its own copy of the conversation.</summary>
public abstract class Brain : IDisposable
{
    public long In, Out, CacheRead, CacheWrite;
    /// <summary>Sends words, or the answers to the calls of the last reply, and waits for the next reply. Throws InvalidDataException with a text for the user.</summary>
    public abstract Task<Reply> Say(string? words, IReadOnlyList<ToolAnswer> answers, CancellationToken stop);
    public virtual void Dispose() { }
    /// <summary>Written once for all roads, so that it can be cached.</summary>
    public const string System = """
        You help a road engineer improve the design of one road inside Masar, a CAD program. Masar does all the calculations; you decide what is worth trying.

        How to work:
        - The first message gives the present design, the ground, the remarks of Masar's design check, the limits, and what the engineer wants.
        - Use try_profile (and try_radii, when you have it) to have Masar build and measure a change. Each trial gets a number, and a later trial can start from it. Trials never change the engineer's project.
        - When you have the trial you recommend, call propose with its number. The engineer sees the present design and your trial side by side and decides.
        - Do what the engineer asked for. When the wish is general, first remove remarks, then reduce earthwork, and keep the change as small as that allows.
        - If the engineer only asks a question, or no trial is better than the present design, answer in text and do not call propose.

        Facts to keep in mind:
        - Stations, levels and lengths are in metres, grades in percent. Stations are running metres, so 0+350 is 350.
        - Vertical curves are symmetric parabolas centred on their PVI. K is the curve length divided by the change of grade in percent, and neighbouring curves must not overlap.
        - Water stands where the grade along the road is close to zero and the crossfall is small. Superelevation and typical sections cannot be changed here.
        - Every number you give the engineer must come from Masar's answers. Say plainly what stays wrong after your change.
        - Bridges, culverts, land and utilities are not known to you unless a message mentions them.

        Write to the engineer in the language of their own words, briefly, in plain text without Markdown.
        """;
}

/// <summary>One measured design. Rules are the levels it has to keep, at the stations of its own alignment.</summary>
public sealed record Trial(int No, Road Road, RoadCalc K, Doc.RoadReport R, LevelRule[] Rules, double Shift, bool Bent)
{
    public double Cut => K.Cor?.Volumes is { Count: > 0 } v ? v[^1].CumCut : 0;
    public double Fill => K.Cor?.Volumes is { Count: > 0 } v ? v[^1].CumFill : 0;
    public double Steep => Enumerable.Range(1, K.Pr.V.Length - 1).Max(i => Math.Abs((K.Pr.V[i].Z - K.Pr.V[i - 1].Z) / (K.Pr.V[i].S - K.Pr.V[i - 1].S)) * 100);
    /// <summary>Greatest cut and fill on the centre line, with their stations.</summary>
    public ((double H, double S) Cut, (double H, double S) Fill) Deep() { var h = K.GroundLine.Where(g => !double.IsNaN(g.Z)).Select(g => (H: K.Pr.ZAt(g.S) - g.Z, g.S)).Where(x => x.H != null).Select(x => (H: x.H!.Value, x.S)).ToList(); if (h.Count == 0) return default; var a = h.MinBy(x => x.H); var b = h.MaxBy(x => x.H); return ((Math.Max(0, -a.H), a.S), (Math.Max(0, b.H), b.S)); }
    /// <summary>Levels that this design does not keep.</summary>
    public List<string> Broken()
    {
        var r = new List<string>(); foreach (var q in Rules)
        {
            double a = Math.Max(q.From, K.Pr.Start), b = Math.Min(q.To, K.Pr.End); if (a > b + 1e-6) continue; int n = (int)Math.Clamp(Math.Ceiling(b - a), 1, 5000); double worst = 0, at = a;
            foreach (var s in Enumerable.Range(0, n + 1).Select(i => a + (b - a) * i / n).Concat(K.Pr.V.Select(v => v.S)).Concat(K.Pr.Curves.Select(c => c.ExtremeS).OfType<double>()).Where(s => s >= a && s <= b)) { var d = K.Pr.ZAt(Math.Clamp(s, K.Pr.Start, K.Pr.End))!.Value - q.Z; var m = q.Side == 0 ? Math.Abs(d) : -q.Side * d; if (m > worst) (worst, at) = (m, s); }
            if (worst > .005) r.Add(FormattableString.Invariant($"The level at station {at:0.##} must be {(q.Side == 0 ? "" : q.Side > 0 ? "at least " : "at most ")}{q.Z:0.###}; it is off by {worst:0.###} m."));
        }
        return r;
    }
}

/// <summary>The work table of the design helper: the facts of one road, and trials that are measured by the program itself. It never touches the project, and no names, coordinates or files are in its texts.</summary>
public sealed class RoadDesk
{
    public const int Most = 16; const int Rows = 80;
    readonly Func<Road, (RoadCalc K, Doc.RoadReport R)> run; readonly double[] minK; readonly string[] a; readonly bool radii;
    public List<Trial> Trials { get; } = new(); public Trial Present => Trials[0]; public Trial? Chosen { get; private set; } public string Why { get; private set; } = ""; public bool Full => Trials.Count > Most;
    public RoadDesk(Road road, string[] check, bool radii, LevelRule[] rules, Func<Road, (RoadCalc, Doc.RoadReport)> run)
    {
        this.run = run; this.radii = radii; a = check; minK = new[] { DesignCheck.MinK(road.Speed, true), DesignCheck.MinK(road.Speed, false) }; Add(road, rules, 0, false);
    }
    static void Need(bool ok, string text) { if (!ok) throw new InvalidDataException(text); }
    static string F(double v, int d = 2) => Math.Round(v, d).ToString("0." + new string('#', d), Geo.Inv);
    Trial Add(Road r, LevelRule[] rules, double shift, bool bent) { var (k, c) = run(r); var t = new Trial(Trials.Count, r, k, c, rules, shift, bent); Trials.Add(t); return t; }

    public ToolSpec[] Tools()
    {
        const string baseOf = "\"base\":{\"type\":\"integer\",\"description\":\"Number of the trial to start from; 0 is the present design\"}"; string Obj(string p, string need) => $"{{\"type\":\"object\",\"properties\":{{{p}}},\"required\":[{need}],\"additionalProperties\":false}}"; string Num(string n, string d) => $"\"{n}\":{{\"type\":\"number\",\"description\":\"{d}\"}}";
        var l = new List<ToolSpec>
        {
            new("ground_levels", $"Ground and design levels on the centre line of the present design between two stations, at an even step. At most {Rows} rows come back, so choose the step accordingly. Use it where the table in the first message is too coarse.", Obj(Num("from", "First station, m") + "," + Num("to", "Last station, m") + "," + Num("step", "Distance between rows, m"), "\"from\",\"to\",\"step\"")),
            new("try_profile", "Builds the road with other PVIs and measures it: remarks, cut, fill, grades and K of the curves. All PVIs of the base design from station 'from' to station 'to', both included, are replaced by 'pvis'; the others stay. The first and last PVI must keep their stations.", Obj(baseOf + "," + Num("from", "Start of the changed part, m") + "," + Num("to", "End of the changed part, m") + ",\"pvis\":{\"type\":\"array\",\"description\":\"The PVIs of the changed part, by station; empty to only delete\",\"items\":" + Obj(Num("station", "m") + "," + Num("level", "m") + "," + Num("curve", "Length of the vertical curve, m; 0 = none"), "\"station\",\"level\",\"curve\"") + "}", "\"base\",\"from\",\"to\",\"pvis\"")),
        };
        if (radii) l.Add(new("try_radii", "Builds the road with other radii of horizontal curves and measures it. The alignment gets another length, so the PVIs are moved along with it and come back with their new stations; use those in later calls.", Obj(baseOf + ",\"radii\":{\"type\":\"array\",\"items\":" + Obj("\"pi\":{\"type\":\"integer\",\"description\":\"Number of the PI in the list\"}," + Num("radius", "m"), "\"pi\",\"radius\"") + "}", "\"base\",\"radii\"")));
        l.Add(new("propose", "Shows a trial to the engineer as your recommendation and ends the work. A trial that breaks a fixed level is refused.", Obj("\"trial\":{\"type\":\"integer\",\"description\":\"Number of the trial\"},\"why\":{\"type\":\"string\",\"description\":\"Two to five sentences for the engineer: what changes, what gets better, what stays wrong\"}", "\"trial\",\"why\""))); return l.ToArray();
    }

    /// <summary>The first message. This is everything that is known about the road outside the program, apart from the results of later trials.</summary>
    public string Facts(string wish)
    {
        var p = Present; var k = p.K; var r = p.Road; var b = new StringBuilder(); void L(string s) => b.Append(s).Append('\n');
        L("WISH OF THE ENGINEER"); L(wish.Trim()); L(""); L("ROAD"); L($"Alignment from station {F(k.Al.Start)} to {F(k.Al.End)}. Speed {F(r.Speed)} km/h. Steepest grade allowed {F(r.MaxGrade)} %. Least radius {F(DesignCheck.MinRadius(r.Speed), 0)} m. Least K: crest {F(minK[0])}, sag {F(minK[1])}."); L($"Compacted fill needs {F(r.FillFactor)} m3 of excavation per m3.");
        if (r.Equations.Length > 0) L("The drawings have station equations: " + string.Join("; ", r.Equations.Select(e => $"running station {F(e.S)} is written {F(e.Ahead)}")) + ". All stations here are running ones.");
        L(""); L("PIs (number, station of the middle of the curve, turn in degrees, radius, spiral)"); int n = 0; for (int i = 1; i < r.Pis.Length - 1; i++) { if (n++ == Rows) { L("(more left out)"); break; } var t = Turn(r.Pis, i); L($"{i + 1}: {F(k.Al.Project(r.Pis[i].P()).S, 1)}, {F(Math.Abs(t), 1)} {(t < 0 ? "right" : "left")}, R {F(r.Pis[i].R)}, spiral {F(r.Pis[i].Ls)}"); } if (r.Pis.Length < 3) L("none: a straight road"); L(radii ? "Radii may be changed (try_radii)." : "Horizontal curves may NOT be changed.");
        L(""); L("LEVELS THAT ARE FIXED"); if (p.Rules.Length == 0) L("none"); foreach (var q in p.Rules) L($"{(q.From == q.To ? $"station {F(q.From)}" : $"stations {F(q.From)} to {F(q.To)}")}: {(q.Side == 0 ? "exactly" : q.Side > 0 ? "at least" : "at most")} {F(q.Z, 3)}");
        double len = k.Pr.End - k.Pr.Start, step = new double[] { 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 5000 }.FirstOrDefault(x => len / x < 60, Math.Ceiling(len / 60)); L(""); L($"GROUND AND DESIGN every {F(step)} m (station, ground, design, design minus ground)"); b.Append(Levels(k.Pr.Start, k.Pr.End, step));
        L(""); L($"CHECK VALUES: least slope {a[0]} % along and across together; rain {a[1]} mm/h, texture {a[2]} mm, deepest water {a[3]} mm; pipe cover {a[4]} m below the surface and {a[5]} m below the pavement."); L(""); L("PRESENT DESIGN (trial 0)"); b.Append(Result(p, k.Pr.Start, k.Pr.End)); L(""); L($"You have {Most} trials."); return b.ToString();
    }
    static double Turn(Pi[] p, int i) { var d = (p[i + 1].P() - p[i].P()).Angle() - (p[i].P() - p[i - 1].P()).Angle(); return Math.IEEERemainder(d, 2 * Math.PI) * 180 / Math.PI; }
    static double? Ground(RoadCalc k, double s)
    {
        var g = k.GroundLine; int lo = 0, hi = g.Count - 1; if (hi < 1 || s < g[0].S - 1e-6 || s > g[hi].S + 1e-6) return null; while (hi - lo > 1) { int m = (lo + hi) / 2; if (g[m].S <= s) lo = m; else hi = m; } double d = g[hi].S - g[lo].S, z = d < 1e-9 ? g[lo].Z : g[lo].Z + (g[hi].Z - g[lo].Z) * (s - g[lo].S) / d; return double.IsNaN(z) ? null : z;
    }
    string Levels(double from, double to, double step)
    {
        var k = Present.K; var b = new StringBuilder(); int n = (int)Math.Floor((to - from) / step + 1e-9); for (int i = 0; i <= n + 1; i++) { double s = i <= n ? from + i * step : to; if (i == n + 1 && to - (from + n * step) < 1e-6) break; var g = Ground(k, s); var z = k.Pr.ZAt(s); b.Append($"{F(s)}, {(g is { } x ? F(x) : "no ground")}, {(z is { } y ? F(y) : "none")}, {(g is { } u && z is { } w ? F(w - u) : "-")}\n"); } return b.ToString();
    }
    static string Safe(string x) => x.Contains('"') ? "a remark with a name in it, which only the engineer sees" : x;
    string Result(Trial t, double from, double to)
    {
        var b = new StringBuilder(); void L(string s) => b.Append(s).Append('\n'); void Some(string head, IReadOnlyList<string> l) { L($"{head}: {(l.Count == 0 ? "none" : l.Count)}"); foreach (var x in l.Take(15)) L("- " + x); if (l.Count > 15) L($"- and {l.Count - 15} more"); }
        if (t.K.Cor == null) L("The corridor could not be built, so there are no quantities: " + Safe(t.K.CorridorError ?? "")); else L($"Cut {F(t.Cut, 0)} m3, fill {F(t.Fill, 0)} m3."); var (c, f) = t.Deep(); L($"Deepest cut on the centre line {F(c.H)} m at {F(c.S, 0)}, highest fill {F(f.H)} m at {F(f.S, 0)}. Steepest grade {F(t.Steep)} %."); if (t.Bent) L($"The centre line moved by up to {F(t.Shift)} m. Length of the alignment {F(t.K.Al.End - t.K.Al.Start)} m, end station {F(t.K.Al.End)}.");
        // remarks that quote a name stay in the program
        Some("Remarks on the geometry", t.R.Shape.Select(Safe).ToList()); Some("Flat stretches", t.R.Flat.Select(x => $"{F(x.From, 0)} to {F(x.To, 0)}, least slope {F(x.Least)} %").ToList()); Some("Water too deep", t.R.Wet.Select(x => $"{F(x.From, 0)} to {F(x.To, 0)}, up to {F(x.Depth, 1)} mm").ToList()); Some("Pipes with too little cover", t.R.Shallow.Select(x => $"at {F(x.S, 0)}, {F(x.Top)} m below the surface").ToList()); if (t.R.Note != "") L(Safe(t.R.Note)); Some("Fixed levels broken", t.Broken());
        var v = t.K.Pr.V; int i0 = Math.Max(0, Array.FindIndex(v, x => x.S >= from - .01) - 1), i1 = Array.FindLastIndex(v, x => x.S <= to + .01) + 1; L("PVIs (station, level, curve length, K, grade to the next)"); if (i0 > 0) L("(those before are unchanged)"); int n = 0; for (int i = i0; i <= Math.Min(i1, v.Length - 1); i++) { if (n++ == 150) { L("(more left out)"); return b.ToString(); } var q = t.K.Pr.Curves.FirstOrDefault(x => x.Index == i); L($"{F(v[i].S)}, {F(v[i].Z, 3)}, {F(v[i].L)}, {(q == null ? "-" : $"{(q.Crest ? "crest" : "sag")} K {F(q.K, 1)}")}, {(i + 1 < v.Length ? F((v[i + 1].Z - v[i].Z) / (v[i + 1].S - v[i].S) * 100, 3) + " %" : "end")}"); }
        if (i1 < v.Length - 1) L("(those after are unchanged)"); return b.ToString();
    }

    static JsonElement Get(JsonElement o, string n) { Need(o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out _), $"\"{n}\" is missing."); return o.GetProperty(n); }
    /// <summary>A number; small models often write it as a text.</summary>
    static double D(JsonElement o, string n) { var e = Get(o, n); double v = double.NaN; if (e.ValueKind == JsonValueKind.Number ? !e.TryGetDouble(out v) : e.ValueKind != JsonValueKind.String || !double.TryParse(e.GetString(), System.Globalization.NumberStyles.Float, Geo.Inv, out v)) v = double.NaN; Need(double.IsFinite(v), $"\"{n}\" is not a number."); return v; }
    Trial T(JsonElement o, string n) { var d = D(o, n); Need(d == Math.Floor(d) && d >= 0 && d < Trials.Count, $"There is no trial {F(d)}; there are 0 to {Trials.Count - 1}."); return Trials[(int)d]; }
    static List<JsonElement> List(JsonElement o, string n) { var e = Get(o, n); if (e.ValueKind == JsonValueKind.String) try { using var q = JsonDocument.Parse(e.GetString()!); e = q.RootElement.Clone(); } catch (JsonException) { } Need(e.ValueKind == JsonValueKind.Array, $"\"{n}\" is not a list."); var l = e.EnumerateArray().ToList(); Need(l.Count <= 500, $"\"{n}\": at most 500."); return l; }

    /// <summary>Does what the model asked for. InvalidDataException = tell the model what was wrong.</summary>
    public string Do(string tool, JsonElement o)
    {
        switch (tool)
        {
            case "ground_levels":
                { var p = Present.K.Pr; double f = Math.Max(D(o, "from"), p.Start), t = Math.Min(D(o, "to"), p.End), s = D(o, "step"); Need(f < t, $"The stations must lie between {F(p.Start)} and {F(p.End)}, the first before the last."); Need(s > 0, "The step must be above 0."); s = Math.Max(s, (t - f) / (Rows - 2)); return $"Step {F(s)} m (station, ground, design, design minus ground)\n" + Levels(f, t, s); }
            case "try_profile":
                {
                    Need(!Full, $"All {Most} trials are used. Call propose, or answer in text."); var t = T(o, "base"); var old = t.K.Pr; double f = D(o, "from"), e = D(o, "to"); Need(f <= e, "'from' is after 'to'."); var add = List(o, "pvis").Select(x => new Pvi(D(x, "station"), D(x, "level"), D(x, "curve"))).ToList();
                    foreach (var q in add) { Need(q.S >= f - .01 && q.S <= e + .01, $"The PVI at {F(q.S)} is outside the changed part {F(f)} to {F(e)}."); Need(q.L >= 0, $"The curve at {F(q.S)} has a negative length."); if (Ground(t.K, q.S) is { } g) Need(Math.Abs(q.Z - g) <= 150, $"The PVI at {F(q.S)} is {F(Math.Abs(q.Z - g), 0)} m away from the ground."); else Need(Math.Abs(q.Z) < 9000, $"The level at {F(q.S)} is not possible."); }
                    var v = old.V.Where(x => x.S < f - .01 || x.S > e + .01).Concat(add).OrderBy(x => x.S).ToArray(); Need(v.Length >= 2 && Math.Abs(v[0].S - old.Start) < .02 && Math.Abs(v[^1].S - old.End) < .02, $"The first PVI must stay at station {F(old.Start, 3)} and the last at {F(old.End, 3)}."); v[0] = v[0] with { S = old.Start, L = 0 }; v[^1] = v[^1] with { S = old.End, L = 0 }; Need(v.Length <= 2000, "Too many PVIs."); for (int i = 1; i < v.Length; i++) Need(v[i].S - v[i - 1].S >= 1, $"Two PVIs lie less than 1 m apart at {F(v[i].S)}.");
                    var pr = new Profile(v); Need(pr.Valid, string.Join(" ", pr.Errors)); var n = Add(t.Road with { Pvis = v }, t.Rules, t.Shift, t.Bent); return $"TRIAL {n.No}\n" + Result(n, f, e) + Left();
                }
            case "try_radii" when radii:
                {
                    Need(!Full, $"All {Most} trials are used. Call propose, or answer in text."); var t = T(o, "base"); var pis = (Pi[])t.Road.Pis.Clone(); var l = List(o, "radii"); Need(l.Count > 0, "\"radii\" is empty."); foreach (var x in l) { double i = D(x, "pi"), rad = D(x, "radius"); Need(i == Math.Floor(i) && i > 1 && i < pis.Length, $"There is no curve at PI {F(i)}."); Need(rad >= 5 && rad <= 100000, $"PI {F(i)}: the radius must be from 5 to 100000 m."); pis[(int)i - 1] = pis[(int)i - 1] with { R = rad }; }
                    var road = t.Road with { Pis = pis }; var al = Alignment.Of(road); Need(al.Errors.Count == 0, string.Join(" ", al.Errors.Select(x => x.Contains('"') ? "The curves do not fit." : x))); double M(double s) => Math.Abs(s - t.K.Al.End) < .01 ? al.End : Math.Abs(s - t.K.Al.Start) < .01 ? al.Start : al.Project(t.K.Al.At(s, 0)).S;
                    var v = t.Road.Pvis.OrderBy(p => p.S).Select(p => p with { S = M(p.S) }).ToArray(); for (int i = 1; i < v.Length; i++) Need(v[i].S - v[i - 1].S >= 1, "With this radius two PVIs of the profile would fall together."); var pr = new Profile(v); Need(pr.Valid, "The vertical curves do not fit on the shorter road: " + string.Join(" ", pr.Errors)); var rules = t.Rules.Select(q => q with { From = M(q.From), To = M(q.To) }).ToArray(); var was = Present.K.Al; double shift = Enumerable.Range(0, 1001).Select(i => was.At(was.Start + (was.End - was.Start) * i / 1000, 0)).Max(p => Math.Abs(al.Project(p).Off));
                    var n = Add(road with { Pvis = v }, rules, shift, true); return $"TRIAL {n.No}\n" + Result(n, pr.Start, pr.End) + Left();
                }
            case "propose":
                { var t = T(o, "trial"); Need(t.No > 0, "Trial 0 is the present design. If it is the best, answer in text."); Need(t.K.Cor != null, "The corridor of this trial could not be built, so it cannot be used."); var bad = t.Broken(); Need(bad.Count == 0, "This trial cannot be used. " + string.Join(" ", bad)); var w = Get(o, "why"); Why = w.ValueKind == JsonValueKind.String ? w.GetString()!.Trim() : ""; Chosen = t; return "Shown to the engineer."; }
            default: throw new InvalidDataException($"There is no tool \"{tool}\". There are: {string.Join(", ", Tools().Select(x => x.Name))}.");
        }
    }
    string Left() => $"{Most + 1 - Trials.Count} trial(s) left.\n";

    /// <summary>Works until a trial is proposed or the model only talks. Returns its last words.</summary>
    public async Task<string> Work(Brain brain, string first, Action<string> tell, CancellationToken stop, int turns = 30)
    {
        tell("Thinking..."); var r = await brain.Say(first, Array.Empty<ToolAnswer>(), stop); bool asked = false; for (int i = 1; ; i++)
        {
            stop.ThrowIfCancellationRequested(); if (r.Calls.Count == 0)
            {
                if (Trials.Count == 1 || asked) return r.Text; asked = true; tell("Asking for a clear answer..."); r = await brain.Say("If you recommend one of the trials, call propose with its number now. If you recommend no change, say so in text.", Array.Empty<ToolAnswer>(), stop); if (r.Calls.Count == 0) return r.Text; continue;
            }
            if (r.Text != "") tell(r.Text); var o = new List<ToolAnswer>(); foreach (var c in r.Calls)
            {
                stop.ThrowIfCancellationRequested(); if (Chosen != null) { o.Add(new(c.Id, c.Name, "The work has ended.", true)); continue; } int was = Trials.Count; string s; bool bad = false; try { s = await Task.Run(() => Do(c.Name, c.Args), stop); } catch (InvalidDataException e) { s = e.Message; bad = true; }
                o.Add(new(c.Id, c.Name, s, bad)); if (bad) tell("Not possible: " + s); else if (Trials.Count > was) { var t = Trials[^1]; tell($"Trial {t.No}: {t.R.Count} remark(s), cut {t.Cut.ToString("#,##0", Geo.Inv)} m3, fill {t.Fill.ToString("#,##0", Geo.Inv)} m3" + (t.Broken().Count > 0 ? ", breaks a fixed level" : "")); }
            }
            if (Chosen != null) return Why; if (i >= turns) throw new InvalidDataException($"The helper made no proposal in {turns} steps, so it was stopped. Nothing was changed. Try a simpler wish or another model (AISETTINGS)."); tell("Thinking..."); r = await brain.Say(null, o, stop);
        }
    }
}

public sealed partial class Doc
{
    /// <summary>Builds and checks other versions of a road beside the screen; what it needs from the document is taken now.</summary>
    public Func<Road, (RoadCalc, RoadReport)> Trier(Road road, string[] a)
    {
        var eg = Surf; var open = OpeningsOf(road); var nets = P.Networks.ToArray(); var names = TargetNames(road).ToDictionary(n => n, n => { try { return SurfaceBy(n); } catch (InvalidDataException) { return null; } });
        return r => { var k = new RoadCalc(r, eg, () => open, n => names.GetValueOrDefault(n)); return (k, Check(k, nets, a)); };
    }
    /// <summary>Why the radii of a road cannot be changed without moving other things by hand; null when they can.</summary>
    public string? Pinned(Road r)
    {
        var l = new List<string>(); void A(bool b, string t) { if (b) l.Add(t); } A(P.Junctions.Any(j => j.Main == r.Name || j.Side == r.Name), "intersections"); A(r.Equations.Length > 0, "station equations"); A(r.Offsets.Length > 0, "offset lines"); A(r.Regions.Length > 0, "regions"); A(r.Super.Length > 0, "superelevation"); A(r.Marks.Length > 0, "marks in the profile"); A(r.Samples != null, "sample lines"); return l.Count == 0 ? null : string.Join(", ", l);
    }
}
