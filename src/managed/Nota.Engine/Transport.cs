// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Playback and musical time for an engine. Serialize mutations on the authoring
/// thread. Use the transport snapshot for related values drawn together on the UI.</summary>
public sealed partial class Transport
{
    private readonly Engine _engine;

    internal Transport(Engine engine) => _engine = engine;

    public double Bpm => NativeMethods.Bpm(_engine.Handle);
    /// <summary>Current playhead position in beats. This lock-free read is safe for UI polling.</summary>
    public double PositionBeats => NativeMethods.PositionBeats(_engine.Handle);
    public bool IsPlaying => NativeMethods.IsPlaying(_engine.Handle) != 0;
    /// <summary>Whether tempo follows the master track's Tempo lane: it has points and no hand
    /// move has taken it over. Calls to <see cref="SetBpm"/> then leave the tempo unchanged;
    /// <see cref="SetBpmByHand"/> takes it over.</summary>
    public bool IsTempoAutomated => NativeMethods.TempoAutomated(_engine.Handle) != 0;

    /// <summary>Beats remaining before the count-in finishes, or zero outside a count-in.</summary>
    public double CountInBeats => NativeMethods.CountInBeats(_engine.Handle);
    public bool LoopEnabled => NativeMethods.LoopEnabled(_engine.Handle) != 0;
    public double LoopStart => NativeMethods.LoopStart(_engine.Handle);
    public double LoopEnd => NativeMethods.LoopEnd(_engine.Handle);
    public LoopRecordingMode LoopRecordingMode => (LoopRecordingMode)NativeMethods.LoopRecordMode(_engine.Handle);

    /// <summary>Start playback immediately. Use this for offline rendering and export.</summary>
    public void Play() => EngineException.Check(NativeMethods.Play(_engine.Handle), nameof(Play));

    /// <summary>Start playback with the configured count-in when the transport is stopped.
    /// Use <see cref="Play"/> for immediate playback, including the transport bar's Play command.</summary>
    public void PlayWithCountIn() => EngineException.Check(NativeMethods.TransportPlayCountIn(_engine.Handle), nameof(PlayWithCountIn));
    public void Stop() => EngineException.Check(NativeMethods.StopTransport(_engine.Handle), nameof(Stop));
    public void Seek(double beat) => EngineException.Check(NativeMethods.Seek(_engine.Handle, beat), nameof(Seek));
    /// <summary>Set the baseline tempo. Succeeds without changing the tempo while the master
    /// Tempo lane has points.</summary>
    public void SetBpm(double bpm)
    {
        if (IsTempoAutomated) return;
        EngineException.Check(NativeMethods.SetBpm(_engine.Handle, bpm), nameof(SetBpm));
    }

    private bool _tempoMoving;

    /// <summary>Begin a hand move of the tempo, until <see cref="EndTempoMove"/>. With automation
    /// recording on during playback the move is written to the master Tempo lane. Otherwise it
    /// takes the tempo over from that lane until automation is re-enabled.</summary>
    public void BeginTempoMove()
    {
        if (_tempoMoving) return;
        _tempoMoving = true;
        _engine.Automation.BeginWrite(_engine.MasterTrack, AutomationTarget.Tempo, -1, -1, "");
    }

    public void EndTempoMove()
    {
        if (!_tempoMoving) return;
        _tempoMoving = false;
        _engine.Automation.EndWrite(_engine.MasterTrack, AutomationTarget.Tempo, -1, -1, "");
    }

    /// <summary>Set the tempo as the user does: a hand move of its own, or part of the open one.</summary>
    public void SetBpmByHand(double bpm)
    {
        if (_tempoMoving) { SetBpm(bpm); return; }
        BeginTempoMove();
        try { SetBpm(bpm); }
        finally { EndTempoMove(); }
    }

    /// <summary>Give a taken-over tempo back to the master Tempo lane.</summary>
    public void ReenableTempoAutomation()
    {
        var lanes = _engine.MasterTrack.Automation;
        for (int i = 0; i < lanes.Count; i++)
            if (lanes.TryGetInfo(i, out var info) && info.Target == AutomationTarget.Tempo) lanes.Reenable(i);
    }

    /// <summary>Set the count-in in bars for <see cref="PlayWithCountIn"/> or recording
    /// started from stop. Zero turns it off.</summary>
    public void SetCountIn(int bars) => EngineException.Check(NativeMethods.SetCountIn(_engine.Handle, bars), nameof(SetCountIn));

    public void SetLoop(bool enabled, double startBeat, double endBeat) => EngineException.Check(
        NativeMethods.SetLoop(_engine.Handle, enabled ? 1 : 0, startBeat, endBeat), nameof(SetLoop));

    /// <summary>Set the Arrangement MIDI loop recording mode from the next pass. Overdub adds
    /// notes each pass. In Replace, its first new note removes notes recorded on earlier passes
    /// of the same take.</summary>
    public void SetLoopRecordingMode(LoopRecordingMode mode) => EngineException.Check(
        NativeMethods.SetLoopRecordMode(_engine.Handle, (int)mode), nameof(SetLoopRecordingMode));

    public double BeatToSeconds(double beat) => NativeMethods.TempoBeatToSeconds(_engine.Handle, beat);
    public double SecondsToBeat(double seconds) => NativeMethods.TempoSecondsToBeat(_engine.Handle, seconds);
    public double TempoAt(double beat) => NativeMethods.TempoBpmAt(_engine.Handle, beat);

    public int RunTempoLaneSelfTest() => NativeMethods.TempoLaneSelfTest(_engine.Handle);

    /// <summary>Read the last coherent rendered block for display interpolation. Returns
    /// false when the engine has no snapshot ready.</summary>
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
