// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using Nota.Application;
using EngineMidiNote = Nota.Engine.MidiNote;
using EngineSceneProps = Nota.Engine.SceneProperties;
using EngineSessionClipProps = Nota.Engine.SessionClipProperties;
using EngineSlotLandingRule = Nota.Engine.SlotLandingRuleInfo;
using EngineSlotTakeLength = Nota.Engine.SlotTakeLengthInfo;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Session view (M5) -------------------------------------------------

    public int SceneCount { get { ThrowIfDisposed(); return _engine.Session.SceneCount; } }

    /// <summary>Creates an empty MIDI clip in a session slot (instrument track).</summary>
    public void AddSessionMidiClip(int trackId, int scene, double lengthBeats = 4.0) =>
        InvokeEngine(() => _engine.Session.AddMidiClip(RequireTrack(trackId), scene, lengthBeats));

    /// <summary>Slot state: 0 empty, 1 filled, 2 queued, 3 playing, 4 recording, 5 record pending (specs/078).</summary>
    public int SessionSlotState(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? (int)_engine.Session.GetSlotState(track, scene) : 0; }

    /// <summary>Loop length of a session slot in beats (0 if empty).</summary>
    public double SessionSlotLength(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetSlotLength(track, scene) : 0; }

    /// <summary>Changes a session slot's loop length in beats (M5-5).</summary>
    public void SetSessionSlotLength(int trackId, int scene, double lengthBeats) =>
        InvokeEngine(() => _engine.Session.SetSlotLength(RequireTrack(trackId), scene, lengthBeats));

    /// <summary>Audio-slot playback gain (linear; 1.0 when not an audio take).</summary>
    public float SessionSlotGain(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetSlotGain(track, scene) : 1f; }

    public void SetSessionSlotGain(int trackId, int scene, float gain)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) _engine.Session.SetSlotGain(track, scene, gain); }

    /// <summary>Sets the Session launch-quantize grid in beats (0 = immediate).</summary>
    public void SetLaunchQuant(double beats) => InvokeEngine(() => _engine.Session.SetLaunchQuantization(beats));

    /// <summary>Launches a session slot (quantized). Empty slot = stop the track.</summary>
    public void LaunchSlot(int trackId, int scene) =>
        InvokeEngine(() => _engine.Session.LaunchSlot(RequireTrack(trackId), scene));

    /// <summary>Stops the playing session slot on a track (quantized).</summary>
    public void StopSlot(int trackId) =>
        InvokeEngine(() => _engine.Session.StopSlot(RequireTrack(trackId)));

    /// <summary>Launches an entire scene (row): every track's slot fires; empty slots stop that track.</summary>
    public void LaunchScene(int scene) => InvokeEngine(() => _engine.Session.LaunchScene(scene));

    /// <summary>Stops all tracks whose playing or queued slot is in the given scene.</summary>
    public void StopScene(int scene) => InvokeEngine(() => _engine.Session.StopScene(scene));

    /// <summary>Withdraws a slot's queued launch before its boundary (#480).</summary>
    public bool CancelSlotLaunch(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Session.CancelSlotLaunch(track, scene); }

    /// <summary>Withdraws a queued scene launch — its clips, the stops it queued, its follow and tempo (#480).</summary>
    public bool CancelSceneLaunch(int scene)
    { ThrowIfDisposed(); return _engine.Session.CancelSceneLaunch(scene); }

    public bool SessionSlotLaunchQueued(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Session.IsSlotLaunchQueued(track, scene); }

    public bool SessionSceneQueued(int scene)
    { ThrowIfDisposed(); return _engine.Session.IsSceneQueued(scene); }

    /// <summary>Stops all session slots on all tracks (quantized).</summary>
    public void StopAllSession() => InvokeEngine(_engine.Session.StopAll);

    /// <summary>Stops every session clip and re-activates the Arrangement timeline (M5).</summary>
    public void BackToArrangement() => InvokeEngine(_engine.Session.ReturnToArrangement);

    /// <summary>True when the Arrangement is playing; false in a session-only jam.</summary>
    public bool ArrangementActive
    { get { ThrowIfDisposed(); return _engine.Session.IsArrangementActive; } }

    /// <summary>Empties a session slot (stops it first if it's playing). False if already empty.</summary>
    public bool ClearSessionSlot(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && InvokeClearSlot(track, scene); }

    private bool InvokeClearSlot(Nota.Engine.Track track, int scene)
    {
        try { _engine.Session.ClearSlot(track, scene); return true; }
        catch (Nota.Engine.EngineException) { return false; }
    }

    /// <summary>Appends a scene row; returns its index.</summary>
    public int AddScene()
    { ThrowIfDisposed(); return _engine.Session.AddScene(); }

    /// <summary>Removes a scene row (always keeps at least one). False if it couldn't.</summary>
    public bool RemoveScene(int scene)
    { ThrowIfDisposed(); return _engine.Session.RemoveScene(scene); }

    /// <summary>Launches a slot looping and overdub-records live MIDI into it (M5-4).</summary>
    public void RecordSessionSlot(int trackId, int scene) =>
        InvokeEngine(() => _engine.Recorder.RecordSlot(RequireTrack(trackId), scene));

    /// <summary>Stops session-slot recording; the slot keeps playing.</summary>
    public void StopSessionRecord() => InvokeEngine(_engine.Recorder.StopSessionRecording);

    /// <summary>Stops one recording slot; the other slots of the take keep recording (specs/086).</summary>
    public void StopSessionRecordSlot(int trackId) =>
        InvokeEngine(() => _engine.Session.StopRecordingSlot(RequireTrack(trackId)));

    /// <summary>Copies a session slot into a new arrangement clip at startBeat; returns its index or -1 (M5-6).</summary>
    public int SessionSlotToArrangement(int trackId, int scene, double startBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.SlotToArrangement(track, scene, startBeat) : -1; }

    /// <summary>Copies an arrangement MIDI clip into a session slot (M5-6).</summary>
    public void ArrangementClipToSession(int trackId, int clipIndex, int scene) =>
        InvokeEngine(() => _engine.Session.CopyFromArrangement(RequireTrack(trackId), clipIndex, scene));

    /// <summary>Copies an arrangement audio clip into a session slot (loops the whole sample).</summary>
    public bool ArrangementAudioClipToSession(int trackId, int clipIndex, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Session.CopyAudioFromArrangement(track, clipIndex, scene); }

    /// <summary>Audio-input recording self-test (M4-3): synthetic capture → clip, no device.</summary>
    public bool AudioRecordSelfTest()
    { ThrowIfDisposed(); return _engine.Session.RunAudioRecordSelfTest(); }

    /// <summary>Device-free self-test of session audio-slot capture + looped playback (M5-4).</summary>
    public bool SessionAudioRecordSelfTest()
    { ThrowIfDisposed(); return _engine.Session.RunSessionAudioRecordSelfTest(); }

    public void SetSessionNotes(int trackId, int scene, NotaNote[] notes)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(notes);
        EngineMidiNote[]? rented = null;
        Span<EngineMidiNote> mapped = notes.Length <= 64
            ? stackalloc EngineMidiNote[notes.Length]
            : (rented = ArrayPool<EngineMidiNote>.Shared.Rent(notes.Length)).AsSpan(0, notes.Length);
        try
        {
            for (int i = 0; i < notes.Length; i++)
            {
                NotaNote note = notes[i];
                mapped[i] = new EngineMidiNote(note.Pitch, note.StartBeat, note.LengthBeats, note.Velocity,
                    note.ExprId, note.ArticulationId, note.Muted != 0);
            }
            _engine.Session.SetNotes(RequireTrack(trackId), scene, mapped);
        }
        catch (Nota.Engine.EngineException error) { throw ToApplicationError(error); }
        finally
        {
            if (rented is not null) ArrayPool<EngineMidiNote>.Shared.Return(rented);
        }
    }

    public NotaNote[] GetSessionNotes(int trackId, int scene)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return Array.Empty<NotaNote>();
        EngineMidiNote[] notes = _engine.Session.GetNotes(track, scene);
        if (notes.Length == 0) return Array.Empty<NotaNote>();
        var result = new NotaNote[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            EngineMidiNote note = notes[i];
            result[i] = new NotaNote(note.Pitch, note.StartBeat, note.LengthBeats, note.Velocity)
            {
                ExprId = note.ExpressionId,
                ArticulationId = note.ArticulationId,
                Muted = note.IsMuted ? 1 : 0,
            };
        }
        return result;
    }

    /// <summary>Captured session audio take. False if the slot holds no audio.</summary>
    public bool TryGetSessionAudioSlot(int trackId, int scene, out NotaSessionAudioSlot info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && _engine.Session.TryGetAudioSlot(track, scene, out var engineInfo))
        {
            info = new NotaSessionAudioSlot
            {
                SampleId = engineInfo.SampleId,
                LengthBeats = engineInfo.LengthBeats,
                SourceOffsetFrames = engineInfo.SourceOffsetFrames,
                LengthFrames = engineInfo.LengthFrames,
                Gain = engineInfo.Gain,
            };
            return true;
        }
        info = default;
        return false;
    }

    /// <summary>Loads a file into a session audio slot (looped over lengthBeats). False on failure.</summary>
    public bool AddSessionAudioClip(int trackId, int scene, string path, double lengthBeats, double sourceOffsetFrames, long lengthFrames, float gain)
    {
        ThrowIfDisposed();
        bool ok = TryTrack(trackId) is { } track
            && _engine.Session.AddAudioClip(track, scene, path, lengthBeats, sourceOffsetFrames, lengthFrames, gain);
        if (ok) RememberSlotSource(trackId, scene, path);
        return ok;
    }

    /// <summary>Drops a whole audio file into a session slot, auto-computing loop length (M7-5).</summary>
    public bool AddSessionAudioFile(int trackId, int scene, string path)
    {
        ThrowIfDisposed();
        bool ok = TryTrack(trackId) is { } track && _engine.Session.AddAudioFile(track, scene, path) != 0;
        if (ok) RememberSlotSource(trackId, scene, path);
        return ok;
    }

    private void RememberSlotSource(int trackId, int scene, string path)
    {
        if (TryGetSessionAudioSlot(trackId, scene, out var info)) RememberSampleSource(info.SampleId, path);
    }

    // --- Session P0 -------------------------------------------------------------

    public bool TryGetSessionClipProps(int trackId, int scene, out NotaSessionClipProps props)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && _engine.Session.TryGetClipProps(track, scene, out var p))
        {
            props = new NotaSessionClipProps
            {
                Color = p.Color,
                LaunchMode = p.LaunchMode,
                QuantBeats = p.QuantBeats,
                Legato = p.Legato ? 1 : 0,
                Loop = p.Loop ? 1 : 0,
                VelocityAmount = p.VelocityAmount,
                FollowA = p.FollowA,
                FollowB = p.FollowB,
                ChanceA = p.ChanceA,
                ChanceB = p.ChanceB,
                FollowBeats = p.FollowBeats,
                JumpScene = p.JumpScene,
                FollowBypass = p.FollowBypass ? 1 : 0,
            };
            return true;
        }
        props = default;
        return false;
    }

    public bool SetSessionClipProps(int trackId, int scene, NotaSessionClipProps props)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return false;
        return _engine.Session.SetClipProps(track, scene, new EngineSessionClipProps(
            props.Color, props.LaunchMode, props.QuantBeats, props.Legato != 0, props.Loop != 0,
            props.VelocityAmount, props.FollowA, props.FollowB, props.ChanceA, props.ChanceB,
            props.FollowBeats, props.JumpScene, props.FollowBypass != 0));
    }

    public string GetSessionClipName(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetClipName(track, scene) : ""; }

    public void SetSessionClipName(int trackId, int scene, string name)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) _engine.Session.SetClipName(track, scene, name); }

    public bool GetSessionSlotStopButton(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Session.GetSlotStopButton(track, scene); }

    public void SetSessionSlotStopButton(int trackId, int scene, bool on)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) _engine.Session.SetSlotStopButton(track, scene, on); }

    public bool TryGetSessionSlotTakeLength(int trackId, int scene, out NotaSlotTakeLength value)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && _engine.Session.TryGetSlotTakeLength(track, scene, out var v))
        {
            value = new NotaSlotTakeLength { Mode = v.Mode, Bars = v.Bars, Beats = v.Beats };
            return true;
        }
        value = default;
        return false;
    }

    public bool SetSessionSlotTakeLength(int trackId, int scene, NotaSlotTakeLength value)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            && _engine.Session.SetSlotTakeLength(track, scene, new EngineSlotTakeLength(value.Mode, value.Bars, value.Beats));
    }

    public double SessionSlotTakeBeats(int trackId, int scene)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetSlotTakeBeats(track, scene) : 0; }

    public bool TryGetSessionSlotLandingRule(int trackId, int scene, out NotaSlotLandingRule value)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && _engine.Session.TryGetSlotLandingRule(track, scene, out var v))
        {
            value = new NotaSlotLandingRule { Action = v.Action, Scene = v.Scene, QuantBeats = v.QuantBeats };
            return true;
        }
        value = default;
        return false;
    }

    public bool SetSessionSlotLandingRule(int trackId, int scene, NotaSlotLandingRule value)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            && _engine.Session.SetSlotLandingRule(track, scene, new EngineSlotLandingRule(value.Action, value.Scene, value.QuantBeats));
    }

    public bool CopySessionSlot(int srcTrackId, int srcScene, int dstTrackId, int dstScene)
    {
        ThrowIfDisposed();
        return TryTrack(srcTrackId) is { } src && TryTrack(dstTrackId) is { } dst
            && _engine.Session.CopySlot(src, srcScene, dst, dstScene);
    }

    public bool TryGetSceneProps(int scene, out NotaSceneProps props)
    {
        ThrowIfDisposed();
        if (_engine.Session.TryGetSceneProps(scene, out var p))
        {
            props = new NotaSceneProps
            {
                Color = p.Color,
                Tempo = p.Tempo,
                SigNum = p.SigNumerator,
                SigDen = p.SigDenominator,
                Follow = p.Follow,
                FollowBeats = p.FollowBeats,
            };
            return true;
        }
        props = default;
        return false;
    }

    public void SetSceneProps(int scene, NotaSceneProps props)
    {
        ThrowIfDisposed();
        _engine.Session.SetSceneProps(scene, new EngineSceneProps(props.Color, props.Tempo, props.SigNum, props.SigDen,
            props.Follow, props.FollowBeats));
    }

    public string GetSceneName(int scene)
    { ThrowIfDisposed(); return _engine.Session.GetSceneName(scene); }

    public void SetSceneName(int scene, string name)
    { ThrowIfDisposed(); _engine.Session.SetSceneName(scene, name); }

    public int InsertScene(int at) { ThrowIfDisposed(); return _engine.Session.InsertScene(at); }
    public int DuplicateScene(int scene) { ThrowIfDisposed(); return _engine.Session.DuplicateScene(scene); }
    public int CaptureScene(int at) { ThrowIfDisposed(); return _engine.Session.CaptureScene(at); }

    public void LaunchSlotVelocity(int trackId, int scene, float velocity) =>
        InvokeEngine(() => _engine.Session.LaunchSlot(RequireTrack(trackId), scene, velocity));

    public void ReleaseSlot(int trackId, int scene) =>
        InvokeEngine(() => _engine.Session.ReleaseSlot(RequireTrack(trackId), scene));

    public void TrackBackToArrangement(int trackId) =>
        InvokeEngine(() => _engine.Session.ReturnTrackToArrangement(RequireTrack(trackId)));

    public int SessionPlayingSlot(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetPlayingSlot(track) : -1; }
    public double SessionSlotPosition(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.GetSlotPosition(track) : 0; }
    public double LaunchQuant { get { ThrowIfDisposed(); return _engine.Session.LaunchQuantizationBeats; } }

    public bool SessionFollow
    {
        get { ThrowIfDisposed(); return _engine.Session.FollowEnabled; }
        set { ThrowIfDisposed(); _engine.Session.FollowEnabled = value; }
    }

    public double SessionRecordLength
    {
        get { ThrowIfDisposed(); return _engine.Session.RecordLengthBeats; }
        set { ThrowIfDisposed(); _engine.Session.RecordLengthBeats = value; }
    }

    public int RecordSessionScene(int scene) { ThrowIfDisposed(); return _engine.Session.RecordScene(scene); }

    public bool TryGetSessionRecordTarget(out int trackId, out int scene, out double elapsedBeats)
    { ThrowIfDisposed(); return _engine.Session.TryGetRecordTarget(out trackId, out scene, out elapsedBeats); }

    public int GetSessionSlotPeaks(int trackId, int scene, float[] outMinMax, int maxPoints)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Session.ReadSlotPeaks(track, scene, outMinMax, maxPoints) : 0; }

    public bool MoveScene(int from, int to)
    { ThrowIfDisposed(); return _engine.Session.MoveScene(from, to); }

    public bool TakeSceneTempoChange(out double bpm, out int num, out int den)
    { ThrowIfDisposed(); return _engine.Session.TakeSceneTempoChange(out bpm, out num, out den); }
}
