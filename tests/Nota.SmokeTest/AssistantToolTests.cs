// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant acting through Nota's tools (specs/124 US3, T040/T052): the in-process catalog
// equals what the MCP server lists; the selector offers the right dozen; arguments are checked
// against the schema; and a scripted model's requests run on a real engine — steps recorded,
// one Undo for the whole request, a destructive call asked about (Deny / Allow for this
// request), refusals for tools not offered, bad arguments, Ask mode and recording, the 25-call
// and three-failure limits, find_tools for a request in Russian, and a server that takes no
// tools. No real model.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Infrastructure;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using static Nota.SmokeTest.AssistantChatTests;

namespace Nota.SmokeTest;

internal static class AssistantToolTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AddCapabilities(services, e);
        var dispatch = new CancellationDispatch();
        services.AddSingleton<IEngineDispatch>(dispatch);
        services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        using var sp = services.BuildServiceProvider();
        var catalog = ToolCatalog.Build(sp);
        var selector = new ToolSelector(catalog);

        foreach (var r in Catalog(catalog)) yield return r;
        foreach (var r in Parity(catalog, e)) yield return r;
        foreach (var r in Selector(selector)) yield return r;
        foreach (var r in Schemas()) yield return r;
        foreach (var r in Requests(selector, e, dispatch)) yield return r;
        yield return PendingPluginEdit();
        foreach (var r in PluginProfileTests.Run()) yield return r;
        yield return PendingStemEdit();
        foreach (var r in DeviceGuideChecks()) yield return r;
    }

    private static IEnumerable<(bool, string)> DeviceGuideChecks()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddAudio();
        int index = track.Devices.AddAudioEffectIndex(3);
        var tools = new Nota.Mcp.Tools.DeviceTools(engine.Tracks, engine.Mixer, engine.History,
            new SyncDispatch(), new NoRefresh());
        string Text(int id) => tools.GetDeviceText(track.Id, index, id).GetAwaiter().GetResult();
        string before = Text(0);
        // The command guides live in the device skills (specs/143 part B).
        var skills = Nota.Mcp.Skills.SkillLibrary.BuiltIn;
        string guide = skills.ForDevice("audio", 3)?.Body ?? "";
        yield return (guide.Contains("clears the loop") && !guide.Contains("Reverb") && before.Length > 0 && Text(0) == before,
            "MCP device skills: the inserted delay has its own skill and keeps its normal text IDs");
        yield return (skills.ForDevice("audio", 999) is null && skills.ForDevice("audio", 22)?.Body.Contains("get_device_state") == true
            && skills.ForDevice("audio", 20)?.Body.Contains("IR name") == true,
            "MCP device skills: unsupported kinds have none and Lens and Chamber have distinct skills");
    }

    private static (bool, string) PendingPluginEdit()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddAudio();
        track.Devices.AddAudioEffect(4);
        track.Devices.AddAudioEffect(4);
        var dispatch = new CancellationDispatch();
        // Change the slot on the dispatch that services pending loads, after the tool captured it.
        dispatch.BeforeNextResult = () => dispatch.BeforeNextResult = () => track.Devices.MoveAudioEffect(0, 1);
        var tools = new Nota.Mcp.Tools.PluginTools(engine.Tracks, engine.Mixer, engine.History,
            dispatch, new NoRefresh(), new PluginCatalog());
        try { tools.SetPluginParam(track.Id, 0, 0, 0.25f).GetAwaiter().GetResult(); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("changed while waiting", StringComparison.Ordinal))
        {
            return (true, "MCP rejects a pending parameter edit after a same-kind device reorder");
        }
        return (false, "MCP rejects a pending parameter edit after a same-kind device reorder");
    }

    private static (bool, string) PendingStemEdit()
    {
        const string label = "stems rejects an old clip job when a replacement project reuses the track id";
        string scratch = Directory.CreateTempSubdirectory("nota-mcp-stems-").FullName;
        try
        {
            string path = Path.Combine(scratch, "source.wav");
            WavWriter.WriteSine(path, seconds: 0.5, freq: 330, sampleRate: 44100);
            using var engine = new Nota.Engine.Engine();
            var ai = new ClipAi(engine.Tracks, engine.Audio, engine.Samples, engine.History,
                new SampleProvenance(engine.Tracks), new ModelStore(scratch, [], null));
            var source = engine.Tracks.AddAudio();
            int clip = source.Clips.AddAudio(path, 0, 0, 0, 1);
            var job = ai.ReadStemSource(source.Id, clip);

            engine.Reset();
            var replacement = engine.Tracks.AddAudio();
            int replacementClip = replacement.Clips.AddAudio(path, 0, 0, 0, 1);
            using var stems = new StemFiles { Paths = [path, path, path, path] };
            try { ai.ApplyStems(job, stems); }
            catch (InvalidOperationException ex) when (ex.Message == "The clip's track is gone.")
            {
                return (replacement.Id == source.Id && engine.Tracks.Count == 1
                    && replacement.Clips.TryGetSnapshot(replacementClip, out var saved) && saved.IsActive, label);
            }
            return (false, label);
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }

    internal static void AddCapabilities(IServiceCollection services, Nota.Engine.Engine engine)
    {
        services.AddSingleton(engine.Tracks);
        services.AddSingleton(engine.Transport);
        services.AddSingleton(engine.Recorder);
        services.AddSingleton(engine.Session);
        services.AddSingleton(engine.Audio);
        services.AddSingleton(engine.Samples);
        services.AddSingleton(engine.Midi);
        services.AddSingleton(engine.Diagnostics);
        services.AddSingleton(engine.Preview);
        services.AddSingleton(engine.Mixer);
        services.AddSingleton(engine.History);
        services.AddSingleton(new SampleProvenance(engine.Tracks));
        services.AddSingleton<IAudioExporter>(new AudioExporter(engine));
    }

    // ---- the catalog (R3) -----------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Catalog(ToolCatalog catalog)
    {
        int declared = ToolSafety.Methods().Count();
        yield return (catalog.All.Count == declared && catalog.All.Select(t => t.Name).Distinct().Count() == declared,
            $"assistant-tools: the catalog has every MCP tool once ({catalog.All.Count} of {declared})");
        yield return (catalog.All.All(t => t.Schema.ValueKind == JsonValueKind.Object && t.Function is not null && t.Description.Length > 0),
            "assistant-tools: each tool has a description, an object schema and a function to call");
        yield return (catalog.Find("remove_track")?.Safety == Safety.Destroy && catalog.Find("get_overview")?.Safety == Safety.Read
                      && catalog.Find("add_audio_track")?.Group == "Track",
            "assistant-tools: descriptors carry the tool's safety and group");
    }

    // The MCP server over the same registrations lists the same names, descriptions and schemas.
    private static IEnumerable<(bool, string)> Parity(ToolCatalog catalog, Nota.Engine.Engine e)
    {
        var server = new NotaMcpServer();
        string? problem = null;
        int listed = 0;
        int bytes = 0;
        try
        {
            int port = FreePort();
            server.StartAsync(port, services =>
            {
                AddCapabilities(services, e);
                services.AddSingleton<IEngineDispatch>(new SyncDispatch());
                services.AddSingleton<IArrangementRefresh>(new NoRefresh());
            }).GetAwaiter().GetResult();
            var transport = new ModelContextProtocol.Client.HttpClientTransport(
                new ModelContextProtocol.Client.HttpClientTransportOptions { Endpoint = new Uri(server.Url!) });
            var client = ModelContextProtocol.Client.McpClient.CreateAsync(transport).GetAwaiter().GetResult();
            try
            {
                var tools = new List<Tool>();
                var cursors = new HashSet<string>();
                string? cursor = null;
                do
                {
                    var page = client.ListToolsAsync(new ListToolsRequestParams { Cursor = cursor })
                        .AsTask().GetAwaiter().GetResult();
                    bytes += JsonSerializer.SerializeToUtf8Bytes(page, McpJsonUtilities.DefaultOptions).Length;
                    tools.AddRange(page.Tools);
                    cursor = page.NextCursor;
                    if (cursor is not null && !cursors.Add(cursor))
                        throw new InvalidOperationException("MCP tools/list repeated a pagination cursor.");
                } while (cursor is not null);
                listed = tools.Count;
                foreach (var t in tools)
                {
                    var mine = catalog.Find(t.Name);
                    if (mine is null) { problem = $"{t.Name} is not in the catalog"; break; }
                    if (mine.Description != (t.Description ?? "")) { problem = $"{t.Name}: descriptions differ"; break; }
                    if (!JsonNode.DeepEquals(JsonNode.Parse(mine.SchemaJson), JsonNode.Parse(t.InputSchema.GetRawText())))
                    { problem = $"{t.Name}: schemas differ"; break; }
                }
                if (problem is null)
                {
                    // Invoke through Kestrel as well. A tools/list response can describe a tool
                    // even when one of the services needed to construct it is missing.
                    var result = client.CallToolAsync("get_overview").AsTask().GetAwaiter().GetResult();
                    if (result.IsError == true || result.Content.Count == 0)
                        problem = "assistant-tools: get_overview failed through the MCP server";
                    var templates = client.ListResourceTemplatesAsync().AsTask().GetAwaiter().GetResult();
                    var guide = client.ReadResourceAsync("nota://skills/nota-delay").AsTask().GetAwaiter().GetResult();
                    if (!templates.Any(t => t.UriTemplate == "nota://skills/{id}") ||
                        guide.Contents.Single() is not ModelContextProtocol.Protocol.TextResourceContents text ||
                        !text.Text.StartsWith("> " + Nota.Mcp.Tools.SkillTools.Notice, StringComparison.Ordinal) ||
                        !text.Text.Contains("clears the loop"))
                        problem = "assistant-tools: MCP device skill discovery or retrieval failed";
                }
            }
            finally { client.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
        catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
        finally { server.StopAsync().GetAwaiter().GetResult(); }
        if (listed > 0)
        {
            // #1171: 261,661 bytes on develop 22622ff6. Leave ~3% for small additions.
            const int budget = 264 * 1024;
            yield return (bytes <= budget,
                $"assistant-tools: MCP tools/list ({listed} tools) uses {bytes} UTF-8 bytes, budget {budget}" +
                (bytes > budget ? $" (over by {bytes - budget} bytes, see #1171)" : ""));
        }
        yield return (problem is null && listed == catalog.All.Count,
            problem ?? $"assistant-tools: the MCP server's tools/list equals the catalog ({listed} tools)");
    }

    // ---- picking tools (R4) ---------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Selector(ToolSelector selector)
    {
        var act = selector.Pick("add an audio track", null, ChatMode.Act);
        yield return (act.Any(t => t.Name == "add_audio_track") && act[0].Name == "get_overview" && act.Count <= ToolSelector.Top + 3,
            $"assistant-tools: \"add an audio track\" offers add_audio_track among {act.Count} ({string.Join(", ", act.Take(5).Select(t => t.Name))}…)");
        var fx = selector.Pick("add an audio effect to the vocals track", null, ChatMode.Act);
        yield return (fx.Any(t => t.Name == "add_device"),
            $"assistant-tools: \"add an audio effect to the vocals track\" offers add_device ({string.Join(", ", fx.Take(6).Select(t => t.Name))}…)");
        var two = selector.Pick("add two audio tracks and name the second one Bass", null, ChatMode.Act);
        yield return (two.Any(t => t.Name == "add_audio_track") && two.Any(t => t.Name == "rename_track"),
            $"assistant-tools: a request with two actions offers a tool for each ({string.Join(", ", two.Select(t => t.Name))})");
        var del = selector.Pick("add an audio track and delete the bass track", null, ChatMode.Act);
        var ruDel = selector.Pick("удали дорожку Bass", null, ChatMode.Act);
        yield return (del.Any(t => t.Name == "remove_track") && ruDel.Any(t => t.Name == "remove_track"),
            "assistant-tools: people's words reach the tools' (delete → remove_track, also in Russian)");
        var follow = selector.Pick("and rename it to Bass", "add an audio track", ChatMode.Act);
        yield return (follow.Any(t => t.Name == "rename_track"),
            "assistant-tools: a follow-up is matched with the message before it");
        var ask = selector.Pick("delete the drums track and add an audio track", null, ChatMode.Ask);
        yield return (ask.All(t => t.Safety == Safety.Read), "assistant-tools: Ask mode offers only tools that change nothing");
        foreach (var music in new[] { "Create uk garage drum loop", "Сделай бит в стиле uk garage", "write a chord progression on the Pad" })
        {
            var m = selector.Pick(music, null, ChatMode.Act);
            yield return (m.Any(t => t.Name == "add_midi_clip") && m.Any(t => t.Name == "add_notes"),
                $"assistant-tools: \"{music}\" offers add_midi_clip and add_notes ({string.Join(", ", m.Take(6).Select(t => t.Name))}…)");
        }
        var undo = selector.Pick("undo redo the last change", null, ChatMode.Act);
        yield return (undo.All(t => t.Name is not ("undo" or "redo")), "assistant-tools: undo and redo are never offered (they're the user's)");
    }

    // ---- arguments against the schema -----------------------------------------------------------

    private static IEnumerable<(bool, string)> Schemas()
    {
        var schema = JsonDocument.Parse("""
            {"type":"object","properties":{
              "trackId":{"type":"integer"},
              "name":{"type":"string"},
              "gain":{"type":"number","minimum":0,"maximum":2},
              "mode":{"type":"string","enum":["a","b"]},
              "ids":{"type":"array","items":{"type":"integer"}},
              "note":{"type":["string","null"]}},
             "required":["trackId"]}
            """).RootElement;
        string? C(string json) => SchemaValidator.Check(schema, JsonDocument.Parse(json).RootElement);
        yield return (C("""{"trackId":3,"name":"x","gain":1.5,"mode":"b","ids":[1,2],"note":null}""") is null,
            "assistant-tools: arguments that fit pass");
        yield return (C("""{"name":"x"}""") == "$.trackId is required", $"assistant-tools: a missing argument is named ({C("""{"name":"x"}""")})");
        yield return (C("""{"trackId":"3"}""") == "$.trackId should be an integer, not a string",
            $"assistant-tools: a wrong type is named ({C("""{"trackId":"3"}""")})");
        yield return (C("""{"trackId":1.5}""") is { } t && t.Contains("integer"), "assistant-tools: 1.5 isn't an integer");
        yield return (C("""{"trackId":1,"colour":2}""") == "$.colour is not a parameter of this tool", "assistant-tools: an unknown argument is an error");
        yield return (C("""{"trackId":1,"gain":3}""") == "$.gain should be at most 2", "assistant-tools: maximum checked");
        yield return (C("""{"trackId":1,"mode":"c"}""") is { } m && m.StartsWith("$.mode should be one of"), "assistant-tools: enum checked");
        yield return (C("""{"trackId":1,"ids":[1,"x"]}""") == "$.ids[1] should be an integer, not a string", "assistant-tools: array items checked");
    }

    // ---- requests on a real engine (T052) -------------------------------------------------------

    private static IEnumerable<(bool, string)> Requests(ToolSelector selector, Nota.Engine.Engine e, CancellationDispatch dispatch)
    {
        bool recording = false;
        var executor = new ToolExecutor(selector, e.Tracks, e.History, dispatch, new NoRefresh(), () => recording);
        var model = new ScriptedModel { Tools = ToolSupport.Yes };
        var conn = new ModelConnection(new MemorySettings(), (_, _, _) => model, new NoKeys());
        conn.SetSource(ModelSourceKind.Ollama);
        conn.SetAddress("http://127.0.0.1:1/");
        conn.SelectModel("m");
        var responder = new ModelResponder(conn, Manual(), null, executor);

        TestSink Turn(string request, ChatMode mode = ChatMode.Act, Func<ToolStep, ConfirmationAnswer>? answer = null)
        {
            var sink = new TestSink();
            if (answer is not null) sink.Answer = answer;
            responder.RunTurnAsync([], request, mode, sink, CancellationToken.None).GetAwaiter().GetResult();
            return sink;
        }
        static string LastTool(ChatRequest r) => r.Messages.Last(m => m.Role == WireRole.Tool).Content;

        // A 4-call request: look, add two tracks, rename the second.
        int before = e.Tracks.Count;
        model.Call(("get_overview", "{}"));
        model.Call(("add_audio_track", "{}"), ("add_audio_track", "{}"));
        model.Reply(r => [new ToolCallDelta(new WireToolCall("", "rename_track", $$"""{"trackId":{{LastTool(r)}},"name":"Bass"}""")), new EndDelta("tool_calls")]);
        model.Say("Added two audio tracks and named the second Bass.");
        var s1 = Turn("add two audio tracks and name the second one Bass");
        var steps = s1.Steps.ToList();
        int bass = int.TryParse(steps.ElementAtOrDefault(2)?.ResultJson, out int id) ? id : -1;
        yield return (steps.Count == 4 && steps.All(s => s.Error is null && s.ResultJson is not null && s.DurationMs >= 0)
                      && steps[3].ArgumentsJson.Contains("Bass") && steps[0].Safety == Safety.Read && steps[1].Safety == Safety.Change,
            $"assistant-tools: a 4-call request records its steps with arguments and results ({string.Join(", ", steps.Select(s => s.Tool + (s.Error is null ? "" : " ✗ " + s.Error)))})");
        yield return (ToolStep.Title("add_midi_clip") == "Add MIDI clip" && ToolStep.Title("get_overview") == "Get overview"
                      && ToolStep.Title("set_lfo_rate") == "Set LFO rate" && steps.ElementAtOrDefault(3)?.Subject is { Length: > 0 },
            $"assistant-tools: steps read as words (\"{ToolStep.Title("add_midi_clip")}\") and name what they work on (\"{steps.ElementAtOrDefault(3)?.Subject}\")");
        yield return (e.Tracks.Count == before + 2 && bass > 0 && e.Tracks.FindById(bass)?.Name == "Bass",
            $"assistant-tools: the request changed the project ({before} → {e.Tracks.Count} tracks)");
        yield return (s1.Added.Last().Markdown.StartsWith("Added two audio tracks") && s1.Added.Last().Source == "model:m",
            "assistant-tools: the model's closing words are the reply");
        yield return (model.Requests[1].Messages.Any(m => m.Role == WireRole.Tool && m.ToolCallId == "call_1")
                      && model.Requests[0].Tools.Any(t => t.Name == "find_tools") && model.Requests[0].Tools.Any(t => t.Name == "add_audio_track"),
            "assistant-tools: tool results go back to the model; find_tools is always offered");
        e.History.Undo();
        bool undone = e.Tracks.Count == before;
        e.History.Redo();
        yield return (undone && e.Tracks.Count == before + 2 && e.Tracks.FindById(bass)?.Name == "Bass",
            "assistant-tools: one Undo takes the whole request back and one Redo re-applies it (SC-004)");

        // Destroy asks: Deny leaves the project alone and tells the model.
        int n = e.Tracks.Count;
        model.Call(("remove_track", $$"""{"trackId":{{bass}}}"""));
        model.Say("You didn't allow it.");
        var s2 = Turn("delete the bass track");
        var denied = s2.Steps.Single();
        yield return (s2.Asked.Count == 1 && s2.Asked[0].What.Contains("Bass") && denied.Error == ToolExecutor.Denied
                      && denied.Confirmation == Confirmation.Denied && e.Tracks.Count == n
                      && LastTool(model.Requests.Last()).Contains(ToolExecutor.Denied),
            $"assistant-tools: a destructive call asks first; Deny changes nothing and the model hears it ({(s2.Asked.Count > 0 ? s2.Asked[0].What : "not asked")})");

        // Allow for this request: the second destructive call of the request doesn't ask.
        int a = e.Tracks.AddAudio().Id, b = e.Tracks.AddAudio().Id;
        n = e.Tracks.Count;
        model.Call(("remove_track", $$"""{"trackId":{{a}}}"""));
        model.Call(("remove_track", $$"""{"trackId":{{b}}}"""));
        model.Say("Removed both.");
        var s3 = Turn("remove both new tracks", answer: _ => ConfirmationAnswer.AllowForRequest);
        yield return (s3.Asked.Count == 1 && e.Tracks.Count == n - 2 && s3.Steps.All(s => s.Error is null)
                      && s3.Steps.First().Confirmation == Confirmation.AllowedForRequest,
            $"assistant-tools: Allow for this request covers the request's next destructive call ({s3.Asked.Count} asked)");
        model.Call(("remove_track", $$"""{"trackId":{{bass}}}"""));
        model.Say("ok");
        var s4 = Turn("remove the bass track");
        yield return (s4.Asked.Count == 1 && e.Tracks.Count == n - 2, "assistant-tools: …and the next request asks again");

        // Refusals: not offered, bad arguments — neither runs.
        n = e.Tracks.Count;
        model.Call(("set_session_follow", """{"on":true}"""), ("add_audio_track", """{"what":1}"""));
        model.Say("ok");
        var s5 = Turn("add an audio track");
        var refused = s5.Steps.ToList();
        yield return (refused.Count == 2 && refused[0].Error == ToolExecutor.NotOffered
                      && refused[1].Error == ToolExecutor.Mismatch + "$.what is not a parameter of this tool" && e.Tracks.Count == n,
            $"assistant-tools: a tool not offered and bad arguments are refused without running ({string.Join(" / ", refused.Select(s => s.Error))})");

        model.Call(("rename_track", """{"trackId":"3","name":"Keys"}"""),
                   ("rename_track", """{"trackId":null,"name":"Keys"}"""),
                   ("get_overview", "{}"));
        model.Say("I checked the project.");
        var badIds = Turn("rename_track");
        yield return (badIds.Steps.Select(step => step.Error).SequenceEqual(new[]
                      {
                          ToolExecutor.Mismatch + "$.trackId should be an integer, not a string",
                          ToolExecutor.Mismatch + "$.trackId should be an integer, not null",
                          null,
                      }), "assistant-tools: string and null track ids are refused and the turn continues");

        using (var stop = new CancellationTokenSource())
        {
            model.Call(("add_audio_track", "{}"));
            var sink = new TestSink();
            dispatch.BeforeNextResult = stop.Cancel;
            responder.RunTurnAsync([], "add_audio_track", ChatMode.Act, sink, stop.Token).GetAwaiter().GetResult();
            yield return (e.Tracks.Count == n && sink.Steps.Single().Confirmation == Confirmation.Cancelled,
                "assistant-tools: cancelling a queued edit closes its step without changing the project");
        }

        model.Call(("set_clip_notes", $$"""{"trackId":{{bass}},"clipIndex":0,"notes":[]}"""));
        model.Say("The notes were left in place.");
        var clear = Turn("set_clip_notes");
        yield return (clear.Asked.Count == 1 && clear.Steps.Single().Confirmation == Confirmation.Denied,
            "assistant-tools: replacing a clip's notes requires confirmation, including an empty replacement");

        model.Call(("move_device_to_track", $$"""{"trackId":{{bass}},"chain":"instrument","index":0,"targetTrackId":1}"""));
        model.Say("The instrument was left in place.");
        var move = Turn("move_device_to_track");
        yield return (move.Asked.Count == 1 && move.Steps.Single().Confirmation == Confirmation.Denied,
            "assistant-tools: instrument transfers require confirmation");

        model.Call(("create_multisample", """{"folder":"Samples","dryRun":false,"savePresets":true}"""));
        model.Say("The presets were left in place.");
        var presets = Turn("create_multisample");
        yield return (presets.Asked.Count == 1 && presets.Steps.Single().Confirmation == Confirmation.Denied,
            "assistant-tools: writing mapped presets requires confirmation");

        // Ask mode: only reading tools are offered; a change is refused.
        model.Call(("get_overview", "{}"), ("add_audio_track", "{}"));
        model.Say("Here is how.");
        var s6 = Turn("add an audio track", ChatMode.Ask);
        var askReq = model.Requests[^2];
        yield return (askReq.Tools.Where(t => t.Name != "find_tools").All(t => selector.Catalog.Find(t.Name)?.Safety == Safety.Read)
                      && s6.Steps.First().Error is null && s6.Steps.Last().Error is ToolExecutor.NotOffered or ToolExecutor.AskMode && e.Tracks.Count == n
                      && askReq.Messages[0].Content.Contains("Ask mode"),
            "assistant-tools: Ask mode offers no tool that changes the project and runs none");

        // Recording: no tool runs.
        recording = true;
        model.Call(("get_overview", "{}"));
        model.Say("ok");
        var s7 = Turn("what tracks do I have");
        recording = false;
        yield return (s7.Steps.Single().Error == ToolExecutor.Recording, "assistant-tools: while recording no tool runs");

        // Limits: the 26th call ends the request; three failures in a row too.
        model.Call(Enumerable.Repeat(("get_overview", "{}"), 26).ToArray());
        var s8 = Turn("look at the project a lot");
        yield return (s8.Steps.Count() == ModelResponder.MaxToolCalls && s8.Added.Last().Step is null
                      && s8.Added.Last().Markdown == Nota.Application.Localization.Loc.F("assistant.tools.limit_calls", ModelResponder.MaxToolCalls),
            $"assistant-tools: the request stops at {ModelResponder.MaxToolCalls} tool calls with a note");
        model.Call(("rename_track", "{}"));
        model.Call(("rename_track", "{}"));
        model.Call(("rename_track", "{}"));
        var s9 = Turn("rename the track");
        yield return (s9.Steps.Count() == 3 && s9.Added.Last().Markdown == Nota.Application.Localization.Loc.T("assistant.tools.limit_failures"),
            "assistant-tools: three failed calls in a row end the request with a note");

        // The server fails after tools ran: what was done stays, a note says so (not the manual).
        n = e.Tracks.Count;
        model.Call(("add_audio_track", "{}"));
        model.Fail(new ModelServerException(ModelServerError.Timeout, "stopped answering"));
        var s12 = Turn("add an audio track and name it Keys");
        yield return (e.Tracks.Count == n + 1 && s12.Added.Last() is { Step: null, FallbackReason: null } last10
                      && last10.Markdown == Nota.Application.Localization.Loc.F("assistant.model.stopped_after_tools", Nota.Application.Localization.Loc.T("assistant.model.reason_timeout")),
            "assistant-tools: a server that stops after tool calls → a note; what was done stays");
        e.History.Undo();

        model.Call(("get_overview", "{}"));
        model.Fail(new ModelServerException(ModelServerError.Timeout, "stopped answering"));
        var failedAsk = Turn("what tracks do I have", ChatMode.Ask);
        yield return (failedAsk.Steps.Single().Error is null
                      && failedAsk.Added.Last().Markdown == Nota.Application.Localization.Loc.F(
                          "assistant.model.stopped_after_tools", Nota.Application.Localization.Loc.T("assistant.model.reason_timeout")),
            "assistant-tools: a failed read-only turn reports the timeout without suggesting Undo");

        // No manual in this installation: a failed model says what went wrong, not "no manual".
        model.Fail(new ModelServerException(ModelServerError.Timeout, "no answer"));
        var noManual = new ModelResponder(conn, new ManualResponder(() => Task.FromResult<ManualSearch?>(null), null, () => "en"), null, executor);
        var s12b = new TestSink();
        noManual.RunTurnAsync([], "add an audio track", ChatMode.Act, s12b, CancellationToken.None).GetAwaiter().GetResult();
        yield return (s12b.Added.Count == 1 && s12b.Added[0].Markdown == Nota.Application.Localization.Loc.F("assistant.model.failed", Nota.Application.Localization.Loc.T("assistant.model.reason_timeout")),
            "assistant-tools: without the manual a failed model says why (" + (s12b.Added.FirstOrDefault()?.Markdown ?? "nothing") + ")");

        // A request in Russian whose words match no tool: find_tools finds them in English.
        n = e.Tracks.Count;
        var ru = selector.Pick("сделай дорожку погромче", null, ChatMode.Act);
        model.Call(("find_tools", """{"query":"add audio track"}"""));
        model.Call(("add_audio_track", "{}"));
        model.Say("Готово.");
        var s10 = Turn("сделай новую аудиодорожку");
        var found = s10.Steps.First();
        yield return (found.Tool == "find_tools" && found.ResultJson!.Contains("add_audio_track") && s10.Steps.Last().Error is null && e.Tracks.Count == n + 1,
            $"assistant-tools: find_tools offers tools for a Russian request ({s10.Steps.Last().Tool} ran; {ru.Count} picked by words)");

        // A server that takes no tools: remembered, and the request asked again without them.
        var plain = new ScriptedModel();
        var conn2 = new ModelConnection(new MemorySettings(), (_, _, _) => plain, new NoKeys());
        conn2.SetSource(ModelSourceKind.Ollama);
        conn2.SetAddress("http://127.0.0.1:1/");
        conn2.SelectModel("m");
        plain.Fail(new ModelServerException(ModelServerError.ToolsUnsupported, "no tools"));
        plain.Say("I can't change the project with this model.");
        var s11 = new TestSink();
        new ModelResponder(conn2, Manual(), null, executor).RunTurnAsync([], "add an audio track", ChatMode.Act, s11, CancellationToken.None).GetAwaiter().GetResult();
        yield return (plain.Requests.Count == 2 && plain.Requests[0].Tools.Count > 0 && plain.Requests[1].Tools.Count == 0
                      && conn2.ToolsFor("m") == ToolSupport.No && s11.Added.Last().FallbackReason == Nota.Application.Localization.Loc.T("assistant.tools.cannot_act"),
            "assistant-tools: a model without tools is remembered, asked again without them, and says it can't act");
    }

    internal static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private sealed class CancellationDispatch : IEngineDispatch
    {
        public Action? BeforeNextResult { private get; set; }

        public Task<T> InvokeAsync<T>(Func<T> func)
        {
            var before = BeforeNextResult;
            BeforeNextResult = null;
            before?.Invoke();
            return Task.FromResult(func());
        }

        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}
