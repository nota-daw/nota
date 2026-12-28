// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Listeners (specs/127 step 2, T061–T063, research R5, R6). A script that calls on(...) gets a
// session: one Jint engine kept for as long as it listens, set up by running the script's top
// level once, on the scripts worker. Each event a listener wants runs its handler there under
// the listener limits (50 ms, 500 k statements, 16 MB): one run at a time per listener, and
// while one waits only the latest event is kept. A handler's edits push no undo step; the values
// it moves are journalled — one journal per script, so two of its listeners on one fader keep the
// value from before the start — and on transport stop the values Restore listeners moved are put
// back; one the user moved by hand meanwhile goes back to the user's value. Three failures in a row turn a
// listener off, with a console line.

using System.Text.Json.Nodes;
using Jint;
using Jint.Native;
using Jint.Native.Json;
using Jint.Native.Object;
using Jint.Runtime;
using Nota.Mcp;
using Nota.Scripting.Events;

namespace Nota.Scripting.Runtime;

public sealed partial class ScriptHost
{
    /// <summary>Failures in a row that turn a listener off.</summary>
    public const int MaxListenerFailures = 3;

    private sealed class Listener(ListenerSpec spec, JsValue handler)
    {
        public readonly ListenerSpec Spec = spec;
        public readonly JsValue Handler = handler;
        public int Failures;
        public bool Enabled = true;
        public JsonObject? Pending;
        public bool Scheduled;
        public long Runs;
    }

    private sealed class Session(Guid id, string label)
    {
        public readonly Guid Id = id;
        public readonly string Label = label;
        public readonly CancellationTokenSource Cts = new();
        public readonly List<Listener> Listeners = [];
        public Jint.Engine? Js;
        public CatalogBridge? Bridge;
        public ScriptClock? Clock;
        /// <summary>What its Restore listeners moved since the transport started. UI thread.</summary>
        public EditJournal? Restore;
        public Action<ConsoleLine> Console = _ => { };
    }

    private readonly Dictionary<Guid, Session> _sessions = new();
    private EventHub? _events;

    /// <summary>A listener's console line (an error, a warning, its log), for the panel.</summary>
    public event Action<Guid, ConsoleLine>? ListenerConsole;

    /// <summary>A session's listeners were set up, or it ended (the inspector's state).</summary>
    public event Action? ListenersChanged;

    /// <summary>The events listeners get; set once by the service.</summary>
    public EventHub? Events
    {
        get => _events;
        set
        {
            if (_events is not null) _events.Raised -= OnEvent;
            _events = value;
            if (_events is not null) _events.Raised += OnEvent;
        }
    }

    /// <summary>Items with a running listener session.</summary>
    public IReadOnlyList<Guid> Listening
    {
        get { lock (_sessions) return _sessions.Keys.ToList(); }
    }

    /// <summary>A listener's state for the inspector: runs so far, failures in a row, on.</summary>
    public IReadOnlyList<(ListenerSpec Spec, long Runs, int Failures, bool Enabled)> ListenerState(Guid id)
    {
        lock (_sessions)
            return _sessions.TryGetValue(id, out var s)
                ? s.Listeners.Select(l => (l.Spec, l.Runs, l.Failures, l.Enabled)).ToList()
                : [];
    }

