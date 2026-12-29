// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Runs scripts (specs/127 research R1, R2). One worker thread, one run at a time in arrival
// order; a user tool called from a running script runs inline on the worker (up to 8 deep). A
// fresh Jint engine per run: no CLR access, no require / fetch / timers, the limits of R6. A run
// either finishes and leaves one undo step, or is reverted (error, limit or Stop).

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jint;
using Jint.Native;
using Jint.Native.Json;
using JsJson = Jint.Native.Json.JsonSerializer;
using NetJson = System.Text.Json.JsonSerializer;
using Jint.Native.Object;
using Jint.Runtime;
using Jint.Runtime.Interop;
using Nota.Application.Tools;
using Nota.Engine;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using Nota.Scripting.Events;
using Nota.Scripting.Model;
using Nota.Scripting.Tools;

namespace Nota.Scripting.Runtime;

public sealed partial class ScriptHost : IDisposable, IScriptRuns
{
    private readonly Func<ToolCatalog> _catalog;
    private readonly TrackCollection _tracks;
    private readonly Transport _transport;
    private readonly Mixer _mixer;
    private readonly EditHistory _history;
    private readonly IEngineDispatch _dispatch;
    private readonly IArrangementRefresh _refresh;
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _worker;
    private readonly object _runs = new();
    private readonly HashSet<CancellationTokenSource> _pending = [];
    private CancellationTokenSource? _current;
    // Worker-only context inherited by nested user tools.
    private RunTransaction? _parent;
    private bool _inListener;
    private EditJournal? _restore;

    [ThreadStatic] private static int _depth;

    /// <summary>User tools a script may call; set once the registry exists.</summary>
    public IUserToolSource? Users { get; set; }

    public ScriptHost(
        Func<ToolCatalog> catalog,
        TrackCollection tracks,
        Transport transport,
        Mixer mixer,
        EditHistory history,
        IEngineDispatch dispatch,
        IArrangementRefresh refresh)
    {
        _catalog = catalog;
        _tracks = tracks;
        _transport = transport;
        _mixer = mixer;
        _history = history;
        _dispatch = dispatch;
        _refresh = refresh;
        _worker = new Thread(Work) { IsBackground = true, Name = "Nota scripts" };
        _worker.Start();
    }

    /// <summary>A run is going on (Stop has something to stop).</summary>
    public bool Busy { get { lock (_runs) return _pending.Count != 0; } }

