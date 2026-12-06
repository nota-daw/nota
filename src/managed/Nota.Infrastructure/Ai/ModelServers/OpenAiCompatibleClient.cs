// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Any server that speaks OpenAI's chat-completions protocol — LM Studio, llama-server, vLLM, a
// cloud provider (specs/124, contracts/model-servers.md § OpenAI-compatible). The model list
// tries LM Studio's richer /api/v0/models first (context length, "tool_use") and falls back to
// the plain /v1/models. Chat streams server-sent events; a tool call arrives in pieces keyed by
// its index and is only handed on once the stream says the message is done.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Nota.Application.Assistant.Model;

namespace Nota.Infrastructure.Ai.ModelServers;

public sealed class OpenAiCompatibleClient(Uri baseAddress, string? key = null, HttpMessageHandler? handler = null)
    : ModelServerHttp(baseAddress, key, handler), IChatModel
{
    private IReadOnlyList<ModelInfo>? _last;

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct)
    {
        var rich = await TryLmStudioAsync(ct).ConfigureAwait(false);
        if (rich is not null) return _last = rich;
        using var doc = await JsonAsync(HttpMethod.Get, "v1/models", null, ct).ConfigureAwait(false);
        var list = Arr(doc.RootElement, "data")
            .Select(m => Str(m, "id"))
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => new ModelInfo(id!))
            .ToList();
        return _last = list;
    }

    // LM Studio's own listing; null when the server isn't LM Studio (404 or anything unexpected).
    private async Task<IReadOnlyList<ModelInfo>?> TryLmStudioAsync(CancellationToken ct)
    {
        JsonDocument doc;
        try { doc = await JsonAsync(HttpMethod.Get, "api/v0/models", null, ct).ConfigureAwait(false); }
        catch (ModelServerException e) when (e.Kind is ModelServerError.NotFound or ModelServerError.BadResponse) { return null; }
        using (doc)
        {
            var data = Arr(doc.RootElement, "data").ToList();
            if (data.Count == 0) return null;
            var list = new List<ModelInfo>();
            foreach (var m in data)
            {
                var id = Str(m, "id");
                if (string.IsNullOrEmpty(id)) continue;
                var type = Str(m, "type");
                if (type is "embeddings") continue;       // not a chat model
                var caps = Arr(m, "capabilities").Select(c => c.GetString()).ToList();
                var ctx = Long(m, "max_context_length");
                list.Add(new ModelInfo(id, null, Str(m, "arch"), null, Str(m, "quantization"),
                    ctx is > 0 and < int.MaxValue ? (int)ctx : null,
                    caps.Contains("tool_use") ? ToolSupport.Yes : ToolSupport.Unknown));
            }
            return list;
        }
    }

    public async Task<ModelInfo> DescribeAsync(string model, CancellationToken ct)
    {
        var known = (_last ?? await ListModelsAsync(ct).ConfigureAwait(false)).FirstOrDefault(m => m.Id == model);
        return known ?? new ModelInfo(model);
    }

    public async IAsyncEnumerable<ChatDelta> ChatAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = request.Model,
            ["messages"] = request.Messages.Select(Message).ToList(),
            ["stream"] = true,
            ["temperature"] = request.Temperature,
        };
        if (request.Tools.Count > 0)
            body["tools"] = request.Tools.Select(t => new
            {
                type = "function",
                function = new { name = t.Name, description = t.Description, parameters = ParseJson(t.ParametersJson, "{\"type\":\"object\"}") },
            }).ToList();

        var calls = new SortedDictionary<int, PendingCall>();
        string reason = "stop";
        await foreach (var line in StreamLinesAsync("v1/chat/completions", body, ct).ConfigureAwait(false))
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;   // comments, event: lines
            var data = line[5..].Trim();
            if (data == "[DONE]") break;
            JsonDocument doc;
            try { doc = JsonDocument.Parse(data); }
            catch (JsonException e) { throw new ModelServerException(ModelServerError.BadResponse, $"{Base} sent an event that isn't JSON.", e); }
            using (doc)
            {
                var root = doc.RootElement;
                var error = Obj(root, "error");
                if (error.ValueKind == JsonValueKind.Object)
                    throw new ModelServerException(ModelServerError.BadResponse, Str(error, "message") ?? $"{Base} reported an error.");
                var choice = Arr(root, "choices").FirstOrDefault();
                if (choice.ValueKind != JsonValueKind.Object) continue;
                var delta = Obj(choice, "delta");
                if (Str(delta, "content") is { Length: > 0 } text) yield return new TextDelta(text);
                var toolChunks = Arr(delta, "tool_calls").ToArray();
                if (toolChunks.Length > 0) yield return new ToolProgressDelta();
                foreach (var tc in toolChunks)
                {
                    int index = tc.TryGetProperty("index", out var ix) && ix.TryGetInt32(out var n) ? n : calls.Count;
                    if (!calls.TryGetValue(index, out var p)) calls[index] = p = new PendingCall();
                    if (Str(tc, "id") is { Length: > 0 } id) p.Id = id;
                    var f = Obj(tc, "function");
                    if (Str(f, "name") is { Length: > 0 } name) p.Name.Append(name);
                    if (Str(f, "arguments") is { } args) p.Args.Append(args);
                }
                if (Str(choice, "finish_reason") is { } fin) reason = fin;
            }
        }
        foreach (var (i, p) in calls)
        {
            if (p.Name.Length == 0) continue;
            var args = p.Args.Length == 0 ? "{}" : p.Args.ToString();
            yield return new ToolCallDelta(new WireToolCall(p.Id ?? $"call_{i}", p.Name.ToString(), args));
        }
        yield return new EndDelta(reason);
    }

    private sealed class PendingCall
    {
        public string? Id;
        public readonly StringBuilder Name = new();
        public readonly StringBuilder Args = new();
    }

    private static Dictionary<string, object?> Message(WireMessage m)
    {
        var d = new Dictionary<string, object?> { ["role"] = RoleName(m.Role), ["content"] = m.Content };
        if (m.ToolCalls is { Count: > 0 } calls)
            d["tool_calls"] = calls.Select(c => new
            {
                id = c.Id,
                type = "function",
                function = new { name = c.Name, arguments = c.ArgumentsJson },
            }).ToList();
        if (m.Role == WireRole.Tool) d["tool_call_id"] = m.ToolCallId ?? "";
        return d;
    }
}
