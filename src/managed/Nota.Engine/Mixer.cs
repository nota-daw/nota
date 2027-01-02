// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Master and cue controls and metering. Serialize edits on the control thread.
/// Meter reads use published data for UI polling.</summary>
public sealed class Mixer
{
    private readonly Engine _engine;

    internal Mixer(Engine engine) => _engine = engine;

    public float MasterVolume => NativeMethods.MasterVolume(_engine.Handle);
    public float MasterPan => NativeMethods.MasterPan(_engine.Handle);
    public float CueVolume => NativeMethods.CueVolume(_engine.Handle);
    public PanLaw PanLaw => (PanLaw)NativeMethods.PanLaw(_engine.Handle);

    public void SetMasterVolume(float gain) => EngineException.Check(
        WriteMasterVolume(gain), nameof(SetMasterVolume));

    /// <summary>Set pan from -1 to 1 after the master devices and before the master fader.
    /// Use a gesture targeting <see cref="MixGestureTarget.Pan"/> for an undoable drag.</summary>
    public void SetMasterPan(float pan) => EngineException.Check(
        WriteMasterPan(pan), nameof(SetMasterPan));

    /// <summary>Set the private Cue mix gain from 0 to 2. The Main mix is unaffected.</summary>
    public void SetCueVolume(float gain) => EngineException.Check(
        WriteCueVolume(gain), nameof(SetCueVolume));

    /// <summary>Change the project pan law. Pass false for <paramref name="checkpoint"/> when
    /// restoring a baseline without an undo step. An unchanged pan law adds no step.</summary>
    public void SetPanLaw(PanLaw law, bool checkpoint = true) => EngineException.Check(
        WritePanLaw(law, checkpoint), nameof(SetPanLaw));

    private EngineResult WriteMasterVolume(float gain) => NativeMethods.SetMasterVolume(_engine.Handle, gain);
    private EngineResult WriteMasterPan(float pan) => NativeMethods.SetMasterPan(_engine.Handle, pan);
    private EngineResult WriteCueVolume(float gain) => NativeMethods.SetCueVolume(_engine.Handle, gain);
    private EngineResult WritePanLaw(PanLaw law, bool checkpoint) =>
        NativeMethods.SetPanLaw(_engine.Handle, (int)law, checkpoint ? 1 : 0);

    public StereoMeter ReadMasterMeter()
    {
        EngineException.Check(NativeMethods.MasterMeter(_engine.Handle, out var value), nameof(ReadMasterMeter));
        return ToMeter(value);
    }

    public StereoMeter ReadCueMeter()
    {
        EngineException.Check(NativeMethods.CueMeter(_engine.Handle, out var value), nameof(ReadCueMeter));
        return ToMeter(value);
    }

    /// <summary>Read the published stereo meter for a track. Returns false when no reading is available.</summary>
    public bool TryReadTrackMeter(int trackId, out StereoMeter meter)
    {
        bool available = NativeMethods.TrackMeter(_engine.Handle, trackId, out var value) != 0;
        meter = ToMeter(value);
        return available;
    }

    /// <summary>Read as many meters as fit and return the total number available.</summary>
    public int ReadTrackMeters(Span<TrackMeter> destination)
    {
        NativeTrackMeter[]? rented = null;
        Span<NativeTrackMeter> meters = destination.Length <= 64
            ? stackalloc NativeTrackMeter[destination.Length]
            : (rented = ArrayPool<NativeTrackMeter>.Shared.Rent(destination.Length)).AsSpan(0, destination.Length);
        try
        {
            int total = ReadNativeTrackMeters(meters);
            for (int i = 0; i < Math.Min(total, meters.Length); i++)
                destination[i] = new TrackMeter(meters[i].TrackId, ToMeter(meters[i].Meter));
            return total;
        }
        finally
        {
            if (rented is not null) ArrayPool<NativeTrackMeter>.Shared.Return(rented);
        }
    }

    private unsafe int ReadNativeTrackMeters(Span<NativeTrackMeter> meters)
    {
        fixed (NativeTrackMeter* pointer = meters)
            return NativeMethods.ReadTrackMeters(_engine.Handle, pointer, meters.Length);
    }

    public int RunMasterAutomationSelfTest() => NativeMethods.MasterAutomationSelfTest(_engine.Handle);

