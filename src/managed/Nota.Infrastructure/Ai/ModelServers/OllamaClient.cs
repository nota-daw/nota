// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Ollama's own API (specs/124, contracts/model-servers.md § Ollama). Nota uses it rather than
// Ollama's OpenAI-compatible endpoint because only the native one tells a model's size,
// family, quantisation, context length and whether it can call tools — what the model list
// shows. Chat streams NDJSON: one JSON object per line, tool calls with arguments as objects.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Nota.Application.Assistant.Model;

namespace Nota.Infrastructure.Ai.ModelServers;

public sealed class OllamaClient(Uri baseAddress, string? key = null, HttpMessageHandler? handler = null)
    : ModelServerHttp(baseAddress, key, handler), IChatModel
{
    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct)
    {
        using var doc = await JsonAsync(HttpMethod.Get, "api/tags", null, ct).ConfigureAwait(false);
        var list = new List<ModelInfo>();
        foreach (var m in Arr(doc.RootElement, "models"))
        {
            var id = Str(m, "name") ?? Str(m, "model");
            if (string.IsNullOrEmpty(id)) continue;
            var d = Obj(m, "details");
            list.Add(new ModelInfo(id, Long(m, "size"), Str(d, "family"), Str(d, "parameter_size"), Str(d, "quantization_level")));
        }
        return list;
    }

    public async Task<ModelInfo> DescribeAsync(string model, CancellationToken ct)
    {
        using var doc = await JsonAsync(HttpMethod.Post, "api/show", new { model }, ct).ConfigureAwait(false);
        var root = doc.RootElement;
        var d = Obj(root, "details");
        var caps = Arr(root, "capabilities").Select(c => c.GetString()).ToList();
        int? context = null;
        var info = Obj(root, "model_info");
        if (info.ValueKind == JsonValueKind.Object)
            foreach (var p in info.EnumerateObject())
                if (p.Name.EndsWith(".context_length", StringComparison.Ordinal) && p.Value.TryGetInt32(out var n)) { context = n; break; }
        var tools = caps.Count == 0 ? ToolSupport.Unknown : caps.Contains("tools") ? ToolSupport.Yes : ToolSupport.No;
        return new ModelInfo(model, null, Str(d, "family"), Str(d, "parameter_size"), Str(d, "quantization_level"), context, tools);
    }

    /// <summary>Whether the model is in memory now; a cold model takes longer to answer (R9).</summary>
    public async Task<bool?> IsLoadedAsync(string model, CancellationToken ct)
    {
        using var doc = await JsonAsync(HttpMethod.Get, "api/ps", null, ct).ConfigureAwait(false);
        return Arr(doc.RootElement, "models").Any(m => Str(m, "name") == model || Str(m, "model") == model);
    }

    public async IAsyncEnumerable<ChatDelta> ChatAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = request.Model,
            ["messages"] = request.Messages.Select(Message).ToList(),
            ["stream"] = true,
            ["options"] = new Dictionary<string, object> { ["num_ctx"] = request.ContextLength, ["temperature"] = request.Temperature },
        };
        if (request.Tools.Count > 0)
            body["tools"] = request.Tools.Select(t => new
            {
                type = "function",
                function = new { name = t.Name, description = t.Description, parameters = ParseJson(t.ParametersJson, "{\"type\":\"object\"}") },
            }).ToList();

        string reason = "stop";
        await foreach (var line in StreamLinesAsync("api/chat", body, ct).ConfigureAwait(false))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException e) { throw new ModelServerException(ModelServerError.BadResponse, $"{Base} sent a line that isn't JSON.", e); }
            using (doc)
            {
                var root = doc.RootElement;
                if (Str(root, "error") is { } err) throw new ModelServerException(ModelServerError.BadResponse, err);
                var msg = Obj(root, "message");
                if (Str(msg, "content") is { Length: > 0 } text) yield return new TextDelta(text);
                foreach (var call in Arr(msg, "tool_calls"))
                {
                    var f = Obj(call, "function");
                    var name = Str(f, "name");
                    if (string.IsNullOrEmpty(name)) continue;
                    var args = Obj(f, "arguments");
                    string json = args.ValueKind switch
                    {
                        JsonValueKind.Object => args.GetRawText(),
                        JsonValueKind.String => args.GetString() ?? "{}",
                        _ => "{}",
                    };
                    yield return new ToolCallDelta(new WireToolCall(Str(call, "id") ?? "", name, json));
                }
                if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                {
                    reason = Str(root, "done_reason") ?? "stop";
                    break;
                }
            }
        }
        yield return new EndDelta(reason);
    }

    private static Dictionary<string, object?> Message(WireMessage m)
    {
        var d = new Dictionary<string, object?> { ["role"] = RoleName(m.Role), ["content"] = m.Content };
        if (m.ToolCalls is { Count: > 0 } calls)
            d["tool_calls"] = calls.Select(c => new { function = new { name = c.Name, arguments = ParseJson(c.ArgumentsJson) } }).ToList();
        if (m.Role == WireRole.Tool && m.ToolName is not null) d["tool_name"] = m.ToolName;
        return d;
    }
}
