// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant with a model (specs/124 US2). A turn: search the manual (098), put the best
// sections in the system message (GroundedPrompt), send the chat as far as it fits
// (ContextBudget — summarising the oldest messages once when it doesn't, FR-027), stream the
// reply to the panel and post-process it. Whenever the model can't answer — no server, wrong
// model, a timeout, an error, an empty reply, a recording running — the reply is 098's quote
// from the manual with a note saying why (FR-011). Stop keeps what was written so far.
// Everything here runs off the UI thread and never touches the audio thread.

using Nota.Application.Localization;

namespace Nota.Application.Assistant.Model;

public sealed class ModelResponder : IAssistantResponder
{
    /// <summary>First output of a turn (R9): a model already in memory, and one the server is loading.</summary>
    public static TimeSpan FirstOutput { get; set; } = TimeSpan.FromSeconds(20);
    public static TimeSpan FirstOutputCold { get; set; } = TimeSpan.FromSeconds(60);
    public static TimeSpan SummaryLimit { get; set; } = TimeSpan.FromSeconds(60);

    private readonly ModelConnection _conn;
    private readonly ManualResponder _manual;
    private readonly Func<bool> _searchOnlyNow;

    /// <param name="searchOnlyNow">True while recording: answers come from the manual only (FR-019).</param>
    public ModelResponder(ModelConnection connection, ManualResponder manual, Func<bool>? searchOnlyNow = null)
    {
        _conn = connection;
        _manual = manual;
        _searchOnlyNow = searchOnlyNow ?? (() => false);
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
        try
        {
            // What the server says about the model, within the first-output limit (R9): a server
            // that doesn't answer at all falls back as soon as a reply would have been late.
            var pre = System.Diagnostics.Stopwatch.StartNew();
            ModelInfo? info;
            bool? loaded;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(FirstOutput);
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
            var firstOutput = (loaded == false ? FirstOutputCold : FirstOutput) - pre.Elapsed;
            if (firstOutput < TimeSpan.FromMilliseconds(200)) firstOutput = TimeSpan.FromMilliseconds(200);
            int context = ContextBudget.ContextFor(info?.ContextLength);

            var sections = result is null ? [] : GroundedPrompt.Pick(result);
            string system = GroundedPrompt.System(sections);
            int fixedCost = ContextBudget.Tokens(system) + ContextBudget.Tokens(request) + 16;
            var chat = await FitAsync(client, model, history, context, fixedCost, sink, ct).ConfigureAwait(false);

            var messages = new List<WireMessage> { new(WireRole.System, system) };
            messages.AddRange(chat);
            messages.Add(new WireMessage(WireRole.User, request));
            var req = new ChatRequest(model, messages, [], context);

            string? text = await StreamAsync(client, req, firstOutput, sink, ct).ConfigureAwait(false);
            if (text is null) return;                       // stopped with nothing written
            if (text.Trim().Length == 0) { FallBack(sink, result, Reason("empty")); return; }
            sink.Add(GroundedPrompt.PostProcess(text, sections, "model:" + model));
        }
        catch (ModelServerException e)
        {
            if (e.Kind == ModelServerError.NotFound) _conn.SelectModel(null);   // pick a model again (spec edge case)
            FallBack(sink, result, Reason(e.Kind switch
            {
                ModelServerError.Timeout => "timeout",
                ModelServerError.NotFound => "not_found",
                ModelServerError.Unauthorized => "unauthorized",
                ModelServerError.Unreachable => "unreachable",
                _ => "bad",
            }, model));
        }
        catch (TimeoutException) { FallBack(sink, result, Reason("timeout")); }
        catch (Exception e) when (e is HttpRequestException or IOException) { FallBack(sink, result, Reason("unreachable")); }
        finally { (client as IDisposable)?.Dispose(); }
    }

    // Whether the model is in memory; unknown when the server can't say. An unreachable server is
    // an error here (it won't answer the chat either).
    private static async Task<bool?> LoadedAsync(IChatModel client, string model, CancellationToken ct)
    {
        try { return await client.IsLoadedAsync(model, ct).ConfigureAwait(false); }
        catch (ModelServerException e) when (e.Kind != ModelServerError.Unreachable) { return null; }
    }

    private static string Reason(string kind, string? model = null) =>
        Loc.F("assistant.model.fallback", kind switch
        {
            "timeout" => Loc.T("assistant.model.reason_timeout"),
            "not_found" => Loc.F("assistant.model.reason_not_found", model ?? ""),
            "unauthorized" => Loc.T("assistant.model.reason_unauthorized"),
            "unreachable" => Loc.T("assistant.model.reason_unreachable"),
            "empty" => Loc.T("assistant.model.reason_empty"),
            _ => Loc.T("assistant.model.reason_bad"),
        });

    // 098's reply for the search already made, with the reason the model didn't answer.
    private static void FallBack(ITurnSink sink, SearchResult? result, string reason)
    {
        sink.DiscardText();
        var reply = result is null ? AssistantReply.Unavailable() : AssistantReply.From(result);
        sink.Add(reply with { FallbackReason = reason });
    }

    // Streams the reply; returns its text, or null when stopped before anything was written.
    // A user's Stop keeps the partial text as the reply.
    private static async Task<string?> StreamAsync(IChatModel client, ChatRequest req, TimeSpan firstOutput, ITurnSink sink, CancellationToken ct)
    {
        var text = new System.Text.StringBuilder();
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
                else if (delta is EndDelta) break;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (text.Length == 0) return null;
            return text.ToString();
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("No answer within " + firstOutput.TotalSeconds + " s.");
        }
        return text.ToString();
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
