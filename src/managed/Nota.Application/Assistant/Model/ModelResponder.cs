// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Assistant with a model (specs/124 US2, US3). A turn: search the manual (098), put the best
// sections in the system message (GroundedPrompt), send the chat as far as it fits
// (ContextBudget — summarising the oldest messages once when it doesn't, FR-027), stream the
// reply to the panel and post-process it. When the model can call tools, the turn also offers
// it about a dozen of Nota's tools picked for the request (IAssistantTools): each call the model
// makes is run, shown as a step and its result sent back, until the model answers in words —
// at most 25 calls, and three failures in a row end it. Whenever the model can't answer — no
// server, wrong model, a timeout, an error, an empty reply, a recording running — the reply is
// 098's quote from the manual with a note saying why (FR-011). Stop keeps what was written so
// far. Everything here runs off the UI thread and never touches the audio thread.

using Nota.Application.Localization;

namespace Nota.Application.Assistant.Model;

public sealed class ModelResponder : IAssistantResponder
{
    /// <summary>First output of a round (R9): a model known to be in memory, and one that may not be
    /// (loading a model from disk and reading a long prompt on a CPU can take minutes). The panel
    /// shows what it's waiting for and for how long, and Stop ends the wait at any time.</summary>
    public static TimeSpan FirstOutput { get; set; } = TimeSpan.FromMinutes(2);
    public static TimeSpan FirstOutputCold { get; set; } = TimeSpan.FromMinutes(10);
    /// <summary>The server's details (model info, what's loaded) before the turn.</summary>
    public static TimeSpan ServerCheck { get; set; } = TimeSpan.FromSeconds(30);
    public static TimeSpan SummaryLimit { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Tool calls in one request (R9).</summary>
    public const int MaxToolCalls = 25;
    /// <summary>Failed tool calls in a row that end the request (R9).</summary>
    public const int MaxFailedCalls = 3;
    /// <summary>How much of a tool's result the model gets back in the turn; the chat stores
    /// <see cref="ToolStep.MaxResultChars"/>.</summary>
    public const int ToolResultChars = 6000;
    /// <summary>The same for a model with room to spare (a context of <see cref="ContextBudget.MaxContext"/>).</summary>
    public const int ToolResultCharsLarge = 10000;
    // How far back a follow-up ("do it", "now the bass") looks for the genre or job it belongs to.
    private const int SkillLookBack = 3;

    /// <summary>How much of one result, or of the request's skills, a context has room for.</summary>
    public static int ResultChars(int context) => context >= ContextBudget.MaxContext ? ToolResultCharsLarge : ToolResultChars;

    private readonly ModelConnection _conn;
    private readonly ManualResponder _manual;
    private readonly Func<bool> _searchOnlyNow;
    private readonly IAssistantTools? _tools;

    /// <param name="searchOnlyNow">True while recording: answers come from the manual only (FR-019).</param>
    /// <param name="tools">Nota's tools for the model, or null to answer in words only.</param>
    public ModelResponder(ModelConnection connection, ManualResponder manual, Func<bool>? searchOnlyNow = null, IAssistantTools? tools = null)
    {
        _conn = connection;
        _manual = manual;
        _searchOnlyNow = searchOnlyNow ?? (() => false);
        _tools = tools;
    }

    public Task<ChatMessage> ReplyAsync(string question, CancellationToken ct = default) => _manual.ReplyAsync(question, ct);

    public async Task RunTurnAsync(IReadOnlyList<ChatMessage> history, string request, ChatMode mode, ITurnSink sink, CancellationToken ct)
    {
        // Search only: 098's reply, no note — that's what the user picked.
        if (!_conn.HasModel)
        {
            sink.Add(await _manual.ReplyAsync(request, ct).ConfigureAwait(false));
            return;
        }
        var result = await _manual.SearchAsync(request, ct).ConfigureAwait(false);
        if (_searchOnlyNow()) { FallBack(sink, result, Loc.T("assistant.model.recording")); return; }
        if (_conn.BaseUri is { } uri && _conn.NeedsRemoteConfirmation(uri))
        {
            FallBack(sink, result, Loc.F("assistant.model.fallback", Loc.T("assistant.model.reason_not_allowed")));
            return;
        }

        string model = _conn.ActiveModel!;
        var client = _conn.CreateClient();
        if (client is null) { sink.Add(await _manual.ReplyAsync(request, ct).ConfigureAwait(false)); return; }
        IToolTurn? turn = null;
        int calls = 0;
        try
        {
            // What the server says about the model (R9): a server that doesn't answer this within
            // ServerCheck won't answer the chat either.
            ModelInfo? info;
            bool? loaded;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(ServerCheck);
                try
                {
                    info = _conn.Models.FirstOrDefault(m => m.Id == model);
                    if (info?.ContextLength is null) info = await _conn.DescribeAsync(model, limit.Token).ConfigureAwait(false) ?? info;
                    loaded = await LoadedAsync(client, model, limit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TimeoutException("The server didn't answer in time.");
                }
            }
            // A server that can't say whether the model is loaded (OpenAI-compatible ones load on
            // demand) gets the cold limit for the first round too.
            var firstOutput = loaded == true ? FirstOutput : FirstOutputCold;
            if (firstOutput < TimeSpan.FromMilliseconds(200)) firstOutput = TimeSpan.FromMilliseconds(200);
            int context = ContextBudget.ContextFor(info?.ContextLength);

            // Tools when the model can call them (R2: the server's word, else what Nota learned).
            var support = info?.Tools is ToolSupport.Yes or ToolSupport.No ? info.Tools : _conn.ToolsFor(model);
            if (_tools is not null && support != ToolSupport.No)
                turn = _tools.Begin(request, PreviousRequest(history), mode);
            bool CannotAct() => _tools is not null && turn is null && mode == ChatMode.Act && _tools.WantsChange(request);
            bool cannotAct = CannotAct();

            var sections = result is null ? [] : GroundedPrompt.Pick(result);
            var skills = SkillsFor(request, history);
            string skillText = "";
            string System()
            {
                string s = GroundedPrompt.System(sections, turn is null ? null : mode, cannotAct, skillText);
                return turn is not null && _tools?.Focus is { Length: > 0 } focus ? s + "\n\n" + focus : s;
            }
            if (skills.Count > 0)
            {
                // Half of what the instructions and tools leave: the rest is the chat and the work itself.
                int room = context - ContextBudget.ReplyReserve - ContextBudget.Tokens(System()) - ContextBudget.Tokens(request) - ToolTokens(turn);
                skillText = GroundedPrompt.Skills(skills, Math.Clamp((int)(room / 2 * 3.5), 0, ResultChars(context)));
                foreach (var s in skills.Where(s => !Shown(history, s))) sink.Add(ChatMessage.ForTool(Step(s)));
            }
            string system = System();
            int fixedCost = ContextBudget.Tokens(system) + ContextBudget.Tokens(request) + 16 + ToolTokens(turn);
            var chat = await FitAsync(client, model, history, context, fixedCost, sink, ct).ConfigureAwait(false);

            var messages = new List<WireMessage> { new(WireRole.System, system) };
            messages.AddRange(chat);
            messages.Add(new WireMessage(WireRole.User, request));

            string source = "model:" + model;
            int failed = 0;
            bool firstRound = true;
            while (true)
            {
                sink.Status(firstRound && loaded == false ? TurnStatus.Loading : TurnStatus.Thinking, model);
                var req = new ChatRequest(model, messages, turn?.Offered ?? [], context);
                Streamed? r;
                try { r = await StreamAsync(client, req, firstOutput, sink, ct).ConfigureAwait(false); }
                catch (ModelServerException e) when (e.Kind == ModelServerError.ToolsUnsupported && turn is not null && calls == 0)
                {
                    // The server says this model takes no tools: remember (R2) and ask again without.
                    _conn.LearnToolSupport(model, false);
                    await turn.DisposeAsync().ConfigureAwait(false);
                    turn = null;
                    cannotAct = CannotAct();
                    messages[0] = new WireMessage(WireRole.System, System());
                    sink.DiscardText();
                    continue;
                }
                firstOutput = FirstOutput;                   // the model is warm after the first round
                firstRound = false;
                if (r is null) return;                       // stopped with nothing written
                if (r.Calls.Count == 0 || turn is null)
                {
                    if (r.Text.Trim().Length == 0)
                    {
                        Failed(sink, result, Reason("empty"), calls, model);
                        return;
                    }
                    var reply = GroundedPrompt.PostProcess(r.Text, sections, source, onlyCited: calls > 0);
                    if (cannotAct) reply = reply with { FallbackReason = Loc.T("assistant.tools.cannot_act") };
                    sink.Add(reply);
                    return;
                }

                if (support == ToolSupport.Unknown) { _conn.LearnToolSupport(model, true); support = ToolSupport.Yes; }
                // Words the model wrote beside its calls stay in the chat, before the steps.
                // They are not the answer yet: Show me only for a section they cite.
                if (r.Text.Trim().Length > 0) sink.Add(GroundedPrompt.PostProcess(r.Text, sections, source, onlyCited: true));
                else sink.DiscardText();
                messages.Add(new WireMessage(WireRole.Assistant, r.Text, r.Calls));

                foreach (var call in r.Calls)
                {
                    if (calls == MaxToolCalls) { sink.Add(Note(Loc.F("assistant.tools.limit_calls", MaxToolCalls), source)); return; }
                    calls++;
                    var pending = new ToolStep(call.Id, call.Name, call.ArgumentsJson, null, null, turn.SafetyOf(call.Name), Confirmation.NotNeeded, 0);
                    var shown = ChatMessage.ForTool(pending);
                    sink.Add(shown);
                    ToolStep step;
                    // While a call waits for the user, its step already says what it works on.
                    Task<ConfirmationAnswer> Confirm(ToolStep asking, string what)
                    {
                        var now = ChatMessage.ForTool(pending with { Subject = asking.Subject, Safety = asking.Safety });
                        sink.Replace(shown, now);
                        shown = now;
                        pending = now.Step!;
                        return sink.AskConfirmationAsync(asking, what, ct);
                    }
                    try { step = await turn.RunAsync(call, Confirm, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException)
                    {
                        sink.Replace(shown, ChatMessage.ForTool(pending with { Confirmation = Confirmation.Cancelled, Error = "stopped" }));
                        throw;
                    }
                    sink.Replace(shown, ChatMessage.ForTool(step with { ResultJson = ToolStep.Clip(step.ResultJson) }));
                    messages.Add(new WireMessage(WireRole.Tool, ForModel(step, ResultChars(context)), ToolCallId: call.Id, ToolName: call.Name));
                    failed = step.Error is null ? 0 : failed + 1;
                    if (failed >= MaxFailedCalls) { sink.Add(Note(Loc.T("assistant.tools.limit_failures"), source)); return; }
                }
                Squeeze(messages, context - ToolTokens(turn));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }   // Stop: what's shown stays
        catch (ModelServerException e)
        {
            if (e.Kind == ModelServerError.NotFound) _conn.SelectModel(null);   // pick a model again (spec edge case)
            Failed(sink, result, Reason(e.Kind switch
            {
                ModelServerError.Timeout => "timeout",
                ModelServerError.NotFound => "not_found",
                ModelServerError.Unauthorized => "unauthorized",
                ModelServerError.Unreachable => "unreachable",
                _ => "bad",
            }, model), calls, model);
        }
        catch (TimeoutException) { Failed(sink, result, Reason("timeout"), calls, model); }
        catch (Exception e) when (e is HttpRequestException or IOException) { Failed(sink, result, Reason("unreachable"), calls, model); }
        finally
        {
            // Closes the request's Undo step, however the request ended (R6).
            if (turn is not null) await turn.DisposeAsync().ConfigureAwait(false);
            (client as IDisposable)?.Dispose();
        }
    }

    // The skills this request names, else the latest earlier request that names any.
    private IReadOnlyList<SkillNote> SkillsFor(string request, IReadOnlyList<ChatMessage> history)
    {
        if (_tools is null) return [];
        var earlier = history.Reverse().Where(m => m.Role == ChatRole.User).Select(m => m.Markdown).Take(SkillLookBack);
        foreach (var text in earlier.Prepend(request))
            if (_tools.SkillsFor(text) is { Count: > 0 } found) return found;
        return [];
    }

    // Shown in the chat as the get_skill call it stands for, once per chat.
    private static ToolStep Step(SkillNote s) =>
        new("skill-" + s.Id, "get_skill", global::System.Text.Json.JsonSerializer.Serialize(new { id = s.Id }),
            global::System.Text.Json.JsonSerializer.Serialize(new { title = s.Title, version = s.Version }), null, Safety.Read, Confirmation.NotNeeded, 0)
        { Subject = s.Title };

    private static bool Shown(IReadOnlyList<ChatMessage> history, SkillNote s) =>
        history.Any(m => m.Step?.CallId == "skill-" + s.Id);

    private static string? PreviousRequest(IReadOnlyList<ChatMessage> history)
    {
        for (int i = history.Count - 1; i >= 0; i--)
            if (history[i].Role == ChatRole.User) return history[i].Markdown;
        return null;
    }

    private static int ToolTokens(IToolTurn? turn) =>
        turn?.Offered.Sum(t => 8 + ContextBudget.Tokens(t.Name) + ContextBudget.Tokens(t.Description) + ContextBudget.Tokens(t.ParametersJson)) ?? 0;

    // A tool's answer as the model reads it: the result (cut to fit), or {"error": "..."}.
    private static string ForModel(ToolStep step, int max)
    {
        if (step.Error is not null) return System.Text.Json.JsonSerializer.Serialize(new { error = step.Error });
        string r = step.ResultJson ?? "null";
        return r.Length <= max ? r : r[..max] + "… (cut)";
    }

    // Keeps a long run of calls inside the context: the oldest results are left out first.
    private static void Squeeze(List<WireMessage> messages, int budget)
    {
        budget -= ContextBudget.ReplyReserve;
        int total = messages.Sum(ContextBudget.Tokens);
        for (int i = 1; i < messages.Count && total > budget; i++)
        {
            var m = messages[i];
            if (m.Role != WireRole.Tool || m.Content.Length < 200) continue;
            var cut = m with { Content = "(result left out to fit the context)" };
            total -= ContextBudget.Tokens(m) - ContextBudget.Tokens(cut);
            messages[i] = cut;
        }
    }

    private static ChatMessage Note(string text, string source) =>
        new(ChatRole.Assistant, text, [], [], DateTime.Now) { Source = source };

    // Whether the model is in memory; unknown when the server can't say. An unreachable server is
    // an error here (it won't answer the chat either).
    private static async Task<bool?> LoadedAsync(IChatModel client, string model, CancellationToken ct)
    {
        try { return await client.IsLoadedAsync(model, ct).ConfigureAwait(false); }
        catch (ModelServerException e) when (e.Kind != ModelServerError.Unreachable) { return null; }
    }

    // Why the model didn't answer, as a phrase for the messages below.
    private static string Reason(string kind, string? model = null) =>
        kind switch
        {
            "timeout" => Loc.T("assistant.model.reason_timeout"),
            "not_found" => Loc.F("assistant.model.reason_not_found", model ?? ""),
            "unauthorized" => Loc.T("assistant.model.reason_unauthorized"),
            "unreachable" => Loc.T("assistant.model.reason_unreachable"),
            "empty" => Loc.T("assistant.model.reason_empty"),
            _ => Loc.T("assistant.model.reason_bad"),
        };

    // The model failed. Before it did anything, the manual answers in its place (FR-011) — or,
    // in an installation without the manual, a line says what went wrong. After tool calls, a
    // note says the request stopped. A call may be read-only, refused or have no Undo entry.
    private static void Failed(ITurnSink sink, SearchResult? result, string why, int calls, string model)
    {
        if (calls > 0)
        {
            sink.DiscardText();
            sink.Add(Note(Loc.F("assistant.model.stopped_after_tools", why), "model:" + model));
        }
        else if (result is null)
        {
            sink.DiscardText();
            sink.Add(Note(Loc.F("assistant.model.failed", why), "model:" + model));
        }
        else FallBack(sink, result, Loc.F("assistant.model.fallback", why));
    }

    // 098's reply for the search already made, with the reason the model didn't answer.
    private static void FallBack(ITurnSink sink, SearchResult? result, string reason)
    {
        sink.DiscardText();
        var reply = result is null ? AssistantReply.Unavailable() : AssistantReply.From(result);
        sink.Add(reply with { FallbackReason = reason });
    }

    private sealed record Streamed(string Text, IReadOnlyList<WireToolCall> Calls);

    // Streams one round of the reply: its text and the tool calls it asked for, or null when
    // stopped before anything was written. A user's Stop keeps the partial text as the reply.
    private static async Task<Streamed?> StreamAsync(IChatModel client, ChatRequest req, TimeSpan firstOutput, ITurnSink sink, CancellationToken ct)
    {
        var text = new System.Text.StringBuilder();
        var calls = new List<WireToolCall>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(firstOutput);
        bool started = false;
        try
        {
            await foreach (var delta in client.ChatAsync(req, limit.Token).ConfigureAwait(false))
            {
                if (!started) { started = true; limit.CancelAfter(Timeout.InfiniteTimeSpan); }
                if (delta is TextDelta t && t.Text.Length > 0)
                {
                    text.Append(t.Text);
                    sink.AppendText(t.Text);
                }
                else if (delta is ToolCallDelta c) calls.Add(c.Call);
                else if (delta is EndDelta) break;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (text.Length == 0) return null;
            return new Streamed(text.ToString(), []);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"No answer within {firstOutput.TotalSeconds:0} s.");
        }
        // Ollama's calls have no ids; the tool results refer to them by position.
        for (int i = 0; i < calls.Count; i++)
            if (calls[i].Id.Length == 0) calls[i] = calls[i] with { Id = "call_" + (i + 1) };
        return new Streamed(text.ToString(), calls);
    }

    // The chat as far as it fits; once over budget, the oldest messages are summarised by the same
    // model and the summary placed in the chat (the user still sees what it covers). When the
    // summary can't be written, the oldest messages are simply left out of the model's view.
    private static async Task<IReadOnlyList<WireMessage>> FitAsync(IChatModel client, string model,
        IReadOnlyList<ChatMessage> history, int context, int fixedCost, ITurnSink sink, CancellationToken ct)
    {
        var fit = ContextBudget.FitChat(history, context, fixedCost);
        if (!fit.NeedsCompaction) return fit.Messages!;

        string? summary = null;
        try { summary = await SummariseAsync(client, model, history, fit.CompactFrom, fit.CompactTo, context, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is ModelServerException or TimeoutException or HttpRequestException or IOException) { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }

        if (string.IsNullOrWhiteSpace(summary)) return ContextBudget.DropOldest(history, context, fixedCost);

        int covers = fit.CompactTo - fit.CompactFrom + (fit.CompactFrom > 0 ? 1 : 0);
        var item = ChatMessage.ForSummary(summary.Trim(), covers);
        sink.Insert(fit.CompactTo, item);
        var after = history.Take(fit.CompactTo).Append(item).Concat(history.Skip(fit.CompactTo)).ToList();
        var again = ContextBudget.FitChat(after, context, fixedCost);
        return again.Messages ?? ContextBudget.DropOldest(after, context, fixedCost);
    }

    public const string SummaryInstruction =
        "Summarise this conversation so far for yourself, to continue it later. Keep the user's goals, " +
        "decisions, what was done in the project and the exact names of tracks, devices, clips and settings. " +
        "Plain text, at most 200 words.";

    private static async Task<string?> SummariseAsync(IChatModel client, string model, IReadOnlyList<ChatMessage> chat,
        int from, int to, int context, CancellationToken ct)
    {
        var part = new List<WireMessage>();
        if (from > 0 && chat[from - 1].Role == ChatRole.Summary) part.Add(ContextBudget.Wire(chat[from - 1])!);
        for (int i = from; i < to; i++) if (ContextBudget.Wire(chat[i]) is { } w) part.Add(w);
        // What's to be summarised must itself fit: keep its most recent part.
        int budget = context - ContextBudget.ReplyReserve - ContextBudget.Tokens(SummaryInstruction) - 64, used = 0;
        var kept = new List<WireMessage>();
        for (int i = part.Count - 1; i >= 0; i--)
        {
            int t = ContextBudget.Tokens(part[i]);
            if (used + t > budget) break;
            used += t;
            kept.Insert(0, part[i]);
        }
        var messages = new List<WireMessage>(kept) { new(WireRole.User, SummaryInstruction) };
        var req = new ChatRequest(model, messages, [], context);
        var text = new System.Text.StringBuilder();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(SummaryLimit);
        await foreach (var d in client.ChatAsync(req, limit.Token).ConfigureAwait(false))
        {
            if (d is TextDelta t) text.Append(t.Text);
            else if (d is EndDelta) break;
        }
        return text.ToString();
    }
}
