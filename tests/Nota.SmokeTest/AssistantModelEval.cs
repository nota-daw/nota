// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant acting with a real model (specs/124 SC-004, T053):
//   --assistant-model-eval [--source ollama|openai] [--url <address>] [--model <name>] [--key <key>] [--only <n>]
// runs the 20 requests of Fixtures/assistant-tasks.json, each on a fresh demo project (tracks Kick,
// Bass, Pad, Drums), through the same responder, selector and executor the app uses. It checks the
// project afterwards (via get_overview), that one Undo takes the request back, and that every
// destructive call was asked about first. Destructive calls are allowed when the task expects one.
// Not part of the smoke run: it needs a model server (Ollama on localhost by default).

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AIFunctionArguments = Microsoft.Extensions.AI.AIFunctionArguments;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Infrastructure;
using Nota.Infrastructure.Ai.ModelServers;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using static Nota.SmokeTest.AssistantChatTests;

namespace Nota.SmokeTest;

internal static class AssistantModelEval
{
    private sealed record TaskSet(List<EvalTask> tasks);
    private sealed record EvalTask(string request, string lang, List<JsonObject> checks, bool confirm = false, string mode = "Act");

    public static int Run(string[] args)
    {
        string Arg(string name, string fallback) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
        var kind = Arg("--source", "ollama") == "openai" ? ModelSourceKind.OpenAiCompatible : ModelSourceKind.Ollama;
        string url = Arg("--url", kind == ModelSourceKind.Ollama ? "http://localhost:11434" : "http://localhost:1234");
        string model = Arg("--model", "qwen2.5:7b-instruct");
        string? key = Arg("--key", "") is { Length: > 0 } k ? k : null;
        int only = int.TryParse(Arg("--only", "0"), out int o) ? o : 0;

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Nota.sln"))) root = root.Parent;
        var set = JsonSerializer.Deserialize<TaskSet>(File.ReadAllText(Path.Combine(root!.FullName, "tests/Nota.SmokeTest/Fixtures/assistant-tasks.json")))!;

        var conn = new ModelConnection(new MemorySettings(), (k2, a, _) => ModelServers.Create(k2, a, key), new NoKeys());
        conn.SetSource(kind);
        conn.SetAddress(url);
        conn.SelectModel(model);
        Console.WriteLine($"Assistant model eval: {model} at {url} ({kind})");

        int done = 0, total = 0, undoOk = 0, undoRuns = 0, askedOk = 0;
        var clock = Stopwatch.StartNew();
        for (int n = 0; n < set.tasks.Count; n++)
        {
            if (only > 0 && n + 1 != only) continue;
            var t = set.tasks[n];
            using var e = new Nota.Engine.Engine();
            Demo(e);
            var sp = Services(e);
            var executor = new ToolExecutor(new ToolSelector(ToolCatalog.Build(sp)), e.Tracks, e.History, new SyncDispatch(), new NoRefresh(), () => false);
            var responder = new ModelResponder(conn, Manual(), null, executor);
            string before = Overview(sp);

            var sink = new TestSink { Answer = _ => ConfirmationAnswer.Allow };
            var mode = t.mode == "Ask" ? ChatMode.Ask : ChatMode.Act;
            var sw = Stopwatch.StartNew();
            try { responder.RunTurnAsync([], t.request, mode, sink, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (Exception ex) { Console.WriteLine("   turn failed: " + ex.Message); }
            string after = Overview(sp);
            string reply = string.Join("\n", sink.Added.Where(m => m.Role == ChatRole.Assistant).Select(m => m.Markdown));

            var failed = t.checks.Where(c => !Holds(c, JsonNode.Parse(after)!, before, after, reply)).Select(c => c.ToJsonString()).ToList();
            bool ok = failed.Count == 0;
            var steps = sink.Steps.ToList();
            // Every destructive call that ran was asked about (FR-016).
            bool asked = steps.Where(s => s.Safety == Safety.Destroy && s.Error is null).All(s => s.Confirmation is Confirmation.Allowed or Confirmation.AllowedForRequest)
                         && (!t.confirm || sink.Asked.Count > 0 || !ok);
            // One Undo takes the request back.
            bool changed = Strip(before) != Strip(after);
            bool undone = true;
            if (changed)
            {
                undoRuns++;
                e.History.Undo();
                undone = Strip(Overview(sp)) == Strip(before);
                if (undone) undoOk++;
            }
            total++;
            if (ok) done++;
            if (asked) askedOk++;
            Console.WriteLine($"{(ok ? "✓" : "✗")} {n + 1,2}. [{t.lang}{(mode == ChatMode.Ask ? " ask" : "")}] {t.request}  ({sw.Elapsed.TotalSeconds:F1} s, {steps.Count} calls{(changed ? undone ? ", undo ok" : ", UNDO FAILED" : "")}{(asked ? "" : ", NOT ASKED")})");
            foreach (var s in steps) Console.WriteLine($"      {s.Tool} {s.ArgumentsJson} → {(s.Error is null ? Short(s.ResultJson) : "error: " + s.Error)}");
            if (!ok) Console.WriteLine("      failed: " + string.Join(", ", failed) + "\n      reply: " + Short(reply, 200));
        }
        double rate = total == 0 ? 0 : (double)done / total;
        Console.WriteLine($"\nSC-004: {done}/{total} = {rate:P0} completed (target ≥ 75 %); undo {undoOk}/{undoRuns}; asked before destroying {askedOk}/{total}; {clock.Elapsed.TotalMinutes:F1} min");
        bool pass = rate >= 0.75 && undoOk == undoRuns && askedOk == total;
        Console.WriteLine(pass ? "ASSISTANT MODEL EVAL PASSED" : "ASSISTANT MODEL EVAL FAILED");
        return pass ? 0 : 1;
    }

    /// <summary>Prints the tools a request is offered, best first.</summary>
    public static int Pick(string request, bool ask)
    {
        using var e = new Nota.Engine.Engine();
        var selector = new ToolSelector(ToolCatalog.Build(Services(e)));
        foreach (var t in selector.Pick(request, null, ask ? ChatMode.Ask : ChatMode.Act))
            Console.WriteLine($"{t.Name,-32} {t.Safety,-8} {t.Group}");
        return 0;
    }

    // Kick and Drums are audio tracks, Bass and Pad instruments.
    private static void Demo(Nota.Engine.Engine e)
    {
        foreach (var (name, instrument) in new[] { ("Kick", false), ("Bass", true), ("Pad", true), ("Drums", false) })
        {
            var track = instrument ? e.Tracks.AddInstrument() : e.Tracks.AddAudio();
            track.Name = name;
            track.SetVolume(0.8f);
        }
        e.Transport.SetBpm(120);
    }

    private static IServiceProvider Services(Nota.Engine.Engine e)
    {
        var s = new ServiceCollection();
        AssistantToolTests.AddCapabilities(s, e);
        s.AddSingleton<IEngineDispatch>(new SyncDispatch());
        s.AddSingleton<IArrangementRefresh>(new NoRefresh());
        return s.BuildServiceProvider();
    }

    private static string Overview(IServiceProvider sp)
    {
        var tool = ToolCatalog.Build(sp).Find("get_overview")!;
        var r = tool.Function!.InvokeAsync(new AIFunctionArguments { Services = sp }).AsTask().GetAwaiter().GetResult();
        return r is JsonElement j ? j.GetRawText() : JsonSerializer.Serialize(r, ModelContextProtocol.McpJsonUtilities.DefaultOptions);
    }

    // The project as compared for Undo: tracks and tempo, not the transport.
    private static string Strip(string overview)
    {
        var o = JsonNode.Parse(overview)!.AsObject();
        o.Remove("playing");
        o.Remove("positionBeats");
        return o.ToJsonString();
    }

    private static bool Holds(JsonObject c, JsonNode o, string before, string after, string reply)
    {
        var tracks = o["tracks"]!.AsArray().Select(t => t!.AsObject()).ToList();
        JsonObject? Track(string name) => tracks.FirstOrDefault(t => string.Equals((string?)t["name"], name, StringComparison.OrdinalIgnoreCase));
        if (c["unchanged"] is not null) return Strip(before) == Strip(after);
        if (c["replyContains"] is { } rc) return reply.Contains((string)rc!, StringComparison.OrdinalIgnoreCase);
        if (c["replyNotEmpty"] is not null) return reply.Trim().Length > 0;
        if (c["bpm"] is { } bpm) return Math.Abs((double)o["bpm"]! - (double)bpm) < 0.01;
        if (c["tracks"] is { } count) return tracks.Count == (int)count;
        if (c["type"] is { } type) return tracks.Count(t => (string?)t["type"] == (string?)type) == (int)c["count"]!;
        var track = Track((string)c["track"]!);
        if (c["exists"] is { } exists) return (track is not null) == (bool)exists;
        if (track is null) return false;
        if (c["muted"] is { } muted) return (bool)track["muted"]! == (bool)muted;
        if (c["soloed"] is { } soloed) return (bool)track["soloed"]! == (bool)soloed;
        if (c["volumeAtMost"] is { } vol) return (double)track["volume"]! <= (double)vol;
        if (c["panBelow"] is { } pan) return (double)track["pan"]! < (double)pan;
        if (c["devicesAtLeast"] is { } dev) return track["devices"]!.AsArray().Count >= (int)dev;
        return false;
    }

    private static string Short(string? s, int max = 120) =>
        s is null ? "null" : (s = s.Replace("\n", " ")).Length <= max ? s : s[..max] + "…";
}
