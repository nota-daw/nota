// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using ManagedEngineException = Nota.Engine.EngineException;
using EngineAutomationPoint = Nota.Engine.AutomationPoint;
using EngineClipAdsr = Nota.Engine.ClipAdsrSettings;
using EngineClipPlacementMove = Nota.Engine.ClipPlacementMove;
using EngineClipRef = Nota.Engine.ClipRef;
using EngineExpressionPoint = Nota.Engine.ExpressionPoint;
using EngineInstrumentKind = Nota.Engine.InstrumentKind;
using EngineMidiEnvelopeKind = Nota.Engine.MidiEnvelopeKind;
using EngineMidiNote = Nota.Engine.MidiNote;
using EngineRetainedAudioTiming = Nota.Engine.RetainedAudioTimingInfo;
using EngineSidechainSettings = Nota.Engine.SidechainSettings;
using EngineTrack = Nota.Engine.Track;
using EngineTrackMidiRoute = Nota.Engine.TrackMidiRoute;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    private EngineTrack? TryTrack(int trackId) => _engine.Tracks.FindById(trackId);

    private EngineTrack RequireTrack(int trackId) =>
        _engine.Tracks.FindById(trackId) ?? throw new NotaEngineException("InvalidArg");

    private static EngineClipRef[] ToClipRefs((int trackId, int index)[] items)
    {
        var refs = new EngineClipRef[items.Length];
        for (int i = 0; i < items.Length; i++)
            refs[i] = new EngineClipRef(items[i].trackId, items[i].index);
        return refs;
    }

    private static AutomationPoint[] FromEnginePoints(EngineAutomationPoint[] points)
    {
        if (points.Length == 0) return Array.Empty<AutomationPoint>();
        var result = new AutomationPoint[points.Length];
        for (int i = 0; i < points.Length; i++)
            result[i] = new AutomationPoint(points[i].Beat, points[i].Value, points[i].Curve);
        return result;
    }

    private delegate void EnginePointsAction(ReadOnlySpan<EngineAutomationPoint> points);

    private void WithEnginePoints(AutomationPoint[] points, EnginePointsAction action)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(points);
        EngineAutomationPoint[]? rented = null;
        Span<EngineAutomationPoint> mapped = points.Length <= 128
            ? stackalloc EngineAutomationPoint[points.Length]
            : (rented = ArrayPool<EngineAutomationPoint>.Shared.Rent(points.Length)).AsSpan(0, points.Length);
        try
        {
            for (int i = 0; i < points.Length; i++)
                mapped[i] = new EngineAutomationPoint(points[i].Beat, points[i].Value, points[i].Curve);
            action(mapped);
        }
        catch (Nota.Engine.EngineException error) { throw ToApplicationError(error); }
        finally
        {
            if (rented is not null) ArrayPool<EngineAutomationPoint>.Shared.Return(rented);
        }
    }
    // --- Tracks & clips ----------------------------------------------------

    /// <summary>Adds an audio track. Returns its id (&gt; 0).</summary>
    public int AddAudioTrack()
    {
        ThrowIfDisposed();
        try { return _engine.Tracks.AddAudio().Id; }
        catch (InvalidOperationException) { throw new NotaEngineException("Failed to add track."); }
    }

    /// <summary>Loads a WAV/FLAC/MP3 and places it at startBeat. Returns the clip index, or -1 on failure.</summary>
    public int AddAudioClip(int trackId, string path, double startBeat)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track || !track.Clips.TryAddAudio(path, startBeat, out int c))
            return -1;
        RememberClipSource(trackId, c, path);
        return c;
    }

    public void SetTrackVolume(int trackId, float volume)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetVolume(volume); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void SetTrackPan(int trackId, float pan)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetPan(pan); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void SetTrackMute(int trackId, bool mute)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetMute(mute); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void SetTrackCue(int trackId, bool on)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetCue(on); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public bool GetTrackCue(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.IsCued ?? false; }
    public void SetTrackSolo(int trackId, bool solo)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetSolo(solo); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public int TrackCount { get { ThrowIfDisposed(); return _engine.Tracks.Count; } }

    /// <summary>Duplicate a track (deep copy) after the source; returns the new id or -1.</summary>
    public int DuplicateTrack(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Tracks.Duplicate(track)?.Id ?? -1 : -1; }
    /// <summary>A new last track built like <paramref name="trackId"/>: its instrument, devices,
    /// mixer and sends, but no clips, Session clips or automation (#301). New id, or -1 for an
    /// unknown id, a return, a group, or an instrument / device that didn't copy. One undo step.</summary>
    public int AddTrackLike(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Tracks.AddLike(track)?.Id ?? -1 : -1; }
    /// <summary>Remove a track. False if the id is unknown.</summary>
    public bool RemoveTrack(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Tracks.Remove(track); }
    /// <summary>Reorder a non-return track to toIndex within the regular track list.</summary>
    public void MoveTrack(int trackId, int toIndex) { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) _engine.Tracks.TryMove(track, toIndex); }
    /// <summary>Add an empty top-level group (submix) track. Returns its id.</summary>
    public int AddGroupTrack()
    {
        ThrowIfDisposed();
        try { return _engine.Tracks.AddGroup().Id; }
        catch (InvalidOperationException) { return -1; }
    }
    /// <summary>Group the given tracks under a new group track; returns the group id (or -1).</summary>
    public int CreateGroup(int[] trackIds) { ThrowIfDisposed(); return _engine.Tracks.Group(trackIds)?.Id ?? -1; }
    /// <summary>Dissolve a group; its children reparent up one level.</summary>
    public void Ungroup(int groupId) { ThrowIfDisposed(); if (TryTrack(groupId) is { } group) _engine.Tracks.TryUngroup(group); }
    /// <summary>Move a track into groupId (-1 = top-level). Rejects cycles/returns.</summary>
    public void SetTrackGroup(int trackId, int groupId)
    {
        ThrowIfDisposed();
        var group = groupId >= 0 ? TryTrack(groupId) : null;
        if ((groupId < 0 || group is not null) && TryTrack(trackId) is { } track)
            _engine.Tracks.TrySetGroup(track, group);
    }

    /// <summary>Duplicates a set of tracks (a group brings its children) after the set's last
    /// member, as one undo step. Returns the new ids in engine order (empty on failure).</summary>
    public int[] DuplicateTracks(int[] trackIds)
    {
        ThrowIfDisposed();
        return _engine.Tracks.Duplicate(trackIds).Select(static track => track.Id).ToArray();
    }

    /// <summary>Removes a set of tracks (a group takes its children) as one undo step.</summary>
    public bool RemoveTracks(int[] trackIds)
    {
        ThrowIfDisposed();
        return _engine.Tracks.Remove(trackIds);
    }

    // --- Send / return buses (M6-1) ----------------------------------------

    /// <summary>Adds a return (aux) effect bus. Returns the track id (>0), or 0 if all return slots are used.</summary>
    public int AddReturnTrack() { ThrowIfDisposed(); return _engine.Tracks.AddReturn()?.Id ?? 0; }
    /// <summary>Post-fader send level (0 = off) from a track to return bus `bus`.</summary>
    public void SetTrackSend(int trackId, int bus, float level)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetSend(bus, level); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public float GetTrackSend(int trackId, int bus) { ThrowIfDisposed(); return TryTrack(trackId)?.GetSend(bus) ?? 0; }
    /// <summary>Number of return buses currently in the graph.</summary>
    public int ReturnTrackCount { get { ThrowIfDisposed(); return _engine.Tracks.ReturnCount; } }
    /// <summary>Bus slot for a return track (>=0), or -1 if the track is not a return.</summary>
    public int TrackReturnIndex(int trackId) { ThrowIfDisposed(); return _engine.Tracks.GetReturnIndex(trackId); }

    // --- Arrangement geometry (M4) -----------------------------------------

    /// <summary>Track summary at <paramref name="index"/> (0..TrackCount-1).</summary>
    public bool TryGetTrackInfo(int index, out NotaTrackInfo info)
    {
        ThrowIfDisposed();
        bool available = _engine.Tracks.TryGetSnapshot(index, out var value);
        info = new NotaTrackInfo
        {
            Id = value.Id, Type = (int)value.Kind, ClipCount = value.ClipCount, Muted = value.IsMuted ? 1 : 0,
            Soloed = value.IsSoloed ? 1 : 0, Armed = value.IsArmed ? 1 : 0, Volume = value.Volume, Pan = value.Pan, GroupId = value.GroupId,
        };
        return available;
    }

    /// <summary>Clip geometry for clip <paramref name="clipIndex"/> on a track.</summary>
    public bool TryGetClipInfo(int trackId, int clipIndex, out NotaClipInfo info)
    {
        ThrowIfDisposed();
        bool available = _engine.Tracks.TryGetClipSnapshot(trackId, clipIndex, out var value);
        info = new NotaClipInfo
        {
            StartBeat = value.StartBeat,
            LengthBeats = value.LengthBeats,
            Kind = (int)value.Kind,
            Active = value.IsActive ? 1 : 0,
        };
        return available;
    }

    // --- Clip editing (M4-2) -----------------------------------------------

    /// <summary>Moves a clip to a new (snapped) start beat.</summary>
    public void MoveClip(int trackId, int clipIndex, double newStartBeat)
    { InvokeEngine(() => RequireTrack(trackId).Clips.Move(clipIndex, newStartBeat)); }

    /// <summary>Moves a clip to another same-type track (instrument→instrument or audio→audio, atomic). Same-track == MoveClip.</summary>
    public void MoveClipToTrack(int srcTrackId, int clipIndex, int destTrackId, double newStartBeat)
    { InvokeEngine(() => RequireTrack(srcTrackId).Clips.MoveTo(clipIndex, RequireTrack(destTrackId), newStartBeat)); }

    /// <summary>Moves a group of clips at once (multi-selection drag): they carve only the clips
    /// that stay put, never each other; same-track clips keep their index. One undo step;
    /// <see cref="LastPlacedClips"/> reports each clip's new position in request order.</summary>
    public bool MoveClipBlock((int trackId, int clipIndex, int destTrackId, double newStartBeat)[] moves)
        => EditClipBlock(moves, ClipBlockEdit.Move);

    public bool CopyClipBlockAt((int trackId, int clipIndex, int destTrackId, double newStartBeat)[] moves)
        => EditClipBlock(moves, ClipBlockEdit.Copy);

    public bool LinkClipBlockAt((int trackId, int clipIndex, int destTrackId, double newStartBeat)[] moves)
        => EditClipBlock(moves, ClipBlockEdit.Link);

    private enum ClipBlockEdit { Move, Copy, Link }

    private bool EditClipBlock((int trackId, int clipIndex, int destTrackId, double newStartBeat)[] moves, ClipBlockEdit edit)
    {
        ThrowIfDisposed();
        if (moves.Length == 0) return false;
        var mapped = new EngineClipPlacementMove[moves.Length];
        for (int i = 0; i < moves.Length; i++)
            mapped[i] = new EngineClipPlacementMove(moves[i].trackId, moves[i].clipIndex, moves[i].destTrackId, moves[i].newStartBeat);
        return edit switch
        {
            ClipBlockEdit.Copy => _engine.Tracks.CopyClipBlockAt(mapped),
            ClipBlockEdit.Link => _engine.Tracks.LinkClipBlockAt(mapped),
            _ => _engine.Tracks.MoveClipBlock(mapped),
        };
    }

    /// <summary>Trims/resizes a clip to a new start + length in beats.</summary>
    public void TrimClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    { InvokeEngine(() => RequireTrack(trackId).Clips.Trim(clipIndex, newStartBeat, newLengthBeats)); }

    public bool StretchMidiClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track && track.Clips.TryStretchMidi(clipIndex, newStartBeat, newLengthBeats);
    }

    public void ResizeAudioClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    { InvokeEngine(() => RequireTrack(trackId).Clips.ResizeAudio(clipIndex, newStartBeat, newLengthBeats)); }

    /// <summary>Sets an unwarped audio clip's source region (clip Start/End); no-op on warped clips.</summary>
    public void SetClipSourceRegion(int trackId, int clipIndex, double offsetFrames, long lengthFrames)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetSourceRegion(clipIndex, offsetFrames, lengthFrames)); }

    /// <summary>Trims a warped clip's played window (beats over the warp); no-op on unwarped clips.</summary>
    public void SetClipWarpTrim(int trackId, int clipIndex, double playStart, double playEnd)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetWarpTrim(clipIndex, playStart, playEnd)); }

    /// <summary>Sets an audio clip's linear playback gain (runtime).</summary>
    public void SetClipGain(int trackId, int clipIndex, float gain)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetGain(clipIndex, gain)); }

    public ClipAdsr GetClipAdsr(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return ClipAdsr.Identity;
        EngineClipAdsr adsr = track.Clips.GetAdsr(clipIndex);
        return new ClipAdsr
        {
            AttackBeats = adsr.AttackBeats,
            DecayBeats = adsr.DecayBeats,
            ReleaseBeats = adsr.ReleaseBeats,
            Sustain = adsr.Sustain,
            Reserved = adsr.Reserved,
        };
    }

    public void SetClipAdsr(int trackId, int clipIndex, ClipAdsr adsr)
    {
        ThrowIfDisposed();
        InvokeEngine(() => RequireTrack(trackId).Clips.SetAdsr(clipIndex,
            new EngineClipAdsr(adsr.AttackBeats, adsr.DecayBeats, adsr.ReleaseBeats, adsr.Sustain, adsr.Reserved)));
    }

    /// <summary>Clip deactivate (key 0): an inactive clip stays on the timeline but plays
    /// nothing (audio or MIDI). Works on audio and instrument tracks.</summary>
    public void SetClipActive(int trackId, int clipIndex, bool active)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetActive(clipIndex, active)); }

    /// <summary>Sets an audio clip's varispeed transpose in semitones (runtime).</summary>
    public void SetClipPitch(int trackId, int clipIndex, float semitones)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetPitch(clipIndex, semitones)); }

    /// <summary>Reverses an audio clip: the played region is read back-to-front. Nothing is
    /// re-rendered (the sample and any warp cache stay in file order), so this is as cheap
    /// as a gain change.</summary>
    public void SetClipReverse(int trackId, int clipIndex, bool reversed)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetReverse(clipIndex, reversed)); }

    /// <summary>Enables/disables warp and picks the mode (rebuilds the stretch cache).</summary>
    public void SetClipWarp(int trackId, int clipIndex, bool enabled, int mode)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetWarp(clipIndex, enabled, (Nota.Engine.WarpMode)mode)); }

    /// <summary>Sets a warped clip's target musical length in beats.</summary>
    public void SetClipWarpLength(int trackId, int clipIndex, double beats)
    { InvokeEngine(() => RequireTrack(trackId).Clips.SetWarpLength(clipIndex, beats)); }

    /// <summary>Detects the clip's source tempo, enables warp, and snaps its length
    /// to the beat grid so it conforms to the project BPM. Returns the detected BPM
    /// (0 when detection fails and the clip is left unchanged).</summary>
    public double AutoWarpClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Clips.AutoWarp(clipIndex) ?? 0; }

    /// <summary>Beats-mode warp: detects transients and pins a grid-snapped marker at
    /// each hit so percussion locks tightly to the grid. Returns detected BPM (0 = failed).</summary>
    public double BeatWarpClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Clips.BeatWarp(clipIndex) ?? 0; }

    /// <summary>Project load: when set, warp edits skip the (heavy) stretch so applying a
    /// project stays fast; the caches are then filled by <see cref="WarpBuildStep"/>.</summary>
    public void SetDeferWarpBuild(bool defer)
    { ThrowIfDisposed(); _engine.Tracks.SetDeferWarpBuild(defer); }

    /// <summary>Builds ~<paramref name="maxFrames"/> device frames of warped audio into the
    /// deferred caches; returns the frames of warped audio still needing a cache (0 = done).</summary>
    public long WarpBuildStep(int maxFrames)
    { ThrowIfDisposed(); return _engine.Tracks.WarpBuildStep(maxFrames); }

    /// <summary>Frames of warped audio still needing a cache (progress denominator).</summary>
    public long WarpBuildRemaining
    { get { ThrowIfDisposed(); return _engine.Tracks.WarpBuildRemaining; } }

    /// <summary>Background warp build: installs a finished cache, starts the next stale clip on
    /// a worker thread. Never blocks; returns frames still needing a cache (0 = done).</summary>
    public long WarpBuildPoll()
    { ThrowIfDisposed(); return _engine.Tracks.WarpBuildPoll(); }

    /// <summary>Per-clip volume envelope (0..1, clip-local beats).</summary>
    public AutomationPoint[] GetClipVolumeEnvelope(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? FromEnginePoints(track.Clips.GetVolumeEnvelope(clipIndex)) : Array.Empty<AutomationPoint>();
    }

    public void SetClipVolumeEnvelope(int trackId, int clipIndex, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Clips.SetVolumeEnvelope(clipIndex, mapped)); }

    /// <summary>Per-clip pan envelope (-1..1, clip-local beats).</summary>
    public AutomationPoint[] GetClipPanEnvelope(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? FromEnginePoints(track.Clips.GetPanEnvelope(clipIndex)) : Array.Empty<AutomationPoint>();
    }

    public void SetClipPanEnvelope(int trackId, int clipIndex, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Clips.SetPanEnvelope(clipIndex, mapped)); }

    /// <summary>MIDI clip envelope (velocity or volume; 0..1, clip-local beats).</summary>
    public AutomationPoint[] GetMidiClipEnvelope(int trackId, int clipIndex, MidiClipEnvelope kind)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            ? FromEnginePoints(track.Clips.GetMidiEnvelope(clipIndex, (EngineMidiEnvelopeKind)kind))
            : Array.Empty<AutomationPoint>();
    }

    public void SetMidiClipEnvelope(int trackId, int clipIndex, MidiClipEnvelope kind, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Clips.SetMidiEnvelope(clipIndex, (EngineMidiEnvelopeKind)kind, mapped)); }

    /// <summary>The controllers a MIDI clip holds curves for (specs/020).</summary>
    public int[] GetMidiClipControllers(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? track.Clips.GetMidiControllers(clipIndex) : Array.Empty<int>();
    }

    public AutomationPoint[] GetMidiClipController(int trackId, int clipIndex, int ctl)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? FromEnginePoints(track.Clips.GetMidiController(clipIndex, ctl)) : Array.Empty<AutomationPoint>();
    }

    public void SetMidiClipController(int trackId, int clipIndex, int ctl, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => RequireTrack(trackId).Clips.SetMidiController(clipIndex, ctl, mapped)); }

    public int[] GetSessionControllers(int trackId, int scene)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? _engine.Session.GetControllers(track, scene) : Array.Empty<int>();
    }

    public AutomationPoint[] GetSessionController(int trackId, int scene, int ctl)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? FromEnginePoints(_engine.Session.GetController(track, scene, ctl)) : Array.Empty<AutomationPoint>();
    }

    public void SetSessionController(int trackId, int scene, int ctl, AutomationPoint[] points)
    { WithEnginePoints(points, mapped => _engine.Session.SetController(RequireTrack(trackId), scene, ctl, mapped)); }

    /// <summary>Replaces a warped clip's source↔beat markers (≥2; sorted internally).</summary>
    public void SetClipWarpMarkers(int trackId, int clipIndex, double[] srcFrames, double[] beats)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Clips.SetWarpMarkers(clipIndex, srcFrames, beats)); }

    /// <summary>Reads a warped clip's markers into the buffers; returns the total count.</summary>
    public int GetClipWarpMarkers(int trackId, int clipIndex, double[] outSrc, double[] outBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.GetWarpMarkers(clipIndex, outSrc, outBeat) : 0; }

    /// <summary>Splits a clip at an absolute beat. Returns the new clip index, or -1.</summary>
    public int SplitClip(int trackId, int clipIndex, double atBeat)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Clips.Split(clipIndex, atBeat) ?? -1; }

    /// <summary>Duplicates a clip immediately after itself. Returns the new clip index, or -1.</summary>
    public int DuplicateClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Clips.Duplicate(clipIndex) ?? -1; }

    /// <summary>Deletes a clip from its track.</summary>
    public void DeleteClip(int trackId, int clipIndex)
    { InvokeEngine(() => RequireTrack(trackId).Clips.Delete(clipIndex)); }

    /// <summary>Deletes a clip, returning false when the engine rejects the index (stale selection)
    /// instead of throwing.</summary>
    public bool TryDeleteClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.Remove(clipIndex); }

    /// <summary>Deletes clip content in [start,end) across the given tracks, splitting at the
    /// range edges. One undo step, no ripple. False when nothing was affected.</summary>
    public bool DeleteClipsInRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.DeleteClipsInRange(trackIds, start, end); }

    /// <summary>Duplicates the [start,end) slice of the given tracks to [end, end+len). Returns
    /// the range length (&gt;0) so the caller can move the selection onto the copy, or 0 on no-op.</summary>
    public double DuplicateRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.DuplicateRange(trackIds, start, end); }

    /// <summary>Insert Silence / Duplicate Time: opens a len-beat gap at `at` across every track
    /// and the master (clips and automation after it move right); duplicate fills it with a copy
    /// of [at-len, at). One undo step. False when nothing moved.</summary>
    public bool InsertTime(double at, double len, bool duplicate)
    { ThrowIfDisposed(); return _engine.Tracks.InsertTime(at, len, duplicate); }

    /// <summary>Splits the given tracks' clips at both [start] and [end], keeping all content, so
    /// the covered slice becomes its own clip(s). One undo step, no ripple. False on no-op.</summary>
    public bool SplitClipsInRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.SplitClipsInRange(trackIds, start, end); }

    public bool SplitFades
    {
        get { ThrowIfDisposed(); return _engine.Tracks.SplitFades; }
        set { ThrowIfDisposed(); _engine.Tracks.SplitFades = value; }
    }

    public bool FadeSplits(int[] trackIds, int[] clipIndices)
    { ThrowIfDisposed(); return _engine.Tracks.FadeSplits(trackIds, clipIndices); }

    /// <summary>Consolidate: replaces each given track's content in [start,end) with one clip
    /// spanning the range (MIDI merged, audio rendered to a new sample). One undo step; the new
    /// clips are reported by <see cref="LastPlacedClips"/>. False when no track had content.</summary>
    public bool ConsolidateRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.ConsolidateRange(trackIds, start, end); }

    /// <summary>Freezes track envelopes so clip moves no longer carry automation (req 8.3.3).</summary>
    public void SetAutomationLock(bool locked)
    { ThrowIfDisposed(); _engine.Tracks.AutomationLock = locked; }

    public bool AutomationLock
    { get { ThrowIfDisposed(); return _engine.Tracks.AutomationLock; } }

    /// <summary>True when the last cross-track move left device/plugin automation on the source.</summary>
    public bool LastMoveKeptDeviceAutomation()
    { ThrowIfDisposed(); return _engine.Tracks.LastMoveKeptDeviceAutomation; }

    /// <summary>Copies a clip to the clipboard. Returns false if the clip doesn't exist.</summary>
    public bool CopyClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.Copy(clipIndex); }

    /// <summary>Cuts a clip (copies it + its automation to the clipboard, then removes both the
    /// clip and the track automation in its span). Returns false if the clip doesn't exist.</summary>
    public bool CutClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.Cut(clipIndex); }

    /// <summary>Pastes the clipboard clip onto a type-matching track at/after the beat
    /// (shifted right to avoid overlap). Returns the new clip index, or -1.</summary>
    public int PasteClip(int destTrackId, double atBeat)
    { ThrowIfDisposed(); return TryTrack(destTrackId) is { } track ? track.Clips.Paste(atBeat) : -1; }

    /// <summary>Clipboard clip kind: -1 empty, 0 audio, 1 midi.</summary>
    public int ClipboardClipKind()
    { ThrowIfDisposed(); return _engine.Tracks.ClipboardClipKind; }

    /// <summary>Copies a set of clips to the block clipboard (with their automation), rebased
    /// to the block start. Returns false when nothing valid was captured.</summary>
    public bool CopyClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); return _engine.Tracks.CopyClipBlock(ToClipRefs(sel)); }

    /// <summary>Cuts a set of clips: copies the block to the clipboard, then removes the clips
    /// and their track automation. Returns false when nothing valid was captured.</summary>
    public bool CutClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); return _engine.Tracks.CutClipBlock(ToClipRefs(sel)); }

    /// <summary>Pastes the block clipboard at <paramref name="atBeat"/> (preserving relative
    /// geometry, one shared non-overlap shift). destTrackId -1 pastes onto the source tracks;
    /// otherwise the block is remapped by the track-index delta to that track. Returns clips pasted.</summary>
    public int PasteClipBlock(double atBeat, int destTrackId = -1)
    { ThrowIfDisposed(); return _engine.Tracks.PasteClipBlock(atBeat, destTrackId); }

    /// <summary>Duplicates a set of clips as one block placed right after itself. Returns the
    /// block length (>0), or -1 when nothing valid was captured.</summary>
    public double DuplicateClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); return _engine.Tracks.DuplicateClipBlock(ToClipRefs(sel)); }

    /// <summary>Number of clips in the block clipboard (0 = empty).</summary>
    public int ClipboardBlockCount()
    { ThrowIfDisposed(); return _engine.Tracks.ClipboardBlockCount; }

    /// <summary>Copies the [start,end) slice of the given tracks' clips to the block clipboard
    /// (relative to <paramref name="start"/>, with automation). False when no clip is covered.</summary>
    public bool CopyRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.CopyRange(trackIds, start, end); }

    /// <summary>Copies the range slice, then carves it out (one undo step). False when no clip is covered.</summary>
    public bool CutRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return _engine.Tracks.CutRange(trackIds, start, end); }

    /// <summary>Copies arrangement clips into session slots: each track's clips, in time order,
    /// fill consecutive slots from <paramref name="startScene"/> (-1 = the first scene row where
    /// every slot needed is empty; missing rows are appended). One undo step. Returns the first
    /// scene row filled, or -1 when nothing landed.</summary>
    public int ArrangementClipsToSession((int trackId, int clipIndex)[] sel, int startScene = -1)
    { ThrowIfDisposed(); return _engine.Tracks.ArrangementClipsToSession(ToClipRefs(sel), startScene); }

    /// <summary>Pastes the block clipboard into session slots, remapped so its top track lands on
    /// <paramref name="destTrackId"/> (-1 = the source tracks); slots fill as in
    /// <see cref="ArrangementClipsToSession"/>. Returns the first scene row filled, or -1.</summary>
    public int PasteClipBlockToSession(int destTrackId, int startScene)
    { ThrowIfDisposed(); return _engine.Tracks.PasteClipBlockToSession(destTrackId, startScene); }

    /// <summary>Copies session slots (trackId, scene) into the arrangement: each track's slots, in
    /// scene order, land back to back from <paramref name="atBeat"/>, placed like a paste (shifted
    /// right as a whole until nothing overlaps) and remapped onto <paramref name="destTrackId"/>
    /// (-1 = their own tracks). One undo step; <see cref="LastPlacedClips"/> reports the new clips.
    /// Returns the number of clips placed.</summary>
    public int SessionSlotsToArrangement((int trackId, int scene)[] slots, double atBeat, int destTrackId = -1)
    { ThrowIfDisposed(); return _engine.Tracks.SessionSlotsToArrangement(ToClipRefs(slots), atBeat, destTrackId); }

    /// <summary>The (trackId, clipIndex) of every clip the last block paste/duplicate produced.</summary>
    public (int trackId, int clipIndex)[] LastPlacedClips()
    {
        ThrowIfDisposed();
        EngineClipRef[] placed = _engine.Tracks.GetLastPlacedClips();
        if (placed.Length == 0) return Array.Empty<(int, int)>();
        var result = new (int, int)[placed.Length];
        for (int i = 0; i < placed.Length; i++) result[i] = (placed[i].TrackId, placed[i].Index);
        return result;
    }

    /// <summary>Sets a clip's user-facing name.</summary>
    public void SetClipName(int trackId, int clipIndex, string name)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Clips.SetName(clipIndex, name); }

    /// <summary>Gets a clip's user-facing name (empty when unset).</summary>
    public string GetClipName(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.GetName(clipIndex) : ""; }

    public ulong GetClipSourceId(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.GetSourceId(clipIndex) : 0; }

    public (double Begin, double End, double Offset)? GetArrangementClipLoop(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.GetArrangementLoop(clipIndex) : null; }

    public bool SetArrangementClipLoop(int trackId, int clipIndex, double begin, double end, double offset, double duration, bool checkpoint)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.SetArrangementLoop(clipIndex, begin, end, offset, duration, checkpoint); }

    public bool ClearArrangementClipLoop(int trackId, int clipIndex, bool checkpoint)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.ClearArrangementLoop(clipIndex, checkpoint); }

    public bool RestoreClipSourceId(int trackId, int clipIndex, ulong sourceId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.RestoreSourceId(clipIndex, sourceId); }

    public (double Offset, double Duration, int Fades)? GetAudioLoopTiming(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.GetAudioLoopTiming(clipIndex) : null; }

    public bool RestoreAudioLoopTiming(int trackId, int clipIndex, double offset, double duration, int fades)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.RestoreAudioLoopTiming(clipIndex, offset, duration, fades); }

    public int MakeClipLoopOccurrenceUnique(int trackId, int clipIndex, double beat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.MakeLoopOccurrenceUnique(clipIndex, beat) : -1; }

    public bool MakeClipUnique(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.MakeUnique(clipIndex); }

    /// <summary>Sets a track's user-facing name.</summary>
    public void SetTrackName(int trackId, string name)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Name = name; }

    /// <summary>Gets a track's user-facing name (empty when unset).</summary>
    public string GetTrackName(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Name : ""; }

    /// <summary>Sets a track's palette colour slot (-1 = auto).</summary>
    public void SetTrackColorIndex(int trackId, int colorIndex)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.ColorIndex = colorIndex; }

    /// <summary>Gets a track's palette colour slot (-1 = auto).</summary>
    public int GetTrackColorIndex(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.ColorIndex : -1; }

    /// <summary>Sets a track's piano roll Fold (specs/045).</summary>
    public void SetTrackPianoFold(int trackId, bool on)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.IsPianoFolded = on; }

    /// <summary>Whether a track's piano roll is folded (false for an unknown track).</summary>
    public bool GetTrackPianoFold(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.IsPianoFolded; }

    /// <summary>Sets a group's Link (specs/076); one undo step, false for a non-group track.</summary>
    public bool SetTrackEditLink(int trackId, bool on)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.SetEditLink(on); }

    /// <summary>Whether a group's Link is on (false for an unknown or non-group track).</summary>
    public bool GetTrackEditLink(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.IsEditLinked; }

    /// <summary>Copies a whole track (incl. devices/clips/automation) to the clipboard.</summary>
    public bool CopyTrack(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && _engine.Tracks.Copy(track); }

    /// <summary>Pastes the clipboard track as a new track. Returns the new track id, or -1.</summary>
    public int PasteTrack()
    { ThrowIfDisposed(); return _engine.Tracks.Paste()?.Id ?? -1; }

    /// <summary>Copies a set of tracks (a group brings its children) to the clipboard.</summary>
    public bool CopyTracks(int[] trackIds)
    { ThrowIfDisposed(); return _engine.Tracks.Copy(trackIds); }

    /// <summary>Pastes the clipboard tracks after <paramref name="afterTrackId"/>, inside its
    /// group (-1 = top-level at the end), as one undo step. Returns the new ids in engine order.</summary>
    public int[] PasteTracks(int afterTrackId)
    { ThrowIfDisposed(); return _engine.Tracks.PasteAfter(afterTrackId); }

    /// <summary>True when a track has been copied to the clipboard.</summary>
    public bool HasTrackClipboard()
    { ThrowIfDisposed(); return _engine.Tracks.HasClipboard; }

    /// <summary>Sets an audio track's record input source: 0 hardware, -1 master, &gt;0 source track id.</summary>
    public void SetTrackRecordInput(int trackId, int source)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.RecordInputSource = source; }

    /// <summary>Gets an audio track's record input source (0 hardware, -1 master, &gt;0 track id).</summary>
    public int GetTrackRecordInput(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.RecordInputSource : 0; }

    /// <summary>Sets which hardware input channels an audio track takes (stereo 1/2, input 1 or input 2).</summary>
    public void SetTrackInputChannels(int trackId, InputChannels channels)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.InputChannels = (int)channels; }

    /// <summary>Gets which hardware input channels an audio track takes.</summary>
    public InputChannels GetTrackInputChannels(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? (InputChannels)track.InputChannels : InputChannels.Stereo; }

    /// <summary>Sets an audio track's hardware input (any channel or odd-aligned pair, specs/086).</summary>
    public bool SetTrackInput(int trackId, InputPick pick)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.SetInput(pick.First, pick.Width); }

    /// <summary>Gets an audio track's hardware input.</summary>
    public InputPick GetTrackInput(int trackId)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return InputPick.Stereo12;
        var (first, width) = track.GetInput();
        return new InputPick(first, width);
    }

    /// <summary>Whether the track's input exists on the open (or probed) capture device.</summary>
    public bool TrackInputAvailable(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.IsInputAvailable; }

    /// <summary>The capture device's input channel count (0 when none is open).</summary>
    public int AudioInputChannelCount()
    {
        ThrowIfDisposed();
        return _engine.Audio.InputChannelCount;
    }

    /// <summary>Sets an instrument track's MIDI input (specs/086): a device by uid (null = All
    /// inputs) and a channel (0 = all, 1–16).</summary>
    public bool SetTrackMidiInput(int trackId, string? uid, int channel)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.SetMidiInput(uid, channel); }

    /// <summary>An instrument track's MIDI input: the device uid (null = All inputs), the channel
    /// (0 = all) and whether that device is connected now (always true for All inputs).</summary>
    public TrackMidiInput GetTrackMidiInput(int trackId)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return TrackMidiInput.All;
        var (uid, channel, connected) = track.GetMidiInput();
        return new TrackMidiInput(uid, channel, connected);
    }

    public bool SetTrackMidiInputs(int trackId, MidiInputList inputs)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return false;
        var routes = inputs.Routes ?? Array.Empty<MidiInputRoute>();
        var mapped = new EngineTrackMidiRoute[routes.Count];
        for (int i = 0; i < routes.Count; i++)
            mapped[i] = new EngineTrackMidiRoute(routes[i].Uid, routes[i].Channels, routes[i].Name ?? "");
        return track.SetMidiInputs(inputs.All, inputs.AllChannels, mapped);
    }

    public MidiInputList GetTrackMidiInputs(int trackId)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return MidiInputList.Everything;
        var (all, allChannels, routes) = track.GetMidiInputs();
        if (all)
            return new MidiInputList(true, allChannels, Array.Empty<MidiInputRoute>());
        var mapped = new MidiInputRoute[routes.Count];
        for (int i = 0; i < routes.Count; i++)
            mapped[i] = new MidiInputRoute(routes[i].Uid, routes[i].Channels, routes[i].Name);
        return new MidiInputList(false, MidiInputRoute.AllChannels, mapped);
    }

    /// <summary>Tests: filters a track to hardware source index <paramref name="source"/> (-2 =
    /// All inputs) without a device to name it by uid.</summary>
    public bool SetTrackMidiInputSourceForTest(int trackId, int source, int channel)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.SetMidiInputSource(source, channel); }

    /// <summary>Tests: feeds a MIDI message as if hardware source <paramref name="source"/> sent it.</summary>
    public void PushMidiForTest(int source, int status, int channel, int d1, int d2)
    {
        ThrowIfDisposed();
        _engine.Midi.PushTestMessage(source, status, channel, d1, d2);
    }

    /// <summary>The source index of a connected MIDI input (-1 when not connected).</summary>
    public int MidiSourceOfUid(string uid)
    { ThrowIfDisposed(); return _engine.Midi.SourceIndexOfUid(uid); }

    /// <summary>The name the capture device gives an input channel ("" when it gives none).</summary>
    public string AudioInputChannelName(int index)
    {
        ThrowIfDisposed();
        return _engine.Audio.GetInputChannelName(index);
    }

    /// <summary>Opens the selected capture device just to read its channels; returns the count.</summary>
    public int ProbeAudioInput()
    {
        ThrowIfDisposed();
        return _engine.Audio.ProbeInput();
    }

    /// <summary>Inputs switched off on the Audio I/O page (0-based): a take skips a track on one.</summary>
    public void SetDisabledInputs(int[] channels)
    {
        ThrowIfDisposed();
        _engine.Audio.SetDisabledInputs(channels);
    }

    /// <summary>Tests: device frames into the capture ring, drained into the running take.</summary>
    public void FeedInputForTest(float[] interleaved, int frames, int channels)
    {
        ThrowIfDisposed();
        _engine.Diagnostics.FeedTestInput(interleaved, frames, channels);
    }

    /// <summary>Tests: pretend a capture device with this many inputs is open (0 clears it).</summary>
    public void SetTestInputDevice(int channels)
    {
        ThrowIfDisposed();
        _engine.Diagnostics.SetTestInputDevice(channels);
    }

    /// <summary>The playback device's output channel count (0 when none is open).</summary>
    public int AudioOutputChannelCount()
    {
        ThrowIfDisposed();
        return _engine.Audio.OutputChannelCount;
    }

    /// <summary>The name the playback device gives an output channel ("" when it gives none).</summary>
    public string AudioOutputChannelName(int index)
    {
        ThrowIfDisposed();
        return _engine.Audio.GetOutputChannelName(index);
    }

    /// <summary>Where Main and Cue go (specs/089), 0-based; cueFirst &lt; 0 = no Cue output.
    /// False for an invalid routing (bad width, odd stereo first, overlapping pairs).</summary>
    public bool SetOutputRouting(int mainFirst, int mainWidth, int cueFirst, int cueWidth)
    {
        ThrowIfDisposed();
        return _engine.Audio.TrySetOutputRouting(mainFirst, mainWidth, cueFirst, cueWidth);
    }

    /// <summary>The routing against the open device: see <see cref="OutputRoutingState"/>.</summary>
    public OutputRoutingState GetOutputRoutingState()
    {
        ThrowIfDisposed();
        return (OutputRoutingState)_engine.Audio.OutputRouting;
    }

    /// <summary>Tests: pretend the output device has this many outputs (0 clears it).</summary>
    public void SetTestOutputDevice(int channels)
    {
        ThrowIfDisposed();
        _engine.Diagnostics.SetTestOutputDevice(channels);
    }

    /// <summary>Tests: place Main and Cue on a device of <paramref name="deviceChannels"/> by the
    /// current routing, as the backends do; returns the routing state.</summary>
    public OutputRoutingState ScatterOutputsForTest(float[] main, float[]? cue, float[] deviceOut, int deviceChannels, int frames)
    {
        ThrowIfDisposed();
        return (OutputRoutingState)_engine.Diagnostics.ScatterTestOutputs(main, cue, deviceOut, deviceChannels, frames);
    }

    /// <summary>Turns live input monitoring on/off for an audio track (hear its record input through the track).</summary>
    public void SetTrackMonitor(int trackId, bool on)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Monitor = on; }

    /// <summary>True when the audio track monitors its record input live.</summary>
    public bool GetTrackMonitor(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Monitor; }

    /// <summary>Test hook: feed the hardware-monitor ring without opening a capture device.</summary>
    public void PushMonitorFramesForTest(float[] interleavedStereo, int frames)
    {
        ThrowIfDisposed();
        _engine.Diagnostics.PushTestMonitorFrames(interleavedStereo, frames);
    }

    /// <summary>Test hook (#563): the rate the pushed monitor frames were captured at (0 = the
    /// engine's) and the capture callback size in frames (0 = leave it).</summary>
    public void SetMonitorInputForTest(double sampleRate, int blockFrames)
    {
        ThrowIfDisposed();
        _engine.Diagnostics.SetTestMonitorInput(sampleRate, blockFrames);
    }

    /// <inheritdoc/>
    public ulong RoutingMidiOutputSerial(int trackId, ulong identity)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetRoutingMidiOutputSerial(identity) : 0; }

    public ulong RoutingObjectId(int trackId, int rackAddress, int chain, int kind, int slot)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetRoutingObjectId(rackAddress, chain, kind, slot) : 0; }

    public void RequestRoutingKeyActivity()
    { ThrowIfDisposed(); _engine.Mixer.RequestRoutingKeyActivity(); }

    public void RoutingOutputActivity(int trackId, int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track) track.ReadRoutingOutputActivity(rackAddress, chain, kind, slot, identity, out peak, out midi);
        else { peak = 0; midi = 0; }
    }

    public void RoutingKeyActivity(int trackId, int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track) track.ReadRoutingKeyActivity(rackAddress, chain, kind, slot, identity, out peak, out midi);
        else { peak = 0; midi = 0; }
    }

    public int RoutingSidechainKind(int trackId, int rackAddress, int chain, int kind, int slot)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetRoutingSidechainKind(rackAddress, chain, kind, slot) : 0; }
    public int SetRoutingSidechain(int trackId, int rackAddress, int chain, int kind, int slot, RoutingSidechain settings)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            ? track.SetRoutingSidechain(rackAddress, chain, kind, slot,
                new EngineSidechainSettings(settings.Source, settings.Part, settings.TapPre, settings.GainDb, settings.Mix))
            : 0;
    }
    public bool TryGetRoutingSidechain(int trackId, int rackAddress, int chain, int kind, int slot, out RoutingSidechain settings)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.TryGetRoutingSidechain(rackAddress, chain, kind, slot, out var value))
        {
            settings = new RoutingSidechain(value.Source, value.Part, value.TapPre, value.GainDb, value.Mix);
            return true;
        }
        settings = default;
        return false;
    }

    public MainOutputResult SetTrackMainOutput(int trackId, int destination)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track ? (MainOutputResult)track.SetMainOutput(destination) : MainOutputResult.InvalidSource;
    }
    public int GetTrackMainOutput(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetMainOutput() : -1; }

    public bool SetTrackSendConnections(int trackId, int[] returnTrackIds, float[] levels)
    {
        ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(returnTrackIds); ArgumentNullException.ThrowIfNull(levels);
        return TryTrack(trackId) is { } track && track.SetSendConnections(returnTrackIds, levels);
    }
    public bool SetTrackSendConnection(int trackId, int returnTrackId, float level)
        => SetTrackSendConnections(trackId, [returnTrackId], [level]);

    public bool SetTrackMidiSources(int trackId, int[] sourceTrackIds)
    {
        ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(sourceTrackIds);
        return TryTrack(trackId) is { } track && track.SetMidiSources(sourceTrackIds);
    }
    public int[] GetTrackMidiSources(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetMidiSources() : Array.Empty<int>(); }

    /// <summary>Sets an instrument track's MIDI input source (receive that track's MIDI; -1 = off).</summary>
    public void SetTrackMidiSource(int trackId, int sourceTrackId)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.SetMidiSource(sourceTrackId); }

    /// <summary>Sets the track's MIDI playback offset in ms (negative = earlier; playback only).</summary>
    public void SetTrackMidiOffsetMs(int trackId, double ms)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.SetMidiOffsetMs(ms); }

    /// <summary>The track's MIDI playback offset in ms (negative = earlier).</summary>
    public double GetTrackMidiOffsetMs(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetMidiOffsetMs() : 0; }

    /// <inheritdoc/>
    public bool SetTrackArticulationMap(int trackId, int defaultId, NotaArticulationEntry[] entries, NotaArticulationAction[] actions, string mapJson)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(actions);
        if (TryTrack(trackId) is not { } track) return false;
        var mappedEntries = new Nota.Engine.ArticulationEntry[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            mappedEntries[i] = new Nota.Engine.ArticulationEntry(e.Id, e.TriggerMode, e.OffsetMs, e.LeadMs, e.ActionStart, e.ActionCount);
        }
        var mappedActions = new Nota.Engine.ArticulationAction[actions.Length];
        for (int i = 0; i < actions.Length; i++)
        {
            var a = actions[i];
            mappedActions[i] = new Nota.Engine.ArticulationAction(a.Kind, a.Channel, a.Data1, a.Data2);
        }
        return track.SetArticulationMap(defaultId, mappedEntries, mappedActions, mapJson);
    }

    /// <inheritdoc/>
    public bool ClearTrackArticulationMap(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.ClearArticulationMap(); }

    /// <inheritdoc/>
    public string? GetTrackArticulationMapJson(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetArticulationMapJson() : null; }

    /// <summary>Gets an instrument track's MIDI input source track id (-1 = off).</summary>
    public int GetTrackMidiSource(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetMidiSource() : -1; }

    // --- freeze (M7) -------------------------------------------------------

    /// <summary>Arms an offline freeze capture of a track. Call with the backend stopped;
    /// returns the number of frames to render (0 = failed/unsupported). Seek to 0 and pump
    /// <see cref="RenderOffline(float[],int)"/> for that many frames, then <see cref="EndFreeze"/>.</summary>
    public long BeginFreeze(int trackId, double lengthBeats)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.BeginFreeze(lengthBeats) : 0; }

    /// <summary>Publishes the captured buffer and marks the track frozen.</summary>
    public void EndFreeze(int trackId) { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.EndFreeze(); }

    /// <summary>Aborts an armed freeze capture without freezing anything.</summary>
    public void CancelFreeze() { ThrowIfDisposed(); _engine.Tracks.CancelFreeze(); }

    /// <summary>Like <see cref="BeginFreeze"/> but sized to exactly <paramref name="lengthBeats"/> (no
    /// ring-out tail) — a one-shot range bounce finished with <see cref="TakeFreezeCapture"/>.</summary>
    public long BeginBounce(int trackId, double lengthBeats)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.BeginBounce(lengthBeats) : 0; }
    public long BeginBounceRange(int trackId, double startBeat, double endBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.BeginBounceRange(startBeat, endBeat) : 0; }

    /// <summary>Copies the armed capture's rendered frames (interleaved stereo, device rate) into
    /// <paramref name="outFrames"/> and disarms it without freezing the track. Returns frames copied.</summary>
    public long TakeFreezeCapture(float[] outFrames)
    { ThrowIfDisposed(); return _engine.Tracks.TakeFreezeCapture(outFrames); }

    /// <summary>Places device-rate interleaved-stereo PCM on an audio track at <paramref name="atBeat"/>
    /// as a new clip, overwriting what it covers (one undo step). Returns the clip index, or -1.</summary>
    public int PasteAudioFrames(int trackId, float[] interleaved, long frames, double atBeat, string? name)
    {
        ThrowIfDisposed();
        if (frames * 2 > interleaved.Length) throw new ArgumentOutOfRangeException(nameof(frames));
        return TryTrack(trackId) is { } track ? track.PasteAudioFrames(interleaved, frames, atBeat, name) : -1;
    }

    /// <summary>Drops a track's freeze buffer and returns it to live processing.</summary>
    public void UnfreezeTrack(int trackId) { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Unfreeze(); }

    /// <summary>True when a track is currently frozen (playing a captured buffer).</summary>
    public bool IsTrackFrozen(int trackId) { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.IsFrozen; }

    /// <summary>Reads a frozen track's opaque audio blob for persistence (empty = not frozen).</summary>
    public byte[] GetFreezeState(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetFreezeState() : System.Array.Empty<byte>(); }

    /// <summary>Restores a frozen track's audio blob (from persistence) and marks it frozen.</summary>
    public void SetFreezeState(int trackId, byte[] data)
    { ThrowIfDisposed(); if (data is { Length: > 0 } && TryTrack(trackId) is { } track) track.SetFreezeState(data); }

    /// <summary>Fetches waveform peaks (min,max pairs) for a clip. Returns the number of buckets written.</summary>
    public int GetClipPeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadPeaks(clipIndex, outMinMax, maxPoints, outRms, useOverview) : 0; }

    /// <summary>Fetches peaks over the whole sample (ignores the clip's trimmed region) for the clip editor.</summary>
    public int GetClipSourcePeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadSourcePeaks(clipIndex, outMinMax, maxPoints, outRms, useOverview) : 0; }

    /// <summary>Fetches peaks over the full warped material (ignores the trim window) for the clip editor.</summary>
    public int GetClipWarpFullPeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadWarpFullPeaks(clipIndex, outMinMax, maxPoints, outRms, useOverview) : 0; }

    /// <summary>Peaks over warped beats [beat0, beat1] of the full material (zoomed clip editor).</summary>
    public int GetClipWarpPeaksRange(int trackId, int clipIndex, double beat0, double beat1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadWarpPeaksRange(clipIndex, beat0, beat1, outMinMax, maxPoints, outRms, useOverview) : 0; }

    /// <summary>Peaks over source frames [frame0, frame1) of the whole sample (zoomed clip editor).</summary>
    public int GetClipSourcePeaksRange(int trackId, int clipIndex, double frame0, double frame1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadSourcePeaksRange(clipIndex, frame0, frame1, outMinMax, maxPoints, outRms, useOverview) : 0; }

    // --- Instrument tracks, MIDI clips & notes -----------------------------

    private int AddInstrumentTrackOf(EngineInstrumentKind kind, string failureMessage)
    {
        ThrowIfDisposed();
        try { return _engine.Tracks.AddInstrument(kind).Id; }
        catch (InvalidOperationException) { throw new NotaEngineException(failureMessage); }
    }

    /// <summary>Adds an instrument track with the built-in Nota Synth. Returns its id.</summary>
    public int AddInstrumentTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Synth, "Failed to add instrument track.");

    /// <summary>Adds an instrument track with the built-in Nota Physical synth. Returns its id.</summary>
    public int AddPhysicalSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.PhysicalSynth, "Failed to add physical synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Aurora wavetable synth. Returns its id.</summary>
    public int AddWavetableSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.WavetableSynth, "Failed to add wavetable synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Volt virtual-analog synth. Returns its id.</summary>
    public int AddVoltSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.VoltSynth, "Failed to add Volt synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Bass synth. Returns its id.</summary>
    public int AddBassSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.BassSynth, "Failed to add Bass synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Pendulum synth. Returns its id.</summary>
    public int AddPendulumSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.PendulumSynth, "Failed to add Pendulum synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Operator FM synth. Returns its id.</summary>
    public int AddOperatorSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.OperatorSynth, "Failed to add Operator synth track.");

    /// <summary>Adds an instrument track with the built-in sampler. Returns id, or throws on decode failure.</summary>
    public int AddSamplerTrack(string path, int rootNote = 60, bool loop = false)
    {
        ThrowIfDisposed();
        int id;
        try { id = _engine.Tracks.AddSampler(path, rootNote, loop).Id; }
        catch (Exception) { throw new NotaEngineException($"Failed to load sampler from {path}."); }
        if (TryGetSamplerInfo(id, out var si)) RememberSampleName(si.SampleId, path);
        return id;
    }

    /// <summary>Adds an empty Sampler instrument track (a sample is loaded later). Returns its id.</summary>
    public int AddSamplerInstrumentTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Sampler, "Failed to add sampler track.");

    /// <summary>Loads a sample file into an existing Sampler track, keeping its params. Returns success.</summary>
    public bool SetTrackSamplerSample(int trackId, string path, int rootNote = 60)
    {
        ThrowIfDisposed();
        bool ok = TryTrack(trackId)?.SetSamplerSample(path, rootNote) ?? false;
        if (ok && TryGetSamplerInfo(trackId, out var si)) RememberSampleName(si.SampleId, path);
        return ok;
    }

    private void RememberSampleName(long sampleId, string path, bool keepBundleCopy = false) =>
        _samples.RememberSample(sampleId, path, keepBundleCopy);

    private void RememberSampleSource(long sampleId, string path) => _samples.RememberSource(sampleId, path);

    private void RememberClipSource(int trackId, int clipIndex, string path)
    {
        if (clipIndex >= 0 && TryGetAudioClipInfo(trackId, clipIndex, out var info))
            _samples.RememberSource(info.SampleId, path);
    }

    public string SampleSource(long sampleId) => _samples.GetSource(sampleId);
    public void SetSampleSource(long sampleId, string path) => _samples.SetSource(sampleId, path);
    public string SampleName(long sampleId) => _samples.GetName(sampleId);
    public void SetSampleName(long sampleId, string name) => _samples.SetName(sampleId, name);

    public bool SetTrackSamplerRoot(int trackId, int rootNote)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SetSamplerRoot(rootNote) ?? false;
    }

    public float SamplerPlayPosition(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SamplerPlayPosition ?? -1f;
    }

    /// <summary>Adds an empty MIDI clip to an instrument track. Returns clip index, or -1.</summary>
    public int AddMidiClip(int trackId, double startBeat, double lengthBeats)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track && track.Clips.TryAddMidi(startBeat, lengthBeats, out int index) ? index : -1;
    }

    /// <summary>Replaces all notes of a MIDI clip (Piano Roll pushes the whole set).</summary>
    public void SetClipNotes(int trackId, int clipIndex, NotaNote[] notes)
        => SetClipNotes(trackId, clipIndex, notes, live: false);

    /// <summary>Live note update with no undo checkpoint — a piano-roll drag pushes this every
    /// frame so playback follows instantly; the UI seeds one undo entry at the gesture start.</summary>
    public void SetClipNotesLive(int trackId, int clipIndex, NotaNote[] notes)
        => SetClipNotes(trackId, clipIndex, notes, live: true);

    private void SetClipNotes(int trackId, int clipIndex, NotaNote[] notes, bool live)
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
            RequireTrack(trackId).Clips.SetNotes(clipIndex, mapped, live);
        }
        catch (Nota.Engine.EngineException error) { throw ToApplicationError(error); }
        finally
        {
            if (rented is not null) ArrayPool<EngineMidiNote>.Shared.Return(rented);
        }
    }

    /// <summary>Currently-pressed live-input pitches (computer keyboard + MIDI), independent of
    /// track routing. Returns the count written into <paramref name="outNotes"/>.</summary>
    public int LiveHeldNotes(int[] outNotes)
    { ThrowIfDisposed(); return _engine.Midi.ReadLiveHeldNotes(outNotes); }

    /// <summary>Reads all notes of a MIDI clip.</summary>
    public NotaNote[] GetClipNotes(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return Array.Empty<NotaNote>();
        EngineMidiNote[] notes = track.Clips.GetNotes(clipIndex);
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

    public int CreateNoteExpression(NotaExprPoint[] points)
    {
        ThrowIfDisposed();
        if (points.Length == 0) return 0;
        EngineExpressionPoint[]? rented = null;
        Span<EngineExpressionPoint> mapped = points.Length <= 64
            ? stackalloc EngineExpressionPoint[points.Length]
            : (rented = ArrayPool<EngineExpressionPoint>.Shared.Rent(points.Length)).AsSpan(0, points.Length);
        try
        {
            for (int i = 0; i < points.Length; i++)
                mapped[i] = new EngineExpressionPoint((int)points[i].Dim, points[i].Beat, points[i].Value);
            return _engine.Midi.CreateNoteExpression(mapped);
        }
        finally
        {
            if (rented is not null) ArrayPool<EngineExpressionPoint>.Shared.Return(rented);
        }
    }

    public NotaExprPoint[] GetNoteExpression(int exprId)
    {
        ThrowIfDisposed();
        if (exprId <= 0) return Array.Empty<NotaExprPoint>();
        EngineExpressionPoint[] points = _engine.Midi.GetNoteExpression(exprId);
        if (points.Length == 0) return Array.Empty<NotaExprPoint>();
        var result = new NotaExprPoint[points.Length];
        for (int i = 0; i < points.Length; i++)
            result[i] = new NotaExprPoint((NoteExpressionDim)points[i].Dimension, points[i].Beat, points[i].Value);
        return result;
    }

    // --- Audio persistence (M7-6b) -----------------------------------------

    /// <summary>Full geometry of an audio clip. False if the clip at that index isn't audio.</summary>
    public bool HasRetainedAudioTiming(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Clips.HasRetainedAudioTiming(clipIndex); }

    public int GetRetainedWarpPeaks(int trackId, int clipIndex, double from, double to, float[] peaks, int count, float[] rms)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Clips.ReadRetainedWarpPeaks(clipIndex, from, to, peaks, count, rms) : 0; }

    public bool TryGetRetainedAudioTiming(int trackId, int clipIndex, out RetainedAudioTiming timing, out AutomationPoint[] points)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.Clips.TryGetRetainedAudioTiming(clipIndex, out var engineTiming, out var enginePoints))
        {
            timing = new RetainedAudioTiming(engineTiming.OriginalStartBeat, engineTiming.FlatBpm,
                engineTiming.StartSeconds, engineTiming.EndSeconds);
            points = FromEnginePoints(enginePoints);
            return true;
        }
        timing = default;
        points = Array.Empty<AutomationPoint>();
        return false;
    }

    public bool RestoreRetainedAudioTiming(int trackId, int clipIndex, RetainedAudioTiming timing, AutomationPoint[] points)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return false;
        bool ok = false;
        var engineTiming = new EngineRetainedAudioTiming(timing.OriginalStartBeat, timing.FlatBpm, timing.StartSeconds, timing.EndSeconds);
        WithEnginePoints(points, mapped => ok = track.Clips.RestoreRetainedAudioTiming(clipIndex, engineTiming, mapped));
        return ok;
    }

    public bool TryGetAudioClipInfo(int trackId, int clipIndex, out NotaAudioClipInfo info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.Clips.TryGetAudioClipInfo(clipIndex, out var engineInfo))
        {
            info = new NotaAudioClipInfo
            {
                StartBeat = engineInfo.StartBeat,
                SourceOffsetFrames = engineInfo.SourceOffsetFrames,
                LengthFrames = engineInfo.LengthFrames,
                Gain = engineInfo.Gain,
                SampleId = engineInfo.SampleId,
                PitchSemitones = engineInfo.PitchSemitones,
                WarpEnabled = engineInfo.WarpEnabled ? 1 : 0,
                WarpMode = (int)engineInfo.WarpMode,
                WarpBeats = engineInfo.WarpBeats,
                WarpPlayStart = engineInfo.WarpPlayStart,
                WarpPlayEnd = engineInfo.WarpPlayEnd,
                Reversed = engineInfo.Reversed ? 1 : 0,
            };
            return true;
        }
        info = default;
        return false;
    }

    /// <summary>Adds an audio clip restoring its source offset/length/gain. Returns clip index or -1.</summary>
    public int AddAudioClipEx(int trackId, string path, double startBeat, double sourceOffsetFrames, long lengthFrames, float gain)
    {
        ThrowIfDisposed();
        int c = TryTrack(trackId) is { } track ? track.Clips.AddAudio(path, startBeat, sourceOffsetFrames, lengthFrames, gain) : -1;
        RememberClipSource(trackId, c, path);
        return c;
    }

    /// <summary>Decoded-sample metadata by id. False if the id isn't found in the live graph.</summary>
    public bool TryGetSampleInfo(long sampleId, out NotaSampleInfo info)
    {
        ThrowIfDisposed();
        if (_engine.Audio.TryGetSampleInfo(sampleId, out var engineInfo))
        {
            info = new NotaSampleInfo { Channels = engineInfo.Channels, Frames = engineInfo.Frames, SampleRate = engineInfo.SampleRate };
            return true;
        }
        info = default;
        return false;
    }

    /// <summary>Reads a sample's full interleaved float data (empty if the id isn't found).</summary>
    public float[] ReadSample(long sampleId)
    { ThrowIfDisposed(); return _engine.Audio.ReadSample(sampleId); }

    /// <summary>Built-in Sampler settings. False if the track's instrument isn't a Sampler.</summary>
    public bool TryGetSamplerInfo(int trackId, out NotaSamplerInfo info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.TryGetSamplerInfo(out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }

    /// <summary>Adds an instrument track with the built-in Nota Grain synth. Returns its id.</summary>
    public int AddGrainSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.GrainSynth, "Failed to add Grain synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Flux vector-morph synth. Returns its id.</summary>
    public int AddFluxSynthTrack() => AddInstrumentTrackOf(EngineInstrumentKind.FluxSynth, "Failed to add Flux synth track.");

    /// <summary>Adds an instrument track with the built-in Nota Rhythm drum machine. Returns its id.</summary>
    public int AddRhythmTrack() => AddInstrumentTrackOf(EngineInstrumentKind.RhythmMachine, "Failed to add Rhythm track.");

    /// <summary>Adds an instrument track with the built-in Nota Monolith mono synth. Returns its id.</summary>
    public int AddMonolithTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Monolith, "Failed to add Monolith track.");

    /// <summary>Adds an instrument track with the built-in Nota Pentad poly synth. Returns its id.</summary>
    public int AddPentadTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Pentad, "Failed to add Pentad track.");

    /// <summary>Adds an instrument track with the built-in Nota Consort paraphonic synth. Returns its id.</summary>
    public int AddConsortTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Consort, "Failed to add Consort track.");

    /// <summary>Adds an instrument track with the built-in Nota Keys electric piano. Returns its id.</summary>
    public int AddKeysTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Keys, "Failed to add Keys track.");

    /// <summary>Adds an instrument track with the built-in Nota Mosaic (empty until a program is set). Returns its id.</summary>
    public int AddMosaicTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Mosaic, "Failed to add Mosaic track.");

    /// <summary>Adds an instrument track with the built-in Nota Twin morphing poly. Returns its id.</summary>
    public int AddTwinTrack() => AddInstrumentTrackOf(EngineInstrumentKind.Twin, "Failed to add Twin track.");

    public bool MosaicSetProgram(int trackId, string text, bool undoable = true)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SetMosaicProgram(text, undoable) ?? false;
    }

    public string MosaicProgram(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.GetMosaicProgram() ?? "";
    }

    public bool TryGetMosaicStatus(int trackId, out NotaMosaicStatus status)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.TryGetMosaicStatus(out var value))
        {
            status = ToAppMosaicStatus(value);
            return true;
        }
        status = default;
        return false;
    }

    public long MosaicZoneSampleId(int trackId, int zone)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.GetMosaicZoneSampleId(zone) ?? 0;
    }

    /// <summary>Sets a named root Nota Mosaic's sample references resolve against
    /// ("samples:Downloaded/x.wav" → &lt;root&gt;/Downloaded/x.wav). Process-wide.</summary>
    public static void SetPathRoot(string name, string path) => Nota.Engine.Engine.SetSamplePathRoot(name, path);

    /// <summary>Decodes up to <paramref name="maxSeconds"/> of a file's head as mono; null on failure.</summary>
    public static float[]? DecodeMono(string path, double maxSeconds, out double sampleRate)
        => Nota.Engine.AudioMedia.DecodeMono(path, maxSeconds, out sampleRate);

    /// <summary>UI editing channel for the track's instrument (e.g. Nota Rhythm step patterns).</summary>
    public void InstrumentAction(int trackId, int id, int iarg, float farg)
    {
        ThrowIfDisposed();
        TryTrack(trackId)?.SendInstrumentAction(id, iarg, farg);
    }

    public bool SetInstrumentStateUndoable(int trackId, byte[] data)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SetInstrumentStateUndoable(data) ?? false;
    }

    public bool SetTrackGrainSample(int trackId, string path, int rootNote = 60)
    {
        ThrowIfDisposed();
        bool ok = TryTrack(trackId)?.SetGrainSample(path, rootNote) ?? false;
        if (ok && TryGetGrainInfo(trackId, out var info)) RememberSampleName(info.SampleId, path, keepBundleCopy: true);
        return ok;
    }

    public bool SetTrackGrainRoot(int trackId, int rootNote)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SetGrainRoot(rootNote) ?? false;
    }

    public bool TryGetGrainInfo(int trackId, out NotaSamplerInfo info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.TryGetGrainInfo(out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }

    private Nota.Engine.RhythmMachine? FindRhythm(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Rhythm;
    }

    public bool SetRhythmVoiceSample(int trackId, int voice, string path)
    {
        ThrowIfDisposed();
        bool ok = TryTrack(trackId)?.Rhythm.SetVoiceSample(voice, path) ?? false;
        if (ok && TryGetRhythmVoiceInfo(trackId, voice, out var vi)) RememberSampleName(vi.SampleId, path);
        return ok;
    }
    public bool TryGetRhythmVoiceInfo(int trackId, int voice, out NotaSamplerInfo info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.Rhythm.TryGetVoiceInfo(voice, out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }
    public int RhythmVoiceSource(int trackId, int voice)
        => FindRhythm(trackId)?.GetVoiceSource(voice) ?? -1;

    public int RhythmVoiceDeviceCount(int trackId, int voice)
        => FindRhythm(trackId)?.GetVoiceDeviceCount(voice) ?? 0;
    public int RhythmAddVoiceDevice(int trackId, int voice, int kind)
        => FindRhythm(trackId)?.AddVoiceDevice(voice, kind) ?? -1;
    public bool RhythmRemoveVoiceDevice(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.RemoveVoiceDevice(voice, dev) ?? false;
    public void RhythmMoveVoiceDevice(int trackId, int voice, int from, int to)
        => FindRhythm(trackId)?.MoveVoiceDevice(voice, from, to);
    public string RhythmVoiceDeviceName(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.GetVoiceDeviceName(voice, dev) ?? "";
    public int RhythmVoiceDeviceBuiltinKind(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.GetVoiceDeviceBuiltinKind(voice, dev) ?? -1;
    public int RhythmVoiceDeviceParamCount(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.GetVoiceDeviceParameterCount(voice, dev) ?? 0;
    public string RhythmVoiceDeviceParamName(int trackId, int voice, int dev, int param)
        => FindRhythm(trackId)?.GetVoiceDeviceParameterName(voice, dev, param) ?? "";
    public float RhythmVoiceDeviceParamMin(int trackId, int voice, int dev, int param)
        => FindRhythm(trackId)?.GetVoiceDeviceParameterMin(voice, dev, param) ?? 0;
    public float RhythmVoiceDeviceParamMax(int trackId, int voice, int dev, int param)
        => FindRhythm(trackId)?.GetVoiceDeviceParameterMax(voice, dev, param) ?? 1f;
    public float RhythmVoiceDeviceParamGet(int trackId, int voice, int dev, int param)
        => FindRhythm(trackId)?.GetVoiceDeviceParameter(voice, dev, param) ?? 0;
    public void RhythmVoiceDeviceParamSet(int trackId, int voice, int dev, int param, float value)
        => FindRhythm(trackId)?.SetVoiceDeviceParameter(voice, dev, param, value);
    public bool RhythmVoiceDeviceBypassed(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.IsVoiceDeviceBypassed(voice, dev) ?? false;
    public void RhythmSetVoiceDeviceBypassed(int trackId, int voice, int dev, bool bypassed)
        => FindRhythm(trackId)?.SetVoiceDeviceBypassed(voice, dev, bypassed);
    public float RhythmVoiceDeviceGainReduction(int trackId, int voice, int dev)
        => FindRhythm(trackId)?.GetVoiceDeviceGainReduction(voice, dev) ?? 0;
    public int RhythmVoiceDeviceScope(int trackId, int voice, int dev, float[] outSamples, int maxSamples)
        => FindRhythm(trackId)?.ReadVoiceDeviceScope(voice, dev, outSamples, maxSamples) ?? 0;
    public int RhythmVoiceDeviceLayerWave(int trackId, int voice, int dev, int layer, float[] outSamples, int maxSamples)
        => FindRhythm(trackId)?.ReadVoiceDeviceLayerWave(voice, dev, layer, outSamples, maxSamples) ?? 0;
    public void RhythmVoiceDeviceAction(int trackId, int voice, int dev, int id, int iarg, float farg)
        => FindRhythm(trackId)?.SendVoiceDeviceAction(voice, dev, id, iarg, farg);
    public string RhythmVoiceDeviceText(int trackId, int voice, int dev, int id)
        => FindRhythm(trackId)?.GetVoiceDeviceText(voice, dev, id) ?? "";
    public string RhythmKitName(int trackId)
        => FindRhythm(trackId)?.KitName ?? "";
    public void RhythmSetKitName(int trackId, string name)
    {
        if (FindRhythm(trackId) is { } rhythm)
            rhythm.KitName = name;
    }
    public string RhythmMacroName(int trackId, int macro)
        => FindRhythm(trackId)?.GetMacroName(macro) ?? "";
    public void RhythmSetMacroName(int trackId, int macro, string name)
        => FindRhythm(trackId)?.SetMacroName(macro, name);
    public int RhythmAddMacroMapping(int trackId, int macro, int voice, int device, int param, float lo, float hi)
        => FindRhythm(trackId)?.AddMacroMapping(macro, voice, device, param, lo, hi) ?? -1;
    public int RhythmMacroMappingCount(int trackId)
        => FindRhythm(trackId)?.MacroMappingCount ?? 0;
    public bool RhythmTryGetMacroMapping(int trackId, int index, out RackMacroMapping mapping, out int curve)
    {
        if (FindRhythm(trackId) is { } rhythm && rhythm.TryGetMacroMapping(index, out var value, out curve))
        {
            mapping = new RackMacroMapping(value.Macro, value.Chain, value.Device, value.Parameter, value.RangeMin, value.RangeMax);
            return true;
        }
        mapping = default;
        curve = 0;
        return false;
    }
    public bool RhythmRemoveMacroMapping(int trackId, int index)
        => FindRhythm(trackId)?.RemoveMacroMapping(index) ?? false;
    public bool RhythmSetMacroMappingRange(int trackId, int index, float lo, float hi)
        => FindRhythm(trackId)?.SetMacroMappingRange(index, lo, hi) ?? false;
    public bool RhythmSetMacroMappingCurve(int trackId, int index, int curve)
        => FindRhythm(trackId)?.SetMacroMappingCurve(index, curve) ?? false;
    public void RhythmClearMacros(int trackId)
        => FindRhythm(trackId)?.ClearMacros();

    public int GrainPlayPositions(int trackId, float[] outPos)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ReadGrainPlayPositions(outPos) ?? 0;
    }

    public int InstrumentVoiceCount(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ActiveVoiceCount ?? -1;
    }

    public int InstrumentHeldNotes(int trackId, int[] outNotes)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ReadHeldNotes(outNotes) ?? 0;
    }

    public int InstrumentScope(int trackId, float[] outv)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ReadInstrumentScope(outv) ?? 0;
    }

    public int InstrumentOutput(int trackId, float[] outv)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ReadInstrumentOutput(outv) ?? 0;
    }

    // ---- External MIDI (specs/115) -------------------------------------------------------------

    /// <summary>Adds an instrument track with External MIDI (no destination yet). Returns its id.</summary>
    public int AddExternalMidiTrack() => AddInstrumentTrackOf(EngineInstrumentKind.ExternalMidi, "Failed to add External MIDI track.");

    public bool SetExternalMidi(int trackId, string outputUid, int channel, string outputName = "", string roleId = "")
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.SetExternalMidi(outputUid, channel, outputName, roleId) ?? false;
    }

    public ExternalMidiDestination? GetExternalMidi(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.GetExternalMidi() is { } destination
            ? new ExternalMidiDestination(destination.OutputUid, destination.Channel, destination.OutputName, destination.RoleId)
            : null;
    }

    public int ExternalMidiStatus(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ExternalMidiStatus ?? -1;
    }

    public uint ExternalMidiDropped(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.ExternalMidiDropped ?? 0;
    }

    public IReadOnlyList<MidiOutputRole> MidiRoles()
    {
        ThrowIfDisposed();
        return _engine.Midi.GetRoles().Select(static role =>
            new MidiOutputRole(role.Id, role.Name, role.OutputUid ?? "", role.OutputName ?? "")).ToArray();
    }

    public bool SetMidiRoles(IReadOnlyList<MidiOutputRole> roles)
    {
        ThrowIfDisposed();
        return _engine.Midi.SetRoles(roles.Select(static role =>
            new Nota.Engine.MidiRoleInfo(role.Id, role.Name, role.OutputUid, role.OutputName)).ToArray());
    }

    public bool RebindMidiRole(string roleId, string outputUid, string outputName)
    {
        ThrowIfDisposed();
        return _engine.Midi.RebindRole(roleId, outputUid, outputName);
    }
}
