// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What the Ollama and OpenAI-compatible clients share (specs/124, research R1): one HttpClient
// per server, a short timeout for list/describe calls, HTTP status → ModelServerError, and
// reading a streamed body line by line with a limit on silence between lines (R9). Error
// messages name the address, never the key.

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Nota.Application.Assistant.Model;

namespace Nota.Infrastructure.Ai.ModelServers;

public abstract class ModelServerHttp : IDisposable
{
    /// <summary>List and describe calls (R9).</summary>
    public static TimeSpan ShortTimeout { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>Silence allowed between two streamed lines (R9).</summary>
    public static TimeSpan StreamSilence { get; set; } = TimeSpan.FromSeconds(30);

    protected readonly Uri Base;
    protected readonly HttpClient Http;

    protected ModelServerHttp(Uri baseAddress, string? key, HttpMessageHandler? handler)
    {
        Base = baseAddress;
        Http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        Http.Timeout = Timeout.InfiniteTimeSpan;          // per call, below
        if (!string.IsNullOrEmpty(key))
            Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public void Dispose() => Http.Dispose();

    protected Uri At(string path) => ModelAddress.Combine(Base, path);

    /// <summary>GET or POST with the short timeout; the parsed JSON body.</summary>
    protected async Task<JsonDocument> JsonAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(ShortTimeout);
        try
        {
            using var req = new HttpRequestMessage(method, At(path));
            if (body is not null) req.Content = JsonContent(body);
            using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            string text = await res.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) throw StatusError(res.StatusCode, text);
            try { return JsonDocument.Parse(text); }
            catch (JsonException e) { throw new ModelServerException(ModelServerError.BadResponse, $"{Base} didn't answer like a model server.", e); }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ModelServerException(ModelServerError.Timeout, $"{Base} didn't answer in time.");
        }
        catch (HttpRequestException e)
        {
            throw new ModelServerException(ModelServerError.Unreachable, $"Couldn't reach {Base}.", e);
        }
    }

    /// <summary>POST and read the streamed body one non-empty line at a time.</summary>
    protected async IAsyncEnumerable<string> StreamLinesAsync(string path, object body, [EnumeratorCancellation] CancellationToken ct)
    {
        HttpResponseMessage res;
        using var req = new HttpRequestMessage(HttpMethod.Post, At(path)) { Content = JsonContent(body) };
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connect.CancelAfter(StreamSilence);
            res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connect.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ModelServerException(ModelServerError.Timeout, $"{Base} didn't answer in time.");
        }
        catch (HttpRequestException e)
        {
            throw new ModelServerException(ModelServerError.Unreachable, $"Couldn't reach {Base}.", e);
        }
        using (res)
        {
            if (!res.IsSuccessStatusCode)
                throw StatusError(res.StatusCode, await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (true)
            {
                string? line;
                using (var silence = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    silence.CancelAfter(StreamSilence);
                    try { line = await reader.ReadLineAsync(silence.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new ModelServerException(ModelServerError.Timeout, $"{Base} stopped answering.");
                    }
                    catch (IOException e)
                    {
                        throw new ModelServerException(ModelServerError.Unreachable, $"{Base} closed the connection.", e);
                    }
                }
                if (line is null) yield break;
                if (line.Length > 0) yield return line;
            }
        }
    }

    private static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    /// <summary>HTTP status → error kind. The body is only looked at for "tools unsupported".</summary>
    protected ModelServerException StatusError(HttpStatusCode status, string body)
    {
        int code = (int)status;
        if (code is 401 or 403) return new(ModelServerError.Unauthorized, $"{Base} refused the key.");
        if (code == 404) return new(ModelServerError.NotFound, $"{Base} doesn't have that model or address.");
        if (code is 400 or 422 && (body.Contains("tool", StringComparison.OrdinalIgnoreCase) || body.Contains("function", StringComparison.OrdinalIgnoreCase)))
            return new(ModelServerError.ToolsUnsupported, "This model can't call tools.");
        return new(ModelServerError.BadResponse, $"{Base} answered {code}.");
    }

    // ---- JSON reading helpers -----------------------------------------------------------------

    protected static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    protected static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;

    protected static JsonElement Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    protected static IEnumerable<JsonElement> Arr(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray() : [];

    /// <summary>Messages in the shape both servers accept for the common fields.</summary>
    protected static string RoleName(WireRole r) => r switch
    {
        WireRole.System => "system",
        WireRole.User => "user",
        WireRole.Assistant => "assistant",
        _ => "tool",
    };

    /// <summary>JSON text as an element to embed in a request; <paramref name="fallback"/> when
    /// the text isn't JSON (a model's broken arguments, an empty schema).</summary>
    protected static JsonElement ParseJson(string json, string fallback = "{}")
    {
        try { return JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? fallback : json).RootElement.Clone(); }
        catch (JsonException) { return JsonDocument.Parse(fallback).RootElement.Clone(); }
    }
}
