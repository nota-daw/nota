// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant's written answers and chats (specs/124 US2, T027): what the model is told and
// what of its reply survives (only links to the cited manual sections), the fallback to the
// manual on every failure within the limit (SC-005), Stop keeping the partial reply, the chat
// history sent in order, compaction when it doesn't fit, the chat store on disk and the
// project's uid that keys it. Against a fake server and a scripted model — no real model.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Infrastructure;
using Nota.Infrastructure.Ai.ModelServers;

namespace Nota.SmokeTest;

internal static class AssistantChatTests
{
    private static ManualSearch? _search;
    private static ManualSearch Search => _search ??= new ManualSearch(ManualIndexSource.ReadEmbedded());

    internal static ManualResponder Manual() =>
        new(() => Task.FromResult<ManualSearch?>(Search), null, () => "en");

    private const string Question = "how do I add an audio track";

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Prompt()) yield return r;
        foreach (var r in Fallbacks()) yield return r;
        foreach (var r in Streaming()) yield return r;
        foreach (var r in History()) yield return r;
        foreach (var r in Store()) yield return r;
        foreach (var r in ProjectUid()) yield return r;
    }

    // ---- the grounded prompt and the post-processing (R7) ---------------------------------------

    private static IEnumerable<(bool, string)> Prompt()
    {
        var result = Search.Search(Question, "en");
        var picked = GroundedPrompt.Pick(result);
        yield return (picked.Count is > 0 and <= GroundedPrompt.MaxSections
                      && picked.Sum(s => GroundedPrompt.Excerpt(s).Length) <= GroundedPrompt.MaxChars + 800,
            "assistant-chat: a turn is grounded in at most four sections of about 3 000 characters");
        string system = GroundedPrompt.System(picked);
        yield return (system.Contains("[1]") && system.Contains(picked[0].PageTitle), "assistant-chat: the sections are numbered in the system message");
        yield return (GroundedPrompt.System([]).Contains("doesn't cover"), "assistant-chat: no section found → the model is told to say the manual doesn't cover it");

        var withSteps = Search.Index.Sections.Where(s => s.Lang == "en" && s.Steps.Count > 0).Take(2).ToList();
        var sections = withSteps.Count == 2 ? withSteps : picked.Take(2).ToList();
        string reply = "Use the track menu [1]. See [the docs](https://evil.example/x) and ![pic](http://x.example/p.png), "
                       + "<https://a.example> www.b.example nota:showme/0 [7] [1, 2]";
        var m = GroundedPrompt.PostProcess(reply, sections, "model:test");
        string md = m.Markdown;
        int links = md.Split("](").Length - 1;
        bool onlyOurs = md.Split("](").Skip(1).All(p => p.StartsWith("nota-manual:", StringComparison.Ordinal) || p.StartsWith("nota:showme/", StringComparison.Ordinal));
        yield return (md.Contains("](" + AssistantReply.ManualLink(sections[0]) + ")") && onlyOurs && links > 0,
            "assistant-chat: [k] becomes a link to section k; no other link survives");
        yield return (!md.Contains("](https://evil") && !md.Contains("![") && md.Contains("`https://a.example`") && md.Contains("`www.b.example`")
                      && md.Contains("`nota:showme/0`"),
            "assistant-chat: the model's own links, images, autolinks and URLs show as plain text");
        yield return (md.Contains("\\[7\\]"), "assistant-chat: a citation with no such section stays text");
        yield return (m.Quoted.Count == 2 && m.Source == "model:test", "assistant-chat: the cited sections are recorded");

        if (withSteps.Count == 2)
        {
            var only2 = GroundedPrompt.PostProcess("It's here [2].", withSteps, "model:test");
            yield return (only2.Walkthroughs.Count == 1 && only2.Walkthroughs[0].Section == withSteps[1],
                "assistant-chat: Show me is offered only for the cited section");
            var none = GroundedPrompt.PostProcess("No citation.", withSteps, "model:test");
            yield return (none.Walkthroughs.Count == 2, "assistant-chat: nothing cited → Show me for every found section with steps");
        }
    }

    // ---- every failure falls back to the manual, within the limit (FR-011, SC-005) ---------------

    private static IEnumerable<(bool, string)> Fallbacks()
    {
        var firstWas = (ModelResponder.FirstOutput, ModelResponder.FirstOutputCold, ModelResponder.ServerCheck);
        ModelResponder.FirstOutput = ModelResponder.FirstOutputCold = ModelResponder.ServerCheck = TimeSpan.FromSeconds(1);
        try
        {
            using var server = new FakeModelServer();
            var (conn, responder) = ForServer(server.Address);

            server.EnqueueChat(
                """{"message":{"role":"assistant","content":"Open the track menu "},"done":false}""",
                """{"message":{"role":"assistant","content":"and pick Add audio track [1]."},"done":true}""");
            var sink = Turn(responder, [], Question);
            var ok = sink.Added.LastOrDefault();
            yield return (ok is { Role: ChatRole.Assistant, FallbackReason: null } && ok.Source == "model:qwen2.5:7b"
                          && ok.Markdown.Contains("nota-manual:") && sink.Appends >= 2,
                "assistant-chat: a model's streamed reply arrives in pieces and is post-processed");
            yield return (sink.Statuses.SequenceEqual([(TurnStatus.Loading, "qwen2.5:7b")]),
                "assistant-chat: while the server loads the model the panel says so (" + string.Join(", ", sink.Statuses) + ")");
            var chatReq = server.Requests.Last(r => r.Path == "/api/chat");
            yield return (chatReq.Body.Contains("\"num_ctx\":16384"), "assistant-chat: Ollama's context is the model's, capped at 16 384");

            (bool, string) FellBack(TestSink s, Stopwatch sw, TimeSpan limit, string what) =>
                (s.Added.Count == 1 && s.Added[0].FallbackReason is { Length: > 0 } && s.Added[0].Source == "search"
                 && s.Added[0].Markdown.Length > 0 && sw.Elapsed < limit + TimeSpan.FromSeconds(1),
                 $"assistant-chat: {what} → the manual's reply with a note, within the limit + 1 s ({sw.Elapsed.TotalSeconds:0.0} s)");

            server.ForceStatus = 500;
            var sw = Stopwatch.StartNew();
            var s500 = Turn(responder, [], Question);
            yield return FellBack(s500, sw, TimeSpan.FromSeconds(1), "a server error");
            server.ForceStatus = null;

            server.EnqueueChat("""{"message":{"content":""},"done":true}""");
            sw.Restart();
            yield return FellBack(Turn(responder, [], Question), sw, TimeSpan.FromSeconds(1), "an empty reply");

            server.LineDelay = TimeSpan.FromSeconds(3);
            server.EnqueueChat("""{"message":{"content":"late"},"done":true}""");
            sw.Restart();
            var late = Turn(responder, [], Question);
            yield return FellBack(late, sw, TimeSpan.FromSeconds(1), "no first output within the limit");
            yield return (late.Added.Count == 1 && !late.Added[0].Markdown.Contains("late"), "assistant-chat: a late reply doesn't replace the fallback");
            server.LineDelay = TimeSpan.Zero;

            conn.SetAddress($"http://127.0.0.1:{FreePort()}/");
            sw.Restart();
            yield return FellBack(Turn(responder, [], Question), sw, TimeSpan.FromSeconds(1), "a stopped server");

            conn.SetAddress(server.Address.ToString());
            var settingsModel = conn.ActiveModel;
            // Nothing scripted → 404 "model not found".
            var gone = Turn(responder, [], Question);
            yield return (gone.Added.Count == 1 && gone.Added[0].FallbackReason is { } r404 && r404.Contains("qwen2.5:7b") && conn.ActiveModel is null,
                "assistant-chat: a model the server doesn't have → fallback and the pick is cleared");
            conn.SelectModel(settingsModel);

            // Search only answers like 098, with no note.
            conn.SetSource(ModelSourceKind.SearchOnly);
            var so = Turn(responder, [], Question);
            yield return (so.Added.Count == 1 && so.Added[0].FallbackReason is null && so.Added[0].Source == "search",
                "assistant-chat: Search only answers from the manual without a note");
            conn.SetSource(ModelSourceKind.Ollama);

            // Recording: the manual answers (FR-019).
            var recording = new ModelResponder(conn, Manual(), () => true);
            var rec = Turn(recording, [], Question);
            yield return (rec.Added.Count == 1 && rec.Added[0].FallbackReason is { Length: > 0 } && server.Requests.Count(q => q.Path == "/api/chat") == 5,
                "assistant-chat: while recording the model isn't asked");

            // A model being loaded gets the cold limit; one already in memory the warm one.
            ModelResponder.FirstOutputCold = TimeSpan.FromSeconds(6);
            server.LineDelay = TimeSpan.FromSeconds(2);
            server.EnqueueChat("""{"message":{"content":"Loaded at last."},"done":true}""");
            var cold = Turn(responder, [], Question);
            yield return (cold.Added.Count == 1 && cold.Added[0].FallbackReason is null && cold.Added[0].Markdown.Contains("Loaded at last"),
                "assistant-chat: a model still loading may take longer than the warm limit to answer");
            server.Ps = """{"models":[{"name":"qwen2.5:7b"}]}""";
            server.EnqueueChat("""{"message":{"content":"too slow"},"done":true}""");
            var warm = Turn(responder, [], Question);
            yield return (warm.Added.Count == 1 && warm.Added[0].FallbackReason is { Length: > 0 }
                          && warm.Statuses.SequenceEqual([(TurnStatus.Thinking, "qwen2.5:7b")]),
                "assistant-chat: a loaded model is held to the warm limit and the panel says it's thinking");
            server.LineDelay = TimeSpan.Zero;
        }
        finally
        {
            (ModelResponder.FirstOutput, ModelResponder.FirstOutputCold, ModelResponder.ServerCheck) = firstWas;
        }
    }

    // ---- Stop keeps what was written (FR-019) ---------------------------------------------------

    private static IEnumerable<(bool, string)> Streaming()
    {
        using var server = new FakeModelServer();
        var (_, responder) = ForServer(server.Address);
        server.LineDelay = TimeSpan.FromMilliseconds(250);
        server.EnqueueChat(
            """{"message":{"content":"one "},"done":false}""",
            """{"message":{"content":"two "},"done":false}""",
            """{"message":{"content":"three "},"done":false}""",
            """{"message":{"content":"four "},"done":false}""",
            """{"message":{"content":"five"},"done":true}""");
        using var cts = new CancellationTokenSource();
        var sink = new TestSink { OnText = s => { if (s.Contains("two")) cts.Cancel(); } };
        Sync(() => responder.RunTurnAsync([], Question, ChatMode.Act, sink, cts.Token));
        var m = sink.Added.SingleOrDefault();
        yield return (m is { FallbackReason: null } && m.Markdown.Contains("one two") && !m.Markdown.Contains("five"),
            "assistant-chat: Stop mid-stream keeps the text written so far as the reply");
    }

    // ---- history and compaction (FR-026, FR-027) ------------------------------------------------

    private static IEnumerable<(bool, string)> History()
    {
        var model = new ScriptedModel { Context = 32768 };
        var (conn, responder) = ForModel(model);
        var chat = new List<ChatMessage>();
        foreach (var t in new[] { "a", "b", "c" })
        {
            chat.Add(ChatMessage.FromUser("question " + t));
            chat.Add(new ChatMessage(ChatRole.Assistant, "answer " + t, [], [], DateTime.Now) { Source = "model:m" });
        }
        model.Say("fine");
        Turn(responder, chat, "question d");
        var sent = model.Requests.Last().Messages;
        var expected = new[] { "question a", "answer a", "question b", "answer b", "question c", "answer c", "question d" };
        yield return (sent[0].Role == WireRole.System && sent.Skip(1).Select(m => m.Content).SequenceEqual(expected)
                      && sent.Skip(1).Select(m => m.Role).SequenceEqual(new[] { WireRole.User, WireRole.Assistant, WireRole.User, WireRole.Assistant, WireRole.User, WireRole.Assistant, WireRole.User }),
            "assistant-chat: a 3-turn chat is sent whole and in order, the request last");

        // Over budget: one summary call, the summary placed before the kept messages.
        model = new ScriptedModel { Context = 4096 };
        (conn, responder) = ForModel(model);
        var big = new List<ChatMessage>();
        for (int i = 0; i < 6; i++)
        {
            big.Add(ChatMessage.FromUser($"Q{i} " + new string('q', 900)));
            big.Add(new ChatMessage(ChatRole.Assistant, $"A{i} " + new string('a', 900), [], [], DateTime.Now));
        }
        model.Say("SUMMARY-TEXT");
        model.Say("answer");
        var sink = Turn(responder, big, "next question");
        var ins = sink.Inserted.Count == 1 ? sink.Inserted[0] : (Index: 0, Message: null);
        yield return (model.Requests.Count == 2 && model.Requests[0].Messages.Last().Content == ModelResponder.SummaryInstruction,
            "assistant-chat: over budget → one summary call first");
        yield return (ins.Message is { Role: ChatRole.Summary } s && s.Markdown == "SUMMARY-TEXT" && s.Covers == ins.Index && ins.Index > 0 && ins.Index < big.Count
                      && big[ins.Index].Role == ChatRole.User,
            "assistant-chat: the summary goes in the chat before the first kept turn and says how many it covers");
        var second = model.Requests.Count == 2 ? model.Requests[1].Messages : [];
        yield return (second.Any(m => m.Role == WireRole.System && m.Content.Contains("SUMMARY-TEXT")) && !second.Any(m => m.Content.StartsWith("Q0 "))
                      && second.Any(m => m.Content.StartsWith("Q5 ")) && sink.Added.LastOrDefault()?.Markdown.StartsWith("answer") == true,
            "assistant-chat: the next request carries the summary instead of the oldest turns");

        // A summary already in the chat: the model's view starts there.
        var summaryAt = ChatMessage.ForSummary("SUMMARY-TEXT", 8);
        var after = big.Take(8).Append(summaryAt).Concat(big.Skip(8)).ToList();
        var view = ContextBudget.View(after, out int start);
        yield return (start == 9 && view[0].Content.Contains("SUMMARY-TEXT") && view.Count == 5, "assistant-chat: the model sees the chat from its latest summary on");

        // The summary call fails: the oldest messages are left out instead.
        model.Requests.Clear();
        model.Fail(new ModelServerException(ModelServerError.BadResponse, "no"));
        model.Say("answer 2");
        var dropped = Turn(responder, big, "next question");
        var sentDrop = model.Requests.Last().Messages;
        yield return (dropped.Inserted.Count == 0 && !sentDrop.Any(m => m.Content.StartsWith("Q0 ")) && sentDrop.Any(m => m.Content.StartsWith("A5 "))
                      && dropped.Added.LastOrDefault()?.FallbackReason is null,
            "assistant-chat: a failed summary drops the oldest messages from the model's view");
        _ = conn;
    }

    // ---- the chat store (R8, data-model.md § ChatSession) ----------------------------------------

    private static IEnumerable<(bool, string)> Store()
    {
        string root = Path.Combine(Path.GetTempPath(), "nota-chats-" + Guid.NewGuid().ToString("N"));
        try
        {
            string key = Guid.NewGuid().ToString("D");
            var store = new ChatStore(root);
            var section = Search.Index.Sections.First(s => s.Steps.Count > 0);
            var chat = new Conversation();
            chat.Add(ChatMessage.FromUser("How do I add a track? " + new string('x', 80)));
            chat.Add(new ChatMessage(ChatRole.Assistant, "Like this [1].", [section], [new Walkthrough(section, section.Steps)], DateTime.Now)
                { Source = "model:m", FallbackReason = null });
            chat.Add(ChatMessage.ForTool(new ToolStep("c1", "get_session", "{}", new string('r', 5000), null, Safety.Read, Confirmation.NotNeeded, 3)));
            chat.Add(ChatMessage.ForSummary("summary", 2));
            store.Save(key, chat);
            yield return (store.List(key).SingleOrDefault()?.Id == chat.Id, "assistant-chat: a saved chat is listed at once");
            Sync(store.FlushAsync);

            var fresh = new ChatStore(root);
            var list = fresh.List(key);
            yield return (list.Count == 1 && list[0].Title.Length <= Conversation.TitleLength && list[0].Title.StartsWith("How do I add a track?"),
                "assistant-chat: the title is the first request, at most 60 characters");
            var back = fresh.Load(key, chat.Id, id => Search.Index.Find(id));
            yield return (back is not null && back.Messages.Select(m => m.Role).SequenceEqual(chat.Messages.Select(m => m.Role))
                          && back.Messages[1].Walkthroughs.Count == 1 && back.Messages[1].Walkthroughs[0].Steps.Count == section.Steps.Count
                          && back.Messages[1].Source == "model:m" && back.Messages[3].Covers == 2 && back.Mode == ChatMode.Act,
                "assistant-chat: a chat comes back with its messages, Show me, source and summary");
            yield return (back?.Messages[2].Step?.ResultJson?.Length <= ToolStep.MaxResultChars + 1, "assistant-chat: a tool result is stored at most 2 000 characters");
            var noIndex = fresh.Load(key, chat.Id, null);
            yield return (noIndex?.Messages[1].Walkthroughs.Count == 1 && noIndex.Messages[1].Walkthroughs[0].Steps.Count == section.Steps.Count,
                "assistant-chat: Show me survives when the manual isn't loaded yet");

            fresh.Rename(key, chat.Id, "Tracks");
            Sync(fresh.FlushAsync);
            yield return (new ChatStore(root).List(key).Single().Title == "Tracks", "assistant-chat: a chat can be renamed");

            string dir = Path.Combine(root, key);
            File.Delete(Path.Combine(dir, ChatStore.IndexName));
            yield return (new ChatStore(root).List(key).Count == 1, "assistant-chat: a missing index is rebuilt from the chat files");

            var badId = Guid.NewGuid();
            File.WriteAllText(Path.Combine(dir, badId + ".json"), "{ not json");
            var afterBad = new ChatStore(root).List(key);
            yield return (afterBad.Count == 1 && File.Exists(Path.Combine(dir, badId + ".json.damaged")) && !File.Exists(Path.Combine(dir, badId + ".json")),
                "assistant-chat: a damaged chat is set aside and skipped");

            var newerId = Guid.NewGuid();
            string newerPath = Path.Combine(dir, newerId + ".json");
            string newerJson = "{\"formatVersion\":2,\"id\":\"" + newerId + "\",\"title\":\"Future\",\"items\":[{\"type\":\"user\",\"text\":\"hi\"}],\"futureField\":1}";
            File.WriteAllText(newerPath, newerJson);
            var s3 = new ChatStore(root);
            var newer = s3.Load(key, newerId);
            if (newer is not null) { newer.Add(ChatMessage.FromUser("more")); s3.Save(key, newer); }
            Sync(s3.FlushAsync);
            yield return (newer is { ReadOnly: true } && File.ReadAllText(newerPath) == newerJson,
                "assistant-chat: a chat from a newer Nota is read-only and never written back");

            string temp = ChatKeys.NewUnsaved();
            var s4 = new ChatStore(root);
            var draft = new Conversation();
            draft.Add(ChatMessage.FromUser("draft"));
            s4.Save(temp, draft);
            string uid = Guid.NewGuid().ToString("D");
            s4.Rekey(temp, uid);
            Sync(s4.FlushAsync);
            yield return (new ChatStore(root).List(uid).SingleOrDefault()?.Id == draft.Id && !Directory.Exists(Path.Combine(root, temp)),
                "assistant-chat: an unsaved project's chats move to its uid on first save");

            s4.Delete(key, chat.Id);
            Sync(s4.FlushAsync);
            yield return (new ChatStore(root).List(key).All(c => c.Id != chat.Id) && !File.Exists(Path.Combine(dir, chat.Id + ".json")),
                "assistant-chat: a deleted chat is gone from the list and the disk");
            yield return (!ChatKeys.IsValid("../x") && !ChatKeys.IsValid("") && ChatKeys.IsValid(uid), "assistant-chat: a chat key can't leave the chats folder");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    // ---- the project's uid (T023) --------------------------------------------------------------

    private static IEnumerable<(bool, string)> ProjectUid()
    {
        string a = Path.Combine(Path.GetTempPath(), "nota-uid-" + Guid.NewGuid().ToString("N"));
        string b = a + "-as";
        try
        {
            var transport = new TransportState(120, 1, false, false);
            string? Uid(string dir) => JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "project.json")))?["uid"]?.GetValue<string>();
            using var eng = new Nota.Engine.Engine();
            var store = eng.ProjectStore();
            store.ForgetProject();
            store.Save(transport, a);
            string? first = Uid(a);
            yield return (Guid.TryParse(first, out _) && store.ProjectUid == first, "assistant-chat: saving a new project writes a uid");
            store.Save(transport, a);
            yield return (Uid(a) == first, "assistant-chat: saving again keeps it");

            using var e2 = new Nota.Engine.Engine();
            var reopened = e2.ProjectStore();
            reopened.Load(a);
            yield return (reopened.ProjectUid == first, "assistant-chat: opening a project reads its uid");
            reopened.Save(transport, b);
            yield return (Uid(b) == first, "assistant-chat: Save As keeps the uid");

            var node = JsonNode.Parse(File.ReadAllText(Path.Combine(b, "project.json")))!.AsObject();
            node.Remove("uid");
            File.WriteAllText(Path.Combine(b, "project.json"), node.ToJsonString());
            using var e3 = new Nota.Engine.Engine();
            var old = e3.ProjectStore();
            old.Load(b);
            yield return (old.ProjectUid is null, "assistant-chat: a project from before has no uid when opened");
            old.Save(transport, b);
            yield return (Guid.TryParse(Uid(b), out _) && Uid(b) != first, "assistant-chat: …and gets one on its next save");

            store.ForgetProject();
            store.Save(transport, a);
            yield return (Uid(a) != first, "assistant-chat: a new project saved over another gets its own uid");
            yield return (!store.Fingerprint(transport).Contains("\"uid\""), "assistant-chat: the uid isn't part of the unsaved-changes fingerprint");
        }
        finally
        {
            foreach (var d in new[] { a, b }) try { Directory.Delete(d, recursive: true); } catch (IOException) { }
        }
    }

    // ---- helpers --------------------------------------------------------------------------------

    private static (ModelConnection, ModelResponder) ForServer(Uri address)
    {
        var settings = new MemorySettings();
        var conn = new ModelConnection(settings, (k, a, key) => ModelServers.Create(k, a, key), new NoKeys());
        conn.SetSource(ModelSourceKind.Ollama);
        conn.SetAddress(address.ToString());
        conn.SelectModel("qwen2.5:7b");
        return (conn, new ModelResponder(conn, Manual()));
    }

    private static (ModelConnection, ModelResponder) ForModel(ScriptedModel model)
    {
        var conn = new ModelConnection(new MemorySettings(), (_, _, _) => model, new NoKeys());
        conn.SetSource(ModelSourceKind.Ollama);
        conn.SetAddress("http://127.0.0.1:1/");
        conn.SelectModel("m");
        return (conn, new ModelResponder(conn, Manual()));
    }

    private static TestSink Turn(IAssistantResponder responder, IReadOnlyList<ChatMessage> history, string request)
    {
        var sink = new TestSink();
        Sync(() => responder.RunTurnAsync(history, request, ChatMode.Act, sink, CancellationToken.None));
        return sink;
    }

    private static void Sync(Func<Task> f) => f().GetAwaiter().GetResult();

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        l.Start();
        int port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    internal sealed class TestSink : ITurnSink
    {
        private readonly StringBuilder _text = new();
        public int Appends;
        public Action<string>? OnText;
        public List<ChatMessage> Added { get; } = new();
        public List<(int Index, ChatMessage? Message)> Inserted { get; } = new();

        public void AppendText(string delta)
        {
            string now;
            lock (_text) { _text.Append(delta); Appends++; now = _text.ToString(); }
            OnText?.Invoke(now);
        }

        public void DiscardText() { lock (_text) _text.Clear(); }
        public void Add(ChatMessage message) { lock (Added) Added.Add(message); }
        public void Replace(ChatMessage old, ChatMessage now)
        {
            lock (Added) { int i = Added.IndexOf(old); if (i >= 0) Added[i] = now; }
        }
        public void Insert(int index, ChatMessage message) => Inserted.Add((index, message));

        /// <summary>How the user answers a confirmation; every question is kept.</summary>
        public Func<ToolStep, ConfirmationAnswer> Answer { get; set; } = _ => ConfirmationAnswer.Deny;
        public List<(ToolStep Step, string What)> Asked { get; } = new();
        public Task<ConfirmationAnswer> AskConfirmationAsync(ToolStep step, string what, CancellationToken ct)
        {
            Asked.Add((step, what));
            return Task.FromResult(Answer(step));
        }

        public List<(TurnStatus Status, string? Model)> Statuses { get; } = new();
        public void Status(TurnStatus status, string? model = null) { lock (Statuses) Statuses.Add((status, model)); }

        public IEnumerable<ToolStep> Steps => Added.Where(m => m.Step is not null).Select(m => m.Step!);
    }

    // A model that answers from a script, recording every request.
    internal sealed class ScriptedModel : IChatModel
    {
        private readonly Queue<Func<IEnumerable<ChatDelta>>> _script = new();
        public List<ChatRequest> Requests { get; } = new();
        public int? Context { get; set; }

        private readonly Queue<Func<ChatRequest, IEnumerable<ChatDelta>>> _replies = new();
        public ToolSupport Tools { get; set; } = ToolSupport.Unknown;

        public void Say(string text) => _script.Enqueue(() => [new TextDelta(text), new EndDelta("stop")]);
        /// <summary>Words, then a call of a tool without arguments.</summary>
        public void Say2(string text, string tool) => _script.Enqueue(() => [new TextDelta(text), new ToolCallDelta(new WireToolCall("", tool, "{}")), new EndDelta("tool_calls")]);
        public void Fail(Exception e) => _script.Enqueue(() => throw e);

        /// <summary>A reply made from the request (to answer with ids an earlier tool returned).</summary>
        public void Reply(Func<ChatRequest, IEnumerable<ChatDelta>> reply) { _replies.Enqueue(reply); _script.Enqueue(null!); }

        /// <summary>A round of tool calls: (name, JSON arguments).</summary>
        public void Call(params (string Name, string Args)[] calls) =>
            _script.Enqueue(() => calls.Select((c, i) => (ChatDelta)new ToolCallDelta(new WireToolCall("", c.Name, c.Args))).Append(new EndDelta("tool_calls")).ToList());

        public Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ModelInfo>>([new ModelInfo("m", ContextLength: Context, Tools: Tools)]);

        public Task<ModelInfo> DescribeAsync(string model, CancellationToken ct) => Task.FromResult(new ModelInfo(model, ContextLength: Context, Tools: Tools));

        public async IAsyncEnumerable<ChatDelta> ChatAsync(ChatRequest request, [EnumeratorCancellation] CancellationToken ct)
        {
            Requests.Add(request);
            await Task.Yield();
            IEnumerable<ChatDelta> next;
            if (_script.Count == 0) next = [new EndDelta("stop")];
            else if (_script.Dequeue() is { } f) next = f();
            else next = _replies.Dequeue()(request);
            foreach (var d in next) yield return d;
        }
    }

    internal sealed class MemorySettings : ISettingsService
    {
        public Settings Current { get; } = new();
        public void Save() { }
        public event Action? Changed { add { } remove { } }
        public string ResolvedSamplesFolder() => Path.GetTempPath();
        public string ResolvedProjectsFolder() => Path.GetTempPath();
        public string PresetsFolder() => Path.GetTempPath();
    }

    internal sealed class NoKeys : IAssistantKeys
    {
        public bool Persistent => false;
        public string? Read(string account) => null;
        public bool Write(string account, string key) => false;
        public bool Delete(string account) => true;
    }
}
