// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Where the Assistant's chats are kept (specs/124 FR-025, R8, data-model.md § ChatSession): per
// project, outside the project file, keyed by the project's uid — an unsaved project uses a
// temporary key, re-keyed when it is first saved. A chat is a Conversation.

namespace Nota.Application.Assistant.Model;

/// <summary>One line of a project's chat list.</summary>
public sealed record ChatSummary(Guid Id, string Title, DateTime LastActivity);

public interface IChatStore
{
    /// <summary>The project's chats, most recent first.</summary>
    IReadOnlyList<ChatSummary> List(string projectKey);

    /// <summary>A chat, or null when it is gone or unreadable (a damaged file is set aside).
    /// <paramref name="findSection"/> turns stored section ids back into sections for Show me.</summary>
    Conversation? Load(string projectKey, Guid id, Func<string, ManualSection?>? findSection = null);

    /// <summary>Saves the chat as it is now; the file is written in the background, atomically.
    /// A read-only chat (from a newer Nota) and an empty one are not written.</summary>
    void Save(string projectKey, Conversation chat);

    void Rename(string projectKey, Guid id, string title);

    void Delete(string projectKey, Guid id);

    /// <summary>An unsaved project was saved: its chats move to the project's uid.</summary>
    void Rekey(string fromKey, string toKey);

    /// <summary>Waits for the writes queued so far.</summary>
    Task FlushAsync();
}

/// <summary>Keys for a project's chats.</summary>
public static class ChatKeys
{
    public const string UnsavedPrefix = "unsaved-";

    /// <summary>A temporary key for a project not saved yet.</summary>
    public static string NewUnsaved() => UnsavedPrefix + Guid.NewGuid().ToString("N");

    public static bool IsUnsaved(string key) => key.StartsWith(UnsavedPrefix, StringComparison.Ordinal);

    /// <summary>Whether a key is safe as one folder name (a GUID or a temporary key).</summary>
    public static bool IsValid(string key) =>
        key.Length is > 0 and <= 80 && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
