// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Master and cue controls and metering.</summary>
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

    public void SetMasterPan(float pan) => EngineException.Check(
        WriteMasterPan(pan), nameof(SetMasterPan));

    public void SetCueVolume(float gain) => EngineException.Check(
        WriteCueVolume(gain), nameof(SetCueVolume));

    public void SetPanLaw(PanLaw law, bool checkpoint = true) => EngineException.Check(
        WritePanLaw(law, checkpoint), nameof(SetPanLaw));

    internal EngineResult WriteMasterVolume(float gain) => NativeMethods.SetMasterVolume(_engine.Handle, gain);
    internal EngineResult WriteMasterPan(float pan) => NativeMethods.SetMasterPan(_engine.Handle, pan);
    internal EngineResult WriteCueVolume(float gain) => NativeMethods.SetCueVolume(_engine.Handle, gain);
    internal EngineResult WritePanLaw(PanLaw law, bool checkpoint) =>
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

    internal unsafe int ReadNativeTrackMeters(Span<NativeTrackMeter> meters)
    {
        fixed (NativeTrackMeter* pointer = meters)
            return NativeMethods.ReadTrackMeters(_engine.Handle, pointer, meters.Length);
    }

    internal int RunMasterAutomationSelfTest() => NativeMethods.MasterAutomationSelfTest(_engine.Handle);

    public void RequestRoutingKeyActivity() => NativeMethods.RequestRoutingKeyActivity(_engine.Handle);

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

    public void EndMixGesture(int gestureHandle)
    {
        EngineHandle handle = _engine.Handle;
        if (gestureHandle > 0)
            NativeMethods.MixGestureEnd(handle, gestureHandle);
    }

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

    internal bool RunMixUndoSelfTest() => NativeMethods.MixUndoSelfTest(_engine.Handle) != 0;

    public unsafe AutomationPoint[] GetMasterVolumeAutomation()
    {
        EngineHandle handle = _engine.Handle;
        return ClipCollection.ReadPoints((ptr, cap) => NativeMethods.MasterVolumeAutomationGet(handle, ptr, cap));
    }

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
}
public readonly record struct MixGestureTarget(MixTargetKind Kind, int TrackId, int DeviceIndex = -1, int ParameterIndex = -1);
public readonly record struct StereoMeasureReading(int TrackId, float LevelDb, float Balance, float Width, float Correlation);
public readonly record struct StereoMeter(float PeakLeft, float PeakRight, float RmsLeft, float RmsRight);
public readonly record struct TrackMeter(int TrackId, StereoMeter Meter);
