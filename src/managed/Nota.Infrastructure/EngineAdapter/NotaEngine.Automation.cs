// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EngineAutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    /// <summary>Device-free self-test (M9): automation interpolation + block-rate apply.</summary>
    public bool AutomationSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunAutomationSelfTest(); }

    /// <summary>Device-free self-test (M9-D): per-segment curvature shaping.</summary>
    public bool AutomationCurveSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunAutomationCurveSelfTest(); }

    /// <summary>Device-free self-test (M9-B): plugin-param automation lane storage + dispatch.</summary>
    public bool PluginAutomationSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunPluginAutomationSelfTest(); }

    /// <summary>Device-free self-test (Instrument Rack): chains sum, mute silences, a macro
    /// mapping drives a child param, and the serialized blob round-trips.</summary>
    public bool RackSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunRackSelfTest(); }

    /// <summary>Device-free self-test (M9-C): automation write path (touch, latch, override).</summary>
    public bool AutomationWriteSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunAutomationWriteSelfTest(); }

    public bool AutomationDeviceRemapSelfTest()
    { ThrowIfDisposed(); return _engine.Automation.RunAutomationDeviceRemapSelfTest(); }

    // --- automation write / record (M9-C). deviceIndex < 0 = instrument. ---
    /// <summary>While on, a control gesture records into that parameter's lane. The
    /// transport record button drives this — <see cref="SetRecording"/> sets it too.</summary>
    public void SetAutomationRecord(bool on)
    { ThrowIfDisposed(); _engine.Automation.IsRecording = on; }
    public bool AutomationRecording
    { get { ThrowIfDisposed(); return _engine.Automation.IsRecording; } }
    /// <summary>Fires on every control gesture-begin so the arrangement can follow a touched knob.</summary>
    public event System.Action<int, AutomationTarget, int, int, string>? AutomationTouched;
    /// <summary><paramref name="latch"/> marks a hardware/MIDI control: it keeps writing
    /// past the release until the transport stops. Mouse gestures pass false.</summary>
    public void BeginAutomationWrite(int trackId, AutomationTarget target, int deviceIndex, int paramIndex, string paramId, bool latch = false)
    {
        ThrowIfDisposed();
        AutomationTouched?.Invoke(trackId, target, deviceIndex, paramIndex, paramId ?? "");
        if (TryTrack(trackId) is { } track)
            _engine.Automation.BeginWrite(track, (EngineAutomationTarget)target, deviceIndex, paramIndex, paramId ?? "", latch);
    }
    public void EndAutomationWrite(int trackId, AutomationTarget target, int deviceIndex, int paramIndex, string paramId)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track)
            _engine.Automation.EndWrite(track, (EngineAutomationTarget)target, deviceIndex, paramIndex, paramId ?? "");
    }
    /// <summary>Hand every lane the user took over by hand back to playback.</summary>
    public void ReenableAutomation()
    { ThrowIfDisposed(); _engine.Automation.ReenableAll(); }
    /// <summary>True while at least one lane is overridden by a hand-moved control.</summary>
    public bool AutomationOverridden
    { get { ThrowIfDisposed(); return _engine.Automation.IsOverridden; } }

    public int AddAutomationLane(int trackId, AutomationTarget target, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Automation.Add((EngineAutomationTarget)target, deviceIndex, paramIndex) : -1; }

    public int AutomationLaneCount(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Automation.Count : 0; }

    public AutomationLaneInfo AutomationLaneInfo(int trackId, int laneIndex)
    {
        ThrowIfDisposed();
        if (!RequireTrack(trackId).Automation.TryGetInfo(laneIndex, out var info))
            throw new NotaEngineException("InvalidArg");
        return new AutomationLaneInfo((AutomationTarget)info.Target, info.DeviceIndex, info.ParameterIndex, info.PointCount);
    }

    public AutomationPoint[] GetAutomationPoints(int trackId, int laneIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? FromEnginePoints(track.Automation.GetPoints(laneIndex)) : Array.Empty<AutomationPoint>();
    }

    public void SetAutomationPoints(int trackId, int laneIndex, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Automation.SetPoints(laneIndex, mapped, live: false)); }

    public void SetAutomationPointsLive(int trackId, int laneIndex, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Automation.SetPoints(laneIndex, mapped, live: true)); }

    public ulong BeginTempoMapping(double beat)
    { ThrowIfDisposed(); return _engine.Transport.BeginTempoMapping(beat); }

    public bool TryPreviewTempoMapping(ulong handle, double destinationSeconds, out TempoMappingPreview preview)
    {
        ThrowIfDisposed();
        if (_engine.Transport.TryPreviewTempoMapping(handle, destinationSeconds, out var value))
        {
            preview = new TempoMappingPreview(value.Seconds, value.MinimumSeconds, value.MaximumSeconds,
                value.BpmBefore, value.BpmAfter);
            return true;
        }
        preview = default;
        return false;
    }

    public bool FinishTempoMapping(ulong handle, bool commit)
    { ThrowIfDisposed(); return _engine.Transport.FinishTempoMapping(handle, commit); }

    public double ConvertTempoMapping(ulong handle, double value, bool toBeat)
    { ThrowIfDisposed(); return _engine.Transport.ConvertTempoMapping(handle, value, toBeat); }

    public AutomationPoint[] GetTempoMappingPoints(ulong handle)
    { ThrowIfDisposed(); return FromEnginePoints(_engine.Transport.GetTempoMappingPoints(handle)); }

    public void RemoveAutomationLane(int trackId, int laneIndex)
    {
        ThrowIfDisposed();
        if (!RequireTrack(trackId).Automation.Remove(laneIndex))
            throw new NotaEngineException("InvalidArg");
    }

    public AutomationPoint[] GetMasterVolumeAutomation()
    { ThrowIfDisposed(); return FromEnginePoints(_engine.Mixer.GetMasterVolumeAutomation()); }

    public void SetMasterVolumeAutomation(AutomationPoint[] points)
    { WithEnginePoints(points, mapped => _engine.Mixer.SetMasterVolumeAutomation(mapped, live: false)); }

    public void SetMasterVolumeAutomationLive(AutomationPoint[] points)
    { WithEnginePoints(points, mapped => _engine.Mixer.SetMasterVolumeAutomation(mapped, live: true)); }
}
