// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant's model connection (specs/124): addresses, the loopback test, the Ollama and
// OpenAI-compatible clients against a fake server (lists, streamed text, tool calls split in
// pieces, every error kind), ModelConnection (connect, pick, tool support, keys) and that a key
// never lands in settings or error text (SC-007). No network, no real model.

using System.Text.Json;
using Nota.Application;
using Nota.Application.Assistant.Model;
using Nota.Infrastructure.Ai.ModelServers;

namespace Nota.SmokeTest;

internal static class AssistantModelTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Addresses()) yield return r;
        foreach (var r in Ollama()) yield return r;
        foreach (var r in OpenAi()) yield return r;
        foreach (var r in Errors()) yield return r;
        foreach (var r in Connection()) yield return r;
        foreach (var r in AssistantChatTests.Run()) yield return r;
        foreach (var r in ToolSafetyTests.Run()) yield return r;
        foreach (var r in AssistantToolTests.Run()) yield return r;
        foreach (var r in McpToolsetTests.Run()) yield return r;
        foreach (var r in ToolHostTests.Run()) yield return r;
        foreach (var r in DeviceInterfaceTests.Run()) yield return r;
        foreach (var r in SkillTests.Run()) yield return r;
        foreach (var r in AssistantSkillTests.Run()) yield return r;
        foreach (var r in SkillStoreTests.Run()) yield return r;
        foreach (var r in StoreToolsTests.Run()) yield return r;
    }

    // ---- addresses and the loopback test (FR-006, R10) -------------------------------------------

    private static IEnumerable<(bool, string)> Addresses()
    {
        string? N(string s, ModelSourceKind k = ModelSourceKind.Ollama) => ModelAddress.Normalize(s, k)?.ToString();
        yield return (N("localhost:11434") == "http://localhost:11434/", "assistant-model: a bare host:port gets http://");
        yield return (N("http://localhost:11434/") == "http://localhost:11434/", "assistant-model: a trailing slash is kept once");
        yield return (N("http://localhost:1234/v1", ModelSourceKind.OpenAiCompatible) == "http://localhost:1234/",
            "assistant-model: a pasted /v1 is dropped for an OpenAI-compatible server");
        yield return (N("https://example.com/proxy/v1/", ModelSourceKind.OpenAiCompatible) == "https://example.com/proxy/",
            "assistant-model: /v1 is dropped under a path prefix too");
        yield return (N("http://localhost:11434/v1") == "http://localhost:11434/v1/", "assistant-model: Ollama's address keeps its path");
        yield return (N("ftp://x") is null && N("") is null && N("   ") is null, "assistant-model: non-http and empty addresses are refused");
        yield return (ModelAddress.Combine(new Uri("https://example.com/proxy/"), "v1/models").ToString() == "https://example.com/proxy/v1/models",
            "assistant-model: paths join under the base");

        bool Local(string u) => RemoteHost.IsOnThisComputer(new Uri(u));
        yield return (Local("http://localhost:1/") && Local("http://127.0.0.5:1/") && Local("http://[::1]:1/"),
            "assistant-model: localhost, 127.x and ::1 are on this computer");
        yield return (!Local("http://192.168.1.10:1/") && !Local("http://10.0.0.2:1/"), "assistant-model: a LAN address is not on this computer");
        yield return (!Local("http://nota-test-host.invalid:1/"), "assistant-model: an address that doesn't resolve is not on this computer");
        yield return (RemoteHost.IsUnencryptedRemote(new Uri("http://192.168.1.10:1/")) && !RemoteHost.IsUnencryptedRemote(new Uri("https://192.168.1.10:1/"))
                      && !RemoteHost.IsUnencryptedRemote(new Uri("http://localhost:1/")),
            "assistant-model: plain http is flagged only for a remote host");
        yield return (RemoteHost.HostKey(new Uri("http://LocalHost:11434/")) == "localhost:11434", "assistant-model: hosts are keyed host:port, lower case");
    }

    // ---- Ollama -------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Ollama()
    {
        using var server = new FakeModelServer();
        using var client = new OllamaClient(server.Address);

        var list = Sync(() => client.ListModelsAsync(CancellationToken.None));
        var q = list.FirstOrDefault(m => m.Id == "qwen2.5:7b");
        yield return (list.Count == 2 && q is { SizeBytes: 4683087332, Family: "qwen2", Parameters: "7.6B", Quantization: "Q4_K_M" },
            "assistant-model: Ollama's list has names, sizes, family, parameters, quantisation");
        yield return (list.Any(m => m.Id == "tiny:latest" && m.Family is null && m.SizeBytes == 12),
            "assistant-model: a model without details still lists");
        yield return (q?.Details == "qwen2 · 7.6B · Q4_K_M", "assistant-model: the list's detail line joins what is known");

        var shown = Sync(() => client.DescribeAsync("qwen2.5:7b", CancellationToken.None));
        yield return (shown.ContextLength == 32768 && shown.Tools == ToolSupport.Yes, "assistant-model: /api/show gives the context length and tool support");
        server.Show = """{"capabilities":["completion"]}""";
        yield return (Sync(() => client.DescribeAsync("x", CancellationToken.None)).Tools == ToolSupport.No,
            "assistant-model: a model without the tools capability can't call tools");
        server.Show = """{"details":{}}""";
        yield return (Sync(() => client.DescribeAsync("x", CancellationToken.None)).Tools == ToolSupport.Unknown,
            "assistant-model: an older Ollama without capabilities says unknown");
        yield return (Sync(() => client.IsLoadedAsync("qwen2.5:7b", CancellationToken.None)) == false, "assistant-model: /api/ps tells a cold model");

        server.EnqueueChat(
            """{"message":{"role":"assistant","content":"Hel"},"done":false}""",
            """{"message":{"role":"assistant","content":"lo"},"done":false}""",
            """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"add_device","arguments":{"trackId":2,"kind":"compressor"}}}]},"done":false}""",
            """{"message":{"role":"assistant","content":""},"done":true,"done_reason":"stop"}""");
        var request = new ChatRequest("qwen2.5:7b",
            [new WireMessage(WireRole.System, "sys"), new WireMessage(WireRole.User, "hi")],
            [new ToolSchema("add_device", "Add a device", """{"type":"object","properties":{"trackId":{"type":"integer"}}}""")],
            8192);
        var deltas = Collect(client.ChatAsync(request, CancellationToken.None));
        string text = string.Concat(deltas.OfType<TextDelta>().Select(d => d.Text));
        var call = deltas.OfType<ToolCallDelta>().SingleOrDefault()?.Call;
        yield return (text == "Hello", "assistant-model: Ollama's streamed text arrives in order");
        yield return (call is { Name: "add_device" } && Json(call.ArgumentsJson).GetProperty("trackId").GetInt32() == 2,
            "assistant-model: Ollama's tool call comes through with object arguments as JSON");
        yield return (deltas.LastOrDefault() is EndDelta { Reason: "stop" }, "assistant-model: the stream ends with the reason");

        var sent = Json(server.Requests.Last(r => r.Path == "/api/chat").Body);
        yield return (sent.GetProperty("stream").GetBoolean() && sent.GetProperty("options").GetProperty("num_ctx").GetInt32() == 8192
                      && sent.GetProperty("tools")[0].GetProperty("function").GetProperty("parameters").GetProperty("type").GetString() == "object",
            "assistant-model: Ollama gets stream, num_ctx and the tool's schema as JSON");
        yield return (server.Requests.All(r => r.Authorization is null), "assistant-model: no Authorization header without a key");

        // A tool result goes back with the tool's name.
        server.EnqueueChat("""{"message":{"content":"ok"},"done":true}""");
        Collect(client.ChatAsync(request with
        {
            Messages =
            [
                new WireMessage(WireRole.User, "go"),
                new WireMessage(WireRole.Assistant, "", [new WireToolCall("", "add_device", """{"trackId":2}""")]),
                new WireMessage(WireRole.Tool, """{"ok":true}""", ToolCallId: "", ToolName: "add_device"),
            ],
        }, CancellationToken.None));
        var msgs = Json(server.Requests.Last(r => r.Path == "/api/chat").Body).GetProperty("messages");
        yield return (msgs[1].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments").GetProperty("trackId").GetInt32() == 2
                      && msgs[2].GetProperty("role").GetString() == "tool" && msgs[2].GetProperty("tool_name").GetString() == "add_device",
            "assistant-model: Ollama gets the assistant's tool call and the tool's result");
    }

    // ---- OpenAI-compatible ------------------------------------------------------------------

    private static IEnumerable<(bool, string)> OpenAi()
    {
        using var server = new FakeModelServer();
        using var plain = new OpenAiCompatibleClient(server.Address);
        var list = Sync(() => plain.ListModelsAsync(CancellationToken.None));
        yield return (list.Count == 1 && list[0].Id == "local-model" && list[0].Tools == ToolSupport.Unknown,
            "assistant-model: /v1/models lists when /api/v0/models isn't there");

        server.LmStudioModels = """
            {"data":[{"id":"qwen2.5-7b-instruct","type":"llm","arch":"qwen2","quantization":"Q4_K_M","max_context_length":32768,"capabilities":["tool_use"]},
                     {"id":"text-embedding-nomic","type":"embeddings"}]}
            """;
        using var lm = new OpenAiCompatibleClient(server.Address);
        list = Sync(() => lm.ListModelsAsync(CancellationToken.None));
        yield return (list.Count == 1 && list[0] is { Id: "qwen2.5-7b-instruct", ContextLength: 32768, Tools: ToolSupport.Yes, Family: "qwen2" },
            "assistant-model: LM Studio's richer list gives context and tool use, without embedding models");

        server.EnqueueChat(
            """data: {"choices":[{"delta":{"role":"assistant","content":"Hi"}}]}""",
            """: keep-alive comment""",
            """data: {"choices":[{"delta":{"tool_calls":[{"index":0,"id":"call_a","type":"function","function":{"name":"set_","arguments":""}}]}}]}""",
            """data: {"choices":[{"delta":{"tool_calls":[{"index":1,"id":"call_b","function":{"name":"get_session","arguments":"{}"}}]}}]}""",
            """data: {"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"name":"tempo","arguments":"{\"bp"}}]}}]}""",
            """data: {"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"m\":120}"}}]}}]}""",
            """data: {"choices":[{"delta":{},"finish_reason":"tool_calls"}]}""",
            """data: [DONE]""");
        using var keyed = new OpenAiCompatibleClient(server.Address, "sk-test-SECRET123");
        var deltas = Collect(keyed.ChatAsync(new ChatRequest("local-model", [new WireMessage(WireRole.User, "hi")], [], 4096), CancellationToken.None));
        var calls = deltas.OfType<ToolCallDelta>().Select(d => d.Call).ToList();
        yield return (string.Concat(deltas.OfType<TextDelta>().Select(d => d.Text)) == "Hi", "assistant-model: SSE text arrives; comment lines are skipped");
        yield return (calls.Count == 2 && calls[0] is { Id: "call_a", Name: "set_tempo" } && Json(calls[0].ArgumentsJson).GetProperty("bpm").GetInt32() == 120
                      && calls[1] is { Id: "call_b", Name: "get_session", ArgumentsJson: "{}" },
            "assistant-model: tool calls split across events are put back together by index");
        yield return (deltas.SkipWhile(d => d is TextDelta).FirstOrDefault() is ToolProgressDelta,
            "assistant-model: OpenAI tool chunks report output before the assembled call arrives");
        yield return (deltas.LastOrDefault() is EndDelta { Reason: "tool_calls" }, "assistant-model: the finish reason comes through");
        var chatReq = server.Requests.Last(r => r.Path == "/v1/chat/completions");
        yield return (chatReq.Authorization == "Bearer sk-test-SECRET123", "assistant-model: the key goes as a Bearer header when set");
        yield return (server.Requests.Where(r => r.Path != "/v1/chat/completions").All(r => r.Authorization is null),
            "assistant-model: requests made without a key carry no Authorization header");

        server.EnqueueChat("""data: {"choices":[{"delta":{"content":"ok"}}]}""", "data: [DONE]");
        Collect(plain.ChatAsync(new ChatRequest("m",
        [
            new WireMessage(WireRole.User, "go"),
            new WireMessage(WireRole.Assistant, "", [new WireToolCall("call_a", "set_tempo", """{"bpm":120}""")]),
            new WireMessage(WireRole.Tool, """{"ok":true}""", ToolCallId: "call_a", ToolName: "set_tempo"),
        ], [new ToolSchema("set_tempo", "Set tempo", "")], 4096), CancellationToken.None));
        var body = Json(server.Requests.Last(r => r.Path == "/v1/chat/completions").Body);
        var m = body.GetProperty("messages");
        yield return (m[1].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments").GetString() == """{"bpm":120}"""
                      && m[2].GetProperty("tool_call_id").GetString() == "call_a"
                      && body.GetProperty("tools")[0].GetProperty("function").GetProperty("parameters").GetProperty("type").GetString() == "object",
            "assistant-model: OpenAI gets tool-call arguments as a string, the result by call id, and an empty schema as an object");
    }

    // ---- errors -----------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Errors()
    {
        using var server = new FakeModelServer();
        ModelServerError? Kind(Func<Task> call)
        {
            try { call().GetAwaiter().GetResult(); return null; }
            catch (ModelServerException e) { return e.Kind; }
        }
        using var ollama = new OllamaClient(server.Address, "sk-test-SECRET123");
        using var openai = new OpenAiCompatibleClient(server.Address, "sk-test-SECRET123");

        server.ForceStatus = 401;
        yield return (Kind(() => ollama.ListModelsAsync(CancellationToken.None)) == ModelServerError.Unauthorized, "assistant-model: 401 → the server refused the key");
        server.ForceStatus = 403;
        yield return (Kind(() => openai.ListModelsAsync(CancellationToken.None)) == ModelServerError.Unauthorized, "assistant-model: 403 → refused too");
        server.ForceStatus = 404;
        yield return (Kind(() => DrainAsync(openai.ChatAsync(new ChatRequest("gone", [], [], 1), CancellationToken.None))) == ModelServerError.NotFound,
            "assistant-model: 404 on chat → the model is gone");
        server.ForceStatus = 400; server.ForceBody = """{"error":"registry.ollama.ai/library/gemma does not support tools"}""";
        yield return (Kind(() => DrainAsync(ollama.ChatAsync(new ChatRequest("gemma", [], [], 1), CancellationToken.None))) == ModelServerError.ToolsUnsupported,
            "assistant-model: 400 about tools → the model can't call tools");
        server.ForceStatus = 500; server.ForceBody = "oops";
        yield return (Kind(() => ollama.ListModelsAsync(CancellationToken.None)) == ModelServerError.BadResponse, "assistant-model: 500 → a bad response");
        server.ForceStatus = null;
        server.Tags = "<html>not json</html>";
        yield return (Kind(() => ollama.ListModelsAsync(CancellationToken.None)) == ModelServerError.BadResponse, "assistant-model: a body that isn't JSON → a bad response");

        var oldShort = ModelServerHttp.ShortTimeout;
        ModelServerHttp.ShortTimeout = TimeSpan.FromMilliseconds(300);
        server.Delay = TimeSpan.FromSeconds(2);
        var kind = Kind(() => openai.ListModelsAsync(CancellationToken.None));
        ModelServerHttp.ShortTimeout = oldShort;
        server.Delay = TimeSpan.Zero;
        yield return (kind == ModelServerError.Timeout, "assistant-model: a server that doesn't answer in time → a timeout");

        int dead = ClosedPort();
        using var nobody = new OllamaClient(new Uri($"http://127.0.0.1:{dead}/"), "sk-test-SECRET123");
        string? message = null;
        try { Sync(() => nobody.ListModelsAsync(CancellationToken.None)); }
        catch (ModelServerException e) when (e.Kind == ModelServerError.Unreachable) { message = e.Message; }
        yield return (message is not null && message.Contains(dead.ToString()), "assistant-model: nothing listening → unreachable, naming the address");

        // Cancel in the middle of a slow stream: the enumeration ends promptly.
        server.LineDelay = TimeSpan.FromMilliseconds(400);
        server.EnqueueChat(Enumerable.Range(0, 20).Select(i => $$"""{"message":{"content":"{{i}}"},"done":false}""").ToArray());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(900));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool cancelled = false;
        try { Sync(() => DrainAsync(ollama.ChatAsync(new ChatRequest("m", [], [], 1), cts.Token))); }
        catch (OperationCanceledException) { cancelled = true; }
        yield return (cancelled && sw.Elapsed < TimeSpan.FromSeconds(3), $"assistant-model: Stop ends a stream mid-way ({sw.ElapsedMilliseconds} ms)");
        server.LineDelay = TimeSpan.Zero;

        // A stream that goes silent after it started → timeout, not a hang. The wait for the first
        // line has no limit here (a server reading a long prompt sends nothing for minutes).
        var oldSilence = ModelServerHttp.StreamSilence;
        ModelServerHttp.StreamSilence = TimeSpan.FromMilliseconds(300);
        server.LineDelay = TimeSpan.FromSeconds(1);
        server.EnqueueChat("""{"message":{"content":"a"},"done":false}""", """{"message":{"content":"b"},"done":true}""");
        var silent = Kind(() => DrainAsync(ollama.ChatAsync(new ChatRequest("m", [], [], 1), CancellationToken.None)));
        ModelServerHttp.StreamSilence = oldSilence;
        server.LineDelay = TimeSpan.Zero;
        yield return (silent == ModelServerError.Timeout, "assistant-model: a stream that goes silent → a timeout");
    }

    // ---- ModelConnection and the key (US1, FR-003–FR-005, SC-007) -------------------------------

    private static IEnumerable<(bool, string)> Connection()
    {
        using var server = new FakeModelServer();
        var settings = new MemorySettings();
        var keys = new MemoryKeys(persistent: true);
        var conn = new ModelConnection(settings, (k, a, key) => ModelServers.Create(k, a, key), keys);

        yield return (conn.Source == ModelSourceKind.SearchOnly && !conn.HasModel, "assistant-model: Search only is the default");
        yield return (settings.Current.AssistantOllamaAddress == "http://localhost:11434", "assistant-model: Ollama's usual address is pre-filled");

        conn.SetSource(ModelSourceKind.Ollama);
        conn.SetAddress(server.Address.ToString());
        bool ok = Sync(() => conn.ConnectAsync());
        yield return (ok && conn.State == ConnectionState.Connected && conn.Models.Count == 2, "assistant-model: Connect lists the server's models");
        conn.SelectModel("qwen2.5:7b");
        yield return (conn.HasModel && settings.Current.AssistantModels["Ollama"] == "qwen2.5:7b", "assistant-model: the pick is saved for this source");
        conn.SetSource(ModelSourceKind.OpenAiCompatible);
        yield return (conn.ActiveModel is null && conn.Models.Count == 0, "assistant-model: another source has its own (empty) pick");
        conn.SetSource(ModelSourceKind.Ollama);
        yield return (conn.ActiveModel == "qwen2.5:7b" && conn.Models.Count == 0, "assistant-model: switching back keeps the Ollama pick (the list waits for Connect)");
        Sync(() => conn.ConnectAsync());

        var described = Sync(() => conn.DescribeAsync("qwen2.5:7b"));
        yield return (described is { ContextLength: 32768, Tools: ToolSupport.Yes, SizeBytes: 4683087332 } && conn.ToolsFor("qwen2.5:7b") == ToolSupport.Yes,
            "assistant-model: describing a model adds context and tools to the listed one");

        // Learned tool support: remembered per server and model, forgotten by Refresh.
        conn.LearnToolSupport("tiny:latest", false);
        yield return (conn.ToolsFor("tiny:latest") == ToolSupport.No, "assistant-model: learned tool support is remembered");
        Sync(() => conn.ConnectAsync(refresh: true));
        yield return (conn.ToolsFor("tiny:latest") == ToolSupport.Unknown, "assistant-model: Refresh forgets what was learned");

        server.ForceStatus = 401;
        ok = Sync(() => conn.ConnectAsync());
        yield return (!ok && conn.State == ConnectionState.Failed && conn.ErrorKind == ModelServerError.Unauthorized && conn.Models.Count == 0,
            "assistant-model: a refused key shows as a failed connect");
        server.ForceStatus = null;

        conn.SetAddress("");
        yield return (!Sync(() => conn.ConnectAsync()) && conn.ErrorKind == ModelServerError.Unreachable, "assistant-model: no address → nothing to connect to");
        conn.SetAddress(server.Address.ToString());

        // Keys: in the secret store, never in settings; session-only where there's no store.
        conn.SetSource(ModelSourceKind.OpenAiCompatible);
        conn.SetAddress(server.Address + "v1");
        bool saved = conn.SetKey("sk-test-SECRET123");
        yield return (saved && keys.Stored.Values.Contains("sk-test-SECRET123") && conn.Key == "sk-test-SECRET123",
            "assistant-model: the key goes to the secret store under the server's host");
        Sync(() => conn.ConnectAsync());
        yield return (server.Requests.Last().Authorization == "Bearer sk-test-SECRET123", "assistant-model: Connect sends the stored key");
        string json = JsonSerializer.Serialize(settings.Current);
        yield return (!json.Contains("SECRET123"), "assistant-model: the key never appears in the settings file (SC-007)");
        server.ForceStatus = 401;
        Sync(() => conn.ConnectAsync());
        yield return (conn.Error is { } err && !err.Contains("SECRET123"), "assistant-model: an error message never contains the key (SC-007)");
        server.ForceStatus = null;
        yield return (ModelConnection.Hint("sk-test-SECRET123") == "••••T123" && ModelConnection.Hint(null) is null, "assistant-model: the key shows back as its last four");
        conn.SetKey(null);
        yield return (keys.Stored.Count == 0 && conn.Key is null, "assistant-model: Forget key removes it from the store");

        var noStore = new ModelConnection(new MemorySettings(), (k, a, key) => ModelServers.Create(k, a, key), new MemoryKeys(persistent: false));
        noStore.SetSource(ModelSourceKind.OpenAiCompatible);
        noStore.SetAddress(server.Address.ToString());
        yield return (!noStore.SetKey("sk-session") && noStore.Key == "sk-session" && !noStore.KeysPersistent,
            "assistant-model: without a secret store the key is kept for the session only");

        // Remote confirmation (FR-006).
        yield return (!conn.NeedsRemoteConfirmation(server.Address), "assistant-model: a loopback server needs no confirmation");
        var lan = new Uri("http://192.168.1.10:1234/");
        yield return (conn.NeedsRemoteConfirmation(lan), "assistant-model: a LAN server needs confirmation first");
        conn.ConfirmRemote(lan);
        yield return (!conn.NeedsRemoteConfirmation(lan) && conn.NeedsRemoteConfirmation(new Uri("http://192.168.1.11:1234/")),
            "assistant-model: a confirmation covers that host only");
    }

    // ---- helpers ----------------------------------------------------------------------------

    private static T Sync<T>(Func<Task<T>> f) => f().GetAwaiter().GetResult();
    private static void Sync(Func<Task> f) => f().GetAwaiter().GetResult();

    private static List<ChatDelta> Collect(IAsyncEnumerable<ChatDelta> stream) => Sync(async () =>
    {
        var list = new List<ChatDelta>();
        await foreach (var d in stream) list.Add(d);
        return list;
    });

    private static async Task DrainAsync(IAsyncEnumerable<ChatDelta> stream) { await foreach (var _ in stream) { } }

    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    private static int ClosedPort()
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private sealed class MemorySettings : ISettingsService
    {
        public Settings Current { get; } = new();
        public void Save() { }
        public event Action? Changed { add { } remove { } }
        public string ResolvedSamplesFolder() => Path.GetTempPath();
        public string ResolvedProjectsFolder() => Path.GetTempPath();
        public string PresetsFolder() => Path.GetTempPath();
    }

    private sealed class MemoryKeys(bool persistent) : IAssistantKeys
    {
        public Dictionary<string, string> Stored { get; } = new();
        public bool Persistent => persistent;
        public string? Read(string account) => Stored.GetValueOrDefault(account);
        public bool Write(string account, string key) { if (!persistent) return false; Stored[account] = key; return true; }
        public bool Delete(string account) => Stored.Remove(account) || true;
    }
}