    public void RequestRoutingKeyActivity() => NativeMethods.RequestRoutingKeyActivity(_engine.Handle);

    /// <summary>A version stamp that changes when the engine resets its project.</summary>
    public long ProjectGeneration => _engine.ProjectGeneration;

    /// <summary>Whether the engine is still live and owns this project generation.</summary>
    public bool IsCurrentProject(long generation) => !_engine.IsDisposed && ProjectGeneration == generation;

    /// <summary>Capture the target's value for undo, or return 0 if it cannot be edited.</summary>
    public int BeginMixGesture(MixGestureTarget target)
    {
        Span<MixGestureTarget> one = stackalloc MixGestureTarget[1];
        one[0] = target;
        return BeginMixGesture(one);
    }

    /// <summary>Capture the targets' current values for undo on the control thread.
    /// Returns 0 when there are no valid targets.</summary>
    public unsafe int BeginMixGesture(ReadOnlySpan<MixGestureTarget> targets)
    {
        if (targets.IsEmpty)
            return 0;
        EngineHandle handle = _engine.Handle;
        NativeMixTarget[]? rented = null;
        Span<NativeMixTarget> native = targets.Length <= 64
            ? stackalloc NativeMixTarget[targets.Length]
            : (rented = ArrayPool<NativeMixTarget>.Shared.Rent(targets.Length)).AsSpan(0, targets.Length);
        try
        {
            for (int i = 0; i < targets.Length; i++)
            {
                MixGestureTarget target = targets[i];
                native[i] = new NativeMixTarget
                {
                    Kind = (int)target.Kind,
                    TrackId = target.TrackId,
                    DeviceIndex = target.DeviceIndex,
                    ParamIndex = target.ParameterIndex,
                };
            }
            fixed (NativeMixTarget* pointer = native)
                return NativeMethods.MixGestureBegin(handle, pointer, native.Length);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeMixTarget>.Shared.Return(rented);
        }
    }

    /// <summary>End a gesture on the control thread. Changed values produce one undo step.
    /// An unchanged gesture produces no step. Discard old handles after a project reset.</summary>
    public void EndMixGesture(int gestureHandle)
    {
        EngineHandle handle = _engine.Handle;
        if (gestureHandle > 0)
            NativeMethods.MixGestureEnd(handle, gestureHandle);
    }

    /// <summary>Read published stereo measurements for non-group tracks in order, then the
    /// master. Writes as many rows as fit and returns the total row count, or zero when
    /// <paramref name="destination"/> is empty.</summary>
    public unsafe int ReadStereoMeasures(Span<StereoMeasureReading> destination)
    {
        if (destination.IsEmpty)
            return 0;
        EngineHandle handle = _engine.Handle;
        NativeStereoMeasure[]? rented = null;
        Span<NativeStereoMeasure> native = destination.Length <= 64
            ? stackalloc NativeStereoMeasure[destination.Length]
            : (rented = ArrayPool<NativeStereoMeasure>.Shared.Rent(destination.Length)).AsSpan(0, destination.Length);
        try
        {
            int count;
            fixed (NativeStereoMeasure* pointer = native)
                count = NativeMethods.StereoMeasures(handle, pointer, native.Length);
            int limit = Math.Clamp(count, 0, destination.Length);
            for (int i = 0; i < limit; i++)
            {
                NativeStereoMeasure row = native[i];
                destination[i] = new StereoMeasureReading(row.TrackId, row.LevelDb, row.Balance, row.Width, row.Correlation);
            }
            return count;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeStereoMeasure>.Shared.Return(rented);
        }
    }

    public bool RunMixUndoSelfTest() => NativeMethods.MixUndoSelfTest(_engine.Handle) != 0;

    public unsafe AutomationPoint[] GetMasterVolumeAutomation()
    {
        EngineHandle handle = _engine.Handle;
        return ClipCollection.ReadPoints((ptr, cap) => NativeMethods.MasterVolumeAutomationGet(handle, ptr, cap));
    }

    public unsafe bool HasMasterVolumeAutomation => NativeMethods.MasterVolumeAutomationGet(_engine.Handle, null, 0) > 0;

