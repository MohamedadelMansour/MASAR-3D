using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Masar.App;
using Masar.Core;

/// <summary>The design helper with invented models: no real one is asked here.</summary>
public class AdvisorTests
{
    static readonly string[] Check = { "0.5", "50", "0.5", "2.5", "1", "0.3" };
    static Doc Make(Func<Road, Road>? f = null, bool bend = false)
    {
        var d = new Doc(); var r = new Road("Secret road", bend ? new Pi[] { new(330000, 3325000), new(330500, 3325000, 100), new(330900, 3325400) } : new Pi[] { new(330000, 3325000), new(331000, 3325000) }) { Speed = 60, Section = new Assembly { LaneWidth = 4, LaneSlope = 2, ShoulderWidth = 1, ShoulderSlope = 4, Pavement = 0, FillSlope = 2, CutSlope = 1, DitchDepth = 0 } }; var end = Alignment.Of(r).End; r = r with { Pvis = new Pvi[] { new(0, 13), new(500, 13), new(end, 13) } };
        d.Edit("x", p => { p.Roads.Add(f?.Invoke(r) ?? r); for (int i = -2; i <= 12; i++) for (int j = -3; j <= 8; j++) p.Points.Add(new($"P{i}_{j}", 3325000 + j * 100, 330000 + i * 100, 10, "")); p.SurfaceOn = true; p.MaxEdge = 0; }); d.Active = 0; Assert.NotNull(d.Surf); return d;
    }
    static RoadDesk Desk(Doc d, bool radii = false, params LevelRule[] rules) => new(d.P.Roads[0], Check, radii, rules, d.Trier(d.P.Roads[0], Check));
    static JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone(); static string Bad(RoadDesk k, string tool, string s) => Assert.Throws<InvalidDataException>(() => k.Do(tool, J(s))).Message;
    const string Lower = """{"base":0,"from":100,"to":900,"pvis":[{"station":500,"level":10.5,"curve":100}]}""";

