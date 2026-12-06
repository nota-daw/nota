// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What of a chat the model sees (specs/124 R8, FR-026, FR-027). The whole chat goes along, from
// the latest summary on, while it fits the model's context: its length (8 192 when the server
// doesn't say; Ollama's num_ctx is capped at 16 384) less a reserve for the reply and the turn's
// own system message, sections and tools. Tokens are estimated at one per 3.5 characters. When
// the chat doesn't fit, the oldest messages are to be summarised — Fit says up to where.

namespace Nota.Application.Assistant.Model;

public static class ContextBudget
{
    public const int DefaultContext = 8192;
    public const int MaxContext = 16384;
    public const int ReplyReserve = 1024;

    /// <summary>The share of the budget the recent messages keep after a compaction.</summary>
    public const double KeepShare = 0.5;

    /// <summary>The context a request asks for: the model's length, capped, or the default.</summary>
    public static int ContextFor(int? modelLength) =>
        modelLength is > 0 ? Math.Min(modelLength.Value, MaxContext) : DefaultContext;

    public static int Tokens(string text) => (int)Math.Ceiling(text.Length / 3.5);

    public static int Tokens(WireMessage m) =>
        4 + Tokens(m.Content) + (m.ToolCalls?.Sum(c => Tokens(c.Name) + Tokens(c.ArgumentsJson)) ?? 0);

    /// <summary>The chat as the model sees it: the latest summary, then everything after it.</summary>
    /// <param name="start">Index of the first message after the latest summary.</param>
    public static IReadOnlyList<WireMessage> View(IReadOnlyList<ChatMessage> chat, out int start)
    {
        start = 0;
        for (int i = chat.Count - 1; i >= 0; i--)
            if (chat[i].Role == ChatRole.Summary) { start = i + 1; break; }
        var wire = new List<WireMessage>();
        if (start > 0) wire.Add(Wire(chat[start - 1])!);
        for (int i = start; i < chat.Count; i++)
            if (Wire(chat[i]) is { } w) wire.Add(w);
        return wire;
    }

    /// <summary>One message as sent to the model. A tool step from an earlier turn goes as a short
    /// note; the turn's own calls are sent as real tool messages by the responder.</summary>
    public static WireMessage? Wire(ChatMessage m) => m.Role switch
    {
        ChatRole.User => new WireMessage(WireRole.User, m.Markdown),
        ChatRole.Assistant when m.Markdown.Length > 0 => new WireMessage(WireRole.Assistant, m.Markdown),
        ChatRole.Summary => new WireMessage(WireRole.System, "Summary of the earlier conversation:\n" + m.Markdown),
        ChatRole.Tool when m.Step is { } s => new WireMessage(WireRole.Assistant,
            $"(called {s.Tool} {s.ArgumentsJson} → {(s.Error is null ? ToolStep.Clip(s.ResultJson) ?? "ok" : "error: " + s.Error)})"),
        _ => null,
    };

    /// <summary>The result of fitting a chat: the messages to send, or where to summarise.</summary>
    /// <param name="Messages">The chat's view, when it fits.</param>
    /// <param name="CompactFrom">First message index to summarise (the view's start).</param>
    /// <param name="CompactTo">Index of the first message to keep (exclusive end of the summary).</param>
    public sealed record Fit(IReadOnlyList<WireMessage>? Messages, int CompactFrom, int CompactTo)
    {
        public bool NeedsCompaction => Messages is null;
    }

    /// <summary>Whether the chat fits beside <paramref name="fixedCost"/> tokens (system message,
    /// sections, tools, request) in <paramref name="context"/>; if not, which messages to summarise
    /// so the most recent ones fit in <see cref="KeepShare"/> of the budget.</summary>
    public static Fit FitChat(IReadOnlyList<ChatMessage> chat, int context, int fixedCost)
    {
        var view = View(chat, out int start);
        int budget = context - ReplyReserve - fixedCost;
        if (view.Sum(Tokens) <= budget) return new Fit(view, start, start);

        int keep = (int)(Math.Max(0, budget) * KeepShare), used = 0, cut = chat.Count;
        for (int i = chat.Count - 1; i >= start; i--)
        {
            int t = Wire(chat[i]) is { } w ? Tokens(w) : 0;
            if (used + t > keep) break;
            used += t;
            cut = i;
        }
        // A user message opens a turn: keep turns whole, so a summary never starts mid-turn.
        while (cut < chat.Count && chat[cut].Role != ChatRole.User) cut++;
        if (cut <= start) cut = Math.Min(chat.Count, start + 1);
        return new Fit(null, start, cut);
    }

    /// <summary>When a summary can't be written: the most recent messages that fit, oldest dropped.</summary>
    public static IReadOnlyList<WireMessage> DropOldest(IReadOnlyList<ChatMessage> chat, int context, int fixedCost)
    {
        var view = View(chat, out _);
        int budget = context - ReplyReserve - fixedCost, used = 0;
        var kept = new List<WireMessage>();
        for (int i = view.Count - 1; i >= 0; i--)
        {
            int t = Tokens(view[i]);
            if (used + t > budget) break;
            used += t;
            kept.Insert(0, view[i]);
        }
        return kept;
    }
}
