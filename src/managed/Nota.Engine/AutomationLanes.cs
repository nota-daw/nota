// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Automation lanes at their current positions on a track.</summary>
public sealed class AutomationLanes
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal AutomationLanes(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public int Count => NativeMethods.AutomationLaneCount(Handle, _track.Id);

    /// <summary>Add a lane and return its current index, or -1 if the target is invalid.</summary>
    public int Add(AutomationTarget target, int deviceIndex = -1, int parameterIndex = -1) =>
        NativeMethods.AddAutomationLane(Handle, _track.Id, (int)target, deviceIndex, parameterIndex);

    public int AddPluginLane(int deviceIndex, string parameterId) =>
        NativeMethods.AddPluginAutomationLane(Handle, _track.Id, deviceIndex, parameterId ?? "");

    public int AddNested(AutomationTarget target, int deviceIndex, int chain, int slot, int parameterIndex, string? parameterId = null) =>
        NativeMethods.AddNestedAutomationLane(Handle, _track.Id, (int)target, deviceIndex, chain, slot, parameterIndex, parameterId);

    /// <summary>Restore a saved send lane, bound to its return track. It does not move the send level.
    /// Returns its current index, or -1 when <paramref name="returnTrackId"/> is not a return.</summary>
    public int AddSend(int returnTrackId) => NativeMethods.AddSendAutomationLane(Handle, _track.Id, returnTrackId);

    /// <summary><see cref="AddSend"/> for a saved lane that did not play: it starts overridden and connects
    /// nothing, so it is not refused for a feedback loop. <see cref="Reenable"/> is, while there is one.</summary>
    public int AddSilentSend(int returnTrackId) => NativeMethods.AddSilentSendAutomationLane(Handle, _track.Id, returnTrackId);

    /// <summary>The lane's id: it names this lane for the life of the project, wherever the lane
    /// moves in the list, and is never given to another. 0 when there is no such lane.</summary>
    public int GetId(int index) => NativeMethods.AutomationLaneId(Handle, _track.Id, index);

    /// <summary>The current index of the lane with this id, or -1 when this track has none.</summary>
    public int IndexOf(int laneId) => NativeMethods.AutomationLaneIndexOf(Handle, _track.Id, laneId);

    /// <summary>Give a loaded lane its saved id. False when another lane already has it.</summary>
    public bool RestoreId(int index, int laneId) =>
        NativeMethods.SetAutomationLaneId(Handle, _track.Id, index, laneId) == EngineResult.Ok;

    /// <summary>The return track a send lane is bound to, or -1 for any other lane.</summary>
    public int GetReturnId(int index) => NativeMethods.AutomationLaneReturn(Handle, _track.Id, index);

    public bool Remove(int index) => NativeMethods.RemoveAutomationLane(Handle, _track.Id, index) == EngineResult.Ok;

    /// <summary>Whether a hand move has taken this lane over (Record off) until re-enabled.</summary>
    public bool IsOverridden(int index)
    {
        foreach (var (track, lane) in _engine.Automation.Overrides)
            if (track == _track.Id && lane == index) return true;
        return false;
    }

    /// <summary>Hand this one lane back to playback; other overrides stay. False if it wasn't
    /// overridden, or is a send that would feed back into itself: it stays overridden.</summary>
    public bool Reenable(int index) => NativeMethods.ReenableAutomationLane(Handle, _track.Id, index) != 0;

    public bool TryGetInfo(int index, out AutomationLaneInfo info)
    {
        bool available = NativeMethods.AutomationLaneInfo(Handle, _track.Id, index,
            out int target, out int device, out int parameter, out int count) == EngineResult.Ok;
        info = new AutomationLaneInfo((AutomationTarget)target, device, parameter, count);
        return available;
    }

    public bool TryGetPath(int index, out int chain, out int slot) =>
        NativeMethods.AutomationLanePath(Handle, _track.Id, index, out chain, out slot) == EngineResult.Ok;

    public string GetParameterId(int index) =>
        NativeText.PtrToUtf8(NativeMethods.AutomationLaneParamId(Handle, _track.Id, index)) ?? "";

    public unsafe AutomationPoint[] GetPoints(int index)
    {
        EngineHandle handle = Handle;
        return ClipCollection.ReadPoints((ptr, cap) => NativeMethods.AutomationGetPoints(handle, _track.Id, index, ptr, cap));
    }

    /// <summary>Copy as many points as fit and return the number written.</summary>
    public unsafe int ReadPoints(int index, Span<AutomationPoint> destination)
    {
        var handle = Handle;
        Span<NativeAutomationPoint> native = destination.Length <= 128
            ? stackalloc NativeAutomationPoint[destination.Length] : new NativeAutomationPoint[destination.Length];
        int written;
        fixed (NativeAutomationPoint* pointer = native)
            written = Math.Clamp(NativeMethods.AutomationGetPoints(handle, _track.Id, index, pointer, native.Length), 0, native.Length);
        for (int i = 0; i < written; i++) destination[i] = new AutomationPoint(native[i].Beat, native[i].Value, native[i].Curve);
        return written;
    }

    /// <summary>Replace all points. Live updates preserve the current undo checkpoint.</summary>
    public unsafe void SetPoints(int index, ReadOnlySpan<AutomationPoint> points, bool live = false)
    {
        var handle = Handle;
        var result = ClipCollection.WithNativePoints(points, (pointer, count) => live
            ? NativeMethods.AutomationSetPointsLive(handle, _track.Id, index, pointer, count)
            : NativeMethods.AutomationSetPoints(handle, _track.Id, index, pointer, count));
        EngineException.Check(result, nameof(SetPoints));
    }
    public void BeginWrite(AutomationTarget target, int deviceIndex, int parameterIndex, string parameterId, bool latch = false) =>
        _engine.Automation.BeginWrite(_track, target, deviceIndex, parameterIndex, parameterId, latch);

    public void EndWrite(AutomationTarget target, int deviceIndex, int parameterIndex, string parameterId) =>
        _engine.Automation.EndWrite(_track, target, deviceIndex, parameterIndex, parameterId);
}

