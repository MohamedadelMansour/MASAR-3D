using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>The key of the design helper: locked by Windows for this user, in a file of its own beside the settings. Elsewhere it is only remembered until the program closes.</summary>
public static class KeySafe
{
    static string? now; static string Place => Path.Combine(Prefs.Dir, "assistant.key");
    public static string? Get()
    {
        if (now != null) return now; if (!OperatingSystem.IsWindows()) return null; try { return now = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Place), null, DataProtectionScope.CurrentUser)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
    }
    /// <summary>False when it could not be stored for the next time.</summary>
    public static bool Set(string key)
    {
        now = key; if (!OperatingSystem.IsWindows()) return false; try { Directory.CreateDirectory(Prefs.Dir); File.WriteAllBytes(Place, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser)); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return false; }
    }
    public static void Forget() { now = null; try { File.Delete(Place); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidDataException($"The key could not be deleted. Delete this file by hand: {Place}"); } }
}

/// <summary>Design helper: a language model suggests changes of a road, the program measures them, the user decides.</summary>
public sealed partial class MainWindow
{
    const string OnClaude = "Claude (internet, your own key)", OnOllama = "Ollama (a model on this computer)"; static bool Claude => Prefs.Get("AI_ON", OnClaude) == OnClaude;
    static string ClaudeModel { get { var m = Prefs.Get("AI_OTHER", "").Trim(); return m != "" ? m : Prefs.Get("AI_MODEL", ClaudeBrain.Models[0].Id); } }

    async Task<bool> AiSettings()
    {
        var address = Prefs.Get("AI_URL", OllamaBrain.Local); var have = await OllamaBrain.Installed(address); var now = Prefs.Get("AI_LOCAL", ""); bool stored = KeySafe.Get() != null, env = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is { Length: > 0 };
        return await Until("Settings of the design helper", async () =>
        {
            var f = new List<Dlg.F> { Ch("Runs on", Prefs.Get("AI_ON", OnClaude), OnClaude, OnOllama), Ch("Claude model", Prefs.Get("AI_MODEL", ClaudeBrain.Models[0].Id), ClaudeBrain.Models.Select(m => m.Id).ToArray()), Tx("Another Claude model (empty = none)", Prefs.Get("AI_OTHER", "")), Ch("How long Claude thinks", Prefs.Get("AI_EFFORT", "Medium"), "Low", "Medium", "High"), new("Claude API key", "", null, false) { Hidden = true }, Ch("Before sending to the internet", Prefs.Get("AI_ASK", "Show me the text"), "Show me the text", "Send without asking"), Tx("Address of Ollama", address), have is { Count: > 0 } ? Ch("Ollama model", now, (have.Contains(now) || now == "" ? have : have.Append(now)).ToArray()) : Tx("Ollama model", now) }; if (stored) f.Add(Ch("Stored key", "Keep", "Keep", "Delete"));
            var r = await Dlg.Form(this, "Settings of the design helper", "Claude is paid by use with your own key from platform.claude.com; numbers of the road are sent to Anthropic. Ollama is free and works without internet, but small models plan worse. " + (stored ? "A key is stored; leave the box empty to keep it." : env ? "The key in ANTHROPIC_API_KEY is used unless you enter one." : "No key is stored yet.") + (have == null ? "\nOllama does not answer at the address below." : have.Count == 0 ? "\nOllama has no model yet. Get one that can use tools, for example: ollama pull qwen3" : ""), f.ToArray()); if (r == null) return false;
            var url = OllamaBrain.Address(r[6]).ToString().TrimEnd('/'); var key = r[4].Trim(); address = url; now = r[7].Trim(); foreach (var (k, v) in new[] { ("AI_ON", r[0]), ("AI_MODEL", r[1]), ("AI_OTHER", r[2].Trim()), ("AI_EFFORT", r[3]), ("AI_ASK", r[5]), ("AI_URL", url), ("AI_LOCAL", now) }) Prefs.Set(k, v);
            if (stored && r[8] == "Delete") { KeySafe.Forget(); stored = false; Say("The stored key is deleted."); } if (key != "") { Need(key.All(c => c > ' ' && c < 127), "This is not a key: it has spaces or other characters."); Say(KeySafe.Set(key) ? "The key is stored, locked by Windows for your user only." : "The key could not be stored; it is remembered until Masar closes."); stored = true; }
            Need(r[0] == OnClaude || now != "", "Choose the model of Ollama."); return true;
        });
    }

