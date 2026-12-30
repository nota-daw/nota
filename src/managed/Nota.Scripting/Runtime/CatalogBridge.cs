// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The `nota` object a script sees (contracts/script-api.md § nota, research R3): every catalogue
// operation by its MCP name, user tools too, plus nota.list() and nota.describe(name). A call is
// JSON in, JSON out through the same AIFunction the MCP server and the Assistant use, after the
// same schema check. A changing call opens the run's undo group first and journals what undo
// does not cover; one above the run's ceiling is refused (FR-010); the first destroying call of
// a run asks once.

using System.Text.Json;
using Jint;
using Jint.Native;
using Jint.Native.Json;
using JsJson = Jint.Native.Json.JsonSerializer;
using NetJson = System.Text.Json.JsonSerializer;
using Jint.Native.Object;
using Jint.Runtime;
using Jint.Runtime.Interop;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using Nota.Application.Tools;
using Nota.Mcp;
using Nota.Mcp.Assistant;

namespace Nota.Scripting.Runtime;

internal sealed class CatalogBridge
{
    private readonly Jint.Engine _js;
    private readonly ToolCatalog _catalog = null!;   // null only while a declaration is read
    private readonly IUserToolSource? _users;
    private readonly IEngineDispatch _dispatch;
    private RunTransaction _tx;
    private readonly ScriptClock _clock;
    private readonly RunRequest _request;
    private CancellationToken _ct;
    private bool _destroyAllowed;

    /// <summary>When set, calls are refused (the declaration is being read, run() is not called).</summary>
    public bool DeclarationOnly { get; set; }

    /// <summary>A listener's bridge (step 2, research R5): its edits push no undo step (history
    /// suspended around each changing call), and the values it moves are journalled for Restore
    /// on stop. A destroying call is refused: there is no one to ask.</summary>
    public bool Listener { get; init; }

    /// <summary>Changing calls made so far (a listener run refreshes the views only when it changed something).</summary>
    public int Changes { get; private set; }

    /// <summary>A listener session reuses one bridge: each handler run gets its listener's
    /// transaction (its journal) and the session's cancellation.</summary>
    public void Rebind(RunTransaction tx, CancellationToken ct, EditJournal? stopJournal)
    {
        _tx = tx;
        _ct = ct;
        _stop = stopJournal;
    }

    private EditJournal? _stop;

    public CatalogBridge(Jint.Engine js, ToolCatalog? catalog, IUserToolSource? users, IEngineDispatch dispatch,
        RunTransaction tx, ScriptClock clock, RunRequest request, CancellationToken ct)
    {
        _js = js;
        _catalog = catalog!;
        _users = users;
        _dispatch = dispatch;
        _tx = tx;
        _clock = clock;
        _request = request;
        _ct = ct;
    }

    public ObjectInstance Build()
    {
        var nota = new JsObject(_js);
        if (DeclarationOnly)
        {
            // Reading a declaration builds no catalogue (it may not exist yet at startup); a
            // call at the top level of a tool fails as a missing function.
            nota.PreventExtensions();
            return nota;
        }
        foreach (var t in _catalog.All)
            nota.FastSetDataProperty(t.Name, Function(t.Name));
        if (_users is not null)
            foreach (var u in _users.Tools)
                nota.FastSetDataProperty(u.Name, Function(u.Name));
        nota.FastSetDataProperty("list", new ClrFunction(_js, "list", (_, _) => List()));
        nota.FastSetDataProperty("describe", new ClrFunction(_js, "describe", (_, a) => Describe(a.At(0).ToString())));
        nota.PreventExtensions();
        return nota;
    }

    private ClrFunction Function(string name) => new(_js, name, (_, a) => Call(name, a.At(0)));

    private JsValue List()
    {
        var items = _catalog.All.Select(t => new { name = t.Name, description = t.Description, safety = Word(t.Safety) })
            .Concat((_users?.Tools ?? []).Select(u => new { name = u.Name, description = u.Description, safety = Word(u.Safety) }));
        return Parse(NetJson.Serialize(items));
    }

    private JsValue Describe(string name)
    {
        if (_catalog.Find(name) is { } t) return Parse(t.SchemaJson);
        if (_users?.Tools.FirstOrDefault(u => u.Name == name) is { } u) return Parse(u.SchemaJson);
        throw Error(name, $"There is no operation called {name}");
    }