/// <summary>Engine-wide automation write/override controls.</summary>
public sealed class AutomationController
{
    private readonly Engine _engine;

    internal AutomationController(Engine engine) => _engine = engine;

    public bool IsRecording
    {
        get => NativeMethods.AutomationRecord(_engine.Handle) != 0;
        set => NativeMethods.SetAutomationRecord(_engine.Handle, value ? 1 : 0);
    }

    public bool IsOverridden => NativeMethods.AutomationOverridden(_engine.Handle) != 0;

    /// <summary>The lanes a hand move has taken over, as (track id, lane index), at this moment.</summary>
    public IReadOnlyList<(int TrackId, int LaneIndex)> Overrides
    {
        get
        {
            int n = NativeMethods.AutomationOverrideCount(_engine.Handle);
            if (n <= 0) return Array.Empty<(int, int)>();
            var list = new List<(int, int)>(n);
            for (int i = 0; i < n; i++)
                if (NativeMethods.AutomationOverrideAt(_engine.Handle, i, out int t, out int l) != 0) list.Add((t, l));
            return list;
        }
    }

    /// <summary>Raised synchronously on the calling thread after a write begins.</summary>
    public event Action<Track, AutomationTarget, int, int, string>? WriteStarted;

    /// <summary>Begin an automation write gesture on the control thread. Pass true for
    /// <paramref name="latch"/> on hardware or MIDI controls so writing continues after release
    /// until transport stops.</summary>
    public void BeginWrite(Track track, AutomationTarget target, int deviceIndex, int parameterIndex, string parameterId, bool latch = false)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        string id = parameterId ?? "";
        NativeMethods.BeginAutomationWrite(_engine.Handle, track.Id, (int)target, deviceIndex, parameterIndex, id, latch ? 1 : 0);
        WriteStarted?.Invoke(track, target, deviceIndex, parameterIndex, id);
    }

    public void EndWrite(Track track, AutomationTarget target, int deviceIndex, int parameterIndex, string parameterId)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        NativeMethods.EndAutomationWrite(_engine.Handle, track.Id, (int)target, deviceIndex, parameterIndex, parameterId ?? "");
    }

    /// <summary>Return all overridden lanes back to automation playback.</summary>
    public void ReenableAll() => NativeMethods.ReenableAutomation(_engine.Handle);

    public bool RunAutomationSelfTest() => NativeMethods.AutomationSelfTest(_engine.Handle) != 0;
    public bool RunAutomationCurveSelfTest() => NativeMethods.AutomationCurveSelfTest(_engine.Handle) != 0;
    public bool RunPluginAutomationSelfTest() => NativeMethods.PluginAutomationSelfTest(_engine.Handle) != 0;
    public bool RunRackSelfTest() => NativeMethods.RackSelfTest(_engine.Handle) != 0;
    public bool RunAutomationWriteSelfTest() => NativeMethods.AutomationWriteSelfTest(_engine.Handle) != 0;
    public bool RunAutomationDeviceRemapSelfTest() => NativeMethods.AutomationDeviceRemapSelfTest(_engine.Handle) != 0;
}

public enum AutomationTarget
{
    Volume = 0,
    Pan = 1,
    DeviceParameter = 2,
    PluginParameter = 3,
    MidiEffectParameter = 4,
    Send = 5,
    Tempo = 6,
    MidiController = 7,
    /// <summary>A field of a CV node (specs/164): the device index is the node's id, the parameter index one of <see cref="ModulatorFields"/>.</summary>
    ModulatorParameter = 8,
}

public readonly record struct AutomationLaneInfo(AutomationTarget Target, int DeviceIndex, int ParameterIndex, int PointCount);
public readonly record struct AutomationPoint(double Beat, float Value, float Curve = 0);