    /// <summary>Replace master volume automation points. Pass true for <paramref name="live"/> to
    /// update during a drag without creating an undo checkpoint.</summary>
    public unsafe void SetMasterVolumeAutomation(ReadOnlySpan<AutomationPoint> points, bool live = false)
    {
        EngineHandle handle = _engine.Handle;
        EngineResult result = ClipCollection.WithNativePoints(points, (ptr, count) => live
            ? NativeMethods.MasterVolumeAutomationSetLive(handle, ptr, count)
            : NativeMethods.MasterVolumeAutomationSet(handle, ptr, count));
        EngineException.Check(result, nameof(SetMasterVolumeAutomation));
    }

    private static StereoMeter ToMeter(NativeStereoMeter value) =>
        new(value.PeakLeft, value.PeakRight, value.RmsLeft, value.RmsRight);
}

public enum PanLaw { Balance = 0, Stereo = 1 }
public enum MixTargetKind
{
    TrackVolume = 0,
    TrackPan = 1,
    MasterVolume = 2,
    DeviceParameter = 3,
    MidiDeviceParameter = 4,
    PluginParameter = 5,
    PresetTag = 6,
    TrackSend = 8,
    /// <summary>A modulator's field: the device index is its id.</summary>
    ModulatorParameter = 11,
    PadParameter = 12,
    /// <summary>A cable's depth: the device index is its number.</summary>
    CableDepth = 13,
}
/// <summary>A Drum Rack pad's own controls, as a <see cref="MixGestureTarget.Pad"/> names them.</summary>
public enum PadControl { Gain = -2, Pan = -3, Tune = -4, Decay = -5 }
public readonly record struct MixGestureTarget(MixTargetKind Kind, int TrackId, int DeviceIndex = -1, int ParameterIndex = -1)
{
    public static MixGestureTarget Volume(int trackId) => new(MixTargetKind.TrackVolume, trackId);
    public static MixGestureTarget Pan(int trackId) => new(MixTargetKind.TrackPan, trackId);
    public static MixGestureTarget Send(int trackId, int bus) => new(MixTargetKind.TrackSend, trackId, bus);
    public static MixGestureTarget Master => new(MixTargetKind.MasterVolume, -1);
    public static MixGestureTarget DeviceParameter(int trackId, int deviceIndex, int parameterIndex) =>
        new(MixTargetKind.DeviceParameter, trackId, deviceIndex, parameterIndex);
    public static MixGestureTarget MidiDeviceParameter(int trackId, int index, int parameterIndex) =>
        new(MixTargetKind.MidiDeviceParameter, trackId, index, parameterIndex);
    public static MixGestureTarget PluginParameter(int trackId, int deviceIndex, int parameterIndex) =>
        new(MixTargetKind.PluginParameter, trackId, deviceIndex, parameterIndex);
    public static MixGestureTarget ModulatorParameter(int trackId, int modulatorId, int field) =>
        new(MixTargetKind.ModulatorParameter, trackId, modulatorId, field);
    public static MixGestureTarget CableDepth(int trackId, int number) => new(MixTargetKind.CableDepth, trackId, number, 0);
    /// <summary>A control of a Drum Rack's pad (specs/167), by its chain. The step stays with the pad if it moves.</summary>
    public static MixGestureTarget Pad(int trackId, int chainIndex, PadControl control) =>
        new(MixTargetKind.PadParameter, trackId, chainIndex, (int)control);
    /// <summary>A parameter of the instrument on a Drum Rack's pad.</summary>
    public static MixGestureTarget PadInstrumentParameter(int trackId, int chainIndex, int parameterIndex) =>
        new(MixTargetKind.PadParameter, trackId, chainIndex, parameterIndex);
    public static MixGestureTarget PresetTag(int trackId, int surface, int index) =>
        new(MixTargetKind.PresetTag, trackId, index, surface);
}
/// <summary>Level in dBFS, balance on the pan scale, stereo width, and correlation averaged
/// over about 300 milliseconds. Width is one minus correlation, clamped to 0 through 1.</summary>
public readonly record struct StereoMeasureReading(int TrackId, float LevelDb, float Balance, float Width, float Correlation);
public readonly record struct StereoMeter(float PeakLeft, float PeakRight, float RmsLeft, float RmsRight);
public readonly record struct TrackMeter(int TrackId, StereoMeter Meter);
