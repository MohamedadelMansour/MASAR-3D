using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
namespace Masar.App;

/// <summary>Claude, through the official library, with the user's own key.</summary>
public sealed class ClaudeBrain : Brain
{
    public const string Host = "api.anthropic.com";
    /// <summary>Models offered in the settings; another name can be typed there. Prices in dollars per million tokens: in, out, read from the cache (December 2026).</summary>
    public static readonly (string Id, double In, double Out, double Read)[] Models = { ("claude-opus-5-6", 4, 20, .2), ("claude-sonnet-5-6", 2, 10, .1), ("claude-haiku-5-5", .1, .5, double.NaN) };
    /// <summary>Models whose refused requests may be answered by another model in the same call.</summary>
    static readonly string[] Backed = { "claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-6", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-6", "claude-sonnet-5-5" };
    readonly AnthropicClient client; readonly string model, effort; readonly List<BetaMessageParam> talk = new(); readonly List<BetaToolUnion> tools;
    /// <summary>Without a key the library looks for one itself (ANTHROPIC_API_KEY, or a sign-in of the ant program).</summary>
    public ClaudeBrain(string? key, string model, string effort, IEnumerable<ToolSpec> tools, string? url = null)
    {
        this.model = model; this.effort = effort; client = key == null ? new() : new() { ApiKey = key }; if (url != null) client = (AnthropicClient)client.WithOptions(o => o with { BaseUrl = url, MaxRetries = 0 });
        this.tools = tools.Select(t => (BetaToolUnion)new BetaTool { Name = t.Name, Description = t.Description, Strict = true, InputSchema = InputSchema.FromRawUnchecked(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(t.Schema)!) }).ToList();
    }
    public override void Dispose() => client.Dispose();
    public override async Task<Reply> Say(string? words, IReadOnlyList<ToolAnswer> answers, CancellationToken stop)
    {
        var part = answers.Select(a => (BetaContentBlockParam)new BetaToolResultBlockParam { ToolUseID = a.Id, Content = a.Text, IsError = a.Error }).ToList(); if (words != null) part.Add(new BetaTextBlockParam { Text = words }); talk.Add(new BetaUserMessageParam { Content = part });
        for (int go = 0; ; go++)
        {
            var m = await Send(stop); var u = m.Usage; In += u.InputTokens; Out += u.OutputTokens; CacheRead += u.CacheReadInputTokens ?? 0; CacheWrite += u.CacheCreationInputTokens ?? 0; var why = m.StopReason?.Raw();
            if (why == "schema_enforcement_failed" && go == 0) continue; // this answer is thrown away; asking again can succeed
            if (why == "refusal") throw new InvalidDataException("Claude declined this request." + ((m.StopDetails?.Value as BetaRefusalStopDetails)?.Explanation is { Length: > 0 } x ? " " + x : "") + " Nothing was changed.");
            if (why is not ("tool_use" or "end_turn" or "stop_sequence")) throw new InvalidDataException($"The answer of Claude was not complete ({why ?? "no reason given"}). Nothing was changed. Try again.");
            // sent back exactly as it came: the thinking in it is signed
            talk.Add(new BetaAssistantMessageParam { Content = m.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() }); var text = new List<string>(); var calls = new List<ToolCall>();
            foreach (var b in m.Content) if (b.TryPickText(out var t)) text.Add(t.Text); else if (b.TryPickToolUse(out var c)) calls.Add(new(c.ID, c.Name, JsonSerializer.SerializeToElement(c.Input))); if (why != "tool_use") calls.Clear(); return new(string.Join("\n", text).Trim(), calls);
        }
    }
    async Task<BetaMessage> Send(CancellationToken stop)
    {
        var p = new MessageCreateParams { Model = model, MaxTokens = 16000, System = System, Tools = tools, Messages = talk.ToList(), CacheControl = new BetaCacheControlEphemeral(), OutputConfig = new BetaOutputConfig { Effort = effort switch { "Low" => Effort.Low, "High" => Effort.High, _ => Effort.Medium } } }; if (Backed.Contains(model)) p = p with { Fallbacks = new Default(), Betas = ["server-side-fallback-2026-07-01"] };
        static InvalidDataException E(string s) => new(s + " Nothing was changed.");
        try { return await client.Beta.Messages.Create(p, stop); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw E("Claude did not answer in time."); }
        catch (AnthropicUnauthorizedException) { throw E("Claude did not accept the key. Enter it again in AISETTINGS."); }
        catch (AnthropicForbiddenException) { throw E("This key may not use the model, or Claude is not available from this place."); }
        catch (AnthropicNotFoundException) { throw E($"There is no model \"{model}\" for this key. Choose another in AISETTINGS."); }
        catch (AnthropicRateLimitException) { throw E("Too many requests, or the limit of your account is reached. Wait a little and try again."); }
        catch (AnthropicOverloadedException) { throw E("Claude is overloaded now. Try again in some minutes."); }
        catch (Anthropic5xxException) { throw E("Claude has a fault at the moment. Try again later."); }
        catch (AnthropicApiException e) { throw E($"Claude refused the request ({(int)e.StatusCode}): {Reason(e.ResponseBody)}"); }
        catch (AnthropicIOException) { throw E($"No connection to {Host}. Check the internet and the firewall."); }
        catch (AnthropicException e) { throw E("Claude could not be used: " + e.Message); }
    }
    static string Reason(string body) { try { return JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>() ?? "no reason given."; } catch (Exception e) when (e is JsonException or InvalidOperationException) { return "no reason given."; } }
    /// <summary>List price of what was used so far; null when the price of the model is not known.</summary>
    public double? Dollars() => Models.FirstOrDefault(m => m.Id == model) is { Id: not null } p && !double.IsNaN(p.Read) ? (In * p.In + CacheWrite * p.In * 1.25 + CacheRead * p.Read + Out * p.Out) / 1e6 : null;
}

/// <summary>A model that runs in Ollama, normally on this computer.</summary>
public sealed class OllamaBrain : Brain
{
    public const string Local = "http://localhost:11434"; readonly HttpClient http; readonly string model, url; readonly JsonArray talk = new(), tools = new();
    public OllamaBrain(string address, string model, IEnumerable<ToolSpec> tools)
    {
        var u = Address(address); url = u.ToString().TrimEnd('/'); this.model = model; http = new(new SocketsHttpHandler { UseProxy = !u.IsLoopback, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) }) { Timeout = Timeout.InfiniteTimeSpan }; // a model on a slow computer may think for many minutes; the user can stop it
        talk.Add(new JsonObject { ["role"] = "system", ["content"] = System }); foreach (var t in tools) this.tools.Add(new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = JsonNode.Parse(t.Schema) } });
    }
    public static Uri Address(string s) => Uri.TryCreate(s.Contains("://") ? s.Trim() : "http://" + s.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.UserInfo == "" ? u : throw new InvalidDataException($"The address of Ollama must look like {Local}.");
    /// <summary>Installed models; null when nothing answers there.</summary>
    public static async Task<List<string>?> Installed(string address)
    {
        try { var u = Address(address); using var h = new HttpClient(new SocketsHttpHandler { UseProxy = !u.IsLoopback, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(2) }; var j = await h.GetFromJsonAsync<JsonObject>(u.ToString().TrimEnd('/') + "/api/tags"); return j?["models"]?.AsArray().Select(m => m?["name"]?.GetValue<string>()).OfType<string>().ToList(); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or InvalidDataException) { return null; }
    }
    public override void Dispose() => http.Dispose();
    public override async Task<Reply> Say(string? words, IReadOnlyList<ToolAnswer> answers, CancellationToken stop)
    {
        foreach (var a in answers) { var o = new JsonObject { ["role"] = "tool", ["tool_name"] = a.Name, ["content"] = (a.Error ? "ERROR: " : "") + a.Text }; if (a.Id != "") o["tool_call_id"] = a.Id; talk.Add(o); } if (words != null) talk.Add(new JsonObject { ["role"] = "user", ["content"] = words });
        static InvalidDataException E(string s) => new(s + " Nothing was changed."); JsonObject j; try
        {
            using var r = await http.PostAsJsonAsync(url + "/api/chat", new JsonObject { ["model"] = model, ["stream"] = false, ["messages"] = talk.DeepClone(), ["tools"] = tools.DeepClone(), ["options"] = new JsonObject { ["num_ctx"] = 32768 } }, stop); var body = await r.Content.ReadAsStringAsync(stop);
            if (!r.IsSuccessStatusCode) { string? w = null; try { w = JsonNode.Parse(body)?["error"]?.GetValue<string>(); } catch (Exception e) when (e is JsonException or InvalidOperationException) { } if (r.StatusCode == HttpStatusCode.NotFound) throw E($"Ollama does not have the model \"{model}\". Get it with: ollama pull {model}"); throw E($"Ollama answered {(int)r.StatusCode}: {w ?? "no reason given"}."); } j = JsonNode.Parse(body) as JsonObject ?? throw new JsonException();
        }
        catch (HttpRequestException) { throw E($"Nothing answers at {url}. Start Ollama, or change the address in AISETTINGS."); }
        catch (JsonException) { throw E($"The answer from {url} is not from Ollama."); }
        try
        {
            if (j["done_reason"]?.GetValue<string>() == "length") throw E("The answer of the model was cut off: its memory is too small for this road."); In += j["prompt_eval_count"]?.GetValue<long>() ?? 0; Out += j["eval_count"]?.GetValue<long>() ?? 0; var m = j["message"]!.AsObject(); talk.Add(m.DeepClone()); var calls = new List<ToolCall>();
            foreach (var c in m["tool_calls"]?.AsArray() ?? new()) { var f = c!["function"]!; var a = f["arguments"]; if (a is JsonValue v && v.TryGetValue<string>(out var s)) try { a = JsonNode.Parse(s); } catch (JsonException) { } calls.Add(new(c["id"]?.GetValue<string>() ?? "", f["name"]!.GetValue<string>(), JsonSerializer.SerializeToElement(a ?? new JsonObject()))); }
            var text = m["content"]?.GetValue<string>() ?? ""; int k = text.LastIndexOf("</think>", StringComparison.Ordinal); return new((k < 0 ? text : text[(k + 8)..]).Trim(), calls);
        }
        catch (Exception e) when (e is NullReferenceException or InvalidOperationException or FormatException) { throw E("The answer of the model could not be read."); }
    }
}
