// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Scripts and user tools (specs/127, delivery step 1): undo group cancel, the catalogue from a
// script, one undo step per run and revert on error, the limits, user tools published to MCP and
// the Assistant, AI drafts, the sandbox, trust and the project's embedded scripts (format v38).
// Step 2: history suspend, listeners (bars, failures, Restore and Keep on stop) and their load.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --scripting`.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Tools;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using Nota.Scripting;
using Nota.Application.Scripts;
using Nota.Scripting.Runtime;

namespace Nota.SmokeTest;

internal static partial class ScriptingTests
{
    public static IEnumerable<(bool, string)> RunAll()
    {
        foreach (var r in UndoCancel()) yield return r;
        foreach (var r in RunHistorySuspend()) yield return r;
        foreach (var r in ToolKeys()) yield return r;
        foreach (var r in ControlRunsCoalesce()) yield return r;
        foreach (var r in Diffs()) yield return r;
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-scripting-" + Guid.NewGuid().ToString("N"));
        using var e = new Nota.Engine.Engine();
        var (service, catalog) = Make(e, dir);
        try
        {
            foreach (var r in CatalogParity(service, catalog)) yield return r;
            foreach (var r in UndoAndRevert(service, e)) yield return r;
            foreach (var r in Limits(service)) yield return r;
            foreach (var r in UserToolPublish(service, catalog, e, dir)) yield return r;
            foreach (var r in Drafts(service, catalog)) yield return r;
            foreach (var r in AssistantFocus(service, catalog)) yield return r;
            foreach (var r in Sandbox(service, e)) yield return r;
            foreach (var r in Trust(service, dir)) yield return r;
            foreach (var r in ProjectRoundTrip(service, e, dir)) yield return r;
            foreach (var r in RunListeners(service, e)) yield return r;
            foreach (var r in RunRestoreOnStop(service, e)) yield return r;
            foreach (var r in RunListenerLoad(service, e)) yield return r;
            foreach (var r in RunToolPatch(service, e)) yield return r;
            foreach (var r in RunShare(service, e, dir)) yield return r;
        }
        finally
        {
            service.Dispose();
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    // T038: a user tool is a key action under "Your tools", keyed by its stable id; a key the
    // user gave it survives the tool being away (renamed, turned off) and comes back with it.
    private static IEnumerable<(bool, string)> ToolKeys()
    {
        var settings = new Nota.Application.Settings();
        string id = Nota.Application.Input.KeyBindings.DynamicPrefix + Guid.NewGuid().ToString("N");
        settings.KeyBindings![id] = new Nota.Application.KeyBindingOverride { Primary = "⌃⌥H" };
        var keys = new Nota.Application.Input.KeyBindings(Nota.Application.Input.KeyActionCatalog.Create(), settings);
        yield return (keys.Get(id) is null && settings.KeyBindings.ContainsKey(id), "a key for a tool that is not loaded yet is kept");
        keys.SetDynamic([new Nota.Application.Input.KeyAction { Id = id, Title = "Humanize", Category = "Your tools", Scope = Nota.Application.Input.KeyScope.Global }]);
        yield return (keys.Current(id)?.ToGlyphs() == "⌃⌥H", "the user's key comes back with the tool: " + keys.Current(id)?.ToGlyphs());
        var groups = Nota.Application.Input.ShortcutLayout.Build(keys.Actions, false);
        yield return (groups.Any(g => g.Title == "Your tools" && g.Rows.Any(r => r.ActionId == id)), "Settings › Shortcuts lists it under Your tools");
        keys.SetDynamic([]);
        yield return (keys.Get(id) is null && settings.KeyBindings.ContainsKey(id), "turning the tool off drops the action, keeps the key");
    }

    // T039: a CC sweep runs a tool one run at a time with the latest value, and the movement is
    // one undo group, closed after the pause; a button runs with defaults.
    private static IEnumerable<(bool, string)> ControlRunsCoalesce()
    {
        var posted = new Queue<Action>();
        var ran = new List<double?>();
        TaskCompletionSource<bool>? inFlight = null;
        int begun = 0, ended = 0, cancelled = 0;
        var runs = new Nota.Scripting.Tools.ControlRuns((_, v) => { ran.Add(v); inFlight = new(); return inFlight.Task; },
            posted.Enqueue, () => begun++, () => ended++, TimeSpan.FromSeconds(1), () => cancelled++);
        var tool = Guid.NewGuid();
        void Frame() { while (posted.Count > 0) posted.Dequeue()(); }
        for (int i = 1; i <= 10; i++) runs.Push(tool, i / 10.0, 0);
        Frame();
        yield return (ran.Count == 1 && ran[0] == 1.0 && begun == 1, $"ten values in one frame make one run with the last: {string.Join(",", ran)}");
        runs.Push(tool, 0.3, 10);
        runs.Push(tool, 0.4, 20);
        Frame();
        yield return (ran.Count == 1, "no second run while one is in flight");
        inFlight!.SetResult(true);
        yield return (ran.Count == 2 && ran[1] == 0.4, "then one run with the latest value");
        inFlight!.SetResult(true);
        runs.Poll(500);
        yield return (ended == 0 && runs.Moving, "the movement stays one undo group before its pause");
        runs.Poll(1100);
        yield return (ended == 1 && begun == 1 && !runs.Moving, "the pause closes it: one undo step");
        runs.Push(tool, null, 2000);
        Frame();
        inFlight!.SetResult(true);
        yield return (ran.Count == 3 && ran[2] is null && begun == 1, "a button runs with the defaults, no movement");
        runs.Push(tool, 0.5, 3000);
        Frame();
        var second = Guid.NewGuid();
        runs.Push(second, 0.7, 3010);
        Frame();
        yield return (begun == 2 && ran.Count == 4, "a second controller waits without nesting another undo group");
        inFlight!.SetResult(false);
        yield return (cancelled == 1 && ended == 1 && begun == 3 && ran.Last() == 0.7,
            "a failed movement rolls back before the second control starts");
        inFlight!.SetResult(true);
        runs.Poll(4200);
        yield return (ended == 2 && cancelled == 1 && !runs.Moving, "the second movement commits independently");
    }

    // T042: the draft's diff in order, with the moved and changed lines where they are.
    private static IEnumerable<(bool, string)> Diffs()
    {
        var d = Nota.Application.Scripts.LineDiff.Compute("a\nb\nc\nd", "a\nB\nc\nd\ne");
        string shape = string.Concat(d.Select(l => l.Kind switch { Nota.Application.Scripts.DiffKind.Added => "+", Nota.Application.Scripts.DiffKind.Removed => "-", _ => "=" } + l.Text));
        yield return (shape == "=a+B-b=c=d+e" || shape == "=a-b+B=c=d+e", "a line diff keeps the order: " + shape);
        yield return (Nota.Application.Scripts.LineDiff.Count("x\ny", "x\ny") == (0, 0), "the same text has no changes");
        yield return (Nota.Application.Scripts.LineDiff.Count("", "one\ntwo") == (2, 1), "from empty: the new lines, and the empty one removed");
    }

    private static (ScriptingService, ToolCatalog) Make(Nota.Engine.Engine e, string dir)
    {
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        ScriptingService? service = null;
        services.AddSingleton<IScriptDrafts>(_ => service!.Tools);
        var sp = services.BuildServiceProvider();
        var catalog = ToolCatalog.Build(sp);
        service = new ScriptingService(dir, () => catalog, e.Tracks, e.Transport, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
        catalog.UserTools = service.Tools;
        return (service, catalog);
    }

    private static RunResult Run(ScriptingService s, string source, Func<string, Task<bool>>? confirm = null, List<ConsoleLine>? console = null)
    {
        var item = s.Create("t " + Guid.NewGuid().ToString("N")[..6], source);
        try { return s.RunAsync(item, l => console?.Add(l), confirm).GetAwaiter().GetResult(); }
        finally { s.Delete(item); }
    }

    // ---- T009: nota_engine_undo_group_cancel ------------------------------------------------------

    private static IEnumerable<(bool, string)> UndoCancel()
    {
        using var e = new Nota.Engine.Engine();
        e.Tracks.AddAudio();
        e.History.Clear();
        e.Tracks.AddAudio();                       // one step the cancel must not touch
        int tracks = e.Tracks.Count;
        bool canUndo = e.History.CanUndo, canRedo = e.History.CanRedo;
        e.History.BeginGroup();
        e.History.BeginGroup();
        e.Tracks.AddAudio();
        e.Tracks.AddInstrument();
        bool nested = e.History.CancelGroup();       // inner: only closes
        e.Transport.SetBpm(97);
        bool outer = e.History.CancelGroup();
        yield return (!nested && outer && e.Tracks.Count == tracks && e.History.CanUndo == canUndo && e.History.CanRedo == canRedo,
            $"scripting: undo cancel reverts the outermost group and leaves no step (tracks {e.Tracks.Count}/{tracks}, nested {nested}, outer {outer})");
        e.History.Undo();
        yield return (e.Tracks.Count == tracks - 1, "scripting: the step before the cancelled group is still the one Undo takes");

        e.History.Redo();
        e.History.Undo();                                // a redo branch to keep
        bool redoBefore = e.History.CanRedo;
        e.History.BeginGroup();
        e.Tracks.AddAudio();
        e.History.CancelGroup();
        yield return (redoBefore && e.History.CanRedo, "scripting: a cancelled group puts the redo branch back");
        e.History.BeginGroup();
        bool empty = e.History.CancelGroup();
        yield return (empty && e.History.CanRedo, "scripting: cancelling a group that changed nothing changes nothing");
    }

    // ---- T015: catalogue parity ---------------------------------------------------------------------

    private static IEnumerable<(bool, string)> CatalogParity(ScriptingService s, ToolCatalog catalog)
    {
        foreach (string tool in new[] { "get_transport", "list_returns", "get_overview" })
        {
            var direct = catalog.Find(tool)!.Function!.InvokeAsync(new AIFunctionArguments { Services = catalog.Services }).AsTask().GetAwaiter().GetResult();
            string want = Norm(direct is JsonElement j ? j.GetRawText() : JsonSerializer.Serialize(direct, ModelContextProtocol.McpJsonUtilities.DefaultOptions));
            var r = Run(s, $"export default tool({{ name: 'Probe', can: 'read', run() {{ return nota.{tool}(); }} }});");
            yield return (r.Ok && Norm(r.ResultJson!) == want, $"scripting: nota.{tool}() returns what MCP returns ({(r.Ok ? "same" : r.Error)})");
        }
        var list = Run(s, "export default tool({ name: 'L', can: 'read', run() { return nota.list().length; } });");
        yield return (list.Ok && int.Parse(list.ResultJson!) == catalog.All.Count + 1,
            $"scripting: nota.list() names every operation, user tools too ({list.ResultJson})");
    }

    private static string Norm(string json) => JsonNode.Parse(json)!.ToJsonString();

    // ---- T016: one undo step, revert on error -------------------------------------------------------

    private static IEnumerable<(bool, string)> UndoAndRevert(ScriptingService s, Nota.Engine.Engine e)
    {
        e.History.Clear();
        int tracks = e.Tracks.Count;
        double bpm = e.Transport.Bpm;
        var ok = Run(s, "nota.add_audio_track();\nnota.add_audio_track();\nnota.set_tempo({ bpm: 133 });");
        yield return (ok.Ok && ok.LeftUndoStep && e.Tracks.Count == tracks + 2, $"scripting: a run that adds two tracks works ({ok.Error})");
        e.History.Undo();
        yield return (e.Tracks.Count == tracks && !e.History.CanUndo, $"scripting: one Undo takes the whole run back ({e.Tracks.Count}/{tracks})");
        e.Transport.SetBpm(bpm);
        e.History.Clear();

        var tempoOnly = Run(s, "nota.set_tempo({ bpm: 131 });");
        yield return (tempoOnly.Ok && !tempoOnly.LeftUndoStep && !e.History.CanUndo,
            "scripting: a run that only sets the tempo says it left no undo step (Nota keeps none for tempo)");
        e.Transport.SetBpm(bpm);

        var bad = Run(s, "nota.add_audio_track();\nnota.set_track_mute({ trackId: nota.add_audio_track(), mute: true });\nlet x = 1;\nx++;\n\n\nthrow new Error('boom');");
        yield return (!bad.Ok && bad.Reverted && bad.ErrorLine == 7 && bad.Error == "boom",
            $"scripting: a throwing script reports its line ({bad.ErrorLine}: {bad.Error})");
        yield return (e.Tracks.Count == tracks && !e.History.CanUndo && !e.History.CanRedo,
            $"scripting: …and leaves the project and history as they were ({e.Tracks.Count}/{tracks})");

        var track = e.Tracks.AddAudio();
        int id = track.Id;
        e.History.Clear();
        var mute = Run(s, $"nota.set_track_mute({{ trackId: {id}, mute: true }});\nnota.set_send({{ trackId: {id}, returnBus: 0, level: 0.9 }});\nthrow new Error('no');");
        e.Tracks.TryGetSnapshot(e.Tracks.Count - 1, out var info);
        yield return (!mute.Ok && !info.IsMuted, "scripting: a reverted run unmutes what it muted (the journal covers what undo does not)");
        var nested = s.Create("Mute nested", $"export default tool({{ name: 'Mute nested', can: 'change', run() {{ nota.set_track_mute({{ trackId: {id}, mute: true }}); }} }});");
        var outer = Run(s, "nota.user_mute_nested(); throw new Error('outer');");
        e.Tracks.TryGetSnapshot(e.Tracks.Count - 1, out info);
        yield return (outer.Error == "outer" && !info.IsMuted, $"scripting: outer rollback includes nested mute ({outer.Error})");
        var ret = e.Tracks.AddReturn()!;
        int bus = e.Tracks.GetReturnIndex(ret.Id);
        track.SetSend(bus, 0.25f);
        e.History.Clear();
        var send = Run(s, $"nota.set_send({{ trackId: {id}, returnBus: {bus}, level: 0.9 }});\nthrow new Error('no');");
        yield return (!send.Ok && Math.Abs(track.GetSend(bus) - 0.25f) < 1e-6f && !e.History.CanUndo,
            $"scripting: a reverted run puts a send back ({track.GetSend(bus)})");
        e.Tracks.Remove(ret);
        s.Delete(nested);
        e.Tracks.Remove(track);
        e.History.Clear();

        var tool = Run(s, "nota.remove_track({ trackId: 99999 });", _ => Task.FromResult(false));
        yield return (!tool.Ok && tool.Error!.Contains("not allowed"), $"scripting: a destroying call asks first; No stops the run ({tool.Error})");
        var caught = Run(s, "try { nota.set_tempo({ bpm: 'fast' }); } catch (e) { log(e.name, e.tool); }");
        yield return (caught.Ok, $"scripting: a tool error is a NotaError the script can catch ({caught.Error})");
    }

    // ---- T017: limits -------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Limits(ScriptingService s)
    {
        var loop = Run(s, "while (true) {}");
        yield return (!loop.Ok && loop.Limit is "time" or "statement" && loop.Elapsed < TimeSpan.FromSeconds(2.5),
            $"scripting: an endless loop stops in time ({loop.Limit}, {loop.Elapsed.TotalSeconds:F2} s)");
        var deep = Run(s, "function f() { return f() + 1; } f();");
        yield return (!deep.Ok && deep.Limit == "recursion", $"scripting: runaway recursion stops ({deep.Limit}: {deep.Error})");
        var mem = Run(s, "const a = []; while (true) a.push('xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx' + a.length);");
        yield return (!mem.Ok && mem.Limit is "memory" or "time" or "statement", $"scripting: a growing array stops ({mem.Limit})");
        var caught = Run(s, "try { while (true) {} } catch (e) { }");
        yield return (!caught.Ok && caught.Limit is not null, "scripting: a limit cannot be caught by the script");
    }

    // ---- T030: user tools published ------------------------------------------------------------------

    private static IEnumerable<(bool, string)> UserToolPublish(ScriptingService s, ToolCatalog catalog, Nota.Engine.Engine e, string dir)
    {
        const string src = """
            export default tool({
              name: "Double tempo",
              description: "Doubles the tempo",
              can: "change",
              params: { factor: number(1, 4, 2).describe("How much") },
              run({ factor }) { const t = nota.get_transport(); nota.set_tempo({ bpm: t.bpm * factor }); return { bpm: t.bpm * factor }; },
            });
            """;
        var item = s.Create("Double tempo", src);
        var info = s.Tools.Tools.FirstOrDefault(t => t.Name == "user_double_tempo");
        yield return (info is not null && info.Safety == Nota.Application.Assistant.Safety.Change && info.Description == "Doubles the tempo. (User tool)"
                      && info.SchemaJson.Contains("\"factor\""),
            $"scripting: a saved tool is published as user_double_tempo ({item.DeclarationError ?? "ok"})");
        yield return (catalog.Find("user_double_tempo") is { Group: "User" }, "scripting: the Assistant's catalogue offers it in group User");

        e.Transport.SetBpm(100);
        Apply(e);                                // the tempo takes effect at the next block
        e.History.Clear();
        string result = s.Tools.InvokeAsync("user_double_tempo", JsonDocument.Parse("{\"factor\":1.5}").RootElement, default).GetAwaiter().GetResult();
        Apply(e);
        yield return (Math.Abs(e.Transport.Bpm - 150) < 1e-6 && result.Contains("150"), $"scripting: calling it runs it with the arguments ({result}, {e.Transport.Bpm})");

        var server = new NotaMcpServer();
        string? problem = null;
        bool listed = false, updated = false, gone = false;
        try
        {
            server.StartAsync(FreePort(), services =>
            {
                AssistantToolTests.AddCapabilities(services, e);
                services.AddSingleton<IEngineDispatch>(new SyncDispatch());
                services.AddSingleton<IArrangementRefresh>(new NoRefresh());
            }, userTools: s.Tools).GetAwaiter().GetResult();
            var transport = new ModelContextProtocol.Client.HttpClientTransport(
                new ModelContextProtocol.Client.HttpClientTransportOptions { Endpoint = new Uri(server.Url!) });
            var client = ModelContextProtocol.Client.McpClient.CreateAsync(transport).GetAwaiter().GetResult();
            try
            {
                listed = client.ListToolsAsync().AsTask().GetAwaiter().GetResult().Any(t => t.Name == "user_double_tempo");
                s.Save(item, src.Replace("Doubles the tempo", "Makes it twice as fast"));
                updated = client.ListToolsAsync().AsTask().GetAwaiter().GetResult()
                    .Any(t => t.Name == "user_double_tempo" && t.Description == "Makes it twice as fast. (User tool)");
                s.SetEnabled(item, false);
                gone = client.ListToolsAsync().AsTask().GetAwaiter().GetResult().All(t => t.Name != "user_double_tempo");
                s.SetEnabled(item, true);
            }
            finally { client.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
        catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
        finally { server.StopAsync().GetAwaiter().GetResult(); }
        yield return (problem is null && listed && updated && gone,
            problem ?? $"scripting: MCP lists the tool, follows an edit and drops it when off (listed {listed}, updated {updated}, gone {gone})");

        var (again, _) = Make(e, dir);
        using (again)
            yield return (again.Tools.Tools.Any(t => t.Name == "user_double_tempo"),
                "scripting: after a restart the library's tools are published at once");

        var clash = s.Create("Clash", "export default tool({ name: 'Add audio track', run() {} });");
        yield return (clash.DeclarationError is { } c && c.Contains("built-in") && s.Tools.Tools.All(t => t.Name != "user_add_audio_track"),
            $"scripting: a tool named like a built-in operation is refused ({clash.DeclarationError})");
        var twin = s.Create("Twin", "export default tool({ name: 'double TEMPO', run() {} });");
        yield return (twin.DeclarationError is { } t2 && t2.Contains("already"), $"scripting: two tools cannot share a name ({twin.DeclarationError})");
        s.Delete(item);
        yield return (s.Tools.Tools.All(t => t.Name != "user_double_tempo") && catalog.Find("user_double_tempo") is null,
            "scripting: a deleted tool leaves MCP and the Assistant");
    }

    // ---- T031: drafts ----------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Drafts(ScriptingService s, ToolCatalog catalog)
    {
        var draftTool = catalog.Find("draft_user_tool")!;
        var args = new AIFunctionArguments(new Dictionary<string, object?>
        {
            ["source"] = JsonDocument.Parse("\"export default tool({ name: 'Halve tempo', run() { nota.set_tempo({ bpm: nota.get_transport().bpm / 2 }); } });\"").RootElement,
        }) { Services = catalog.Services };
        var idObj = draftTool.Function!.InvokeAsync(args).AsTask().GetAwaiter().GetResult();
        Guid id = Guid.Parse(idObj is JsonElement j ? j.GetString()! : idObj!.ToString()!);
        var item = s.Find(id)!;
        yield return (item.Draft is not null && s.Tools.Tools.All(t => t.Name != "user_halve_tempo"),
            "scripting: draft_user_tool makes a draft that is not callable");
        bool bad = false;
        try { s.Tools.Draft(id, "export default tool({ name: 'x', run() { ", "mcp", ""); }
        catch (ArgumentException ex) { bad = ex.Message.StartsWith("Line "); }
        yield return (bad, "scripting: a draft that does not parse is refused with its line");
        s.AllowDraft(item);
        yield return (item.Draft is null && s.Tools.Tools.Any(t => t.Name == "user_halve_tempo"), "scripting: Allow promotes the draft");
        var names = ToolSafety.ByName.Keys.Where(n => n.Contains("user_tool") || n.Contains("script")).ToList();
        yield return (names.All(n => n is "list_user_tools" or "read_user_tool" or "draft_user_tool"),
            $"scripting: the AI can list, read and draft — nothing that allows, deletes or trusts ({string.Join(", ", names)})");
        s.Delete(item);
    }

    // ---- T055: what the user has open, for the Assistant (FR-005a) ----------------------------------------

    private static IEnumerable<(bool, string)> AssistantFocus(ScriptingService s, ToolCatalog catalog)
    {
        var item = s.Create("Focused one", "log('open');");
        var read = catalog.Find("read_user_tool")!;
        object? Read()
        {
            var args = new AIFunctionArguments(new Dictionary<string, object?>()) { Services = catalog.Services };
            try { return read.Function!.InvokeAsync(args).AsTask().GetAwaiter().GetResult(); }
            catch (Exception ex) { return ex; }
        }
        s.Tools.Focused = null;
        yield return (Read() is Exception ex && ex.Message.Contains("pass an id"),
            "scripting: read_user_tool without an id asks for one when nothing is open");
        s.Tools.Focused = item.Id;
        var got = Read();
        string text = got is JsonElement je ? je.GetRawText() : JsonSerializer.Serialize(got);
        yield return (text.Contains("Focused one") && text.Contains("log("),
            "scripting: read_user_tool without an id reads the script open in the Scripts panel");
        var selector = new ToolSelector(catalog);
        string[] pinned = ["read_user_tool", "draft_user_tool"];
        var act = selector.Pick("make it louder", null, Nota.Application.Assistant.ChatMode.Act, pinned).Select(t => t.Name).ToList();
        var ask = selector.Pick("make it louder", null, Nota.Application.Assistant.ChatMode.Ask, pinned).Select(t => t.Name).ToList();
        yield return (act.Contains("read_user_tool") && act.Contains("draft_user_tool") && ask.Contains("read_user_tool") && !ask.Contains("draft_user_tool"),
            "scripting: an open script offers the Assistant its read and draft tools (draft only in Act)");
        s.Tools.Focused = null;
        s.Delete(item);
    }

    // ---- T043: the sandbox -------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Sandbox(ScriptingService s, Nota.Engine.Engine e)
    {
        var r = Run(s, "export default tool({ name: 'Probe', can: 'read', run() { return [typeof require, typeof fetch, typeof importNamespace, typeof System, typeof process, typeof setTimeout, typeof XMLHttpRequest]; } });");
        yield return (r.Ok && r.ResultJson!.Replace("\"undefined\"", "").Trim('[', ']', ',').Replace(",", "") == "",
            $"scripting: no require, fetch, CLR, process or timers ({r.ResultJson})");
        double bpm = e.Transport.Bpm;
        var ro = Run(s, "export default tool({ name: 'Sneaky', can: 'read', run() { nota.set_tempo({ bpm: 61 }); } });");
        yield return (!ro.Ok && ro.Error!.Contains("needs 'change'") && e.Transport.Bpm == bpm,
            $"scripting: a read tool cannot change the project ({ro.Error})");
    }

    // ---- T044: trust ----------------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Trust(ScriptingService s, string dir)
    {
        var local = s.Create("Shared", "on('bar', () => log(1));");
        var project = (Nota.Application.IProjectScripts)s;
        project.Apply([new Nota.Application.ProjectScript(local.Id, "script", "Shared", local.Source, 1, "", "", true)]);
        yield return (s.Items.Count(x => x.Id == local.Id) == 1 && s.Find(local.Id)?.Origin == ScriptOrigin.Project,
            "scripting: an embedded listener shadows its library copy");
        project.Apply([]);
        yield return (s.Find(local.Id) == local, "scripting: closing the project restores the library copy");
        s.Delete(local);
        var patch = new Nota.Application.Patches.PatchDocument("tool", "Imported");
        patch.AddBlock("event.run", 0, 0, id: "go");
        project.Apply([new Nota.Application.ProjectScript(Guid.NewGuid(), "toolPatch", "Imported", patch.ToJson(), 1, "", "", true)]);
        var imported = s.ProjectItems.Single();
        s.SavePatch(imported, imported.Source + " ");
        yield return (s.TrustOf(imported) == ScriptTrustState.Untrusted && imported.Tool is null,
            "scripting: editing a project patch does not grant trust");
        const string src = "export default tool({ name: 'From elsewhere', run() { return 1; } });";
        var id = Guid.NewGuid();
        ((Nota.Application.IProjectScripts)s).Apply([new Nota.Application.ProjectScript(id, "script", "From elsewhere", src, 3, "", "", true)]);
        var item = s.Find(id)!;
        yield return (s.TrustOf(item) == ScriptTrustState.Untrusted && s.Tools.Tools.All(t => t.Name != "user_from_elsewhere"),
            "scripting: a project's script from elsewhere opens off");
        var refused = s.RunAsync(item, null, null).GetAwaiter().GetResult();
        yield return (!refused.Ok, "scripting: an untrusted script does not run");
        s.Allow(item);
        yield return (s.TrustOf(item) == ScriptTrustState.Allowed && s.Tools.Tools.Any(t => t.Name == "user_from_elsewhere"),
            "scripting: Allow turns it on and publishes it");
        s.Save(item, src.Replace("return 1", "return 2"));
        yield return (s.TrustOf(item) == ScriptTrustState.Allowed, "scripting: editing it in this Nota keeps it allowed");

        string changed = src.Replace("return 1", "nota.remove_track({ trackId: 1 })");
        ((Nota.Application.IProjectScripts)s).Apply([new Nota.Application.ProjectScript(id, "script", "From elsewhere", changed, 4, "", "", true)]);
        item = s.Find(id)!;
        yield return (s.TrustOf(item) == ScriptTrustState.Untrusted && s.Trust.LastAllowed(id)!.Contains("return 2"),
            "scripting: changed outside Nota, it is off again and the review has the last allowed text");
        var fresh = new Nota.Scripting.Trust.TrustStore(dir);
        yield return (fresh.IsAllowed(Nota.Scripting.Trust.Fingerprint.Of(src.Replace("return 1", "return 2"))),
            "scripting: trust survives a restart (scripting/trust.json)");
        ((Nota.Application.IProjectScripts)s).Apply([]);
    }

    // ---- T014: format v38 -------------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> ProjectRoundTrip(ScriptingService s, Nota.Engine.Engine e, string dir)
    {
        string bundle = Path.Combine(dir, "p.nota");
        var store = e.ProjectStore();
        store.Scripts = s;
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        ((Nota.Application.IProjectScripts)s).Apply([
            new Nota.Application.ProjectScript(a, "script", "One", "log('one');", 1, "", "", true),
            new Nota.Application.ProjectScript(b, "script", "Two", "log('two');\r\nlog(2);", 1, "me", "two lines", false, "log('draft');", "assistant", "make it two"),
        ]);
        store.Save(new Nota.Application.TransportState(120, 1, false, false), bundle);
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(bundle, ProjectService.ManifestName)))!;
        yield return ((int)json["formatVersion"]! == ProjectService.CurrentFormatVersion && json["scripting"]?["items"]?.AsArray().Count == 2
                      && File.Exists(Path.Combine(bundle, "scripting", a + ".js")),
            "scripting: a project writes its scripts (manifest entries and scripting/<id>.js)");
        ((Nota.Application.IProjectScripts)s).Apply([]);
        using var e2 = new Nota.Engine.Engine();
        var store2 = e2.ProjectStore();
        store2.Scripts = s;
        store2.Load(bundle);
        var two = s.Find(b);
        yield return (s.ProjectItems.Count == 2 && two is { Enabled: false, Description: "two lines" } && two.Source == "log('two');\r\nlog(2);"
                      && two.Draft?.Request == "make it two",
            $"scripting: …and reads them back ({s.ProjectItems.Count} items)");

        var items = json["scripting"]!["items"]!.AsArray();
        items[0]!["file"] = Path.Combine(bundle, "scripting", b + ".js");
        items[1]!["file"] = "../outside.js";
        File.WriteAllText(Path.Combine(bundle, ProjectService.ManifestName), json.ToJsonString());
        store2.Load(bundle);
        yield return (s.ProjectItems.Count == 0, "scripting: absolute and parent-relative manifest paths are ignored");

        var old = JsonNode.Parse(File.ReadAllText(Path.Combine(bundle, ProjectService.ManifestName)))!.AsObject();
        old["formatVersion"] = 37;
        old.Remove("scripting");
        File.WriteAllText(Path.Combine(bundle, ProjectService.ManifestName), old.ToJsonString());
        var doc = ProjectService.Load(bundle);
        yield return (doc.Scripting is null && doc.FormatVersion == 37 || doc.Scripting is null, "scripting: a v37 file opens with no scripts");
        ((Nota.Application.IProjectScripts)s).Apply([]);
    }

    private static void Apply(Nota.Engine.Engine e) => e.RenderOffline(new float[512], 256, 48000.0);

    // ---- step 3: tool patches (T068) ------------------------------------------------------------

    // "Alternate mute": On bar start → bar mod 2 → If = 1 → set_track_mute on, else off. It
    // compiles, mutes the track on odd bars over 8 bars, round-trips, refuses a wrong wire with a
    // reason, shows as script, and a failing box is named by the error's line.
    private static IEnumerable<(bool, string)> RunToolPatch(ScriptingService s, Nota.Engine.Engine e)
    {
        int track = e.Tracks.AddAudio().Id;
        var doc = new Nota.Application.Patches.PatchDocument("tool", "Alternate mute");
        doc.AddBlock("event.bar", 60, 70, id: "bar");
        doc.AddBlock("logic.math", 220, 150, new JsonObject { ["op"] = "mod", ["b"] = 2 }, "odd");
        doc.AddBlock("logic.if", 300, 70, new JsonObject { ["op"] = "=", ["than"] = 1 }, "if");
        doc.AddBlock("value.track", 10, 280, new JsonObject { ["value"] = track }, "trk");
        doc.AddBlock("op.set_track_mute", 560, 54, new JsonObject { ["mute"] = true }, "on");
        doc.AddBlock("op.set_track_mute", 560, 200, new JsonObject { ["mute"] = false }, "off");
        var blocks = s.Blocks();
        var wires = new[]
        {
            ("bar.fired", "if.run"), ("bar.bar", "odd.a"), ("odd.out", "if.value"), ("if.yes", "on.run"), ("if.no", "off.run"),
            ("trk.out", "on.trackId"), ("trk.out", "off.trackId"),
        };
        var refused = new List<string>();
        foreach (var (from, to) in wires)
        {
            var w = Nota.Application.Patches.PatchWire.Parse(from, to)!;
            if (Nota.Scripting.Patches.ToolPatchCompiler.CheckWire(doc, blocks, w) is { } why) refused.Add($"{from}→{to}: {why}");
            else doc.AddWire(w);
        }
        yield return (refused.Count == 0, "scripting: the Alternate mute patch wires up " + string.Join("; ", refused));
        string? wrong = Nota.Scripting.Patches.ToolPatchCompiler.CheckWire(doc, blocks, Nota.Application.Patches.PatchWire.Parse("bar.fired", "odd.b")!);
        string? twice = Nota.Scripting.Patches.ToolPatchCompiler.CheckWire(doc, blocks, Nota.Application.Patches.PatchWire.Parse("bar.beat", "if.value")!);
        yield return (wrong?.Contains("event") == true && twice?.Contains("already has a wire") == true,
            $"scripting: a wrong wire is refused with a reason ({wrong} / {twice})");

        var compiled = Nota.Scripting.Patches.ToolPatchCompiler.Compile(doc, blocks);
        yield return (compiled.Ok && compiled.Script.Contains("on(\"bar\"") && compiled.Script.Contains("nota.set_track_mute(")
                      && compiled.Script.Contains("__mod(ev.bar, 2)"),
            "scripting: Show as script prints the patch as JavaScript: " + (compiled.Ok ? compiled.Script.Replace("\n", " ⏎ ") : string.Join("; ", compiled.Errors)));
        var (again, _) = Nota.Application.Patches.PatchDocument.Parse(doc.ToJson());
        yield return (again is not null && again.Blocks.Count == 6 && again.Wires.Count == wires.Length && again.Position("on") == (560, 54),
            "scripting: a patch round-trips through its JSON");
        var extra = JsonNode.Parse(doc.ToJson())!.AsObject();
        extra["card"] = new JsonObject { ["sections"] = new JsonArray() };
        var (kept, _) = Nota.Application.Patches.PatchDocument.Parse(extra.ToJsonString());
        yield return (kept!.ToJson().Contains("\"card\""), "scripting: keys a patch does not know are kept");

        // An event box may only start what can be put back when the patch stops: adding a track
        // from On bar is refused at check time (from On run it is fine).
        var adds = new Nota.Application.Patches.PatchDocument("tool", "Adds");
        adds.AddBlock("event.bar", 0, 0, id: "bar");
        adds.AddBlock("op.add_audio_track", 200, 0, id: "add");
        adds.AddWire(Nota.Application.Patches.PatchWire.Parse("bar.fired", "add.run")!);
        var refusedAdd = Nota.Scripting.Patches.ToolPatchCompiler.Compile(adds, blocks);
        yield return (!refusedAdd.Ok && refusedAdd.Errors.Any(er => er.Block == "add" && er.Message.Contains("On run")),
            "scripting: an event box can't start an edit that can't be put back: " + string.Join("; ", refusedAdd.Errors));

        var item = s.Create("Alternate mute", doc.ToJson(), ScriptKind.ToolPatch);
        Flush(s);
        yield return (item.Kind == ScriptKind.ToolPatch && item.DeclarationError is null && item.Listens is [{ Event: "bar" }] && s.Host.Listening.Contains(item.Id),
            $"scripting: a saved tool patch listens like a script ({item.DeclarationError})");
        e.Transport.SetBpm(120);
        e.Transport.Seek(0);
        e.Transport.Play();
        var buf = new float[2 * 2048];
        var muted = new List<string>();
        int lastBar = 0;
        for (int guard = 0; guard < 2000 && e.Transport.PositionBeats < 31.9; guard++)
        {
            e.RenderOffline(buf, 2048, 48000.0);
            TickListeners(s);
            int bar = (int)Math.Floor(e.Transport.PositionBeats / 4) + 1;
            if (bar == lastBar) continue;
            lastBar = bar;
            bool on = e.Tracks.FindById(track)?.TryGetSnapshot(out var info) == true && info.IsMuted;
            muted.Add(bar + (on ? "m" : "-"));
        }
        Transport(s, e, false);
        string shape = string.Join(" ", muted);
        yield return (shape == "1m 2- 3m 4- 5m 6- 7m 8-", "scripting: the patch mutes the track on odd bars over 8 bars: " + shape);
        s.Delete(item);
        Flush(s);

        var tool = new Nota.Application.Patches.PatchDocument("tool", "Mute missing");
        tool.AddBlock("event.run", 0, 0, id: "go");
        tool.AddBlock("op.set_track_mute", 200, 0, new JsonObject { ["trackId"] = "nope", ["mute"] = true }, "bad");
        tool.AddWire(Nota.Application.Patches.PatchWire.Parse("go.fired", "bad.run")!);
        tool.AddBlock("op.set_track_mute", 400, 0, new JsonObject { ["trackId"] = "nope", ["mute"] = false }, "next");
        tool.AddWire(Nota.Application.Patches.PatchWire.Parse("bad.done", "next.run")!);
        var t = s.Create("Mute missing", tool.ToJson(), ScriptKind.ToolPatch);
        var run = s.RunAsync(t, null, null).GetAwaiter().GetResult();
        string? box = s.BlockAt(t, run.ErrorLine);
        yield return (t.Tool is { Can: Nota.Application.Assistant.Safety.Change } && !run.Ok && box == "bad",
            $"scripting: a patch with On run is a tool, and a failing box is named ({run.Error}, line {run.ErrorLine} → {box})");
        s.Delete(t);
    }

    // ---- step 2: listeners (T056–T058, T066) ----------------------------------------------------

    // T058: under history suspend (nesting) edits push no undo step and the redo branch stays.
    private static IEnumerable<(bool, string)> RunHistorySuspend()
    {
        using var e = new Nota.Engine.Engine();
        e.History.Clear();
        int id = e.Tracks.AddAudio().Id;
        e.History.Undo();
        bool redo = e.History.CanRedo;
        int tracks = e.Tracks.Count;
        e.History.Suspend();
        e.History.Suspend();
        var a = e.Tracks.AddAudio();
        e.History.Resume();
        e.Tracks.AddAudio();                 // still suspended: the outer one is open
        a.SetVolume(0.3f);
        e.History.Resume();
        yield return (redo && e.History.CanRedo && !e.History.CanUndo && e.Tracks.Count == tracks + 2,
            $"scripting: edits under history suspend push no step and keep redo (undo {e.History.CanUndo}, redo {e.History.CanRedo}, tracks {e.Tracks.Count}/{tracks + 2})");
        e.Tracks.AddAudio();
        yield return (e.History.CanUndo && !e.History.CanRedo, "scripting: after resume an edit is a step again");
        e.History.Resume();                 // one too many: ignored
        e.Tracks.AddAudio();
        yield return (e.History.CanUndo, "scripting: a stray resume does not suspend or break history");
        _ = id;
    }

    // Play or stop the transport offline, then read it into the hub and let the listeners run.
    private static void Transport(ScriptingService s, Nota.Engine.Engine e, bool play)
    {
        if (play) e.Transport.Play(); else e.Transport.Stop();
        for (int i = 0; i < 4 && e.Transport.IsPlaying != play; i++) Apply(e);
        s.Events.Tick();
        Flush(s);
    }

    // Drain each event before advancing playback. Flush runs a fresh script engine,
    // so doing it on every silent block adds GC pressure to the timed listeners.
    private static void TickListeners(ScriptingService s)
    {
        long before = s.Events.Count;
        s.Events.Tick();
        if (s.Events.Count != before) Flush(s);
    }

    // The worker runs in order: a run queued behind the listeners' finishes after them.
    private static void Flush(ScriptingService s) => s.Host.RunAsync(new RunRequest("", "flush")).GetAwaiter().GetResult();

    private static float Volume(Nota.Engine.Engine e, int track) =>
        e.Tracks.FindById(track)?.TryGetSnapshot(out var info) == true ? info.Volume : float.NaN;

    // T056: a bar listener logs 1–8 over 8 bars; one that throws three times turns itself off.
    private static IEnumerable<(bool, string)> RunListeners(ScriptingService s, Nota.Engine.Engine e)
    {
        var logs = new List<string>();
        var errors = new List<ConsoleLine>();
        void OnLine(Guid _, ConsoleLine l) { lock (logs) { if (l.Kind == ConsoleKind.Log) logs.Add(l.Text); else errors.Add(l); } }
        s.Host.ListenerConsole += OnLine;
        e.Transport.SetBpm(120);
        e.Transport.SetTimeSignature(4, 4);
        e.Transport.Seek(0);
        var item = s.Create("Bars", "on('bar', function (ev) { log(ev.bar); });");
        Flush(s);
        yield return (item.Listens is [{ Event: "bar", OnStop: Nota.Application.Scripts.StopMode.Restore }] && s.Host.Listening.Contains(item.Id),
            "scripting: a script with on('bar', …) is read as a listener and starts listening");
        e.Transport.Play();
        var buf = new float[2 * 2048];
        for (int guard = 0; guard < 2000 && e.Transport.PositionBeats < 31.9; guard++)
        {
            e.RenderOffline(buf, 2048, 48000.0);
            TickListeners(s);
        }
        Transport(s, e, false);
        string got;
        string diagnostics;
        lock (logs)
        {
            got = string.Join(",", logs);
            diagnostics = string.Join(" ", errors.Select(l => l.Text));
        }
        yield return (got == "1,2,3,4,5,6,7,8", $"scripting: a bar listener logs each bar 1–8 over 8 bars: {got} {diagnostics}".TrimEnd());
        s.Delete(item);
        Flush(s);
        yield return (!s.Host.Listening.Contains(item.Id), "scripting: a deleted script stops listening");

        int before = e.Tracks.Count;
        var structural = s.Create("Structure", "on('tempo', () => { nota.add_audio_track(); });");
        Flush(s);
        s.Events.Tick();
        e.Transport.SetBpm(119);
        Apply(e);
        s.Events.Tick();
        Flush(s);
        yield return (e.Tracks.Count == before && s.Host.ListenerState(structural.Id) is [{ Failures: > 0 }],
            "scripting: listeners refuse structural edits before they change the project");
        s.Delete(structural);
        var bad = s.Create("Fails", "on('tempo', function () { throw new Error('boom'); });");
        Flush(s);
        s.Events.Tick();                  // the tempo's baseline
        for (int i = 0; i < 4; i++)
        {
            e.Transport.SetBpm(121 + i);
            Apply(e);
            s.Events.Tick();
            Flush(s);
        }
        var state = s.Host.ListenerState(bad.Id);
        int failed;
        bool said;
        lock (logs)
        {
            failed = errors.Count(l => l.Kind == ConsoleKind.Error && l.Text.Contains("boom"));
            said = errors.Any(l => l.Kind == ConsoleKind.Warn && l.Text.Contains("is off"));
        }
        yield return (state is [{ Enabled: false, Failures: 3 }] && failed == 3 && said,
            $"scripting: three failures in a row turn a listener off and say so (errors {failed}, said {said})");
        s.Delete(bad);
        Flush(s);
        s.Host.ListenerConsole -= OnLine;
        e.Transport.SetBpm(120);
    }

    // T057: Restore puts the value back on stop and leaves no undo step; Keep keeps it; a hand
    // edit during playback becomes the value to restore to.
    private static IEnumerable<(bool, string)> RunRestoreOnStop(ScriptingService s, Nota.Engine.Engine e)
    {
        var trackObj = e.Tracks.AddAudio();
        int track = trackObj.Id;
        trackObj.SetVolume(0.8f);
        Apply(e);
        e.History.Clear();
        string Raise(string mode) => "function raise() { nota.set_track_volume({ trackId: " + track + ", volume: 0.25 }); }\n"
            + "on('transportStart', raise" + mode + ");\non('tempo', raise" + mode + ");";

        var nested = s.Create("Lower", $"export default tool({{ name: 'Lower', can: 'change', run() {{ nota.set_track_volume({{ trackId: {track}, volume: 0.4 }}); }} }});");
        var caller = s.Create("Call lower", "on('transportStart', () => nota.user_lower());");
        Flush(s);
        Transport(s, e, true);
        float lowered = Volume(e, track);
        Transport(s, e, false);
        yield return (Math.Abs(lowered - 0.4f) < 1e-4 && Math.Abs(Volume(e, track) - 0.8f) < 1e-4 && !e.History.CanUndo,
            $"scripting: Restore includes nested tool edits ({lowered} → {Volume(e, track)})");
        s.Delete(caller);
        s.Delete(nested);
        var restore = s.Create("Raise", Raise(""));
        Flush(s);
        Transport(s, e, true);
        float during = Volume(e, track);
        bool noStep = !e.History.CanUndo;
        Transport(s, e, false);
        yield return (Math.Abs(during - 0.25f) < 1e-4 && Math.Abs(Volume(e, track) - 0.8f) < 1e-4 && noStep && !e.History.CanUndo,
            $"scripting: Restore puts the listener's value back on stop and leaves no undo step ({during} → {Volume(e, track)}, undo {e.History.CanUndo})");

        Transport(s, e, true);
        trackObj.SetVolume(0.6f);    // the user moves the fader while it plays
        Apply(e);
        float hand = Volume(e, track);
        s.Events.Tick();                  // the tempo's baseline
        e.Transport.SetBpm(131);
        Apply(e);
        s.Events.Tick();                  // the listener writes again
        Flush(s);
        float again = Volume(e, track);
        Transport(s, e, false);
        yield return (Math.Abs(again - 0.25f) < 1e-4 && Math.Abs(Volume(e, track) - 0.6f) < 1e-4,
            $"scripting: a hand edit during playback becomes the value Restore goes back to (hand {hand}, listener {again}, after stop {Volume(e, track)})");
        s.Delete(restore);
        Flush(s);

        trackObj.SetVolume(0.8f);
        var keep = s.Create("Keep", Raise(", { onStop: 'keep' }"));
        Flush(s);
        Transport(s, e, true);
        Transport(s, e, false);
        yield return (keep.Listens.All(l => l.OnStop == Nota.Application.Scripts.StopMode.Keep) && Math.Abs(Volume(e, track) - 0.25f) < 1e-4,
            $"scripting: Keep leaves the listener's value when the transport stops ({Volume(e, track)})");
        s.Delete(keep);
        Flush(s);

        // A listener may recolour and rename a track (what a tool patch's event box does): both
        // come back on stop, like a volume.
        trackObj.ColorIndex = 2;
        trackObj.Name = "Before";
        Apply(e);
        e.History.Clear();
        var paint = s.Create("Paint", "on('transportStart', () => { nota.set_track_color({ trackId: " + track + ", colorIndex: 5 }); "
            + "nota.rename_track({ trackId: " + track + ", name: 'Playing' }); });");
        Flush(s);
        Transport(s, e, true);
        (int Color, string Name) painted = (trackObj.ColorIndex, trackObj.Name);
        Transport(s, e, false);
        yield return (painted == (5, "Playing") && trackObj.ColorIndex == 2 && trackObj.Name == "Before" && !e.History.CanUndo,
            $"scripting: a listener may set a track's colour and name, and both come back on stop ({painted} → {trackObj.ColorIndex}, {trackObj.Name})");
        s.Delete(paint);
        Flush(s);
        e.Transport.SetBpm(120);
    }

    // T066 (SC-005): 20 beat listeners at 140 BPM over 10 minutes of offline-driven time. Every
    // beat reaches every listener, none fails, and a frame's event work stays far below a frame.
    private static IEnumerable<(bool, string)> RunListenerLoad(ScriptingService s, Nota.Engine.Engine e)
    {
        e.Transport.SetBpm(140);
        e.Transport.Seek(0);
        var items = Enumerable.Range(0, 20)
            .Select(i => s.Create("Beat " + i, "var n = 0; on('beat', function (ev) { n++; if (ev.beat < 1) throw new Error('beat'); });"))
            .ToList();
        Flush(s);
        e.Transport.Play();
        const int block = 768;                     // 16 ms at 48 kHz: one UI frame per tick
        var buf = new float[2 * block];
        double slowest = 0;
        int ticks = 0;
        var sw = new System.Diagnostics.Stopwatch();
        for (; ticks < 10 * 60 * 48000 / block; ticks++)
        {
            e.RenderOffline(buf, block, 48000.0);
            sw.Restart();
            s.Events.Tick();
            slowest = Math.Max(slowest, sw.Elapsed.TotalMilliseconds);
            if (ticks % 24 == 0) Flush(s);         // drain before the next beat (26.8 ticks), avoiding coalescing
        }
        Flush(s);
        int beats = (int)Math.Floor(e.Transport.PositionBeats);
        e.Transport.Stop();
        Apply(e);
        var runs = items.Select(i => s.Host.ListenerState(i.Id) is [var st] ? st : default).ToList();
        long least = runs.Min(r => r.Runs);
        bool allOn = runs.All(r => r.Enabled && r.Failures == 0);
        yield return TimingBudget.Check(allOn && least >= beats * 0.98, slowest < 4.0,
            $"scripting: 20 beat listeners over 10 min at 140 BPM: each ran {least} times for ~{beats} beats, none failed, slowest tick {slowest:F2} ms");
        foreach (var i in items) s.Delete(i);
        Flush(s);
        e.Transport.Seek(0);
        e.Transport.SetBpm(120);
    }

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