    [Fact]
    public void Trials_AreMeasuredByTheProgram_AndTheProjectStays()
    {
        var d = Make(); var was = d.P; var k = Desk(d); var s = k.Do("try_profile", J(Lower)); Assert.Equal(2, k.Trials.Count); var t = k.Trials[1]; var own = Corridor.Build(d.P.Roads[0] with { Pvis = new Pvi[] { new(0, 13), new(500, 10.5, 100), new(1000, 13) } }, d.Surf!); Assert.Equal(own.Volumes[^1].CumFill, t.Fill, 6); Assert.True(t.Fill < k.Present.Fill);
        Assert.Contains("TRIAL 1", s); Assert.Contains("sag K 100", s); Assert.Contains("15 trial(s) left", s); Assert.Same(was, d.P); Assert.Equal(13, d.P.Roads[0].Pvis[1].Z); Assert.True(k.Present.R.Flat.Count > 0 || k.Present.R.Count > 0); k.Do("propose", J("""{"trial":1,"why":"less fill"}""")); Assert.Same(t, k.Chosen); Assert.Equal("less fill", k.Why);
    }
    [Fact]
    public void Facts_HaveNoNamesOrCoordinates()
    {
        var d = Make(r => r with { ProfileName = "Client X", Offsets = new[] { new OffsetLine("Villa Y", 5) }, Section = r.Section }, true); var f = Desk(d, true).Facts("less fill"); foreach (var x in new[] { "Secret", "Client", "Villa", "3325", "3300", "3305", "3309" }) Assert.DoesNotContain(x, f); Assert.Contains("less fill", f); Assert.Contains("45 left, R 100", f); Assert.Contains("0, 10, 13, 3", f); Assert.Contains("below the 123 m minimum".Replace("123", DesignCheck.MinRadius(60).ToString("0")), f);
        Assert.Contains("\"a remark with a name".TrimStart('"'), Desk(Make(r => { var m = r.Section; return r with { Section = m with { Right = m.Parts(true).Select(p => p with { Level = "surface:Villa Z" }).ToArray() } }; })).Facts("x"));
    }
    [Fact]
    public void WrongInput_IsToldToTheModel()
    {
        var k = Desk(Make()); Assert.Contains("There is no trial 3", Bad(k, "try_profile", Lower.Replace("\"base\":0", "\"base\":3"))); Assert.Contains("\"pvis\" is missing", Bad(k, "try_profile", """{"base":0,"from":1,"to":2}""")); Assert.Contains("outside the changed part", Bad(k, "try_profile", Lower.Replace("500", "950"))); Assert.Contains("overlap", Bad(k, "try_profile", """{"base":0,"from":100,"to":900,"pvis":[{"station":400,"level":12,"curve":300},{"station":500,"level":12.5,"curve":300}]}"""));
        Assert.Contains("must stay at station 0", Bad(k, "try_profile", """{"base":0,"from":0,"to":600,"pvis":[{"station":500,"level":12,"curve":0}]}""")); Assert.Contains("away from the ground", Bad(k, "try_profile", Lower.Replace("10.5", "1050"))); Assert.Contains("not a number", Bad(k, "try_profile", Lower.Replace("10.5", "\"NaN\""))); Assert.Contains("There is no tool", Bad(k, "try_radii", "{}")); Assert.Contains("no tool", Bad(k, "delete_all", "{}")); Assert.Contains("Trial 0 is the present", Bad(k, "propose", """{"trial":0,"why":""}""")); Assert.Contains("missing", Bad(k, "try_profile", "[1]")); Assert.Single(k.Trials);
        k.Do("try_profile", J(Lower.Replace("10.5", "\"10.5\""))); Assert.Equal(2, k.Trials.Count); for (int i = 0; i < 15; i++) k.Do("try_profile", J(Lower)); Assert.Contains("trials are used", Bad(k, "try_profile", Lower)); Assert.InRange(k.Do("ground_levels", J("""{"from":0,"to":1000,"step":0.01}""")).Split('\n').Length, 50, 85);
    }
    [Fact]
    public void FixedLevels_CannotBeProposedAway()
    {
        var k = Desk(Make(), false, new LevelRule(500, 500, 13, 0)); Assert.Contains("must be 13; it is off by", k.Do("try_profile", J(Lower))); Assert.Contains("cannot be used", Bad(k, "propose", """{"trial":1,"why":"x"}""")); Assert.Null(k.Chosen); Assert.Empty(k.Present.Broken());
        Assert.Contains("at least 11", Desk(Make(), false, new LevelRule(300, 600, 11, 1)).Do("try_profile", J(Lower))); Assert.Contains("Fixed levels broken: none", Desk(Make(), false, new LevelRule(300, 600, 10, 1), new LevelRule(0, 0, 13, 0)).Do("try_profile", J(Lower)));
    }
    [Fact]
    public void Radii_MoveTheProfileAlong()
    {
        var d = Make(null, true); var k = Desk(d, true, new LevelRule(d.Of(d.P.Roads[0]).Al.End, d.Of(d.P.Roads[0]).Al.End, 13, 0)); Assert.Contains("There is no curve at PI 1", Bad(k, "try_radii", """{"base":0,"radii":[{"pi":1,"radius":200}]}""")); var s = k.Do("try_radii", J("""{"base":0,"radii":[{"pi":2,"radius":200}]}""")); var t = k.Trials[1]; Assert.True(t.Bent); Assert.Equal(200, t.Road.Pis[1].R); Assert.Equal(100, d.P.Roads[0].Pis[1].R); Assert.Equal(t.K.Al.End, t.Road.Pvis[^1].S, 6); Assert.Empty(t.Broken());
        double e = 1 / Math.Cos(Math.PI / 8) - 1; Assert.InRange(t.Shift, 100 * e * .98, 100 * e * 1.02); Assert.True(t.K.Al.End < k.Present.K.Al.End); Assert.Contains("moved by up to 8.", s); Assert.ThrowsAny<InvalidDataException>(() => k.Do("try_radii", J("""{"base":0,"radii":[{"pi":2,"radius":5000}]}"""))); Assert.Null(d.Pinned(d.P.Roads[0])); Assert.Equal("superelevation", d.Pinned(d.P.Roads[0] with { Super = new[] { new SuperPoint(100, 2, 2) } }));
    }

