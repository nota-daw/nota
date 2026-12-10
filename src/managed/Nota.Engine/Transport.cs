// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Playback and musical time for an engine. Mutations use the authoring thread.</summary>
public sealed partial class Transport
{
    private readonly Engine _engine;

    internal Transport(Engine engine) => _engine = engine;

    public double Bpm => NativeMethods.Bpm(_engine.Handle);
    public double PositionBeats => NativeMethods.PositionBeats(_engine.Handle);
    public bool IsPlaying => NativeMethods.IsPlaying(_engine.Handle) != 0;
    public bool IsTempoAutomated => NativeMethods.TempoAutomated(_engine.Handle) != 0;
    public double CountInBeats => NativeMethods.CountInBeats(_engine.Handle);
    public bool LoopEnabled => NativeMethods.LoopEnabled(_engine.Handle) != 0;
    public double LoopStart => NativeMethods.LoopStart(_engine.Handle);
    public double LoopEnd => NativeMethods.LoopEnd(_engine.Handle);
    public LoopRecordingMode LoopRecordingMode => (LoopRecordingMode)NativeMethods.LoopRecordMode(_engine.Handle);

    public void Play() => EngineException.Check(NativeMethods.Play(_engine.Handle), nameof(Play));
    public void PlayWithCountIn() => EngineException.Check(NativeMethods.TransportPlayCountIn(_engine.Handle), nameof(PlayWithCountIn));
    public void Stop() => EngineException.Check(NativeMethods.StopTransport(_engine.Handle), nameof(Stop));
    public void Seek(double beat) => EngineException.Check(NativeMethods.Seek(_engine.Handle, beat), nameof(Seek));
    public void SetBpm(double bpm) => EngineException.Check(NativeMethods.SetBpm(_engine.Handle, bpm), nameof(SetBpm));
    public void SetCountIn(int bars) => EngineException.Check(NativeMethods.SetCountIn(_engine.Handle, bars), nameof(SetCountIn));

    public void SetLoop(bool enabled, double startBeat, double endBeat) => EngineException.Check(
        NativeMethods.SetLoop(_engine.Handle, enabled ? 1 : 0, startBeat, endBeat), nameof(SetLoop));

    public void SetLoopRecordingMode(LoopRecordingMode mode) => EngineException.Check(
        NativeMethods.SetLoopRecordMode(_engine.Handle, (int)mode), nameof(SetLoopRecordingMode));

    public double BeatToSeconds(double beat) => NativeMethods.TempoBeatToSeconds(_engine.Handle, beat);
    public double SecondsToBeat(double seconds) => NativeMethods.TempoSecondsToBeat(_engine.Handle, seconds);
    public double TempoAt(double beat) => NativeMethods.TempoBpmAt(_engine.Handle, beat);

    internal int RunTempoLaneSelfTest() => NativeMethods.TempoLaneSelfTest(_engine.Handle);

    /// <summary>Read the last coherent rendered block for display interpolation.</summary>
    public bool TryGetSnapshot(out TransportSnapshot snapshot)
    {
        if (NativeMethods.GetTransportSnapshot(_engine.Handle, out var value) == 0)
        {
            snapshot = default;
            return false;
        }

        snapshot = new TransportSnapshot(value.StartBeat, value.PositionBeats, value.Bpm, value.LoopStart,
            value.LoopEnd, value.DurationSeconds, value.ElapsedSeconds, value.Playing != 0, value.Looping != 0);
        return true;
    }
}

public enum LoopRecordingMode { Overdub = 0, Replace = 1 }

/// <summary>A coherent block snapshot for display. Musical positions are measured in beats.</summary>
public readonly record struct TransportSnapshot(double StartBeat, double PositionBeats, double Bpm, double LoopStart,
    double LoopEnd, double DurationSeconds, double ElapsedSeconds, bool IsPlaying, bool IsLooping);
