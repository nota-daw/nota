// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;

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
    protected Task<int> WaitForPluginLoadsAsync(Func<int> poll) => WaitUntilNoneAsync(poll, 10);

    /// <summary>Gives the clips an ARA plug-in still analyses (specs/155) up to a minute before an export, which
    /// would otherwise render them as recorded. Returns how many are left.</summary>
    protected Task<int> WaitForAraClipsAsync(Func<int> poll) => WaitUntilNoneAsync(poll, 60);

    private async Task<int> WaitUntilNoneAsync(Func<int> poll, double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        int left = await Read(poll);
        while (left > 0 && DateTime.UtcNow < until)
        {
            await Task.Delay(33, AssistantToken);
            left = await Read(poll);
        }
        return left;
    }

    /// <summary>Throws a readable error when a hosted plug-in (<paramref name="deviceIndex"/> -1 = instrument) is
    /// still loading or couldn't load: it has no parameters yet. Built-ins always pass. UI thread.</summary>
    protected static void RequireLoaded(TrackCollection tracks, int trackId, int deviceIndex)
    {
        if (tracks.FindById(trackId)?.Devices is not { } devices) return;
        var state = devices.GetPluginLoadStatus(deviceIndex).State;
        if (state == PluginLoadState.Loaded) return;
        if (state == PluginLoadState.Unloaded)
            throw new InvalidOperationException("the plug-in is unloaded while its track is off; activate the track first");
        throw new InvalidOperationException(state == PluginLoadState.Failed
            ? "the plug-in couldn't load, so it has no parameters to set (Try again on its card)"
            : "the plug-in is still loading; set its parameters once it has loaded");
    }

    /// <summary>Set one built-in audio effect parameter in a MixEdit gesture step.</summary>
    protected static void DevParam(TrackCollection tracks, Mixer mixer, int trackId, int deviceIndex, int paramIndex, float value)
    {
        if (tracks.FindById(trackId)?.Devices is not { } devices) return;
        MixEdit.Step(mixer, () => devices.SetAudioEffectParameter(deviceIndex, paramIndex, value),
            MixGestureTarget.DeviceParameter(trackId, deviceIndex, paramIndex));
    }

    /// <summary>Set one hosted plug-in or built-in instrument parameter in a MixEdit gesture step.</summary>
    protected static void PlugParam(TrackCollection tracks, Mixer mixer, int trackId, int deviceIndex, int paramIndex, float value)
    {
        RequireLoaded(tracks, trackId, deviceIndex);
        if (tracks.FindById(trackId)?.Devices is not { } devices) return;
        MixEdit.Step(mixer, () => devices.SetPluginParameter(deviceIndex, paramIndex, value),
            MixGestureTarget.PluginParameter(trackId, deviceIndex, paramIndex));
    }
}