    private JsValue Call(string name, JsValue argument)
    {
        if (DeclarationOnly) throw Error(name, "Operations run only inside run(), not while the tool is declared");
        string json = argument.IsUndefined() || argument.IsNull() ? "{}" : new JsJson(_js).Serialize(argument).ToString();
        using var paused = _clock.Pause();
        _ct.ThrowIfCancellationRequested();

        JsonElement args;
        try { args = JsonDocument.Parse(json).RootElement.Clone(); }
        catch (JsonException) { throw Error(name, "The argument is not plain data"); }
        if (args.ValueKind != JsonValueKind.Object) throw Error(name, "Pass one object with the operation's arguments");

        var builtIn = _catalog.Find(name);
        var user = builtIn is null ? _users?.Tools.FirstOrDefault(u => u.Name == name) : null;
        if (builtIn is null && user is null) throw Error(name, $"There is no operation called {name}");
        var safety = builtIn?.Safety ?? user!.Safety;
        if (safety > _request.Ceiling)
            throw Error(name, $"{name} needs '{Word(safety)}', this tool can '{Word(_request.Ceiling)}'");
        if (builtIn is not null && SchemaValidator.Check(builtIn.Schema, args) is { } problem)
            throw Error(name, "Wrong arguments: " + problem);

        if (safety == Safety.Destroy && !_destroyAllowed)
        {
            bool yes = _request.ConfirmDestroy is { } ask && ask(ToolTitle(name, args)).GetAwaiter().GetResult();
            if (!yes) throw Error(name, $"{name} was not allowed");
            _destroyAllowed = true;
        }
        if (Listener && builtIn is { Group: not "User" } && safety != Safety.Read && !EditJournal.Restorable.Contains(name))
            throw Error(name, "Listeners can only change values they can restore.");
        if (safety != Safety.Read) Changes++;
        if (safety != Safety.Read)
            _dispatch.InvokeAsync(() =>
            {
                _tx.BeforeChangeOnUiThread();
                if (Listener)
                {
                    // The run's journal reverts a failed run; the stop journal is Restore on stop.
                    if (EditJournal.Restorable.Contains(name))
                    {
                        _tx.Journal.BeforeCall(name, args);
                        _stop?.BeforeCall(name, args);
                    }
                    _tx.History.Suspend();
                }
                else if (EditJournal.Covered.Contains(name)) _tx.Journal.BeforeCall(name, args);
                else _tx.Undoable = true;   // engine undo records it
            }).GetAwaiter().GetResult();

        string result;
        try
        {
            if (builtIn is not null)
            {
                var fnArgs = new AIFunctionArguments(args.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()))
                {
                    Services = _catalog.Services,
                };
                var value = builtIn.Function!.InvokeAsync(fnArgs, _ct).AsTask().GetAwaiter().GetResult();
                result = Serialize(value);
            }
            else result = _users!.InvokeAsync(name, args, _ct).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (_ct.IsCancellationRequested) { throw; }
        catch (ScriptLimitException) { throw; }
        catch (JavaScriptException) { throw; }
        catch (Exception e)
        {
            var inner = e is System.Reflection.TargetInvocationException { InnerException: { } ie } ? ie : e;
            throw Error(name, inner.Message.Length > 0 ? inner.Message : inner.GetType().Name);
        }
        finally
        {
            if (Listener && safety != Safety.Read)
                _dispatch.InvokeAsync(() =>
                {
                    _tx.History.Resume();
                    _tx.Journal.AfterCall();
                    _stop?.AfterCall();
                    return true;
                }).GetAwaiter().GetResult();
        }
        return Parse(result);
    }

    private JsValue Parse(string json) => string.IsNullOrEmpty(json) ? JsValue.Null : new JsonParser(_js).Parse(json);

    internal static string Serialize(object? result) => result switch
    {
        null => "null",
        JsonElement j => j.GetRawText(),
        string s => NetJson.Serialize(s),
        _ => NetJson.Serialize(result, McpJsonUtilities.DefaultOptions),
    };

    /// <summary>A NotaError the script can catch: the tool's message, with .tool.</summary>
    private JavaScriptException Error(string tool, string message)
    {
        var error = _js.Intrinsics.Error.Construct(message);
        error.Set("name", "NotaError");
        error.Set("tool", tool);
        return new JavaScriptException(error);
    }

    internal static string Word(Safety s) => s switch { Safety.Read => "read", Safety.Change => "change", _ => "destroy" };

    private static string ToolTitle(string name, JsonElement args)
    {
        var parts = args.EnumerateObject().Select(p => $"{p.Name} {(p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.GetRawText())}");
        string words = Nota.Application.Assistant.ToolStep.Title(name);
        return parts.Any() ? words + " (" + string.Join(", ", parts) + ")" : words;
    }
}
