// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Editing;

namespace Nota.Mcp;

/// <summary>Undo and parameter helpers for tools still using the application engine port.</summary>
public abstract class EngineTools(IAudioEngine engine, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, engine.BeginUndoGroup, engine.EndUndoGroup)
{
    protected readonly IAudioEngine E = engine;

    /// <summary>Set a built-in audio effect's parameter as an undoable value change.</summary>
    protected void DevParam(int trackId, int deviceIndex, int paramIndex, float value)
        => MixEdit.Step(E, () => E.DeviceSetParam(trackId, deviceIndex, paramIndex, value), MixTarget.DeviceParam(trackId, deviceIndex, paramIndex));

    /// <summary>Set a MIDI effect's parameter as an undoable value change.</summary>
    protected void MidiParam(int trackId, int index, int paramIndex, float value)
        => MixEdit.Step(E, () => E.MidiEffectSetParam(trackId, index, paramIndex, value), MixTarget.MidiDeviceParam(trackId, index, paramIndex));

    /// <summary>Set a normalized plug-in / instrument parameter (deviceIndex -1 = the instrument)
    /// as an undoable value change. A hosted plug-in that hasn't loaded has no parameters yet and
    /// would drop the write (specs/113), so that is an error, not a silent success; tools that
    /// write a hosted plug-in's params call <see cref="SettlePluginLoadsAsync"/> first.</summary>
    protected void PlugParam(int trackId, int deviceIndex, int paramIndex, float value)
    {
        RequireLoaded(trackId, deviceIndex);
        MixEdit.Step(E, () => E.PluginParamSet(trackId, deviceIndex, paramIndex, value), MixTarget.PluginParam(trackId, deviceIndex, paramIndex));
    }

    /// <summary>Throws a readable error when a hosted plug-in (deviceIndex -1 = the instrument) is
    /// still loading or couldn't load: it has no parameters yet. Built-ins always pass. UI thread.</summary>
    protected void RequireLoaded(int trackId, int deviceIndex)
    {
        var state = E.DevicePluginLoadState(trackId, deviceIndex);
        if (state == PluginLoadState.Loaded) return;
        throw new InvalidOperationException(state == PluginLoadState.Failed
            ? "the plug-in couldn't load, so it has no parameters to set (Try again on its card)"
            : "the plug-in is still loading; set its parameters once it has loaded");
    }

    protected Task<int> SettlePluginLoadsAsync() => WaitForPluginLoadsAsync(() => E.WaitPluginLoads(0));

    /// <summary>Resolve a track id to its enumeration index (0..TrackCount-1), or -1. UI thread.</summary>
    protected int IndexOfTrack(int trackId)
    {
        int n = E.TrackCount;
        for (int i = 0; i < n; i++) if (E.TryGetTrackInfo(i, out var ti) && ti.Id == trackId) return i;
        return -1;
    }

    protected static string TypeName(int type) => type switch { 1 => "instrument", 2 => "return", 3 => "group", _ => "audio" };
}
