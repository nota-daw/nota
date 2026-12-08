// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant panel's conversation (specs/098, extended by specs/124): the questions asked and
// the replies. In Search only it lives for the running session (098 FR); with a model it is a
// chat — kept per project by an IChatStore, with tool steps and compaction summaries among the
// messages (specs/124 data-model.md § ChatSession). A turn comes from an IAssistantResponder,
// which reports what it writes through an ITurnSink.

namespace Nota.Application.Assistant;

/// <summary>What a message is: the user's words, a reply, one tool call (specs/124 US3) or a
/// summary of earlier messages written for the model (FR-027).</summary>
public enum ChatRole { User, Assistant, Tool, Summary }

/// <summary>Ask = read-only tools; Act = all of them (FR-016a). Per chat, default Act.</summary>
public enum ChatMode { Ask, Act }

/// <summary>What a tool does to the project (contracts/tools.md).</summary>
public enum Safety { Read, Change, Destroy }

/// <summary>How a tool call got the user's go-ahead (FR-016).</summary>
public enum Confirmation { NotNeeded, Allowed, AllowedForRequest, Denied, Cancelled }

/// <summary>The user's answer on a confirmation card.</summary>
public enum ConfirmationAnswer { Allow, AllowForRequest, Deny }

/// <summary>A how-to's anchored steps, offered under a reply as Show me.</summary>
public sealed record Walkthrough(ManualSection Section, IReadOnlyList<AnchoredStep> Steps);

/// <summary>One tool call the model made. <see cref="ResultJson"/> is kept to
/// <see cref="MaxResultChars"/> characters.</summary>
public sealed record ToolStep(
    string CallId,
    string Tool,
    string ArgumentsJson,
    string? ResultJson,
    string? Error,
    Safety Safety,
    Confirmation Confirmation,
    long DurationMs)
{
    public const int MaxResultChars = 2000;

    /// <summary>What the call worked on, in the user's words (a track's name), when Nota knows it.</summary>
    public string? Subject { get; init; }

    // Words the tools' names write in lower case that people write otherwise.
    private static readonly Dictionary<string, string> Cased = new(StringComparer.Ordinal)
    {
        ["midi"] = "MIDI", ["bpm"] = "BPM", ["fx"] = "FX", ["lfo"] = "LFO", ["eq"] = "EQ", ["cc"] = "CC",
        ["id"] = "ID", ["ids"] = "IDs", ["cv"] = "CV", ["vst"] = "VST", ["vst3"] = "VST3", ["mpe"] = "MPE",
        ["adsr"] = "ADSR", ["ai"] = "AI", ["mcp"] = "MCP", ["ui"] = "UI", ["db"] = "dB", ["hz"] = "Hz",
    };

    /// <summary>A tool's name as a label: "add_midi_clip" → "Add MIDI clip".</summary>
    public static string Title(string tool)
    {
        var words = tool.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => Cased.TryGetValue(w, out var c) ? c : w).ToArray();
        if (words.Length == 0) return tool;
        if (char.IsLower(words[0][0])) words[0] = char.ToUpperInvariant(words[0][0]) + words[0][1..];
        return string.Join(' ', words);
    }

    public static string? Clip(string? json) =>
        json is null || json.Length <= MaxResultChars ? json : json[..MaxResultChars] + "…";
}

/// <summary>One message. A reply's <see cref="Markdown"/> refers to its walkthroughs as
/// <c>nota:showme/&lt;n&gt;</c> links, n indexing <see cref="Walkthroughs"/>.</summary>
public sealed record ChatMessage(
    ChatRole Role,
    string Markdown,
    IReadOnlyList<ManualSection> Quoted,
    IReadOnlyList<Walkthrough> Walkthroughs,
    DateTime Time)
{
    /// <summary>Where a reply came from: <c>model:&lt;id&gt;</c> or <c>search</c>.</summary>
    public string Source { get; init; } = "search";

    /// <summary>Why a model didn't answer and the manual did (FR-011), shown above the reply.</summary>
    public string? FallbackReason { get; init; }

    /// <summary>The tool call of a <see cref="ChatRole.Tool"/> message.</summary>
    public ToolStep? Step { get; init; }

    /// <summary>How many earlier messages a <see cref="ChatRole.Summary"/> stands for.</summary>
    public int Covers { get; init; }

    public static ChatMessage FromUser(string text) => new(ChatRole.User, text, [], [], DateTime.Now);

    public static ChatMessage ForTool(ToolStep step) => new(ChatRole.Tool, "", [], [], DateTime.Now) { Step = step };

    public static ChatMessage ForSummary(string text, int covers) =>
        new(ChatRole.Summary, text, [], [], DateTime.Now) { Covers = covers };
}

