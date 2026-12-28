// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;

namespace Nota.Infrastructure.Generation;

/// <summary>A model's own program, running for one generation and answering on this computer only
/// (specs/152 contracts/generator-servers.md). Being another process, it can crash or run out of
/// memory without touching Nota, and its memory is free again when it ends.</summary>
internal sealed class GeneratorServer : IDisposable
{
    private const int KeptLines = 40;
    private static readonly TimeSpan StartsWithin = TimeSpan.FromMinutes(5);   // reading 6 GB from a slow disk

    private readonly Process _process;
    private readonly HttpClient _http;
    private readonly Queue<string> _output = new();
    private readonly string _pidFile;
    private readonly ILogSink? _log;

    private GeneratorServer(Process process, int port, string pidFile, ILogSink? log)
    {
        _process = process;
        _pidFile = pidFile;
        _log = log;
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromMinutes(2) };
    }

    public static async Task<GeneratorServer> StartAsync(string program, IEnumerable<string> args, string pidFile, ILogSink? log, CancellationToken ct)
    {
        StopLeftOver(pidFile, log);
        int port = FreePort();
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(program)!,
        };
        foreach (var a in args) start.ArgumentList.Add(a);
        foreach (var a in new[] { "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture) }) start.ArgumentList.Add(a);

        var process = new Process { StartInfo = start };
        GeneratorServer server;
        try
        {
            server = new GeneratorServer(process, port, pidFile, log);
            process.OutputDataReceived += server.Heard;
            process.ErrorDataReceived += server.Heard;
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new GenerationException(GenerationFailure.Stopped, Loc.T("generate.error.did_not_start"), e);
        }
        try
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            // Playback comes first: the generator gets what the rest of the computer leaves.
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            try { File.WriteAllText(pidFile, FormattableString.Invariant($"{process.Id} {process.StartTime.ToUniversalTime().Ticks}")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            var since = Stopwatch.StartNew();
            while (!await server.HealthyAsync(ct).ConfigureAwait(false))
            {
                server.ThrowIfEnded();
                if (since.Elapsed > StartsWithin) throw new GenerationException(GenerationFailure.Stopped, Loc.T("generate.error.did_not_start"));
                await Task.Delay(200, ct).ConfigureAwait(false);
            }
            return server;
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    private void Heard(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Data)) return;
        lock (_output)
        {
            _output.Enqueue(e.Data);
            if (_output.Count > KeptLines) _output.Dequeue();
        }
    }

    private async Task<bool> HealthyAsync(CancellationToken ct)
    {
        try
        {
            using var r = await _http.GetAsync("health", ct).ConfigureAwait(false);
            return r.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
    }

    /// <summary>Posts a job, waits for it and returns its answer from <paramref name="result"/>
    /// ("result=1", "stream=0").</summary>
    public async Task<byte[]> RunAsync(string path, JsonNode body, string result, CancellationToken ct)
    {
        string? id = null;
        try
        {
            using (var posted = await _http.PostAsJsonAsync(path, body, ct).ConfigureAwait(false))
            {
                posted.EnsureSuccessStatusCode();
                id = (await posted.Content.ReadFromJsonAsync<JsonNode>(ct).ConfigureAwait(false))?["id"]?.ToString();
            }
            if (string.IsNullOrEmpty(id)) throw Failed();
            id = Uri.EscapeDataString(id);
            while (true)
            {
                var status = (await _http.GetFromJsonAsync<JsonNode>($"job?id={id}", ct).ConfigureAwait(false))?["status"]?.ToString();
                if (status == "done") break;
                if (status is not ("running" or "queued" or "pending")) throw Failed();
                await Task.Delay(250, ct).ConfigureAwait(false);
            }
            return await _http.GetByteArrayAsync($"job?id={id}&{result}", ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException or IOException
                                  || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw Failed(e);
        }
    }

    private void ThrowIfEnded()
    {
        if (_process.HasExited) throw Failed();
    }

    // The programs say why they stopped only in their output.
    private GenerationException Failed(Exception? inner = null)
    {
        string said;
        lock (_output) said = string.Join('\n', _output);
        _log?.Warn("Generate audio: the generator stopped" + (_process.HasExited ? $" ({_process.ExitCode})" : "") + (said.Length > 0 ? ":\n" + said : ""));
        string[] memory = ["out of memory", "OutOfDeviceMemory", "OutOfHostMemory", "failed to allocate", "alloc_buffer", "bad_alloc", "Insufficient Memory"];
        return memory.Any(m => said.Contains(m, StringComparison.OrdinalIgnoreCase))
            ? new GenerationException(GenerationFailure.OutOfMemory, Loc.T("generate.error.out_of_memory"), inner)
            : new GenerationException(GenerationFailure.Stopped, Loc.T("generate.error.stopped"), inner);
    }

    /// <summary>Ends a program that outlived a Nota that crashed. The start time tells it from another
    /// process that got its number since.</summary>
    private static void StopLeftOver(string pidFile, ILogSink? log)
    {
        try
        {
            if (!File.Exists(pidFile)) return;
            var parts = File.ReadAllText(pidFile).Split(' ');
            File.Delete(pidFile);
            using var old = Process.GetProcessById(int.Parse(parts[0], CultureInfo.InvariantCulture));
            if (old.StartTime.ToUniversalTime().Ticks != long.Parse(parts[1], CultureInfo.InvariantCulture)) return;
            old.Kill(entireProcessTree: true);
            log?.Info("Generate audio: stopped a generator left over from an earlier run");
        }
        catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException or InvalidOperationException
                                  or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OverflowException) { }
    }

    private static int FreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        // There is nothing to save in it, and its memory is wanted back at once.
        try { _process.Kill(entireProcessTree: true); _process.WaitForExit(5000); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        _process.Dispose();
        _http.Dispose();
        try { File.Delete(_pidFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
