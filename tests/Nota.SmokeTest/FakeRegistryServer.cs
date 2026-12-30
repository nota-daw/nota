// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A registry's index.json on a loopback port for the store checks (#1015): the checks point a store
// at one, switch it to another and stop one to stand for a registry that can't be reached, so what
// a store lists never depends on the network. Each server serves one index and owns its port.

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nota.SmokeTest;

internal sealed class FakeRegistryServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly object _gate = new();
    private string? _json;

    /// <summary>The index URL to point a store at.</summary>
    public string Url { get; }

    /// <summary>What the index answers with; null answers with an error, as a registry that is up
    /// but failing does.</summary>
    public string? Json
    {
        get { lock (_gate) return _json; }
        set { lock (_gate) _json = value; }
    }

    /// <summary>How many requests reached the server.</summary>
    public int Requests => Volatile.Read(ref _requests);
    private int _requests;

    public FakeRegistryServer(string? json = null)
    {
        _json = json;
        int port = FreePort();
        Url = $"http://127.0.0.1:{port}/index.json";
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch (Exception) { return; }   // stopped
            Interlocked.Increment(ref _requests);
            var res = ctx.Response;
            try
            {
                if (Json is not { } json)
                {
                    res.StatusCode = 503;
                    res.ContentLength64 = 0;
                    res.Close();
                    continue;
                }
                var bytes = Encoding.UTF8.GetBytes(json);
                res.StatusCode = 200;
                res.ContentType = "application/json";
                res.ContentLength64 = bytes.Length;
                await res.OutputStream.WriteAsync(bytes);
                res.Close();
            }
            catch (Exception) { try { res.Abort(); } catch (Exception) { /* client gone */ } }
        }
    }

    /// <summary>Takes the source offline: nothing answers on its port any more.</summary>
    public void Stop()
    {
        try { _listener.Stop(); _listener.Close(); } catch (Exception) { /* already closed */ }
    }

    public void Dispose() => Stop();

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