/// <summary>Where a turn writes what it produces. Calls come from the turn's thread; the panel's
/// implementation hands them to the UI thread.</summary>
public interface ITurnSink
{
    /// <summary>More text of the reply being written (streamed).</summary>
    void AppendText(string delta);

    /// <summary>The streamed text was not the answer (the model failed): forget it.</summary>
    void DiscardText();

    /// <summary>A finished message: the reply (replacing the streamed text), a tool step.</summary>
    void Add(ChatMessage message);

    /// <summary>A message added earlier changed (a tool step got its result).</summary>
    void Replace(ChatMessage old, ChatMessage now);

    /// <summary>A message placed among the earlier ones (a compaction summary).</summary>
    void Insert(int index, ChatMessage message);

    /// <summary>Asks the user about a destructive call (FR-016); waits with no time limit.</summary>
    Task<ConfirmationAnswer> AskConfirmationAsync(ToolStep step, string what, CancellationToken ct);

    /// <summary>What the turn is waiting for, shown until text or a step arrives.
    /// <paramref name="model"/> names the model for <see cref="TurnStatus.Loading"/> and
    /// <see cref="TurnStatus.Thinking"/>.</summary>
    void Status(TurnStatus status, string? model = null) { }
}

/// <summary>What a running turn is waiting for.</summary>
public enum TurnStatus
{
    /// <summary>The manual search (and the server's details).</summary>
    Searching,
    /// <summary>The server is loading the model into memory.</summary>
    Loading,
    /// <summary>The model is reading the request and writing.</summary>
    Thinking,
}

/// <summary>Answers a question. Called off the UI thread.</summary>
public interface IAssistantResponder
{
    /// <summary>The reply to one question on its own (098).</summary>
    Task<ChatMessage> ReplyAsync(string question, CancellationToken ct = default);

    /// <summary>One turn of a chat: <paramref name="history"/> is the chat before the request
    /// (the request itself is already shown). The default answers like <see cref="ReplyAsync"/>.</summary>
    async Task RunTurnAsync(IReadOnlyList<ChatMessage> history, string request, ChatMode mode, ITurnSink sink, CancellationToken ct)
    {
        var reply = await ReplyAsync(request, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        sink.Add(reply);
    }
}

/// <summary>A chat's messages, oldest first, and what identifies it.</summary>
public sealed class Conversation
{
    public const int FormatVersion = 1;
    public const int TitleLength = 60;

    private readonly List<ChatMessage> _messages = new();

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateTime Created { get; init; } = DateTime.UtcNow;
    public DateTime LastActivity { get; set; } = DateTime.UtcNow;
    public ChatMode Mode { get; set; } = ChatMode.Act;

    /// <summary>Written by a newer Nota: shown, never written back (data-model.md).</summary>
    public bool ReadOnly { get; init; }

    public IReadOnlyList<ChatMessage> Messages => _messages;

    /// <summary>Bumped when a message is replaced or inserted (not appended): a view redraws all.</summary>
    public int Revision { get; private set; }

    /// <summary>Raised after a message is added, replaced or inserted, or the conversation is cleared.</summary>
    public event Action? Changed;

    public Conversation() { }

    public Conversation(IEnumerable<ChatMessage> messages) => _messages.AddRange(messages);

    public void Add(ChatMessage message)
    {
        _messages.Add(message);
        Touch(message);
        Changed?.Invoke();
    }

    public void Replace(ChatMessage old, ChatMessage now)
    {
        int i = _messages.IndexOf(old);
        if (i < 0) { Add(now); return; }
        _messages[i] = now;
        Revision++;
        Touch(now);
        Changed?.Invoke();
    }

    public void Insert(int index, ChatMessage message)
    {
        _messages.Insert(Math.Clamp(index, 0, _messages.Count), message);
        Revision++;
        Touch(message);
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (_messages.Count == 0) return;
        _messages.Clear();
        Revision++;
        Changed?.Invoke();
    }

    /// <summary>A chat's title from its first request: one line, at most <see cref="TitleLength"/> characters.</summary>
    public static string TitleFrom(string request)
    {
        var line = string.Join(' ', request.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= TitleLength ? line : line[..(TitleLength - 1)].TrimEnd() + "…";
    }

    private void Touch(ChatMessage message)
    {
        LastActivity = DateTime.UtcNow;
        if (Title.Length == 0 && message.Role == ChatRole.User) Title = TitleFrom(message.Markdown);
    }
}