    /// <summary>Answers requests one after the other and keeps them.</summary>
    sealed class Fake : IDisposable
    {
        readonly HttpListener l = new(); public readonly string Url; public readonly List<(string Path, JsonNode? Body, System.Collections.Specialized.NameValueCollection Head)> Got = new();
        public Fake(params (int Code, string Body)[] answers)
        {
            var s = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); s.Start(); int port = ((IPEndPoint)s.LocalEndpoint).Port; s.Stop(); Url = $"http://localhost:{port}"; l.Prefixes.Add(Url + "/"); l.Start(); _ = Task.Run(async () => { try { foreach (var (code, body) in answers) { var c = await l.GetContextAsync(); using var r = new StreamReader(c.Request.InputStream, Encoding.UTF8); var t = await r.ReadToEndAsync(); lock (Got) Got.Add((c.Request.Url!.PathAndQuery, t == "" ? null : JsonNode.Parse(t), c.Request.Headers)); c.Response.StatusCode = code; c.Response.ContentType = "application/json"; var b = Encoding.UTF8.GetBytes(body); await c.Response.OutputStream.WriteAsync(b); c.Response.Close(); } } catch (Exception) { } });
        }
        public void Dispose() => l.Close();
    }
    static (int, string) Ol(string content, params string[] calls) => (200, $$"""{"model":"m","message":{"role":"assistant","content":{{JsonSerializer.Serialize(content)}},"tool_calls":[{{string.Join(",", calls)}}]},"done":true,"done_reason":"stop","prompt_eval_count":100,"eval_count":7}"""); static string OlCall(string n, string a) => $$$"""{"function":{"name":"{{{n}}}","arguments":{{{a}}}}}""";
    static (int, string) Cl(string stop, params string[] blocks) => (200, $$"""{"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-6","content":[{{string.Join(",", blocks)}}],"stop_reason":"{{stop}}","stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":20,"cache_read_input_tokens":1000,"cache_creation_input_tokens":100} }"""); static string Use(string id, string n, string a) => $$"""{"type":"tool_use","id":"{{id}}","name":"{{n}}","input":{{a}},"caller":{"type":"direct"} }"""; const string Thought = """{"type":"thinking","thinking":"","signature":"c2lnbmVk"}""";
    static async Task<string> Fails(RoadDesk k, Brain b) => (await Assert.ThrowsAsync<InvalidDataException>(() => k.Work(b, "f", _ => { }, default))).Message;

    [Fact]
    public async Task Ollama_WorksThroughToAProposal()
    {
        using var s = new Fake(Ol("<think>hm</think>Trying", OlCall("try_profile", Lower), OlCall("nothing", "{}")), Ol("", OlCall("propose", JsonSerializer.Serialize("""{"trial":"1","why":"ردم أقل"}""")))); var k = Desk(Make()); using var b = new OllamaBrain(s.Url + "/", "m", k.Tools()); var log = new List<string>(); Assert.Equal("ردم أقل", await k.Work(b, "facts", log.Add, default)); Assert.Equal(1, k.Chosen!.No); Assert.Contains("Trying", log); Assert.Contains(log, x => x.StartsWith("Trial 1: ")); Assert.Equal((200, 14), (b.In, b.Out));
        Assert.Equal("/api/chat", s.Got[0].Path); var m = s.Got[1].Body!["messages"]!.AsArray(); Assert.Equal(new[] { "system", "user", "assistant", "tool", "tool" }, m.Select(x => (string)x!["role"]!)); Assert.StartsWith("ERROR: There is no tool", (string)m[4]!["content"]!); Assert.Equal(3, s.Got[0].Body!["tools"]!.AsArray().Count); Assert.False((bool)s.Got[0].Body!["stream"]!);
    }
    [Fact]
    public async Task Ollama_FaultsAreExplained()
    {
        using (var s = new Fake((404, """{"error":"model not found"}"""))) { var k = Desk(Make()); using var b = new OllamaBrain(s.Url, "zz", k.Tools()); Assert.Contains("ollama pull zz", await Fails(k, b)); } using (var s = new Fake((200, "<html>"))) { var k = Desk(Make()); using var b = new OllamaBrain(s.Url, "zz", k.Tools()); Assert.Contains("not from Ollama", await Fails(k, b)); }
        { var k = Desk(Make()); using var b = new OllamaBrain("http://localhost:1", "zz", k.Tools()); Assert.Contains("Nothing answers", await Fails(k, b)); Assert.Null(await OllamaBrain.Installed("http://localhost:1")); } Assert.Throws<InvalidDataException>(() => OllamaBrain.Address("file:///etc/passwd")); Assert.Equal("http://localhost:11434/", OllamaBrain.Address(" localhost:11434 ").ToString()); Assert.Throws<InvalidDataException>(() => OllamaBrain.Address("")); using (var s = new Fake((200, """{"models":[{"name":"qwen3:8b"}]}"""))) Assert.Equal(new[] { "qwen3:8b" }, await OllamaBrain.Installed(s.Url));
    }
    [Fact]
    public async Task Claude_SendsWhatTheServiceExpects()
    {
        using var s = new Fake(Cl("tool_use", Thought, """{"type":"text","text":"One try."}""", Use("t1", "try_profile", Lower), Use("t2", "propose", """{"trial":9,"why":"x"}""")), Cl("schema_enforcement_failed"), Cl("tool_use", Use("t3", "propose", """{"trial":1,"why":"Less fill."}"""))); var k = Desk(Make()); using var b = new ClaudeBrain("test-key", "claude-opus-5-6", "Medium", k.Tools(), s.Url); Assert.Equal("Less fill.", await k.Work(b, "facts", _ => { }, default)); Assert.Equal(1, k.Chosen!.No);
        var (path, q, head) = s.Got[0]; Assert.StartsWith("/v1/messages", path); Assert.Equal("Bearer test-key", head["Authorization"]); Assert.Contains("server-side-fallback-2026-07-01", head["anthropic-beta"]); Assert.Equal("claude-opus-5-6", (string)q!["model"]!); Assert.Equal("default", (string)q["fallbacks"]!); Assert.Equal("medium", (string)q["output_config"]!["effort"]!); foreach (var no in new[] { "thinking", "temperature", "tool_choice" }) Assert.Null(q[no]); foreach (var t in q["tools"]!.AsArray()) { Assert.True((bool)t!["strict"]!); Assert.False((bool)t["input_schema"]!["additionalProperties"]!); Assert.Equal("object", (string)t["input_schema"]!["type"]!); }
        var m = s.Got[1].Body!["messages"]!.AsArray(); Assert.Equal(3, m.Count); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Thought), m[1]!["content"]![0])); Assert.Equal("direct", (string)m[1]!["content"]![2]!["caller"]!["type"]!); var a = m[2]!["content"]!.AsArray(); Assert.Equal(new[] { "t1", "t2" }, a.Select(x => (string)x!["tool_use_id"]!)); Assert.True((bool)a[1]!["is_error"]!); Assert.True(JsonNode.DeepEquals(s.Got[1].Body, s.Got[2].Body)); Assert.True(JsonNode.DeepEquals(q["messages"]![0], m[0]));
        Assert.Equal((30, 60, 3000, 300), (b.In, b.Out, b.CacheRead, b.CacheWrite)); Assert.Equal((30 * 4 + 300 * 5 + 3000 * .2 + 60 * 20) / 1e6, b.Dollars()!.Value, 9);
    }
    [Fact]
    public async Task Claude_FaultsAreExplained_AndTheKeyIsNotRepeated()
    {
        async Task<string> F((int, string) answer, string model = "claude-opus-5-6") { using var s = new Fake(answer); var k = Desk(Make()); using var b = new ClaudeBrain("test-key", model, "Low", k.Tools(), s.Url); var t = await Fails(k, b); Assert.DoesNotContain("test-key", t); Assert.EndsWith("Nothing was changed.", t.Replace(" Try again.", "")); if (model == "other") { Assert.Null(s.Got[0].Body!["fallbacks"]); Assert.Null(b.Dollars()); } return t; } static (int, string) Er(int c, string m) => (c, $$"""{"type":"error","error":{"type":"x","message":"{{m}}"} }""");
        Assert.Contains("did not accept the key", await F(Er(401, "invalid x-api-key"))); Assert.Contains("no model \"other\"", await F(Er(404, "model"), "other")); Assert.Contains("limit of your account", await F(Er(429, "slow"))); Assert.Contains("overloaded", await F(Er(529, "o"))); Assert.Contains("has a fault", await F(Er(500, "o"))); Assert.Contains("(400): credit balance is too low", await F(Er(400, "credit balance is too low"))); Assert.Contains("declined", await F(Cl("refusal"))); Assert.Contains("not complete (max_tokens)", await F(Cl("max_tokens", Use("t", "propose", "{}"))));
        { var k = Desk(Make()); using var b = new ClaudeBrain("test-key", "m", "Low", k.Tools(), "http://localhost:1"); Assert.Contains("No connection", await Fails(k, b)); }
    }
    sealed class Script : Brain { readonly Queue<Reply> q; public List<string?> Words = new(); public Script(params Reply[] r) => q = new(r); public override Task<Reply> Say(string? w, IReadOnlyList<ToolAnswer> a, CancellationToken stop) { Words.Add(w); return Task.FromResult(q.Count > 1 ? q.Dequeue() : q.Peek()); } }
    [Fact]
    public async Task Work_EndsInEveryCase()
    {
        static Reply R(string t, params (string N, string A)[] c) => new(t, c.Select(x => new ToolCall("", x.N, J(x.A))).ToList()); var k = Desk(Make()); Assert.Equal("All good.", await k.Work(new Script(R("All good.")), "f", _ => { }, default)); Assert.Null(k.Chosen); var b = new Script(R("", ("try_profile", Lower)), R("Trial 1 is better."), R("", ("propose", """{"trial":1,"why":"y"}"""))); Assert.Equal("y", await Desk(Make()).Work(b, "f", _ => { }, default)); Assert.Equal(3, b.Words.Count); Assert.Contains("call propose", b.Words[2]);
        Assert.Contains("no proposal in 30 steps", (await Assert.ThrowsAsync<InvalidDataException>(() => Desk(Make()).Work(new Script(R("", ("nothing", "{}"))), "f", _ => { }, default))).Message); using var stop = new CancellationTokenSource(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Desk(Make()).Work(new Script(R("", ("nothing", "{}"))), "f", _ => stop.Cancel(), stop.Token));
    }
}