    /// <summary>Run a script. Never call from the worker; a nested run (a user tool calling a user
    /// tool) goes through <see cref="RunNested"/>.</summary>
    public Task<RunResult> RunAsync(RunRequest request, CancellationToken ct = default)
    {
        if (Thread.CurrentThread == _worker) return Task.FromResult(RunNested(request, ct));
        var done = new TaskCompletionSource<RunResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_runs)
        {
            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _pending.Add(cts);
            _queue.Add(() =>
            {
                lock (_runs) _current = cts;
                try { done.SetResult(Execute(request, cts.Token)); }
                catch (Exception e) { done.SetException(e); }
                finally
                {
                    lock (_runs) { _pending.Remove(cts); _current = null; }
                    cts.Dispose();
                }
            });
        }
        return done.Task;
    }

    /// <summary>Stop the run going on now; it is reverted.</summary>
    public void Stop() { lock (_runs) _current?.Cancel(); }

    // The queue barrier completes after cancellation, rollback and UI refresh, even for tools
    // submitted outside the panel or waiting behind another run.
    public Task StopAsync()
    {
        var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_runs)
        {
            foreach (var run in _pending) run.Cancel();
            _queue.Add(() => drained.SetResult());
        }
        return drained.Task;
    }

    private RunResult RunNested(RunRequest request, CancellationToken ct)
    {
        if (_depth >= ScriptLimits.MaxToolDepth)
            return new RunResult(false, null, $"User tools call each other more than {ScriptLimits.MaxToolDepth} deep", null, TimeSpan.Zero, false, true);
        return Execute(request, ct);
    }

    private void Work()
    {
        foreach (var job in _queue.GetConsumingEnumerable()) job();
    }

    private RunResult Execute(RunRequest request, CancellationToken ct)
    {
        _depth++;
        var limits = request.Limits ?? ScriptLimits.OneShot;
        var clock = new ScriptClock(limits.Time, ct);
        var parent = _parent;
        var tx = new RunTransaction(_tracks, _transport, _mixer, _history, _dispatch, _refresh, request.Undoable && !_inListener);
        _parent = tx;
        var total = Stopwatch.StartNew();
        string? resultJson = null, error = null, limit = null;
        int? line = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            var js = NewEngine(limits, clock);
            var console = request.Console ?? (_ => { });
            var bridge = new CatalogBridge(js, _catalog(), Users, _dispatch, tx, clock, request, ct) { Listener = _inListener };
            if (_inListener) bridge.Rebind(tx, ct, _restore);
            ObjectInstance? declared = null;
            Install(js, bridge, console, d => declared = d);
            clock.Reset();
            js.Execute(Strip(request.Source), request.Label);
            if (declared is not null)
            {
                var run = declared.Get("run");
                if (run is not Jint.Native.Function.Function)
                    throw new JavaScriptException(js.Intrinsics.TypeError, "tool({...}) needs a run function");
                var args = Arguments(js, declared, request.Arguments);
                var value = js.Invoke(run, declared, [args]);
                resultJson = value.IsUndefined() ? "null" : new JsJson(js).Serialize(value).ToString();
            }
        }
        catch (JavaScriptException e)
        {
            error = e.Error is ObjectInstance o && o.Get("message") is var m && !m.IsUndefined() ? m.ToString() : e.Message;
            line = e.Location.Start.Line > 0 ? e.Location.Start.Line : null;
        }
        catch (ScriptLimitException e) { error = e.Message; limit = e.Limit; }
        catch (StatementsCountOverflowException) { error = "Stopped: the script went over its statement limit"; limit = "statement"; }
        catch (MemoryLimitExceededException) { error = "Stopped: the script went over its memory limit"; limit = "memory"; }
        catch (RecursionDepthOverflowException) { error = "Stopped: the script went over its recursion limit"; limit = "recursion"; }
        catch (OperationCanceledException) { error = "Stopped"; }
        catch (Acornima.ParseErrorException e) { error = e.Description; line = e.LineNumber; }
        catch (JintException e) { error = e.Message; }
        finally { _depth--; _parent = parent; }

        if (ct.IsCancellationRequested) error = "Stopped";
        bool ok = error is null;
        bool reverted = false;
        if (ok) tx.CommitAsync(parent).GetAwaiter().GetResult();
        else { tx.RevertAsync().GetAwaiter().GetResult(); reverted = true; }
        bool step = ok && tx.Changed && tx.Undoable && request.Undoable;
        return new RunResult(ok, resultJson, error, line, total.Elapsed, step, reverted) { Limit = limit };
    }

    private static Jint.Engine NewEngine(ScriptLimits limits, ScriptClock clock) => new(o =>
    {
        o.Strict();
        o.MaxStatements(limits.Statements);
        o.LimitMemory(limits.MemoryBytes);
        o.LimitRecursion(limits.Recursion);
        o.Constraints.Constraints.Add(clock);
    });

    private void Install(Jint.Engine js, CatalogBridge bridge, Action<ConsoleLine> console, Action<ObjectInstance> declare,
        Action<ListenerSpec, JsValue>? listen = null)
    {
        js.SetValue("nota", bridge.Build());
        js.SetValue("__declare", new ClrFunction(js, "__declare", (_, a) =>
        {
            if (a.At(0) is not ObjectInstance d) throw new JavaScriptException(js.Intrinsics.TypeError, "tool() takes one object");
            declare(d);
            return JsValue.Undefined;
        }));
        // on(...): a listener session keeps the handler; a one-shot run and a declaration read
        // only check the call (and the declaration notes what it listens to).
        js.SetValue("__listen", new ClrFunction(js, "__listen", (_, a) =>
        {
            var spec = ReadListener(js, a.At(0).ToString(), a.At(1), a.At(2));
            listen?.Invoke(spec, a.At(1));
            return JsValue.Undefined;
        }));
        js.Execute(Prelude.Source);
        js.Execute("delete globalThis.__declare; delete globalThis.__listen;");
        var random = new Random();
        string Text(JsValue[] args) => string.Join(" ", args.Select(v => v.IsString() ? v.ToString()
            : v.IsObject() ? new JsJson(js).Serialize(v).ToString() : v.ToString()));
        js.SetValue("log", new ClrFunction(js, "log", (_, a) => { console(new(DateTimeOffset.Now, ConsoleKind.Log, Text(a))); return JsValue.Undefined; }));
        js.SetValue("warn", new ClrFunction(js, "warn", (_, a) => { console(new(DateTimeOffset.Now, ConsoleKind.Warn, Text(a))); return JsValue.Undefined; }));
        js.SetValue("clamp", new ClrFunction(js, "clamp", (_, a) =>
            Math.Clamp(TypeConverter.ToNumber(a.At(0)), TypeConverter.ToNumber(a.At(1)), Math.Max(TypeConverter.ToNumber(a.At(1)), TypeConverter.ToNumber(a.At(2))))));
        js.SetValue("jitter", new ClrFunction(js, "jitter", (_, a) => (random.NextDouble() * 2 - 1) * TypeConverter.ToNumber(a.At(0))));
        js.SetValue("seed", new ClrFunction(js, "seed", (_, a) => { random = new Random((int)TypeConverter.ToNumber(a.At(0))); return JsValue.Undefined; }));
    }

    /// <summary>The declared defaults, overlaid with the caller's arguments.</summary>
    private static JsValue Arguments(Jint.Engine js, ObjectInstance declared, JsonElement? given)
    {
        var args = new JsObject(js);
        if (declared.Get("params") is ObjectInstance ps)
            foreach (var key in ps.GetOwnPropertyKeys())
                if (ps.Get(key) is ObjectInstance p && p.Get("default") is var d && !d.IsUndefined())
                    args.Set(key, d);
        if (given is { ValueKind: JsonValueKind.Object } g && new JsonParser(js).Parse(g.GetRawText()) is ObjectInstance overlay)
            foreach (var key in overlay.GetOwnPropertyKeys())
                args.Set(key, overlay.Get(key));
        return args;
    }

    // `export default tool({...})`: a run is one script, not a module, so the keyword pair is
    // blanked (same length, so columns stay) and the expression is what remains.
    internal static string Strip(string source) => ExportDefault().Replace(source, m => new string(' ', m.Length));

    [GeneratedRegex(@"(?m)^[ \t]*export[ \t]+default[ \t]+")]
    private static partial Regex ExportDefault();

    [GeneratedRegex(@"\btool[ \t]*\(")]
    private static partial Regex DeclaresTool();

    /// <summary>Read what a script declares with tool({...}) without calling run: same limits,
    /// no operations. Null declaration and no error: a plain script.</summary>
    public (ToolDeclaration? Tool, string? Error, int? Line) Declare(string source) => Declare(source, out _);

    /// <summary>As <see cref="Declare(string)"/>, and what the script listens to with on(...).</summary>
    public (ToolDeclaration? Tool, string? Error, int? Line) Declare(string source, out IReadOnlyList<ListenerSpec> listens)
    {
        var heard = new List<ListenerSpec>();
        listens = heard;
        var clock = new ScriptClock(ScriptLimits.OneShot.Time, CancellationToken.None);
        ObjectInstance? declared = null;
        // A plain script's top-level code calls operations, which reading a declaration cannot:
        // it stops there, and that is not an error of the script (only its syntax is).
        bool plain = !DeclaresTool().IsMatch(source);
        try
        {
            var js = NewEngine(ScriptLimits.OneShot, clock);
            var tx = new RunTransaction(_tracks, _transport, _mixer, _history, _dispatch, _refresh, false);
            var bridge = new CatalogBridge(js, null, Users, _dispatch, tx, clock, new RunRequest(source, "declare"), CancellationToken.None)
            {
                DeclarationOnly = true,
            };
            Install(js, bridge, _ => { }, d => declared = d, (spec, _) => heard.Add(spec));
            clock.Reset();
            js.Execute(Strip(source), "declare");
            if (declared is null) return (null, null, null);
            var (tool, problem) = UserToolDeclaration.Read(js, declared);
            return (tool, problem, null);
        }
        catch (JavaScriptException) when (plain && declared is null) { return (null, null, null); }
        catch (JavaScriptException e)
        {
            string message = e.Error is ObjectInstance o && o.Get("message") is var m && !m.IsUndefined() ? m.ToString() : e.Message;
            return (null, message, e.Location.Start.Line > 0 ? e.Location.Start.Line : null);
        }
        catch (Acornima.ParseErrorException e) { return (null, e.Description, e.LineNumber); }
        catch (Exception) when (plain && declared is null) { return (null, null, null); }
        catch (Exception e) { return (null, e.Message, null); }
    }

    public void Dispose()
    {
        Stop();
        _queue.CompleteAdding();
    }
}
