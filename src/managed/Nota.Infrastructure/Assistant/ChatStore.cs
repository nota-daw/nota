// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant's chats on disk (specs/124 R8, data-model.md § ChatSession):
//   <DataDir>/assistant/chats/<projectKey>/<chatId>.json   one chat
//   <DataDir>/assistant/chats/<projectKey>/index.json      [{id, title, lastActivity}]
// The index is a convenience: rebuilt from the chat files when missing, damaged or out of step.
// A chat file that can't be read is renamed *.damaged and skipped; one written by a newer Nota
// (formatVersion > 1) is shown read-only and never written back. Writes go through one
// background queue, each atomically (temp + rename); the list and a chat being written are
// answered from memory meanwhile, so the UI never waits on the disk.

using System.Text.Json;
using System.Text.Json.Serialization;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;

namespace Nota.Infrastructure;

public sealed class ChatStore : IChatStore
{
    public const string IndexName = "index.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = false,
    };

    private readonly string _root;
    private readonly object _lock = new();
    private Task _queue = Task.CompletedTask;
    private readonly Dictionary<string, List<ChatSummary>> _lists = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, Guid), ChatFile> _pending = new();

    public ChatStore(string? root = null) =>
        _root = root ?? Path.Combine(NotaPaths.DataDir, "assistant", "chats");

    private string Dir(string key) =>
        ChatKeys.IsValid(key) ? Path.Combine(_root, key) : throw new ArgumentException("Bad chat key.", nameof(key));

    private string FileOf(string key, Guid id) => Path.Combine(Dir(key), id.ToString("D") + ".json");

    // ---- list ------------------------------------------------------------------------------

    public IReadOnlyList<ChatSummary> List(string projectKey)
    {
        lock (_lock)
        {
            if (!_lists.TryGetValue(projectKey, out var list))
                _lists[projectKey] = list = ReadIndex(projectKey);
            return list.OrderByDescending(c => c.LastActivity).ToList();
        }
    }

    private List<ChatSummary> ReadIndex(string key)
    {
        string dir = Dir(key);
        if (!Directory.Exists(dir)) return new();
        var files = ChatFiles(dir);
        try
        {
            var index = JsonSerializer.Deserialize<List<IndexEntry>>(File.ReadAllText(Path.Combine(dir, IndexName)), Json);
            if (index is not null && index.Count == files.Count
                && index.All(e => files.Contains(e.Id.ToString("D") + ".json", StringComparer.OrdinalIgnoreCase)))
                return index.Select(e => new ChatSummary(e.Id, e.Title ?? "", e.LastActivity)).ToList();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or NotSupportedException) { }
        return Rebuild(key, dir, files);
    }

    private static List<string> ChatFiles(string dir) =>
        Directory.EnumerateFiles(dir, "*.json").Select(Path.GetFileName).OfType<string>()
            .Where(n => !n.Equals(IndexName, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(Path.GetFileNameWithoutExtension(n), out _))
            .ToList();

    // The index from the chat files themselves; damaged ones are set aside.
    private List<ChatSummary> Rebuild(string key, string dir, List<string> files)
    {
        var list = new List<ChatSummary>();
        foreach (var name in files)
        {
            var path = Path.Combine(dir, name);
            if (ReadFile(path) is { } f) list.Add(new ChatSummary(f.Id, f.Title ?? "", f.LastActivity));
        }
        var snapshot = list.ToList();
        Enqueue(() => WriteIndex(key, snapshot));
        return list;
    }

    // ---- load ------------------------------------------------------------------------------

    public Conversation? Load(string projectKey, Guid id, Func<string, ManualSection?>? findSection = null)
    {
        ChatFile? file;
        lock (_lock) _pending.TryGetValue((projectKey, id), out file);
        file ??= ReadFile(FileOf(projectKey, id));
        if (file is null)
        {
            lock (_lock)
                if (_lists.TryGetValue(projectKey, out var list)) list.RemoveAll(c => c.Id == id);
            return null;
        }
        return ToConversation(file, findSection);
    }

    // A chat file, or null when missing; a damaged one is renamed *.damaged.
    private static ChatFile? ReadFile(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var f = JsonSerializer.Deserialize<ChatFile>(File.ReadAllText(path), Json);
            if (f is not null && f.Id != Guid.Empty && f.Items is not null) return f;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException) { }
        try { File.Move(path, path + ".damaged", overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    // ---- write -----------------------------------------------------------------------------

    public void Save(string projectKey, Conversation chat)
    {
        if (chat.ReadOnly || chat.Messages.Count == 0) return;
        var file = ToFile(chat);
        lock (_lock)
        {
            _pending[(projectKey, chat.Id)] = file;
            Upsert(projectKey, new ChatSummary(chat.Id, chat.Title, chat.LastActivity));
        }
        Enqueue(() =>
        {
            lock (_lock)
            {
                // A later Save of the same chat replaced the snapshot: write the newest one.
                if (!_pending.TryGetValue((projectKey, chat.Id), out var newest)) return;
                file = newest;
            }
            Directory.CreateDirectory(Dir(projectKey));
            WriteAtomic(FileOf(projectKey, chat.Id), JsonSerializer.Serialize(file, Json));
            lock (_lock)
                if (_pending.TryGetValue((projectKey, chat.Id), out var still) && ReferenceEquals(still, file))
                    _pending.Remove((projectKey, chat.Id));
            WriteIndex(projectKey, null);
        });
    }

    public void Rename(string projectKey, Guid id, string title)
    {
        title = Conversation.TitleFrom(title);
        if (title.Length == 0) return;
        lock (_lock)
        {
            var list = ListLocked(projectKey);
            int i = list.FindIndex(c => c.Id == id);
            if (i >= 0) list[i] = list[i] with { Title = title };
            if (_pending.TryGetValue((projectKey, id), out var p)) p.Title = title;
        }
        Enqueue(() =>
        {
            string path = FileOf(projectKey, id);
            if (ReadFile(path) is { } f && f.FormatVersion <= Conversation.FormatVersion)
            {
                f.Title = title;
                WriteAtomic(path, JsonSerializer.Serialize(f, Json));
            }
            WriteIndex(projectKey, null);
        });
    }

    public void Delete(string projectKey, Guid id)
    {
        lock (_lock)
        {
            ListLocked(projectKey).RemoveAll(c => c.Id == id);
            _pending.Remove((projectKey, id));
        }
        Enqueue(() =>
        {
            File.Delete(FileOf(projectKey, id));
            WriteIndex(projectKey, null);
        });
    }

    public void Rekey(string fromKey, string toKey)
    {
        if (fromKey == toKey) return;
        lock (_lock)
        {
            var moved = ListLocked(fromKey);
            _lists.Remove(fromKey);
            var target = ListLocked(toKey);
            target.AddRange(moved.Where(m => target.All(t => t.Id != m.Id)));
            // Writes queued under the old key run first (the queue is in order), then the move.
        }
        Enqueue(() =>
        {
            string from = Dir(fromKey), to = Dir(toKey);
            if (!Directory.Exists(from)) return;
            if (!Directory.Exists(to)) Directory.Move(from, to);
            else
            {
                foreach (var name in ChatFiles(from)) File.Move(Path.Combine(from, name), Path.Combine(to, name), overwrite: true);
                Directory.Delete(from, recursive: true);
            }
            WriteIndex(toKey, null);
        });
    }

    public Task FlushAsync()
    {
        lock (_lock) return _queue;
    }

    private List<ChatSummary> ListLocked(string key)
    {
        if (!_lists.TryGetValue(key, out var list)) _lists[key] = list = ReadIndex(key);
        return list;
    }

    private void Upsert(string key, ChatSummary summary)
    {
        var list = ListLocked(key);
        int i = list.FindIndex(c => c.Id == summary.Id);
        if (i >= 0) list[i] = summary; else list.Add(summary);
    }

    private void Enqueue(Action write)
    {
        lock (_lock)
            _queue = _queue.ContinueWith(_ =>
            {
                try { write(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Console.Error.WriteLine("[assistant] chat store: " + e.Message);
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    // The index from the list in memory (or the given one).
    private void WriteIndex(string key, List<ChatSummary>? list)
    {
        List<IndexEntry> entries;
        lock (_lock)
            entries = (list ?? (_lists.TryGetValue(key, out var l) ? l : new()))
                .Select(c => new IndexEntry { Id = c.Id, Title = c.Title, LastActivity = c.LastActivity }).ToList();
        string dir = Dir(key);
        if (!Directory.Exists(dir)) return;
        WriteAtomic(Path.Combine(dir, IndexName), JsonSerializer.Serialize(entries, Json));
    }

    private static void WriteAtomic(string path, string text)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    // ---- mapping ---------------------------------------------------------------------------

    private static ChatFile ToFile(Conversation c) => new()
    {
        FormatVersion = Conversation.FormatVersion,
        Id = c.Id,
        Title = c.Title,
        Created = c.Created,
        LastActivity = c.LastActivity,
        Mode = c.Mode,
        Items = c.Messages.Select(ToItem).ToList(),
    };

    private static ItemDto ToItem(ChatMessage m) => m.Role switch
    {
        ChatRole.User => new ItemDto { Type = "user", Time = m.Time, Text = m.Markdown },
        ChatRole.Summary => new ItemDto { Type = "summary", Time = m.Time, Text = m.Markdown, Covers = m.Covers },
        ChatRole.Tool => new ItemDto { Type = "tool", Time = m.Time, Step = m.Step is { } s ? s with { ResultJson = ToolStep.Clip(s.ResultJson) } : null },
        _ => new ItemDto
        {
            Type = "assistant",
            Time = m.Time,
            Markdown = m.Markdown,
            Cited = m.Quoted.Select(s => s.Id).ToList(),
            Walkthroughs = m.Walkthroughs.Select(w => new WalkDto
            {
                Section = w.Section.Id, PageTitle = w.Section.PageTitle, Heading = w.Section.Heading, Steps = w.Steps.ToList(),
            }).ToList(),
            Source = m.Source,
            FallbackReason = m.FallbackReason,
        },
    };

    private static Conversation ToConversation(ChatFile f, Func<string, ManualSection?>? find)
    {
        var messages = new List<ChatMessage>();
        foreach (var i in f.Items!)
        {
            switch (i.Type)
            {
                case "user":
                    messages.Add(new ChatMessage(ChatRole.User, i.Text ?? "", [], [], i.Time));
                    break;
                case "summary":
                    messages.Add(new ChatMessage(ChatRole.Summary, i.Text ?? "", [], [], i.Time) { Covers = i.Covers ?? 0 });
                    break;
                case "tool" when i.Step is not null:
                    messages.Add(new ChatMessage(ChatRole.Tool, "", [], [], i.Time) { Step = i.Step });
                    break;
                case "assistant":
                    var quoted = (i.Cited ?? []).Select(id => find?.Invoke(id)).OfType<ManualSection>().ToList();
                    var walks = (i.Walkthroughs ?? []).Select(w =>
                    {
                        var s = find?.Invoke(w.Section ?? "") ?? Stub(w);
                        return new Walkthrough(s, w.Steps ?? []);
                    }).ToList();
                    messages.Add(new ChatMessage(ChatRole.Assistant, i.Markdown ?? "", quoted, walks, i.Time)
                    {
                        Source = i.Source ?? "search",
                        FallbackReason = i.FallbackReason,
                    });
                    break;
            }
        }
        return new Conversation(messages)
        {
            Id = f.Id,
            Title = f.Title ?? "",
            Created = f.Created,
            LastActivity = f.LastActivity,
            Mode = f.Mode,
            ReadOnly = f.FormatVersion > Conversation.FormatVersion,
        };
    }

    // A walkthrough whose section is gone from this manual: its saved title and steps.
    private static ManualSection Stub(WalkDto w)
    {
        string id = w.Section ?? "";
        int slash = id.IndexOf('/'), hash = id.IndexOf('#');
        string lang = slash > 0 ? id[..slash] : "en";
        string page = slash > 0 ? (hash > slash ? id[(slash + 1)..hash] : id[(slash + 1)..]) : "";
        string slug = hash >= 0 ? id[(hash + 1)..] : "";
        return new ManualSection(id, lang, page, w.PageTitle ?? "", w.Heading ?? "", slug, "", null, true, false, w.Steps ?? []);
    }

    private sealed class ChatFile
    {
        public int FormatVersion { get; set; }
        public Guid Id { get; set; }
        public string? Title { get; set; }
        public DateTime Created { get; set; }
        public DateTime LastActivity { get; set; }
        public ChatMode Mode { get; set; } = ChatMode.Act;
        public List<ItemDto>? Items { get; set; }
    }

    private sealed class ItemDto
    {
        public string Type { get; set; } = "";
        public DateTime Time { get; set; }
        public string? Text { get; set; }
        public string? Markdown { get; set; }
        public List<string>? Cited { get; set; }
        public List<WalkDto>? Walkthroughs { get; set; }
        public string? Source { get; set; }
        public string? FallbackReason { get; set; }
        public ToolStep? Step { get; set; }
        public int? Covers { get; set; }
    }

    private sealed class WalkDto
    {
        public string? Section { get; set; }
        public string? PageTitle { get; set; }
        public string? Heading { get; set; }
        public List<AnchoredStep>? Steps { get; set; }
    }

    private sealed class IndexEntry
    {
        public Guid Id { get; set; }
        public string? Title { get; set; }
        public DateTime LastActivity { get; set; }
    }
}
