// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Mcp;

/// <summary>Dispatches a tool on the authoring thread and groups mutations for undo.</summary>
public abstract class ToolGroup(IEngineDispatch dispatch, IArrangementRefresh refresh, Action beginUndoGroup, Action endUndoGroup)
{
    // The in-process Assistant sets this for one invocation. Capture it before dispatch so
    // the queued callback can check it even when the dispatcher has a different context.
    private static readonly AsyncLocal<CancellationToken> AssistantCancellation = new();

    internal static async Task<T> InvokeAssistantAsync<T>(Func<ValueTask<T>> invoke, CancellationToken ct)
    {
        var previous = AssistantCancellation.Value;
        AssistantCancellation.Value = ct;
        try
        {
            ct.ThrowIfCancellationRequested();
            return await invoke().ConfigureAwait(false);
        }
        finally { AssistantCancellation.Value = previous; }
    }

    protected static CancellationToken AssistantToken => AssistantCancellation.Value;

    /// <summary>Run a read on the engine's UI thread and return the value.</summary>
    protected Task<T> Read<T>(Func<T> func)
    {
        var ct = AssistantToken;
        return dispatch.InvokeAsync(() =>
        {
            ct.ThrowIfCancellationRequested();
            return func();
        });
    }

    /// <summary>Run an edit on the UI thread, then refresh the arrangement/device panel.</summary>
    protected Task Mutate(Action action) => Mutate(() =>
    {
        action();
        return true;
    });

    /// <summary>Run an edit that returns a value on the UI thread, then refresh.</summary>
    protected Task<T> Mutate<T>(Func<T> func) => Read(() =>
    {
        T value;
        beginUndoGroup();
        try { value = func(); }
        finally { endUndoGroup(); }
        refresh.Refresh();
        return value;
    });

    /// <summary>
    /// Hosted plug-ins load after they are inserted (specs/113). Gives the ones still loading up to
    /// 10 s to land, one service pass per UI tick with this (MCP) thread waiting in between, so the
    /// window stays responsive. Returns how many still load. Call it before an export (the render
    /// holds the UI thread, so nothing attaches during it) and before writing a hosted plug-in's
    /// parameters.
    /// </summary>
    protected async Task<int> WaitForPluginLoadsAsync(Func<int> poll)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        int left = await Read(poll);
        while (left > 0 && DateTime.UtcNow < until)
        {
            await Task.Delay(33, AssistantToken);
            left = await Read(poll);
        }
        return left;
    }
}
