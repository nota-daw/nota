// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A model server on a loopback port for the Assistant's checks (specs/124): it answers the
// subset of Ollama's API and the OpenAI-compatible API that Nota uses
// (contracts/model-servers.md) from scripted replies, and records what Nota sent — so the
// checks never need a real model or the network.

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nota.SmokeTest;

internal sealed class FakeModelServer : IDisposable
{
    public sealed record Received(string Method, string Path, string? Authorization, string Body);

    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<string[]> _chat = new();
    private readonly object _gate = new();

    public Uri Address { get; }
    public List<Received> Requests { get; } = new();

    // ---- scripted answers (null = 404) ----------------------------------------------------------
    public string? Tags { get; set; } = """
        {"models":[{"name":"qwen2.5:7b","model":"qwen2.5:7b","size":4683087332,
          "details":{"family":"qwen2","parameter_size":"7.6B","quantization_level":"Q4_K_M"}},
         {"name":"tiny:latest","size":12}]}
        """;
    public string? Show { get; set; } = """
        {"details":{"family":"qwen2","parameter_size":"7.6B","quantization_level":"Q4_K_M"},
         "model_info":{"general.architecture":"qwen2","qwen2.context_length":32768},
         "capabilities":["completion","tools"]}
        """;
    public string? Ps { get; set; } = """{"models":[]}""";
    public string? LmStudioModels { get; set; }
    public string? V1Models { get; set; } = """{"object":"list","data":[{"id":"local-model","object":"model"}]}""";
    /// <summary>Every request answers with this status (and a small body) when set.</summary>
    public int? ForceStatus { get; set; }
    public string ForceBody { get; set; } = "{\"error\":\"forced\"}";
    /// <summary>Wait before answering anything.</summary>
    public TimeSpan Delay { get; set; }
    /// <summary>Wait between streamed lines.</summary>
    public TimeSpan LineDelay { get; set; }

    /// <summary>The next chat request streams these lines (NDJSON for Ollama, "data: …" for OpenAI).</summary>
    public void EnqueueChat(params string[] lines) { lock (_gate) _chat.Enqueue(lines); }

    public FakeModelServer()
    {
        int port = FreePort();
        Address = new Uri($"http://127.0.0.1:{port}/");
        _listener.Prefixes.Add(Address.ToString());
        _listener.Start();
        _ = Task.Run(Loop);
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch (Exception) { return; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        string body;
        using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = await r.ReadToEndAsync();
        string path = req.Url!.AbsolutePath.TrimEnd('/');
        lock (_gate) Requests.Add(new Received(req.HttpMethod, path, req.Headers["Authorization"], body));
        var res = ctx.Response;
        try
        {
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, _stop.Token);
            if (ForceStatus is { } status) { await Write(res, status, ForceBody); return; }
            switch (path)
            {
                case "/api/tags": await Write(res, Tags); break;
                case "/api/show": await Write(res, Show); break;
                case "/api/ps": await Write(res, Ps); break;
                case "/api/v0/models": await Write(res, LmStudioModels); break;
                case "/v1/models": await Write(res, V1Models); break;
                case "/api/chat":
                case "/v1/chat/completions":
                    string[]? lines;
                    lock (_gate) lines = _chat.Count > 0 ? _chat.Dequeue() : null;
                    if (lines is null) { await Write(res, null); break; }
                    res.StatusCode = 200;
                    res.ContentType = path == "/api/chat" ? "application/x-ndjson" : "text/event-stream";
                    res.SendChunked = true;
                    foreach (var line in lines)
                    {
                        if (LineDelay > TimeSpan.Zero) await Task.Delay(LineDelay, _stop.Token);
                        var bytes = Encoding.UTF8.GetBytes(line + "\n" + (path == "/api/chat" ? "" : "\n"));
                        await res.OutputStream.WriteAsync(bytes, _stop.Token);
                        await res.OutputStream.FlushAsync(_stop.Token);
                    }
                    res.Close();
                    break;
                default: await Write(res, null); break;
            }
        }
        catch (Exception)
        {
            try { res.Abort(); } catch (Exception) { /* client gone */ }
        }
    }

    private static async Task Write(HttpListenerResponse res, string? json) =>
        await Write(res, json is null ? 404 : 200, json ?? "{\"error\":\"not found\"}");

    private static async Task Write(HttpListenerResponse res, int status, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        res.StatusCode = status;
        res.ContentType = "application/json";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listener.Stop(); _listener.Close(); } catch (Exception) { /* already closed */ }
    }
}
