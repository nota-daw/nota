// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Runs the model's tool calls for the Assistant (specs/124 contracts/tools.md § Executor). A
// call is refused — with a short English reason the model can act on — when the tool wasn't
// offered, the chat is in Ask mode and the tool changes the project, a recording is running, or
// the arguments don't fit the schema. A destructive call waits for the user (Allow / Allow for
// this request / Deny, no time limit). The first call that changes the project opens an engine
// undo group that stays open until the request ends, so the whole request is one Undo step (R6);
// the tools' own groups nest inside it.

using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;

namespace Nota.Mcp.Assistant;

/// <summary>The Assistant's tools over a catalog. <paramref name="recording"/> says whether
/// the transport records now (every call is refused then, FR-018).</summary>
public sealed class ToolExecutor(
    ToolSelector selector, Nota.Engine.TrackCollection tracks, Nota.Engine.EditHistory history,
    IEngineDispatch dispatch, IArrangementRefresh refresh, Func<bool> recording)
    : IAssistantTools
{
    private readonly ToolSelector _selector = selector;
    private readonly Nota.Engine.TrackCollection _tracks = tracks;
    private readonly Nota.Engine.EditHistory _history = history;
    private readonly IEngineDispatch _dispatch = dispatch;
    private readonly IArrangementRefresh _refresh = refresh;
    private readonly Func<bool> _recording = recording;

    // Refusals, as the model reads them (contracts/tools.md).
    public const string NotOffered = "tool not offered";
    public const string Mismatch = "arguments do not match the schema: ";
    public const string Denied = "the user denied this action";
    public const string AskMode = "ask mode: this tool changes the project";
    public const string Recording = "recording is in progress";

    public ToolSelector Selector => _selector;

    public bool WantsChange(string request)
    {
        var best = _selector.Rank(request, ChatMode.Act, 1);
        return best.Count > 0 && best[0].Safety != Safety.Read;
    }

    // More than two would crowd out the project and the tools.
    private const int MaxSkills = 2;

    public IReadOnlyList<SkillNote> SkillsFor(string request) =>
        [.. Tools.SkillTools.Library(_selector.Catalog.Services).NamedIn(request).Take(MaxSkills)
            .Select(s => new SkillNote(s.Id, s.Title, s.Version, s.Body.Trim()))];

    public IToolTurn Begin(string request, string? previousRequest, ChatMode mode) => Begin(request, previousRequest, mode, null);

    /// <summary>A turn that also offers <paramref name="pinned"/> tools (what the user has open, specs/127).</summary>
    public IToolTurn Begin(string request, string? previousRequest, ChatMode mode, IReadOnlyList<string>? pinned) =>
        new Turn(this, _selector.Pick(request, previousRequest, mode, pinned), mode);

    private sealed class Turn : IToolTurn
    {
        private readonly ToolExecutor _x;
        private readonly ChatMode _mode;
        private readonly List<ToolDescriptor> _offered;
        private readonly object _gate = new();
        private IReadOnlyList<ToolSchema>? _schemas;
        private bool _allowAllDestructive;
        private bool _undoOpen;

        public Turn(ToolExecutor x, IReadOnlyList<ToolDescriptor> offered, ChatMode mode)
        {
            _x = x;
            _mode = mode;
            _offered = offered.ToList();
        }

        public IReadOnlyList<ToolSchema> Offered
        {
            get
            {
                lock (_gate)
                    return _schemas ??= _offered.Select(t => new ToolSchema(t.Name, t.Description, t.SchemaJson))
                        .Append(new ToolSchema(ToolSelector.FindTools, ToolSelector.FindToolsDescription, ToolSelector.FindToolsSchema))
                        .ToList();
            }
        }

        public Safety SafetyOf(string tool) =>
            tool == ToolSelector.FindTools ? Safety.Read : _x._selector.Catalog.Find(tool)?.Safety ?? Safety.Destroy;

        public async Task<ToolStep> RunAsync(WireToolCall call, Func<ToolStep, string, Task<ConfirmationAnswer>> confirm, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            var safety = SafetyOf(call.Name);
            string? subject = null;
            ToolStep Step(string? result, string? error, Confirmation c = Confirmation.NotNeeded) =>
                new(call.Id, call.Name, call.ArgumentsJson, result, error, safety, c, clock.ElapsedMilliseconds) { Subject = subject };

            JsonElement args;
            try
            {
                string text = string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson;
                using var document = JsonDocument.Parse(text);
                args = document.RootElement.Clone();
                if (args.ValueKind != JsonValueKind.Object) return Step(null, Mismatch + "$ should be an object");
            }
            catch (JsonException) { return Step(null, Mismatch + "$ is not valid JSON"); }
            if (call.Name == ToolSelector.FindTools)
            {
                subject = TextSubject(args, "query");
                return Step(Find(args), null);
            }

            ToolDescriptor? tool;
            lock (_gate) tool = _offered.FirstOrDefault(t => t.Name == call.Name);
            if (tool is null) return Step(null, NotOffered);
            if (_mode == ChatMode.Ask && safety != Safety.Read) return Step(null, AskMode);
            if (_x._recording()) return Step(null, Recording);
            if (SchemaValidator.Check(tool.Schema, args) is { } problem) return Step(null, Mismatch + problem);

            safety = call.Name switch
            {
                "move_device_to_track" when args.TryGetProperty("chain", out var chain)
                    && chain.ValueKind == JsonValueKind.String && chain.GetString() == "instrument" => Safety.Destroy,
                "create_multisample" when args.TryGetProperty("dryRun", out var dryRun) && dryRun.ValueKind == JsonValueKind.False
                    && (args.TryGetProperty("savePresets", out var save) && save.ValueKind == JsonValueKind.True
                        || args.TryGetProperty("trackId", out var track) && track.ValueKind == JsonValueKind.Number
                            && track.TryGetInt32(out int trackId) && trackId > 0) => Safety.Destroy,
                _ => safety,
            };
            subject = await SubjectAsync(args).ConfigureAwait(false);
            var confirmation = Confirmation.NotNeeded;
            // Downloads and removals ask in Nota's own prompt, one for the whole request (specs/143 Q3).
            if (safety == Safety.Destroy && ToolSafety.AsksMusician(call.Name)) confirmation = Confirmation.NotNeeded;
            else if (safety == Safety.Destroy && !_allowAllDestructive)
            {
                string what = await DescribeAsync(tool, args).ConfigureAwait(false);
                var answer = await confirm(Step(null, null), what).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (answer == ConfirmationAnswer.Deny) return Step(null, Denied, Confirmation.Denied);
                if (answer == ConfirmationAnswer.AllowForRequest) _allowAllDestructive = true;
                confirmation = answer == ConfirmationAnswer.AllowForRequest ? Confirmation.AllowedForRequest : Confirmation.Allowed;
                if (_x._recording()) return Step(null, Recording, confirmation);
                clock.Restart();   // the step's time is the call's, not the user's thinking
            }
            else if (safety == Safety.Destroy) confirmation = Confirmation.AllowedForRequest;

            ct.ThrowIfCancellationRequested();
            if (tool.Safety != Safety.Read && !_undoOpen)
            {
                await _x._dispatch.InvokeAsync(_x._history.BeginGroup).ConfigureAwait(false);
                _undoOpen = true;
            }

            try
            {
                var fnArgs = new AIFunctionArguments(args.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()))
                {
                    Services = _x._selector.Catalog.Services,
                };
                var result = await ToolGroup.InvokeAssistantAsync(
                    () => tool.Function!.InvokeAsync(fnArgs, ct), ct).ConfigureAwait(false);
                // What these find may have to be downloaded first.
                if (call.Name is "search_skills" or "list_downloads") Offer("install_downloads");
                return Step(Serialize(result), null, confirmation);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                var inner = e is System.Reflection.TargetInvocationException { InnerException: { } ie } ? ie : e;
                return Step(null, inner.Message.Length > 0 ? inner.Message : inner.GetType().Name, confirmation);
            }
        }

        private void Offer(string name)
        {
            if (_x._selector.Catalog.Find(name) is not { } tool || !ToolSelector.Allowed(tool, _mode)) return;
            lock (_gate)
                if (!_offered.Contains(tool)) { _offered.Add(tool); _schemas = null; }
        }

        private static string Serialize(object? result) => result switch
        {
            null => "null",
            JsonElement j => j.GetRawText(),
            string s => s,
            _ => JsonSerializer.Serialize(result, McpJsonUtilities.DefaultOptions),
        };

        // find_tools: search the catalog, offer what it finds for the rest of the request.
        private string Find(JsonElement args)
        {
            string query = args.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString()! : "";
            int limit = args.TryGetProperty("limit", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out int n) ? n : 6;
            limit = Math.Clamp(limit, 1, ToolSelector.FindLimit);
            var found = _x._selector.Rank(query, _mode, limit);
            lock (_gate)
            {
                foreach (var t in found)
                    if (!_offered.Contains(t)) { _offered.Add(t); _schemas = null; }
            }
            return JsonSerializer.Serialize(found.Select(t => new { name = t.Name, description = t.Description }), McpJsonUtilities.DefaultOptions);
        }

        // What a call works on, for its step's label: the track it names, else a name or query it
        // passes. Looked up before the call (a renamed track shows the name it had).
        private async Task<string?> SubjectAsync(JsonElement args)
        {
            foreach (var p in args.EnumerateObject())
                if (p.Name.Equals("trackId", StringComparison.OrdinalIgnoreCase)
                    && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int id))
                {
                    try
                    {
                        string name = await _x._dispatch.InvokeAsync(() => _x._tracks.FindById(id)?.Name ?? "").ConfigureAwait(false);
                        if (name.Length > 0) return name;
                    }
                    catch (Exception) { }
                }
            return TextSubject(args, "name") ?? TextSubject(args, "query");
        }

        private static string? TextSubject(JsonElement args, string key) =>
            args.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                && value.GetString() is { Length: > 0 and <= 40 } text ? text : null;

        // "remove_track: track 3 "Bass"" — the tool in words and its arguments, with track names.
        private async Task<string> DescribeAsync(ToolDescriptor tool, JsonElement args)
        {
            var parts = new List<string>();
            foreach (var p in args.EnumerateObject())
            {
                string v = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText();
                if (p.Name.Equals("trackId", StringComparison.OrdinalIgnoreCase)
                    && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int id))
                {
                    string name = "";
                    try { name = await _x._dispatch.InvokeAsync(() => _x._tracks.FindById(id)?.Name ?? "").ConfigureAwait(false); }
                    catch (Exception) { }
                    v = name.Length > 0 ? $"{id} “{name}”" : v;
                }
                parts.Add($"{p.Name} {v}");
            }
            string words = ToolStep.Title(tool.Name);
            return parts.Count == 0 ? words : words + " (" + string.Join(", ", parts) + ")";
        }

        public async ValueTask DisposeAsync()
        {
            if (!_undoOpen) return;
            _undoOpen = false;
            await _x._dispatch.InvokeAsync(() =>
            {
                _x._history.EndGroup();
                _x._refresh.Refresh();
            }).ConfigureAwait(false);
        }
    }
}