    void RegisterAi()
    {
        cmd.Tips["AISETTINGS"] = "Claude or a model on this computer, and its key, for the design helper"; cmd.Tips["AIDESIGN"] = "An AI helper proposes a better profile or radii; Masar measures it and you decide";
        cmd.Add("AISETTINGS", "ASSISTANTSETTINGS", async () => { NotForKids(); if (await AiSettings()) Say($"The design helper runs on {(Claude ? ClaudeModel : Prefs.Get("AI_LOCAL", "") + " in Ollama")}."); });
        cmd.Add("AIDESIGN", "AI ASSISTANT DESIGNHELPER", async () =>
        {
            NotForKids(); var k = Al(); var road = k.Road; Need(doc.Surf != null, "Build a ground surface first."); Need(road.Pvis.Length > 1 && k.Pr.Valid, road.Pvis.Length > 1 ? string.Join(" ", k.Pr.Errors) : "The helper improves a design; make a first one with PROFILEFIT, SUGGEST or PROFILECHEAPEST."); Need(k.GroundLine.Any(g => !double.IsNaN(g.Z)), "The alignment does not cross the surface.");
            if (Claude ? KeySafe.Get() == null && Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is null or "" : Prefs.Get("AI_LOCAL", "") == "") { Say("The design helper has to be set up first."); if (!await AiSettings()) return; Need(!Claude || KeySafe.Get() != null || Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is { Length: > 0 }, "Claude needs a key (AISETTINGS)."); }
            var pinned = doc.Pinned(road); var key = "AI_" + road.Name + "_"; const string only = "Profile only", both = "Profile and radii of curves"; string[] r = Array.Empty<string>(); var rules = new List<LevelRule>(); if (!await Until("Design helper", async () =>
            {
                var cross = doc.P.Junctions.Where(j => j.Main == road.Name || j.Side == road.Name).ToList(); r = await Ask($"Design helper: {road.Name}", $"Runs on {(Claude ? ClaudeModel : Prefs.Get("AI_LOCAL", "") + " in Ollama")} (AISETTINGS). Write what you want in Arabic or English. Remarks are counted with the values last used in DESIGNCHECK." + (cross.Count > 0 ? $"\nThe level at {cross.Count} intersection(s) is kept." : "") + (pinned == null ? "" : $"\nRadii stay as they are, because these would have to move with them: {pinned}.") + "\nLevels to respect, for example: 0+250 = 12.5; 1+100 > 14; 0+300 to 0+500 > 11",
                    new("AI_WISH", "What do you want?", "Remove the remarks, then reduce the earthwork.", null, false), O(key + "WHAT", "May change", pinned == null ? new[] { only, both } : new[] { only }), O(key + "ENDS", "Levels at the two ends", "Keep the present ones", "May change"), new(key + "LEV", "Levels to respect", "", null, false)); Need(r[0].Trim() != "", "Write what you want."); Need(r[0].Length <= 4000, "That is too long; at most 4000 characters.");
                rules = Economy.Rules(r[3], x => Sta(x, "Levels", k.Al)).ToList(); foreach (var q in rules) Need(q.To >= k.Pr.Start && q.From <= k.Pr.End, $"The level {Ui.N(q.Z)} is outside the profile."); foreach (var j in cross) { var s = k.Al.Project(j.At).S; if (k.Pr.ZAt(s) is { } z) rules.Add(new(s, s, z, 0)); } if (r[2][0] == 'K') { rules.Add(new(k.Pr.Start, k.Pr.Start, k.Pr.V[0].Z, 0)); rules.Add(new(k.Pr.End, k.Pr.End, k.Pr.V[^1].Z, 0)); } return true;
            })) return;
            var check = new[] { ("DC_FLAT", "0.5"), ("DC_RAIN", "50"), ("DC_TEX", "0.5"), ("DC_FILM", "2.5"), ("DC_TOP", "1"), ("DC_BED", "0.3") }.Select(x => S(Math.Max(0, Prefs.Num(x.Item1, D(x.Item2))))).ToArray(); var was = doc.P; var trier = doc.Trier(road, check); Say("Measuring the present design..."); var desk = await Task.Run(() => new RoadDesk(road, check, r[1] == both, rules.ToArray(), trier)); var facts = desk.Facts(r[0]);
            bool away = Claude || !OllamaBrain.Address(Prefs.Get("AI_URL", OllamaBrain.Local)).IsLoopback; if (away && Prefs.Get("AI_ASK", "Show me the text") != "Send without asking")
            {
                int go = await Dlg.Read(this, "This text will be sent", (Claude ? "To Anthropic, with your key. You pay for what is used." : "To the computer at " + Prefs.Get("AI_URL", "") + ".") + " No names of the project, the road or files, no coordinates and no drawing. Results of the trials follow, with the same kind of numbers.", facts, "Send", "Send, and do not ask again", "Cancel"); if (go is not (0 or 1)) return; if (go == 1) Prefs.Set("AI_ASK", "Send without asking");
            }
            using Brain brain = Claude ? new ClaudeBrain(KeySafe.Get(), ClaudeModel, Prefs.Get("AI_EFFORT", "Medium"), desk.Tools()) : new OllamaBrain(Prefs.Get("AI_URL", OllamaBrain.Local), Prefs.Get("AI_LOCAL", ""), desk.Tools()); string? words; try { words = await Dlg.Work(this, "Design helper", (tell, stop) => desk.Work(brain, facts, tell, stop)); }
            finally { if (brain.In + brain.Out > 0) Say($"Used {brain.In + brain.CacheRead + brain.CacheWrite:#,##0} tokens in and {brain.Out:#,##0} out" + ((brain as ClaudeBrain)?.Dollars() is { } usd ? $", about ${usd.ToString("0.000", Geo.Inv)} at the list prices of December 2026." : ".")); }
            if (words == null) { Say("Stopped. Nothing was changed."); return; } Need(ReferenceEquals(was, doc.P), "The project was changed in the meantime. Start again."); if (desk.Chosen is not { } t) { await Dlg.Read(this, "Design helper", "The helper proposes no change.", words == "" ? "(It said nothing more.)" : words, "Close"); return; }
            await AiShow(road, desk, t, check);
        });
    }
    async Task AiShow(Road road, RoadDesk desk, Trial t, string[] check)
    {
        var o = desk.Present; var rows = new List<string[]>(); string V(double x) => x.ToString("#,##0", Geo.Inv); string F2(double x) => x.ToString("0.00", Geo.Inv); void Row(string n, double x, double y, Func<double, string> f) => rows.Add(new[] { n, f(x), f(y), f(y - x) }); var (oc, of) = o.Deep(); var (nc, nf) = t.Deep();
        Row("Remarks on the geometry", o.R.Shape.Count, t.R.Shape.Count, V); Row("Flat stretches", o.R.Flat.Count, t.R.Flat.Count, V); Row("Stretches with too much water", o.R.Wet.Count, t.R.Wet.Count, V); Row("Pipes without enough cover", o.R.Shallow.Count, t.R.Shallow.Count, V); Row("Cut m3", o.Cut, t.Cut, V); Row("Fill m3", o.Fill, t.Fill, V); Row("Steepest grade %", o.Steep, t.Steep, F2); Row("Deepest cut at the centre m", oc.H, nc.H, F2); Row("Highest fill at the centre m", of.H, nf.H, F2); Row("PVIs", o.K.Pr.V.Length, t.K.Pr.V.Length, V); if (t.Bent) { Row("Length m", o.K.Al.End - o.K.Al.Start, t.K.Al.End - t.K.Al.Start, F2); rows.Add(new[] { "Centre line moves by up to m", "", F2(t.Shift), "" }); }
        List<string[]> Left(Trial x) => x.R.Shape.Concat(x.R.Flat.Select(q => $"{x.K.Al.Sta(q.From)} to {x.K.Al.Sta(q.To)}: least slope {F2(q.Least)}%")).Concat(x.R.Wet.Select(q => $"{x.K.Al.Sta(q.From)} to {x.K.Al.Sta(q.To)}: water up to {Ui.N(q.Depth, 1)} mm")).Concat(x.R.Shallow.Select(q => $"{x.K.Al.Sta(q.S)}: {q.Pipe} is {F2(q.Top)} m below the surface")).Concat(x.R.Note != "" ? new[] { x.R.Note } : Array.Empty<string>()).Select(q => new[] { x == t ? "Proposed" : "Present", q }).ToList();
        var bends = Enumerable.Range(1, Math.Max(0, road.Pis.Length - 2)).Where(i => road.Pis[i].R != t.Road.Pis[i].R).Select(i => new[] { (i + 1).ToString(Geo.Inv), Ui.N(road.Pis[i].R), Ui.N(t.Road.Pis[i].R) }).ToList();
        await ShowTable($"{road.Name}: proposal of the design helper", ("Compared, measured by Masar", new[] { "Item", "Present", "Proposed", "Difference" }, rows), ("Radii", new[] { "PI", "Present", "Proposed" }, bends), ("PVIs", new[] { "Station", "Level", "Curve m" }, t.K.Pr.V.Select(v => new[] { t.K.Al.Sta(v.S), F2(v.Z), Ui.N(v.L) }).ToList()), ("Remarks that stay", new[] { "Design", "Remark" }, Left(t).Concat(Left(o)).ToList()));
        string warn = t.R.Count > o.R.Count ? $"WARNING: it has {t.R.Count} remark(s), the present design has {o.R.Count}.\n" : t.R.Count == o.R.Count && t.Cut + t.Fill > o.Cut + o.Fill + 1 ? $"WARNING: it has as many remarks as the present design and {V(t.Cut + t.Fill - o.Cut - o.Fill)} m3 more cut and fill together.\n" : ""; const string use = "Use it", aside = "Keep it beside"; var ways = t.Bent ? new[] { use, "Forget it" } : new[] { use, aside, "Forget it" };
        int w = await Dlg.Read(this, "Design helper", warn + $"Measured by Masar: remarks {o.R.Count} to {t.R.Count}, cut {V(o.Cut)} to {V(t.Cut)} m3, fill {V(o.Fill)} to {V(t.Fill)} m3. The words below are the helper's own and may be wrong. The engineer is responsible for the design." + (t.Bent ? " The radii change too: check the right of way and what lies beside the road. Other profiles kept beside this one are not moved." : " If you use it, the present design stays beside it (PROFILES).") + " Undo takes it back.", desk.Why == "" ? "(It gave no reason.)" : desk.Why, ways); if (w < 0 || ways[w] == "Forget it") { Say("Nothing was changed."); return; }
        var taken = road.Others.Select(x => x.Name).Append(road.ProfileName ?? "Design").ToHashSet(StringComparer.OrdinalIgnoreCase); var name = "Helper"; for (int i = 2; taken.Contains(name); i++) name = $"Helper {i}"; var v = t.Road.Pvis;
        if (ways[w] == aside) doc.SetRoad("Design helper", x => x with { Others = x.Others.Append(new(name, v)).ToArray() }); else if (t.Bent) doc.SetRoad("Design helper", x => x with { Pis = t.Road.Pis, Pvis = v }); else doc.SetRoad("Design helper", x => x with { Pvis = v, ProfileName = name, Others = x.Others.Append(new(x.ProfileName ?? "Design", x.Pvis)).ToArray() }); prof.Fit(); views.SelectedIndex = 2; Say(ways[w] == aside ? $"Kept as \"{name}\" (PROFILES)." : t.Bent ? "The new radii and profile are in use." : $"In use: {name}, {v.Length} PVIs.");
    }
    static void NotForKids()
    {
#if KIDS
        throw new InvalidDataException("This tool is not in the edition for children.");
#endif
    }
}