    /// <summary>Start listening: set the script up on the worker (its top level runs once, its
    /// on(...) calls register handlers). An item that is listening already is restarted.</summary>
    public Task<string?> StartListeningAsync(Guid id, string source, string label, Safety ceiling)
    {
        StopListening(id);
        var session = new Session(id, label);
        session.Console = line => ListenerConsole?.Invoke(id, line);
        lock (_sessions) _sessions[id] = session;
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            string? error = null;
            try { error = SetUp(session, source, ceiling); }
            catch (Exception e) { error = e.Message; }
            if (error is not null)
            {
                lock (_sessions) if (_sessions.TryGetValue(id, out var s) && ReferenceEquals(s, session)) _sessions.Remove(id);
                session.Console(new(DateTimeOffset.Now, ConsoleKind.Error, error));
            }
            _dispatch.InvokeAsync(() => { UpdateInterest(); return true; }).GetAwaiter().GetResult();
            ListenersChanged?.Invoke();
            done.SetResult(error);
        });
        return done.Task;
    }

    /// <summary>Stop listening. With <paramref name="restore"/>, Restore listeners put back what
    /// they moved since the transport started (an edit or a turned-off script while playing).
    /// UI thread.</summary>
    public void StopListening(Guid id, bool restore = false)
    {
        Session? s;
        lock (_sessions)
        {
            if (!_sessions.Remove(id, out s)) return;
        }
        s.Cts.Cancel();
        if (restore) RestoreSession(s);
        UpdateInterest();
        ListenersChanged?.Invoke();
    }

    public void StopAllListening()
    {
        foreach (var id in Listening) StopListening(id);
    }

    // ---- set-up (worker) ----------------------------------------------------------------------

    private string? SetUp(Session session, string source, Safety ceiling)
    {
        var limits = ScriptLimits.Listener;
        var clock = new ScriptClock(limits.Time, session.Cts.Token);
        var js = NewEngine(limits, clock);
        var setupTx = new RunTransaction(_tracks, _transport, _mixer, _history, _dispatch, _refresh, false);
        // No one to ask while playing: a listener can change, never destroy.
        var request = new RunRequest(source, session.Label, ceiling > Safety.Change ? Safety.Change : ceiling,
            Limits: limits, Console: session.Console, Undoable: false);
        var bridge = new CatalogBridge(js, _catalog(), Users, _dispatch, setupTx, clock, request, session.Cts.Token) { Listener = true };
        session.Js = js;
        session.Bridge = bridge;
        session.Clock = clock;
        clock.Reset();
        Install(js, bridge, session.Console, _ => { }, (spec, handler) =>
            session.Listeners.Add(new Listener(spec, handler)));
        session.Restore = new EditJournal(_tracks, _transport, _mixer);
        try
        {
            _depth++;
            js.Execute(Strip(source), session.Label);
        }
        catch (JavaScriptException e) { return Where(e) + Message(e); }
        catch (ScriptLimitException e) { return e.Message; }
        catch (StatementsCountOverflowException) { return "Stopped: the script went over its statement limit"; }
        catch (MemoryLimitExceededException) { return "Stopped: the script went over its memory limit"; }
        catch (RecursionDepthOverflowException) { return "Stopped: the script went over its recursion limit"; }
        catch (OperationCanceledException) { return null; }
        catch (Acornima.ParseErrorException e) { return $"Line {e.LineNumber}: {e.Description}"; }
        finally { _depth--; }
        return session.Listeners.Count == 0 ? "The script calls on(...) nowhere: nothing to listen to" : null;
    }

    // ---- events (UI thread) -------------------------------------------------------------------

    private void OnEvent(string kind, JsonObject payload)
    {
        List<Session> sessions;
        lock (_sessions) sessions = _sessions.Values.ToList();
        // The listeners' journals count from transport start; at stop they are put back before
        // the stop handlers run (those may set things for the stop themselves). Queued on the
        // worker, so a handler run already waiting finishes first.
        if (kind is "transportStart" or "transportStop")
        {
            bool stop = kind == "transportStop";
            _queue.Add(() => _dispatch.InvokeAsync(() =>
            {
                foreach (var s in sessions)
                    if (stop) RestoreSession(s);
                    else s.Restore?.Clear();
                return true;
            }).GetAwaiter().GetResult());
        }
        foreach (var s in sessions)
            foreach (var l in s.Listeners)
            {
                if (!l.Enabled || l.Spec.Event != kind || !ListenerSpec.Matches(l.Spec.Filter, payload)) continue;
                lock (l)
                {
                    l.Pending = (JsonObject)payload.DeepClone();
                    if (l.Scheduled) continue;   // one waits already: it takes the latest event
                    l.Scheduled = true;
                }
                var session = s;
                var listener = l;
                _queue.Add(() => RunListener(session, listener));
            }
    }

    // Put back what the session's Restore listeners moved (Keep listeners journal nothing; a value
    // a Keep listener moved after a Restore one is spared like a hand edit). UI thread.
    private void RestoreSession(Session s)
    {
        if (s.Restore is not { IsEmpty: false } journal) return;
        _history.Suspend();
        try { journal.Revert(sparingUserEdits: true); }
        finally { _history.Resume(); }
        _refresh.Refresh();
    }

    private void UpdateInterest()
    {
        if (_events is null) return;
        List<ListenerSpec> specs;
        lock (_sessions) specs = _sessions.Values.SelectMany(s => s.Listeners).Select(l => l.Spec).ToList();
        // Start and stop are always wanted while anything listens: they bound Restore.
        _events.SetInterest(specs.Count == 0 ? [] : specs.Select(s => s.Event).Concat(["transportStart", "transportStop"]));
        _events.ClearWatches();
        foreach (var spec in specs)
            if (spec.Event is "macro" or "param" && spec.Filter is { } f && Int(f, "track") is { } track && Int(f, "param") is { } param)
                _events.Watch(spec.Event, track, Int(f, "device") ?? -1, param);
    }

    private static int? Int(JsonObject o, string key) =>
        o.TryGetPropertyValue(key, out var n) && n is JsonValue v && v.TryGetValue<double>(out var d) ? (int)d : null;

    // ---- a handler run (worker) ---------------------------------------------------------------

    private void RunListener(Session s, Listener l)
    {
        JsonObject? payload;
        lock (l)
        {
            l.Scheduled = false;
            payload = l.Pending;
            l.Pending = null;
        }
        if (payload is null || s.Cts.IsCancellationRequested || !l.Enabled || s.Js is not { } js || s.Bridge is not { } bridge) return;
        var run = new RunTransaction(_tracks, _transport, _mixer, _history, _dispatch, _refresh, false);
        _parent = run;
        _inListener = true;
        _restore = l.Spec.OnStop == StopMode.Restore ? s.Restore : null;
        bridge.Rebind(run, s.Cts.Token, _restore);
        s.Clock?.Reset();
        int changesBefore = bridge.Changes;
        string? error = null;
        int? line = null;
        _depth++;
        try
        {
            var arg = new JsonParser(js).Parse(payload.ToJsonString());
            js.Invoke(l.Handler, JsValue.Undefined, [arg]);
        }
        catch (JavaScriptException e) { error = Message(e); line = e.Location.Start.Line > 0 ? e.Location.Start.Line : null; }
        catch (ScriptLimitException e) { error = e.Message; }
        catch (StatementsCountOverflowException) { error = "Stopped: the listener went over its statement limit"; }
        catch (MemoryLimitExceededException) { error = "Stopped: the listener went over its memory limit"; }
        catch (RecursionDepthOverflowException) { error = "Stopped: the listener went over its recursion limit"; }
        catch (OperationCanceledException) { error = "Stopped"; }
        catch (JintException e) { error = e.Message; }
        finally { _depth--; _parent = null; _inListener = false; _restore = null; }

        l.Runs++;
        bool changed = bridge.Changes != changesBefore;
        if (error is not null && changed)
            // A failed run puts back its own partial edits (FR-006), without an undo step.
            _dispatch.InvokeAsync(() =>
            {
                _history.Suspend();
                try { run.Journal.Revert(); }
                finally { _history.Resume(); }
                s.Restore?.Resync();
                return true;
            }).GetAwaiter().GetResult();
        if (changed) _dispatch.InvokeAsync(() => { _refresh.Refresh(); return true; });
        if (error is null) { l.Failures = 0; return; }
        l.Failures++;
        s.Console(new(DateTimeOffset.Now, ConsoleKind.Error, $"on(\"{l.Spec.Event}\"): {error}", line));
        if (l.Failures >= MaxListenerFailures)
        {
            l.Enabled = false;
            s.Console(new(DateTimeOffset.Now, ConsoleKind.Warn,
                $"on(\"{l.Spec.Event}\") is off: it failed {MaxListenerFailures} times in a row. Save the script to turn it on again."));
            ListenersChanged?.Invoke();
        }
    }

    private static string Message(JavaScriptException e) =>
        e.Error is ObjectInstance o && o.Get("message") is var m && !m.IsUndefined() ? m.ToString() : e.Message;

    private static string Where(JavaScriptException e) => e.Location.Start.Line > 0 ? $"Line {e.Location.Start.Line}: " : "";

    // on(event, handler, options): the spec, or a TypeError naming what is wrong.
    internal static ListenerSpec ReadListener(Jint.Engine js, string ev, JsValue handler, JsValue options)
    {
        if (!ListenerSpec.Events.Contains(ev))
            throw new JavaScriptException(js.Intrinsics.TypeError, $"on(): there is no event \"{ev}\" (one of {string.Join(", ", ListenerSpec.Events)})");
        if (handler is not Jint.Native.Function.Function)
            throw new JavaScriptException(js.Intrinsics.TypeError, "on(): the second argument is the function to run");
        var mode = StopMode.Restore;
        JsonObject? filter = null;
        if (options is ObjectInstance o)
        {
            if (JsonNode.Parse(new Jint.Native.Json.JsonSerializer(js).Serialize(o).ToString()) is JsonObject all)
            {
                if (all.TryGetPropertyValue("onStop", out var stop))
                {
                    string word = stop?.ToString() ?? "";
                    mode = word switch
                    {
                        "restore" => StopMode.Restore,
                        "keep" => StopMode.Keep,
                        _ => throw new JavaScriptException(js.Intrinsics.TypeError, "on(): onStop is \"restore\" or \"keep\""),
                    };
                    all.Remove("onStop");
                }
                if (all.Count > 0) filter = all;
            }
        }
        return new ListenerSpec(ev, filter, mode);
    }
}
