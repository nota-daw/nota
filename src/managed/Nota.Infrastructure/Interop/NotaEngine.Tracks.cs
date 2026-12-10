// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using EngineClipCollection = Nota.Engine.ClipCollection;
using EngineTrack = Nota.Engine.Track;
using NativeMidiNote = Nota.Engine.Interop.NativeMidiNote;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Tracks & clips ----------------------------------------------------

    /// <summary>Adds an audio track. Returns its id (&gt; 0).</summary>
    public int AddAudioTrack()
    {
        ThrowIfDisposed();
        var id = _engine.Tracks.AddAudioId();
        if (id <= 0) throw new NotaEngineException("Failed to add track.");
        return id;
    }

    /// <summary>Loads a WAV/FLAC/MP3 and places it at startBeat. Returns the clip index, or -1 on failure.</summary>
    public int AddAudioClip(int trackId, string path, double startBeat)
    {
        ThrowIfDisposed();
        int c = EngineClipCollection.AddAudio(_engine, trackId, path, startBeat);
        RememberClipSource(trackId, c, path);
        return c;
    }

    public void SetTrackVolume(int trackId, float volume) { ThrowIfDisposed(); Check(NativeMethods.SetTrackVolume(_handle, trackId, volume)); }
    public void SetTrackPan(int trackId, float pan)
    {
        ThrowIfDisposed();
        CheckEngineResult(EngineTrack.SetPan(_engine, trackId, pan));
    }
    public void SetTrackMute(int trackId, bool mute) { ThrowIfDisposed(); Check(NativeMethods.SetTrackMute(_handle, trackId, mute ? 1 : 0)); }
    public void SetTrackCue(int trackId, bool on) { ThrowIfDisposed(); NativeMethods.SetTrackCue(_handle, trackId, on ? 1 : 0); }
    public bool GetTrackCue(int trackId) { ThrowIfDisposed(); return NativeMethods.GetTrackCue(_handle, trackId) == 1; }
    public void SetTrackSolo(int trackId, bool solo) { ThrowIfDisposed(); Check(NativeMethods.SetTrackSolo(_handle, trackId, solo ? 1 : 0)); }
    public int TrackCount { get { ThrowIfDisposed(); return _engine.Tracks.Count; } }

    /// <summary>Duplicate a track (deep copy) after the source; returns the new id or -1.</summary>
    public int DuplicateTrack(int trackId) { ThrowIfDisposed(); return NativeMethods.DuplicateTrack(_handle, trackId); }
    /// <summary>A new last track built like <paramref name="trackId"/>: its instrument, devices,
    /// mixer and sends, but no clips, Session clips or automation (#301). New id, or -1 for an
    /// unknown id, a return, a group, or an instrument / device that didn't copy. One undo step.</summary>
    public int AddTrackLike(int trackId) { ThrowIfDisposed(); return NativeMethods.AddTrackLike(_handle, trackId); }
    /// <summary>Remove a track. False if the id is unknown.</summary>
    public bool RemoveTrack(int trackId) { ThrowIfDisposed(); return NativeMethods.RemoveTrack(_handle, trackId) == NativeMethods.NotaResult.Ok; }
    /// <summary>Reorder a non-return track to toIndex within the regular track list.</summary>
    public void MoveTrack(int trackId, int toIndex) { ThrowIfDisposed(); NativeMethods.MoveTrack(_handle, trackId, toIndex); }
    /// <summary>Add an empty top-level group (submix) track. Returns its id.</summary>
    public int AddGroupTrack() { ThrowIfDisposed(); return NativeMethods.AddGroupTrack(_handle); }
    /// <summary>Group the given tracks under a new group track; returns the group id (or -1).</summary>
    public int CreateGroup(int[] trackIds) { ThrowIfDisposed(); return trackIds is { Length: > 0 } ? NativeMethods.CreateGroup(_handle, trackIds, trackIds.Length) : -1; }
    /// <summary>Dissolve a group; its children reparent up one level.</summary>
    public void Ungroup(int groupId) { ThrowIfDisposed(); NativeMethods.Ungroup(_handle, groupId); }
    /// <summary>Move a track into groupId (-1 = top-level). Rejects cycles/returns.</summary>
    public void SetTrackGroup(int trackId, int groupId) { ThrowIfDisposed(); NativeMethods.SetTrackGroup(_handle, trackId, groupId); }

    /// <summary>Duplicates a set of tracks (a group brings its children) after the set's last
    /// member, as one undo step. Returns the new ids in engine order (empty on failure).</summary>
    public int[] DuplicateTracks(int[] trackIds)
    {
        ThrowIfDisposed();
        if (trackIds is not { Length: > 0 }) return Array.Empty<int>();
        var buf = new int[TrackCount + 1];   // a copy can't outnumber the existing tracks
        int n = NativeMethods.DuplicateTracks(_handle, trackIds, trackIds.Length, buf, buf.Length);
        return n > 0 ? buf[..Math.Min(n, buf.Length)] : Array.Empty<int>();
    }

    /// <summary>Removes a set of tracks (a group takes its children) as one undo step.</summary>
    public bool RemoveTracks(int[] trackIds)
    {
        ThrowIfDisposed();
        return trackIds is { Length: > 0 }
            && NativeMethods.RemoveTracks(_handle, trackIds, trackIds.Length) == NativeMethods.NotaResult.Ok;
    }

    // --- Send / return buses (M6-1) ----------------------------------------

    /// <summary>Adds a return (aux) effect bus. Returns the track id (>0), or 0 if all return slots are used.</summary>
    public int AddReturnTrack() { ThrowIfDisposed(); return NativeMethods.AddReturnTrack(_handle); }
    /// <summary>Post-fader send level (0 = off) from a track to return bus `bus`.</summary>
    public void SetTrackSend(int trackId, int bus, float level) { ThrowIfDisposed(); Check(NativeMethods.SetTrackSend(_handle, trackId, bus, level)); }
    public float GetTrackSend(int trackId, int bus) { ThrowIfDisposed(); return NativeMethods.GetTrackSend(_handle, trackId, bus); }
    /// <summary>Number of return buses currently in the graph.</summary>
    public int ReturnTrackCount { get { ThrowIfDisposed(); return NativeMethods.ReturnTrackCount(_handle); } }
    /// <summary>Bus slot for a return track (>=0), or -1 if the track is not a return.</summary>
    public int TrackReturnIndex(int trackId) { ThrowIfDisposed(); return NativeMethods.TrackReturnIndex(_handle, trackId); }

    // --- Arrangement geometry (M4) -----------------------------------------

    /// <summary>Track summary at <paramref name="index"/> (0..TrackCount-1).</summary>
    public bool TryGetTrackInfo(int index, out NotaTrackInfo info)
    {
        ThrowIfDisposed();
        bool available = _engine.Tracks.TryGetInfo(index, out var value);
        info = new NotaTrackInfo
        {
            Id = value.Id, Type = value.Kind, ClipCount = value.ClipCount, Muted = value.Muted,
            Soloed = value.Soloed, Armed = value.Armed, Volume = value.Volume, Pan = value.Pan, GroupId = value.GroupId,
        };
        return available;
    }

    /// <summary>Clip geometry for clip <paramref name="clipIndex"/> on a track.</summary>
    public bool TryGetClipInfo(int trackId, int clipIndex, out NotaClipInfo info)
    {
        ThrowIfDisposed();
        return NativeMethods.GetClipInfo(_handle, trackId, clipIndex, out info) != 0;
    }

    // --- Clip editing (M4-2) -----------------------------------------------

    /// <summary>Moves a clip to a new (snapped) start beat.</summary>
    public void MoveClip(int trackId, int clipIndex, double newStartBeat)
    { ThrowIfDisposed(); Check(NativeMethods.ClipMove(_handle, trackId, clipIndex, newStartBeat)); }

    /// <summary>Moves a clip to another same-type track (instrument→instrument or audio→audio, atomic). Same-track == MoveClip.</summary>
    public void MoveClipToTrack(int srcTrackId, int clipIndex, int destTrackId, double newStartBeat)
    { ThrowIfDisposed(); Check(NativeMethods.ClipMoveToTrack(_handle, srcTrackId, clipIndex, destTrackId, newStartBeat)); }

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
        var t = new int[moves.Length]; var c = new int[moves.Length]; var d = new int[moves.Length]; var s = new double[moves.Length];
        for (int i = 0; i < moves.Length; i++) (t[i], c[i], d[i], s[i]) = moves[i];
        var result = edit switch
        {
            ClipBlockEdit.Copy => NativeMethods.ClipsBlockCopyAt(_handle, t, c, d, s, moves.Length),
            ClipBlockEdit.Link => NativeMethods.ClipsBlockLinkAt(_handle, t, c, d, s, moves.Length),
            _ => NativeMethods.ClipsBlockMove(_handle, t, c, d, s, moves.Length),
        };
        return result == NativeMethods.NotaResult.Ok;
    }

    /// <summary>Trims/resizes a clip to a new start + length in beats.</summary>
    public void TrimClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    { ThrowIfDisposed(); Check(NativeMethods.ClipTrim(_handle, trackId, clipIndex, newStartBeat, newLengthBeats)); }

    public bool StretchMidiClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipStretchMidi(_handle, trackId, clipIndex, newStartBeat, newLengthBeats) == NativeMethods.NotaResult.Ok;
    }

    public void ResizeAudioClip(int trackId, int clipIndex, double newStartBeat, double newLengthBeats)
    { ThrowIfDisposed(); Check(NativeMethods.ClipResizeAudio(_handle, trackId, clipIndex, newStartBeat, newLengthBeats)); }

    /// <summary>Sets an unwarped audio clip's source region (clip Start/End); no-op on warped clips.</summary>
    public void SetClipSourceRegion(int trackId, int clipIndex, double offsetFrames, long lengthFrames)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetSourceRegion(_handle, trackId, clipIndex, offsetFrames, lengthFrames)); }

    /// <summary>Trims a warped clip's played window (beats over the warp); no-op on unwarped clips.</summary>
    public void SetClipWarpTrim(int trackId, int clipIndex, double playStart, double playEnd)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetWarpTrim(_handle, trackId, clipIndex, playStart, playEnd)); }

    /// <summary>Sets an audio clip's linear playback gain (runtime).</summary>
    public void SetClipGain(int trackId, int clipIndex, float gain)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetGain(_handle, trackId, clipIndex, gain)); }

    public ClipAdsr GetClipAdsr(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipGetAdsr(_handle, trackId, clipIndex, out var a) != 0 ? a : ClipAdsr.Identity;
    }

    public void SetClipAdsr(int trackId, int clipIndex, ClipAdsr adsr)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetAdsr(_handle, trackId, clipIndex, in adsr)); }

    /// <summary>Clip deactivate (key 0): an inactive clip stays on the timeline but plays
    /// nothing (audio or MIDI). Works on audio and instrument tracks.</summary>
    public void SetClipActive(int trackId, int clipIndex, bool active)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetActive(_handle, trackId, clipIndex, active ? 1 : 0)); }

    /// <summary>Sets an audio clip's varispeed transpose in semitones (runtime).</summary>
    public void SetClipPitch(int trackId, int clipIndex, float semitones)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetPitch(_handle, trackId, clipIndex, semitones)); }

    /// <summary>Reverses an audio clip: the played region is read back-to-front. Nothing is
    /// re-rendered (the sample and any warp cache stay in file order), so this is as cheap
    /// as a gain change.</summary>
    public void SetClipReverse(int trackId, int clipIndex, bool reversed)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetReverse(_handle, trackId, clipIndex, reversed ? 1 : 0)); }

    /// <summary>Enables/disables warp and picks the mode (rebuilds the stretch cache).</summary>
    public void SetClipWarp(int trackId, int clipIndex, bool enabled, int mode)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetWarp(_handle, trackId, clipIndex, enabled ? 1 : 0, mode)); }

    /// <summary>Sets a warped clip's target musical length in beats.</summary>
    public void SetClipWarpLength(int trackId, int clipIndex, double beats)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetWarpLength(_handle, trackId, clipIndex, beats)); }

    /// <summary>Detects the clip's source tempo, enables warp, and snaps its length
    /// to the beat grid so it conforms to the project BPM. Returns the detected BPM
    /// (0 when detection fails and the clip is left unchanged).</summary>
    public double AutoWarpClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipAutoWarp(_handle, trackId, clipIndex); }

    /// <summary>Beats-mode warp: detects transients and pins a grid-snapped marker at
    /// each hit so percussion locks tightly to the grid. Returns detected BPM (0 = failed).</summary>
    public double BeatWarpClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipBeatWarp(_handle, trackId, clipIndex); }

    /// <summary>Project load: when set, warp edits skip the (heavy) stretch so applying a
    /// project stays fast; the caches are then filled by <see cref="WarpBuildStep"/>.</summary>
    public void SetDeferWarpBuild(bool defer)
    { ThrowIfDisposed(); NativeMethods.SetDeferWarpBuild(_handle, defer ? 1 : 0); }

    /// <summary>Builds ~<paramref name="maxFrames"/> device frames of warped audio into the
    /// deferred caches; returns the frames of warped audio still needing a cache (0 = done).</summary>
    public long WarpBuildStep(int maxFrames)
    { ThrowIfDisposed(); return NativeMethods.WarpBuildStep(_handle, maxFrames); }

    /// <summary>Frames of warped audio still needing a cache (progress denominator).</summary>
    public long WarpBuildRemaining
    { get { ThrowIfDisposed(); return NativeMethods.WarpBuildRemaining(_handle); } }

    /// <summary>Background warp build: installs a finished cache, starts the next stale clip on
    /// a worker thread. Never blocks; returns frames still needing a cache (0 = done).</summary>
    public long WarpBuildPoll()
    { ThrowIfDisposed(); return NativeMethods.WarpBuildPoll(_handle); }

    /// <summary>Per-clip volume envelope (0..1, clip-local beats).</summary>
    public AutomationPoint[] GetClipVolumeEnvelope(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        int count = NativeMethods.ClipVolumeEnvGet(_handle, trackId, clipIndex, null, 0);
        if (count == 0) return System.Array.Empty<AutomationPoint>();
        var buf = new AutomationPoint[count];
        int written = NativeMethods.ClipVolumeEnvGet(_handle, trackId, clipIndex, buf, count);
        return written == count ? buf : buf[..written];
    }

    public void SetClipVolumeEnvelope(int trackId, int clipIndex, AutomationPoint[] points)
    { ThrowIfDisposed(); Check(NativeMethods.ClipVolumeEnvSet(_handle, trackId, clipIndex, points, points.Length)); }

    /// <summary>Per-clip pan envelope (-1..1, clip-local beats).</summary>
    public AutomationPoint[] GetClipPanEnvelope(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        int count = NativeMethods.ClipPanEnvGet(_handle, trackId, clipIndex, null, 0);
        if (count == 0) return System.Array.Empty<AutomationPoint>();
        var buf = new AutomationPoint[count];
        int written = NativeMethods.ClipPanEnvGet(_handle, trackId, clipIndex, buf, count);
        return written == count ? buf : buf[..written];
    }

    public void SetClipPanEnvelope(int trackId, int clipIndex, AutomationPoint[] points)
    { ThrowIfDisposed(); Check(NativeMethods.ClipPanEnvSet(_handle, trackId, clipIndex, points, points.Length)); }

    /// <summary>MIDI clip envelope (velocity or volume; 0..1, clip-local beats).</summary>
    public AutomationPoint[] GetMidiClipEnvelope(int trackId, int clipIndex, MidiClipEnvelope kind)
    {
        ThrowIfDisposed();
        int count = NativeMethods.MidiClipEnvGet(_handle, trackId, clipIndex, (int)kind, null, 0);
        if (count == 0) return System.Array.Empty<AutomationPoint>();
        var buf = new AutomationPoint[count];
        int written = NativeMethods.MidiClipEnvGet(_handle, trackId, clipIndex, (int)kind, buf, count);
        return written == count ? buf : buf[..written];
    }

    public void SetMidiClipEnvelope(int trackId, int clipIndex, MidiClipEnvelope kind, AutomationPoint[] points)
    { ThrowIfDisposed(); Check(NativeMethods.MidiClipEnvSet(_handle, trackId, clipIndex, (int)kind, points, points.Length)); }

    /// <summary>The controllers a MIDI clip holds curves for (specs/020).</summary>
    public int[] GetMidiClipControllers(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        int count = NativeMethods.MidiClipCtlList(_handle, trackId, clipIndex, null, 0);
        if (count == 0) return System.Array.Empty<int>();
        var buf = new int[count];
        int written = NativeMethods.MidiClipCtlList(_handle, trackId, clipIndex, buf, count);
        return written == count ? buf : buf[..written];
    }

    public AutomationPoint[] GetMidiClipController(int trackId, int clipIndex, int ctl)
    {
        ThrowIfDisposed();
        int count = NativeMethods.MidiClipCtlGet(_handle, trackId, clipIndex, ctl, null, 0);
        if (count == 0) return System.Array.Empty<AutomationPoint>();
        var buf = new AutomationPoint[count];
        int written = NativeMethods.MidiClipCtlGet(_handle, trackId, clipIndex, ctl, buf, count);
        return written == count ? buf : buf[..written];
    }

    public void SetMidiClipController(int trackId, int clipIndex, int ctl, AutomationPoint[] points)
    { ThrowIfDisposed(); Check(NativeMethods.MidiClipCtlSet(_handle, trackId, clipIndex, ctl, points, points.Length)); }

    public int[] GetSessionControllers(int trackId, int scene)
    {
        ThrowIfDisposed();
        int count = NativeMethods.SessionCtlList(_handle, trackId, scene, null, 0);
        if (count == 0) return System.Array.Empty<int>();
        var buf = new int[count];
        int written = NativeMethods.SessionCtlList(_handle, trackId, scene, buf, count);
        return written == count ? buf : buf[..written];
    }

    public AutomationPoint[] GetSessionController(int trackId, int scene, int ctl)
    {
        ThrowIfDisposed();
        int count = NativeMethods.SessionCtlGet(_handle, trackId, scene, ctl, null, 0);
        if (count == 0) return System.Array.Empty<AutomationPoint>();
        var buf = new AutomationPoint[count];
        int written = NativeMethods.SessionCtlGet(_handle, trackId, scene, ctl, buf, count);
        return written == count ? buf : buf[..written];
    }

    public void SetSessionController(int trackId, int scene, int ctl, AutomationPoint[] points)
    { ThrowIfDisposed(); Check(NativeMethods.SessionCtlSet(_handle, trackId, scene, ctl, points, points.Length)); }

    /// <summary>Replaces a warped clip's source↔beat markers (≥2; sorted internally).</summary>
    public void SetClipWarpMarkers(int trackId, int clipIndex, double[] srcFrames, double[] beats)
    { ThrowIfDisposed(); Check(NativeMethods.ClipSetWarpMarkers(_handle, trackId, clipIndex, srcFrames, beats, srcFrames.Length)); }

    /// <summary>Reads a warped clip's markers into the buffers; returns the total count.</summary>
    public int GetClipWarpMarkers(int trackId, int clipIndex, double[] outSrc, double[] outBeat)
    { ThrowIfDisposed(); return NativeMethods.ClipGetWarpMarkers(_handle, trackId, clipIndex, outSrc, outBeat, outSrc.Length); }

    /// <summary>Splits a clip at an absolute beat. Returns the new clip index, or -1.</summary>
    public int SplitClip(int trackId, int clipIndex, double atBeat)
    { ThrowIfDisposed(); return NativeMethods.ClipSplit(_handle, trackId, clipIndex, atBeat); }

    /// <summary>Duplicates a clip immediately after itself. Returns the new clip index, or -1.</summary>
    public int DuplicateClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipDuplicate(_handle, trackId, clipIndex); }

    /// <summary>Deletes a clip from its track.</summary>
    public void DeleteClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); Check(NativeMethods.ClipDelete(_handle, trackId, clipIndex)); }

    /// <summary>Deletes a clip, returning false when the engine rejects the index (stale selection)
    /// instead of throwing.</summary>
    public bool TryDeleteClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipDelete(_handle, trackId, clipIndex) == NativeMethods.NotaResult.Ok; }

    /// <summary>Deletes clip content in [start,end) across the given tracks, splitting at the
    /// range edges. One undo step, no ripple. False when nothing was affected.</summary>
    public bool DeleteClipsInRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return NativeMethods.ClipsDeleteRange(_handle, trackIds, trackIds.Length, start, end) == NativeMethods.NotaResult.Ok; }

    /// <summary>Duplicates the [start,end) slice of the given tracks to [end, end+len). Returns
    /// the range length (&gt;0) so the caller can move the selection onto the copy, or 0 on no-op.</summary>
    public double DuplicateRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); double r = NativeMethods.ClipsDuplicateRange(_handle, trackIds, trackIds.Length, start, end); return r > 0 ? r : 0; }

    /// <summary>Insert Silence / Duplicate Time: opens a len-beat gap at `at` across every track
    /// and the master (clips and automation after it move right); duplicate fills it with a copy
    /// of [at-len, at). One undo step. False when nothing moved.</summary>
    public bool InsertTime(double at, double len, bool duplicate)
    { ThrowIfDisposed(); return NativeMethods.ArrangementInsertTime(_handle, at, len, duplicate ? 1 : 0) == NativeMethods.NotaResult.Ok; }

    /// <summary>Splits the given tracks' clips at both [start] and [end], keeping all content, so
    /// the covered slice becomes its own clip(s). One undo step, no ripple. False on no-op.</summary>
    public bool SplitClipsInRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return NativeMethods.ClipsSplitRange(_handle, trackIds, trackIds.Length, start, end) == NativeMethods.NotaResult.Ok; }

    public bool SplitFades
    {
        get { ThrowIfDisposed(); return NativeMethods.EngineSplitFades(_handle) != 0; }
        set { ThrowIfDisposed(); NativeMethods.EngineSetSplitFades(_handle, value ? 1 : 0); }
    }

    public bool FadeSplits(int[] trackIds, int[] clipIndices)
    {
        ThrowIfDisposed();
        if (trackIds.Length == 0 || trackIds.Length != clipIndices.Length) return false;
        return NativeMethods.ClipsFadeSplits(_handle, trackIds, clipIndices, trackIds.Length) == NativeMethods.NotaResult.Ok;
    }

    /// <summary>Consolidate: replaces each given track's content in [start,end) with one clip
    /// spanning the range (MIDI merged, audio rendered to a new sample). One undo step; the new
    /// clips are reported by <see cref="LastPlacedClips"/>. False when no track had content.</summary>
    public bool ConsolidateRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return NativeMethods.ClipsConsolidateRange(_handle, trackIds, trackIds.Length, start, end) == NativeMethods.NotaResult.Ok; }

    /// <summary>Freezes track envelopes so clip moves no longer carry automation (req 8.3.3).</summary>
    public void SetAutomationLock(bool locked)
    { ThrowIfDisposed(); NativeMethods.SetAutomationLock(_handle, locked ? 1 : 0); }

    public bool AutomationLock
    { get { ThrowIfDisposed(); return NativeMethods.AutomationLock(_handle) != 0; } }

    /// <summary>True when the last cross-track move left device/plugin automation on the source.</summary>
    public bool LastMoveKeptDeviceAutomation()
    { ThrowIfDisposed(); return NativeMethods.LastMoveKeptDeviceAutomation(_handle) != 0; }

    /// <summary>Copies a clip to the clipboard. Returns false if the clip doesn't exist.</summary>
    public bool CopyClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipCopy(_handle, trackId, clipIndex) == NativeMethods.NotaResult.Ok; }

    /// <summary>Cuts a clip (copies it + its automation to the clipboard, then removes both the
    /// clip and the track automation in its span). Returns false if the clip doesn't exist.</summary>
    public bool CutClip(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipCut(_handle, trackId, clipIndex) == NativeMethods.NotaResult.Ok; }

    /// <summary>Pastes the clipboard clip onto a type-matching track at/after the beat
    /// (shifted right to avoid overlap). Returns the new clip index, or -1.</summary>
    public int PasteClip(int destTrackId, double atBeat)
    { ThrowIfDisposed(); return NativeMethods.ClipPaste(_handle, destTrackId, atBeat); }

    /// <summary>Clipboard clip kind: -1 empty, 0 audio, 1 midi.</summary>
    public int ClipboardClipKind()
    { ThrowIfDisposed(); return NativeMethods.ClipClipboardKind(_handle); }

    private static (int[] tracks, int[] clips) SplitSel((int trackId, int clipIndex)[] sel)
    {
        var t = new int[sel.Length]; var c = new int[sel.Length];
        for (int i = 0; i < sel.Length; i++) { t[i] = sel[i].trackId; c[i] = sel[i].clipIndex; }
        return (t, c);
    }

    /// <summary>Copies a set of clips to the block clipboard (with their automation), rebased
    /// to the block start. Returns false when nothing valid was captured.</summary>
    public bool CopyClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); var (t, c) = SplitSel(sel); return NativeMethods.ClipsBlockCopy(_handle, t, c, sel.Length) == NativeMethods.NotaResult.Ok; }

    /// <summary>Cuts a set of clips: copies the block to the clipboard, then removes the clips
    /// and their track automation. Returns false when nothing valid was captured.</summary>
    public bool CutClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); var (t, c) = SplitSel(sel); return NativeMethods.ClipsBlockCut(_handle, t, c, sel.Length) == NativeMethods.NotaResult.Ok; }

    /// <summary>Pastes the block clipboard at <paramref name="atBeat"/> (preserving relative
    /// geometry, one shared non-overlap shift). destTrackId -1 pastes onto the source tracks;
    /// otherwise the block is remapped by the track-index delta to that track. Returns clips pasted.</summary>
    public int PasteClipBlock(double atBeat, int destTrackId = -1)
    { ThrowIfDisposed(); return NativeMethods.ClipsBlockPaste(_handle, atBeat, destTrackId); }

    /// <summary>Duplicates a set of clips as one block placed right after itself. Returns the
    /// block length (>0), or -1 when nothing valid was captured.</summary>
    public double DuplicateClipBlock((int trackId, int clipIndex)[] sel)
    { ThrowIfDisposed(); var (t, c) = SplitSel(sel); return NativeMethods.ClipsBlockDuplicate(_handle, t, c, sel.Length); }

    /// <summary>Number of clips in the block clipboard (0 = empty).</summary>
    public int ClipboardBlockCount()
    { ThrowIfDisposed(); return NativeMethods.ClipsBlockCount(_handle); }

    /// <summary>Copies the [start,end) slice of the given tracks' clips to the block clipboard
    /// (relative to <paramref name="start"/>, with automation). False when no clip is covered.</summary>
    public bool CopyRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return NativeMethods.ClipsCopyRange(_handle, trackIds, trackIds.Length, start, end) == NativeMethods.NotaResult.Ok; }

    /// <summary>Copies the range slice, then carves it out (one undo step). False when no clip is covered.</summary>
    public bool CutRange(int[] trackIds, double start, double end)
    { ThrowIfDisposed(); return NativeMethods.ClipsCutRange(_handle, trackIds, trackIds.Length, start, end) == NativeMethods.NotaResult.Ok; }

    /// <summary>Copies arrangement clips into session slots: each track's clips, in time order,
    /// fill consecutive slots from <paramref name="startScene"/> (-1 = the first scene row where
    /// every slot needed is empty; missing rows are appended). One undo step. Returns the first
    /// scene row filled, or -1 when nothing landed.</summary>
    public int ArrangementClipsToSession((int trackId, int clipIndex)[] sel, int startScene = -1)
    { ThrowIfDisposed(); var (t, c) = SplitSel(sel); return NativeMethods.ClipsToSession(_handle, t, c, sel.Length, startScene); }

    /// <summary>Pastes the block clipboard into session slots, remapped so its top track lands on
    /// <paramref name="destTrackId"/> (-1 = the source tracks); slots fill as in
    /// <see cref="ArrangementClipsToSession"/>. Returns the first scene row filled, or -1.</summary>
    public int PasteClipBlockToSession(int destTrackId, int startScene)
    { ThrowIfDisposed(); return NativeMethods.ClipsBlockPasteToSession(_handle, destTrackId, startScene); }

    /// <summary>Copies session slots (trackId, scene) into the arrangement: each track's slots, in
    /// scene order, land back to back from <paramref name="atBeat"/>, placed like a paste (shifted
    /// right as a whole until nothing overlaps) and remapped onto <paramref name="destTrackId"/>
    /// (-1 = their own tracks). One undo step; <see cref="LastPlacedClips"/> reports the new clips.
    /// Returns the number of clips placed.</summary>
    public int SessionSlotsToArrangement((int trackId, int scene)[] slots, double atBeat, int destTrackId = -1)
    { ThrowIfDisposed(); var (t, s) = SplitSel(slots); return NativeMethods.SessionSlotsToArrangement(_handle, t, s, slots.Length, atBeat, destTrackId); }

    /// <summary>The (trackId, clipIndex) of every clip the last block paste/duplicate produced.</summary>
    public (int trackId, int clipIndex)[] LastPlacedClips()
    {
        ThrowIfDisposed();
        int n = NativeMethods.ClipsLastPlaced(_handle, null, null, 0);
        if (n <= 0) return Array.Empty<(int, int)>();
        var t = new int[n]; var c = new int[n];
        int written = NativeMethods.ClipsLastPlaced(_handle, t, c, n);
        var outp = new (int, int)[written];
        for (int i = 0; i < written; i++) outp[i] = (t[i], c[i]);
        return outp;
    }

    /// <summary>Sets a clip's user-facing name.</summary>
    public void SetClipName(int trackId, int clipIndex, string name)
    { ThrowIfDisposed(); NativeMethods.ClipSetName(_handle, trackId, clipIndex, name ?? ""); }

    /// <summary>Gets a clip's user-facing name (empty when unset).</summary>
    public string GetClipName(int trackId, int clipIndex)
    { ThrowIfDisposed(); return ReadNativeString((b, c) => NativeMethods.ClipGetName(_handle, trackId, clipIndex, b, c)); }

    public ulong GetClipSourceId(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipSourceId(_handle, trackId, clipIndex); }

    public (double Begin, double End, double Offset)? GetArrangementClipLoop(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipGetArrangementLoop(_handle, trackId, clipIndex, out double begin,
            out double end, out double offset) != 0 ? (begin, end, offset) : null;
    }

    public bool SetArrangementClipLoop(int trackId, int clipIndex, double begin, double end, double offset, double duration, bool checkpoint)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipSetArrangementLoop(_handle, trackId, clipIndex, begin, end, offset, duration,
            checkpoint ? 1 : 0) == NativeMethods.NotaResult.Ok;
    }

    public bool ClearArrangementClipLoop(int trackId, int clipIndex, bool checkpoint)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipClearArrangementLoop(_handle, trackId, clipIndex, checkpoint ? 1 : 0) == NativeMethods.NotaResult.Ok;
    }

    public bool RestoreClipSourceId(int trackId, int clipIndex, ulong sourceId)
    { ThrowIfDisposed(); return NativeMethods.ClipRestoreSourceId(_handle, trackId, clipIndex, sourceId) == NativeMethods.NotaResult.Ok; }

    public (double Offset, double Duration, int Fades)? GetAudioLoopTiming(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipAudioLoopTiming(_handle, trackId, clipIndex, out double offset,
            out double duration, out int fades) != 0 ? (offset, duration, fades) : null;
    }

    public bool RestoreAudioLoopTiming(int trackId, int clipIndex, double offset, double duration, int fades)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipRestoreAudioLoopTiming(_handle, trackId, clipIndex, offset, duration, fades)
            == NativeMethods.NotaResult.Ok;
    }

    public int MakeClipLoopOccurrenceUnique(int trackId, int clipIndex, double beat)
    {
        ThrowIfDisposed();
        return NativeMethods.ClipMakeLoopOccurrenceUnique(_handle, trackId, clipIndex, beat);
    }

    public bool MakeClipUnique(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.ClipMakeUnique(_handle, trackId, clipIndex) == NativeMethods.NotaResult.Ok; }

    /// <summary>Sets a track's user-facing name.</summary>
    public void SetTrackName(int trackId, string name)
    { ThrowIfDisposed(); NativeMethods.TrackSetName(_handle, trackId, name ?? ""); }

    /// <summary>Gets a track's user-facing name (empty when unset).</summary>
    public string GetTrackName(int trackId)
    { ThrowIfDisposed(); return ReadNativeString((b, c) => NativeMethods.TrackGetName(_handle, trackId, b, c)); }

    /// <summary>Sets a track's palette colour slot (-1 = auto).</summary>
    public void SetTrackColorIndex(int trackId, int colorIndex)
    { ThrowIfDisposed(); NativeMethods.TrackSetColor(_handle, trackId, colorIndex); }

    /// <summary>Gets a track's palette colour slot (-1 = auto).</summary>
    public int GetTrackColorIndex(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetColor(_handle, trackId); }

    /// <summary>Sets a track's piano roll Fold (specs/045).</summary>
    public void SetTrackPianoFold(int trackId, bool on)
    { ThrowIfDisposed(); NativeMethods.TrackSetPianoFold(_handle, trackId, on ? 1 : 0); }

    /// <summary>Whether a track's piano roll is folded (false for an unknown track).</summary>
    public bool GetTrackPianoFold(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetPianoFold(_handle, trackId) == 1; }

    /// <summary>Sets a group's Link (specs/076); one undo step, false for a non-group track.</summary>
    public bool SetTrackEditLink(int trackId, bool on)
    { ThrowIfDisposed(); return NativeMethods.TrackSetEditLink(_handle, trackId, on ? 1 : 0) == NativeMethods.NotaResult.Ok; }

    /// <summary>Whether a group's Link is on (false for an unknown or non-group track).</summary>
    public bool GetTrackEditLink(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetEditLink(_handle, trackId) == 1; }

    /// <summary>Copies a whole track (incl. devices/clips/automation) to the clipboard.</summary>
    public bool CopyTrack(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackCopy(_handle, trackId) == NativeMethods.NotaResult.Ok; }

    /// <summary>Pastes the clipboard track as a new track. Returns the new track id, or -1.</summary>
    public int PasteTrack()
    { ThrowIfDisposed(); return NativeMethods.TrackPaste(_handle); }

    /// <summary>Copies a set of tracks (a group brings its children) to the clipboard.</summary>
    public bool CopyTracks(int[] trackIds)
    {
        ThrowIfDisposed();
        return trackIds is { Length: > 0 }
            && NativeMethods.TrackCopyMany(_handle, trackIds, trackIds.Length) == NativeMethods.NotaResult.Ok;
    }

    /// <summary>Pastes the clipboard tracks after <paramref name="afterTrackId"/>, inside its
    /// group (-1 = top-level at the end), as one undo step. Returns the new ids in engine order.</summary>
    public int[] PasteTracks(int afterTrackId)
    {
        ThrowIfDisposed();
        var buf = new int[4096];   // far above any real clipboard; paste reports the full count
        int n = NativeMethods.TrackPasteAfter(_handle, afterTrackId, buf, buf.Length);
        return n > 0 ? buf[..Math.Min(n, buf.Length)] : Array.Empty<int>();
    }

    /// <summary>True when a track has been copied to the clipboard.</summary>
    public bool HasTrackClipboard()
    { ThrowIfDisposed(); return NativeMethods.TrackHasClipboard(_handle) != 0; }

    /// <summary>Sets an audio track's record input source: 0 hardware, -1 master, &gt;0 source track id.</summary>
    public void SetTrackRecordInput(int trackId, int source)
    { ThrowIfDisposed(); NativeMethods.TrackSetRecordInput(_handle, trackId, source); }

    /// <summary>Gets an audio track's record input source (0 hardware, -1 master, &gt;0 track id).</summary>
    public int GetTrackRecordInput(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetRecordInput(_handle, trackId); }

    /// <summary>Sets which hardware input channels an audio track takes (stereo 1/2, input 1 or input 2).</summary>
    public void SetTrackInputChannels(int trackId, InputChannels channels)
    { ThrowIfDisposed(); NativeMethods.TrackSetInputChannels(_handle, trackId, (int)channels); }

    /// <summary>Gets which hardware input channels an audio track takes.</summary>
    public InputChannels GetTrackInputChannels(int trackId)
    { ThrowIfDisposed(); return (InputChannels)NativeMethods.TrackGetInputChannels(_handle, trackId); }

    /// <summary>Sets an audio track's hardware input (any channel or odd-aligned pair, specs/086).</summary>
    public bool SetTrackInput(int trackId, InputPick pick)
    { ThrowIfDisposed(); return NativeMethods.TrackSetInput(_handle, trackId, pick.First, pick.Width) == NativeMethods.NotaResult.Ok; }

    /// <summary>Gets an audio track's hardware input.</summary>
    public InputPick GetTrackInput(int trackId)
    {
        ThrowIfDisposed();
        int v = NativeMethods.TrackGetInput(_handle, trackId);
        return v < 0 ? InputPick.Stereo12 : new InputPick(v & 0xFF, (v >> 8) & 0xFF);
    }

    /// <summary>Whether the track's input exists on the open (or probed) capture device.</summary>
    public bool TrackInputAvailable(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackInputAvailable(_handle, trackId) != 0; }

    /// <summary>The capture device's input channel count (0 when none is open).</summary>
    public int AudioInputChannelCount()
    { ThrowIfDisposed(); return NativeMethods.AudioInputChannelCount(_handle); }

    /// <summary>Sets an instrument track's MIDI input (specs/086): a device by uid (null = All
    /// inputs) and a channel (0 = all, 1–16).</summary>
    public bool SetTrackMidiInput(int trackId, string? uid, int channel)
    {
        ThrowIfDisposed();
        return NativeMethods.TrackSetMidiInputUid(_handle, trackId, string.IsNullOrEmpty(uid) ? null : uid, channel)
               == NativeMethods.NotaResult.Ok;
    }

    /// <summary>An instrument track's MIDI input: the device uid (null = All inputs), the channel
    /// (0 = all) and whether that device is connected now (always true for All inputs).</summary>
    public TrackMidiInput GetTrackMidiInput(int trackId)
    {
        ThrowIfDisposed();
        string uid = ReadNativeString((b, c) => NativeMethods.TrackGetMidiInputUid(_handle, trackId, b, c));
        int v = NativeMethods.TrackGetMidiInput(_handle, trackId);
        int source = (v & 0xFF) - 2, channel = (v >> 8) & 0xFF;
        return new TrackMidiInput(uid.Length == 0 ? null : uid, channel, uid.Length == 0 || source >= 0);
    }


    public bool SetTrackMidiInputs(int trackId, MidiInputList inputs)
    {
        ThrowIfDisposed();
        var routes = inputs.Routes ?? Array.Empty<MidiInputRoute>();
        var uids = routes.Select(r => r.Uid).ToArray();
        var names = routes.Select(r => r.Name ?? "").ToArray();
        var masks = routes.Select(r => r.Channels).ToArray();
        return NativeMethods.TrackSetMidiInputs(_handle, trackId, inputs.All ? 1 : 0, inputs.AllChannels, uids, names, masks, uids.Length)
               == NativeMethods.NotaResult.Ok;
    }

    public MidiInputList GetTrackMidiInputs(int trackId)
    {
        ThrowIfDisposed();
        int n = NativeMethods.TrackMidiInputCount(_handle, trackId);
        if (n < 0) return n == -1
            ? new MidiInputList(true, NativeMethods.TrackMidiInputAllChannels(_handle, trackId), Array.Empty<MidiInputRoute>())
            : MidiInputList.Everything;
        var routes = new List<MidiInputRoute>(n);
        for (int i = 0; i < n; i++)
        {
            string Text(int field, out ushort mask)
            {
                int len = NativeMethods.TrackMidiInputAt(_handle, trackId, i, field, null, 0, out mask);
                if (len <= 0) return "";
                var buf = new byte[len + 1];
                NativeMethods.TrackMidiInputAt(_handle, trackId, i, field, buf, buf.Length, out mask);
                return System.Text.Encoding.UTF8.GetString(buf, 0, len);
            }
            string uid = Text(0, out ushort channels);
            if (uid.Length == 0) continue;
            routes.Add(new MidiInputRoute(uid, channels, Text(1, out _)));
        }
        return new MidiInputList(false, MidiInputRoute.AllChannels, routes);
    }

    /// <summary>Tests: filters a track to hardware source index <paramref name="source"/> (-2 =
    /// All inputs) without a device to name it by uid.</summary>
    public bool SetTrackMidiInputSourceForTest(int trackId, int source, int channel)
    { ThrowIfDisposed(); return NativeMethods.TrackSetMidiInput(_handle, trackId, source, channel) == NativeMethods.NotaResult.Ok; }

    /// <summary>Tests: feeds a MIDI message as if hardware source <paramref name="source"/> sent it.</summary>
    public void PushMidiForTest(int source, int status, int channel, int d1, int d2)
    { ThrowIfDisposed(); NativeMethods.EnginePushMidiForTest(_handle, source, status, channel, d1, d2); }

    /// <summary>The source index of a connected MIDI input (-1 when not connected).</summary>
    public int MidiSourceOfUid(string uid)
    { ThrowIfDisposed(); return NativeMethods.MidiSourceOfUid(_handle, uid); }

    /// <summary>The name the capture device gives an input channel ("" when it gives none).</summary>
    public string AudioInputChannelName(int index)
    { ThrowIfDisposed(); return ReadNativeString((b, c) => NativeMethods.AudioInputChannelName(_handle, index, b, c)); }

    /// <summary>Opens the selected capture device just to read its channels; returns the count.</summary>
    public int ProbeAudioInput()
    { ThrowIfDisposed(); return NativeMethods.AudioInputProbe(_handle); }

    /// <summary>Inputs switched off on the Audio I/O page (0-based): a take skips a track on one.</summary>
    public void SetDisabledInputs(int[] channels)
    { ThrowIfDisposed(); NativeMethods.AudioInputSetDisabled(_handle, channels, channels.Length); }

    /// <summary>Tests: device frames into the capture ring, drained into the running take.</summary>
    public void FeedInputForTest(float[] interleaved, int frames, int channels)
    { ThrowIfDisposed(); NativeMethods.EngineFeedInputTest(_handle, interleaved, frames, channels); }

    /// <summary>Tests: pretend a capture device with this many inputs is open (0 clears it).</summary>
    public void SetTestInputDevice(int channels)
    { ThrowIfDisposed(); NativeMethods.EngineSetTestInputDevice(_handle, channels); }

    /// <summary>The playback device's output channel count (0 when none is open).</summary>
    public int AudioOutputChannelCount()
    { ThrowIfDisposed(); return NativeMethods.AudioOutputChannelCount(_handle); }

    /// <summary>The name the playback device gives an output channel ("" when it gives none).</summary>
    public string AudioOutputChannelName(int index)
    { ThrowIfDisposed(); return ReadNativeString((b, c) => NativeMethods.AudioOutputChannelName(_handle, index, b, c)); }

    /// <summary>Where Main and Cue go (specs/089), 0-based; cueFirst &lt; 0 = no Cue output.
    /// False for an invalid routing (bad width, odd stereo first, overlapping pairs).</summary>
    public bool SetOutputRouting(int mainFirst, int mainWidth, int cueFirst, int cueWidth)
    {
        ThrowIfDisposed();
        return NativeMethods.AudioSetOutputRouting(_handle, mainFirst, mainWidth, cueFirst, cueWidth)
               == NativeMethods.NotaResult.Ok;
    }

    /// <summary>The routing against the open device: see <see cref="OutputRoutingState"/>.</summary>
    public OutputRoutingState GetOutputRoutingState()
    { ThrowIfDisposed(); return (OutputRoutingState)NativeMethods.AudioOutputRoutingState(_handle); }

    /// <summary>Tests: pretend the output device has this many outputs (0 clears it).</summary>
    public void SetTestOutputDevice(int channels)
    { ThrowIfDisposed(); NativeMethods.EngineSetTestOutputDevice(_handle, channels); }

    /// <summary>Tests: place Main and Cue on a device of <paramref name="deviceChannels"/> by the
    /// current routing, as the backends do; returns the routing state.</summary>
    public OutputRoutingState ScatterOutputsForTest(float[] main, float[]? cue, float[] deviceOut, int deviceChannels, int frames)
    {
        ThrowIfDisposed();
        return (OutputRoutingState)NativeMethods.AudioScatterTest(_handle, main, cue, deviceOut, deviceChannels, frames);
    }

    /// <summary>Turns live input monitoring on/off for an audio track (hear its record input through the track).</summary>
    public void SetTrackMonitor(int trackId, bool on)
    { ThrowIfDisposed(); NativeMethods.TrackSetMonitor(_handle, trackId, on ? 1 : 0); }

    /// <summary>True when the audio track monitors its record input live.</summary>
    public bool GetTrackMonitor(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetMonitor(_handle, trackId) != 0; }

    /// <summary>Test hook: feed the hardware-monitor ring without opening a capture device.</summary>
    public void PushMonitorFramesForTest(float[] interleavedStereo, int frames)
    { ThrowIfDisposed(); NativeMethods.EnginePushMonitorFrames(_handle, interleavedStereo, frames); }

    /// <summary>Test hook (#563): the rate the pushed monitor frames were captured at (0 = the
    /// engine's) and the capture callback size in frames (0 = leave it).</summary>
    public void SetMonitorInputForTest(double sampleRate, int blockFrames)
    { ThrowIfDisposed(); NativeMethods.EngineSetMonitorInputTest(_handle, sampleRate, blockFrames); }

    /// <inheritdoc/>
    public ulong RoutingMidiOutputSerial(int trackId, ulong identity)
    { ThrowIfDisposed(); return NativeMethods.RoutingMidiOutputSerial(_handle, trackId, identity); }

    public ulong RoutingObjectId(int trackId, int rackAddress, int chain, int kind, int slot)
    { ThrowIfDisposed(); return NativeMethods.RoutingObjectId(_handle, trackId, rackAddress, chain, kind, slot); }

    public void RequestRoutingKeyActivity()
    { ThrowIfDisposed(); NativeMethods.RequestRoutingKeyActivity(_handle); }

    public void RoutingOutputActivity(int trackId, int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    { ThrowIfDisposed(); NativeMethods.RoutingOutputActivity(_handle, trackId, rackAddress, chain, kind, slot, identity, out peak, out midi); }

    public void RoutingKeyActivity(int trackId, int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    { ThrowIfDisposed(); NativeMethods.RoutingKeyActivity(_handle, trackId, rackAddress, chain, kind, slot, identity, out peak, out midi); }

    public int RoutingSidechainKind(int trackId, int rackAddress, int chain, int kind, int slot)
    { ThrowIfDisposed(); return NativeMethods.RoutingSidechainKind(_handle, trackId, rackAddress, chain, kind, slot); }
    public int SetRoutingSidechain(int trackId, int rackAddress, int chain, int kind, int slot, RoutingSidechain settings)
    {
        ThrowIfDisposed();
        return NativeMethods.SetRoutingSidechain(_handle, trackId, rackAddress, chain, kind, slot,
            settings.Source, settings.Part, settings.TapPre ? 1 : 0, settings.GainDb, settings.Mix);
    }
    public bool TryGetRoutingSidechain(int trackId, int rackAddress, int chain, int kind, int slot, out RoutingSidechain settings)
    {
        ThrowIfDisposed();
        bool ok = NativeMethods.RoutingSidechain(_handle, trackId, rackAddress, chain, kind, slot,
            out int source, out int part, out int pre, out float gain, out float mix) != 0;
        settings = new(source, part, pre != 0, gain, mix); return ok;
    }

    public MainOutputResult SetTrackMainOutput(int trackId, int destination)
    { ThrowIfDisposed(); return NativeMethods.SetTrackMainOutput(_handle, trackId, destination); }
    public int GetTrackMainOutput(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackMainOutput(_handle, trackId); }

    public bool SetTrackSendConnections(int trackId, int[] returnTrackIds, float[] levels)
    {
        ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(returnTrackIds); ArgumentNullException.ThrowIfNull(levels);
        return returnTrackIds.Length == levels.Length
            && NativeMethods.SetTrackSendConnections(_handle, trackId, returnTrackIds, levels, returnTrackIds.Length) == NativeMethods.NotaResult.Ok;
    }
    public bool SetTrackSendConnection(int trackId, int returnTrackId, float level)
        => SetTrackSendConnections(trackId, [returnTrackId], [level]);

    public bool SetTrackMidiSources(int trackId, int[] sourceTrackIds)
    {
        ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(sourceTrackIds);
        return NativeMethods.SetTrackMidiSources(_handle, trackId, sourceTrackIds, sourceTrackIds.Length) == NativeMethods.NotaResult.Ok;
    }
    public int[] GetTrackMidiSources(int trackId)
    {
        ThrowIfDisposed();
        int count = NativeMethods.TrackMidiSourceCount(_handle, trackId);
        var ids = new int[count];
        for (int i = 0; i < count; i++) ids[i] = NativeMethods.TrackMidiSourceAt(_handle, trackId, i);
        return ids;
    }

    /// <summary>Sets an instrument track's MIDI input source (receive that track's MIDI; -1 = off).</summary>
    public void SetTrackMidiSource(int trackId, int sourceTrackId)
    { ThrowIfDisposed(); NativeMethods.TrackSetMidiSource(_handle, trackId, sourceTrackId); }

    /// <summary>Sets the track's MIDI playback offset in ms (negative = earlier; playback only).</summary>
    public void SetTrackMidiOffsetMs(int trackId, double ms)
    { ThrowIfDisposed(); NativeMethods.TrackSetMidiOffsetMs(_handle, trackId, ms); }

    /// <summary>The track's MIDI playback offset in ms (negative = earlier).</summary>
    public double GetTrackMidiOffsetMs(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetMidiOffsetMs(_handle, trackId); }

    /// <inheritdoc/>
    public bool SetTrackArticulationMap(int trackId, int defaultId, NotaArticulationEntry[] entries, NotaArticulationAction[] actions, string mapJson)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(actions);
        var json = System.Text.Encoding.UTF8.GetBytes(mapJson ?? "");
        return NativeMethods.TrackSetArticulationMap(_handle, trackId, defaultId, entries, entries.Length,
            actions, actions.Length, json, json.Length) == NativeMethods.NotaResult.Ok;
    }

    /// <inheritdoc/>
    public bool ClearTrackArticulationMap(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackClearArticulationMap(_handle, trackId) == NativeMethods.NotaResult.Ok; }

    /// <inheritdoc/>
    public string? GetTrackArticulationMapJson(int trackId)
    {
        ThrowIfDisposed();
        int n = NativeMethods.TrackGetArticulationMapJson(_handle, trackId, null, 0);
        if (n <= 0) return null;
        var buf = new byte[n];
        int got = NativeMethods.TrackGetArticulationMapJson(_handle, trackId, buf, n);
        return got == n ? System.Text.Encoding.UTF8.GetString(buf) : null;   // changed in between: ask again
    }

    /// <summary>Gets an instrument track's MIDI input source track id (-1 = off).</summary>
    public int GetTrackMidiSource(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackGetMidiSource(_handle, trackId); }

    // --- freeze (M7) -------------------------------------------------------

    /// <summary>Arms an offline freeze capture of a track. Call with the backend stopped;
    /// returns the number of frames to render (0 = failed/unsupported). Seek to 0 and pump
    /// <see cref="RenderOffline(float[],int)"/> for that many frames, then <see cref="EndFreeze"/>.</summary>
    public long BeginFreeze(int trackId, double lengthBeats)
    { ThrowIfDisposed(); return NativeMethods.TrackFreezeBegin(_handle, trackId, lengthBeats); }

    /// <summary>Publishes the captured buffer and marks the track frozen.</summary>
    public void EndFreeze(int trackId) { ThrowIfDisposed(); NativeMethods.TrackFreezeEnd(_handle, trackId); }

    /// <summary>Aborts an armed freeze capture without freezing anything.</summary>
    public void CancelFreeze() { ThrowIfDisposed(); NativeMethods.TrackFreezeCancel(_handle); }

    /// <summary>Like <see cref="BeginFreeze"/> but sized to exactly <paramref name="lengthBeats"/> (no
    /// ring-out tail) — a one-shot range bounce finished with <see cref="TakeFreezeCapture"/>.</summary>
    public long BeginBounce(int trackId, double lengthBeats)
    { ThrowIfDisposed(); return NativeMethods.TrackBounceBegin(_handle, trackId, lengthBeats); }
    public long BeginBounceRange(int trackId, double startBeat, double endBeat)
    { ThrowIfDisposed(); return NativeMethods.TrackBounceRangeBegin(_handle, trackId, startBeat, endBeat); }

    /// <summary>Copies the armed capture's rendered frames (interleaved stereo, device rate) into
    /// <paramref name="outFrames"/> and disarms it without freezing the track. Returns frames copied.</summary>
    public long TakeFreezeCapture(float[] outFrames)
    { ThrowIfDisposed(); return NativeMethods.TrackFreezeTake(_handle, outFrames, outFrames.Length / 2); }

    /// <summary>Places device-rate interleaved-stereo PCM on an audio track at <paramref name="atBeat"/>
    /// as a new clip, overwriting what it covers (one undo step). Returns the clip index, or -1.</summary>
    public int PasteAudioFrames(int trackId, float[] interleaved, long frames, double atBeat, string? name)
    {
        ThrowIfDisposed();
        if (frames * 2 > interleaved.Length) throw new ArgumentOutOfRangeException(nameof(frames));
        return NativeMethods.TrackPasteAudioFrames(_handle, trackId, interleaved, frames, atBeat, name);
    }

    /// <summary>Drops a track's freeze buffer and returns it to live processing.</summary>
    public void UnfreezeTrack(int trackId) { ThrowIfDisposed(); NativeMethods.TrackUnfreeze(_handle, trackId); }

    /// <summary>True when a track is currently frozen (playing a captured buffer).</summary>
    public bool IsTrackFrozen(int trackId) { ThrowIfDisposed(); return NativeMethods.TrackIsFrozen(_handle, trackId) != 0; }

    /// <summary>Reads a frozen track's opaque audio blob for persistence (empty = not frozen).</summary>
    public byte[] GetFreezeState(int trackId)
    {
        ThrowIfDisposed();
        int n = NativeMethods.TrackFreezeGetState(_handle, trackId, null, 0);
        if (n <= 0) return System.Array.Empty<byte>();
        var buf = new byte[n];
        NativeMethods.TrackFreezeGetState(_handle, trackId, buf, n);
        return buf;
    }

    /// <summary>Restores a frozen track's audio blob (from persistence) and marks it frozen.</summary>
    public void SetFreezeState(int trackId, byte[] data)
    { ThrowIfDisposed(); if (data is { Length: > 0 }) NativeMethods.TrackFreezeSetState(_handle, trackId, data, data.Length); }

    // Fill a growing buffer from a length-returning native getter, then decode UTF-8.
    private static string ReadNativeString(System.Func<byte[], int, int> fill)
    {
        var buf = new byte[128];
        int len = fill(buf, buf.Length);
        if (len >= buf.Length) { buf = new byte[len + 1]; len = fill(buf, buf.Length); }
        return len <= 0 ? "" : System.Text.Encoding.UTF8.GetString(buf, 0, System.Math.Min(len, buf.Length));
    }

    /// <summary>Fetches waveform peaks (min,max pairs) for a clip. Returns the number of buckets written.</summary>
    public int GetClipPeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    {
        ThrowIfDisposed();
        return outRms is null && !useOverview
            ? NativeMethods.ClipGetPeaks(_handle, trackId, clipIndex, outMinMax, maxPoints)
            : Levels(NativeMethods.ClipLevelsPlayed, trackId, clipIndex, 0, 0, outMinMax, maxPoints, outRms, useOverview);
    }

    /// <summary>Fetches peaks over the whole sample (ignores the clip's trimmed region) for the clip editor.</summary>
    public int GetClipSourcePeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    {
        ThrowIfDisposed();
        return outRms is null && !useOverview
            ? NativeMethods.ClipGetSourcePeaks(_handle, trackId, clipIndex, outMinMax, maxPoints)
            : Levels(NativeMethods.ClipLevelsSource, trackId, clipIndex, 0, 0, outMinMax, maxPoints, outRms, useOverview);
    }

    /// <summary>Fetches peaks over the full warped material (ignores the trim window) for the clip editor.</summary>
    public int GetClipWarpFullPeaks(int trackId, int clipIndex, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    {
        ThrowIfDisposed();
        return outRms is null && !useOverview
            ? NativeMethods.ClipGetWarpFullPeaks(_handle, trackId, clipIndex, outMinMax, maxPoints)
            : Levels(NativeMethods.ClipLevelsWarpFull, trackId, clipIndex, 0, 0, outMinMax, maxPoints, outRms, useOverview);
    }

    /// <summary>Peaks over warped beats [beat0, beat1] of the full material (zoomed clip editor).</summary>
    public int GetClipWarpPeaksRange(int trackId, int clipIndex, double beat0, double beat1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    {
        ThrowIfDisposed();
        return outRms is null && !useOverview
            ? NativeMethods.ClipGetWarpPeaksRange(_handle, trackId, clipIndex, beat0, beat1, outMinMax, maxPoints)
            : Levels(NativeMethods.ClipLevelsWarpRange, trackId, clipIndex, beat0, beat1, outMinMax, maxPoints, outRms, useOverview);
    }

    /// <summary>Peaks over source frames [frame0, frame1) of the whole sample (zoomed clip editor).</summary>
    public int GetClipSourcePeaksRange(int trackId, int clipIndex, double frame0, double frame1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false)
    {
        ThrowIfDisposed();
        return outRms is null && !useOverview
            ? NativeMethods.ClipGetSourcePeaksRange(_handle, trackId, clipIndex, frame0, frame1, outMinMax, maxPoints)
            : Levels(NativeMethods.ClipLevelsSourceRange, trackId, clipIndex, frame0, frame1, outMinMax, maxPoints, outRms, useOverview);
    }

    // Both buffers must hold maxPoints buckets; the native side writes past neither.
    private int Levels(int view, int trackId, int clipIndex, double a, double b, float[] outMinMax, int maxPoints, float[]? outRms, bool useOverview)
    {
        int capacity = Math.Min(maxPoints, outMinMax.Length / 2);
        if (outRms is not null) capacity = Math.Min(capacity, outRms.Length);
        if (useOverview) view |= NativeMethods.ClipLevelsOverview;
        return NativeMethods.ClipGetLevels(_handle, trackId, clipIndex, view, a, b, outMinMax, outRms, capacity);
    }

    // --- Instrument tracks, MIDI clips & notes -----------------------------

    /// <summary>Adds an instrument track with the built-in Nota Synth. Returns its id.</summary>
    public int AddInstrumentTrack()
    {
        ThrowIfDisposed();
        var id = _engine.Tracks.AddInstrumentId();
        if (id <= 0) throw new NotaEngineException("Failed to add instrument track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Physical synth. Returns its id.</summary>
    public int AddPhysicalSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddPhysicalSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add physical synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Aurora wavetable synth. Returns its id.</summary>
    public int AddWavetableSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddWavetableSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add wavetable synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Volt virtual-analog synth. Returns its id.</summary>
    public int AddVoltSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddVoltSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Volt synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Bass synth. Returns its id.</summary>
    public int AddBassSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddBassSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Bass synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Pendulum synth. Returns its id.</summary>
    public int AddPendulumSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddPendulumSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Pendulum synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Operator FM synth. Returns its id.</summary>
    public int AddOperatorSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddOperatorSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Operator synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in sampler. Returns id, or throws on decode failure.</summary>
    public int AddSamplerTrack(string path, int rootNote = 60, bool loop = false)
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddSamplerTrack(_handle, path, rootNote, loop ? 1 : 0);
        if (id <= 0) throw new NotaEngineException($"Failed to load sampler from {path}.");
        if (TryGetSamplerInfo(id, out var si)) RememberSampleName(si.SampleId, path);
        return id;
    }

    /// <summary>Adds an empty Sampler instrument track (a sample is loaded later). Returns its id.</summary>
    public int AddSamplerInstrumentTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddSamplerInstrumentTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add sampler track.");
        return id;
    }

    /// <summary>Loads a sample file into an existing Sampler track, keeping its params. Returns success.</summary>
    public bool SetTrackSamplerSample(int trackId, string path, int rootNote = 60)
    {
        ThrowIfDisposed();
        bool ok = NativeMethods.SetTrackSamplerSample(_handle, trackId, path, rootNote) != 0;
        if (ok && TryGetSamplerInfo(trackId, out var si)) RememberSampleName(si.SampleId, path);
        return ok;
    }

    // Source names of loaded samples (the native buffer keeps only the audio).
    private readonly Dictionary<long, string> _sampleNames = new();

    private void RememberSampleName(long sampleId, string path, bool keepBundleCopy = false)
    {
        if (sampleId == 0) return;
        lock (_sampleNames) _sampleNames[sampleId] = System.IO.Path.GetFileNameWithoutExtension(path);
        RememberSampleSource(sampleId, path, keepBundleCopy);
    }

    // Where each loaded sample came from on disk (spec 092, #581): Locate finds the file a
    // clip was made from, and the project keeps the path across a reload. Grain also needs
    // a usable reference to the bundle copy when a preset is saved after reopening a project.
    private readonly Dictionary<long, string> _sampleSources = new();

    private void RememberSampleSource(long sampleId, string path, bool keepBundleCopy = false)
    {
        if (sampleId == 0 || string.IsNullOrEmpty(path)) return;
        string full;
        try { full = System.IO.Path.GetFullPath(path); } catch { return; }
        if (IsBundleCopy(full))
        {
            if (!keepBundleCopy) return;
        }
        else if (Nota.Application.Browser.SampleFolderRules.IsSameOrInside(full, System.IO.Path.GetTempPath()))
            return;   // Scratch files from freezes, stems and other renders are transient.
        lock (_sampleSources) _sampleSources[sampleId] = full;
    }

    private void RememberClipSource(int trackId, int clipIndex, string path)
    {
        if (clipIndex >= 0 && NativeMethods.GetAudioClipInfo(_handle, trackId, clipIndex, out var info) != 0)
            RememberSampleSource(info.SampleId, path);
    }

    /// <summary>A path inside a project bundle's samples folder (a copy, not a source).</summary>
    internal static bool IsBundleCopy(string path)
    {
        var dir = System.IO.Path.GetDirectoryName(path);
        if (dir is null || !string.Equals(System.IO.Path.GetFileName(dir), "samples", StringComparison.OrdinalIgnoreCase)) return false;
        var bundle = System.IO.Path.GetDirectoryName(dir);
        return bundle is not null && bundle.EndsWith(".nota", StringComparison.OrdinalIgnoreCase);
    }

    public string SampleSource(long sampleId)
    { lock (_sampleSources) return _sampleSources.TryGetValue(sampleId, out var p) ? p : ""; }

    public void SetSampleSource(long sampleId, string path)
    {
        if (sampleId == 0) return;
        lock (_sampleSources)
        {
            if (string.IsNullOrEmpty(path)) _sampleSources.Remove(sampleId);
            else _sampleSources[sampleId] = path;
        }
    }

    public string SampleName(long sampleId)
    { lock (_sampleNames) return _sampleNames.TryGetValue(sampleId, out var n) ? n : ""; }

    public void SetSampleName(long sampleId, string name)
    { if (sampleId != 0) lock (_sampleNames) _sampleNames[sampleId] = name ?? ""; }

    public bool SetTrackSamplerRoot(int trackId, int rootNote)
    { ThrowIfDisposed(); return NativeMethods.SetTrackSamplerRoot(_handle, trackId, rootNote) != 0; }

    public float SamplerPlayPosition(int trackId)
    { ThrowIfDisposed(); return NativeMethods.SamplerPlayPosition(_handle, trackId); }

    /// <summary>Adds an empty MIDI clip to an instrument track. Returns clip index, or -1.</summary>
    public int AddMidiClip(int trackId, double startBeat, double lengthBeats)
    {
        ThrowIfDisposed();
        return EngineClipCollection.AddMidi(_engine, trackId, startBeat, lengthBeats);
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
        // NotaNote still mirrors the ABI. Keep the existing batched transfer while
        // its app callers migrate to managed note values.
        var native = MemoryMarshal.Cast<NotaNote, NativeMidiNote>(notes.AsSpan());
        CheckEngineResult(EngineClipCollection.WriteNotes(_engine, trackId, clipIndex, native, live));
    }

    /// <summary>Currently-pressed live-input pitches (computer keyboard + MIDI), independent of
    /// track routing. Returns the count written into <paramref name="outNotes"/>.</summary>
    public int LiveHeldNotes(int[] outNotes)
    { ThrowIfDisposed(); return NativeMethods.LiveHeldNotes(_handle, outNotes, outNotes.Length); }

    /// <summary>Reads all notes of a MIDI clip.</summary>
    public NotaNote[] GetClipNotes(int trackId, int clipIndex)
    {
        ThrowIfDisposed();
        int count = EngineClipCollection.CountNotes(_engine, trackId, clipIndex);
        if (count == 0) return Array.Empty<NotaNote>();
        var buf = new NotaNote[count];
        int written = EngineClipCollection.ReadNotes(_engine, trackId, clipIndex,
            MemoryMarshal.Cast<NotaNote, NativeMidiNote>(buf.AsSpan()));
        return written == count ? buf : buf[..written];
    }

    public int CreateNoteExpression(NotaExprPoint[] points)
    {
        ThrowIfDisposed();
        return points.Length == 0 ? 0 : NativeMethods.NoteExprCreate(_handle, points, points.Length);
    }

    public NotaExprPoint[] GetNoteExpression(int exprId)
    {
        ThrowIfDisposed();
        if (exprId <= 0) return Array.Empty<NotaExprPoint>();
        int count = NativeMethods.NoteExprPoints(_handle, exprId, null, 0);
        if (count <= 0) return Array.Empty<NotaExprPoint>();
        var buf = new NotaExprPoint[count];
        int written = NativeMethods.NoteExprPoints(_handle, exprId, buf, count);
        return written == count ? buf : buf[..written];
    }

    // --- Audio persistence (M7-6b) -----------------------------------------

    /// <summary>Full geometry of an audio clip. False if the clip at that index isn't audio.</summary>
    public bool HasRetainedAudioTiming(int trackId, int clipIndex)
    { ThrowIfDisposed(); return NativeMethods.GetRetainedAudioTiming(_handle, trackId, clipIndex, out _, null, 0) >= 0; }

    public int GetRetainedWarpPeaks(int trackId, int clipIndex, double from, double to, float[] peaks, int count, float[] rms)
    {
        ThrowIfDisposed();
        return NativeMethods.RetainedWarpPeaks(_handle, trackId, clipIndex, from, to, peaks,
            Math.Min(count, Math.Min(peaks.Length / 2, rms.Length)), rms);
    }

    public bool TryGetRetainedAudioTiming(int trackId, int clipIndex, out RetainedAudioTiming timing, out AutomationPoint[] points)
    {
        ThrowIfDisposed();
        int count = NativeMethods.GetRetainedAudioTiming(_handle, trackId, clipIndex, out timing, null, 0);
        points = count > 0 ? new AutomationPoint[count] : Array.Empty<AutomationPoint>();
        return count >= 0 && (count == 0 ||
            NativeMethods.GetRetainedAudioTiming(_handle, trackId, clipIndex, out timing, points, count) == count);
    }

    public bool RestoreRetainedAudioTiming(int trackId, int clipIndex, RetainedAudioTiming timing, AutomationPoint[] points)
    {
        ThrowIfDisposed();
        return NativeMethods.RestoreRetainedAudioTiming(_handle, trackId, clipIndex, in timing, points, points.Length)
            == NativeMethods.NotaResult.Ok;
    }

    public bool TryGetAudioClipInfo(int trackId, int clipIndex, out NotaAudioClipInfo info)
    { ThrowIfDisposed(); return NativeMethods.GetAudioClipInfo(_handle, trackId, clipIndex, out info) != 0; }

    /// <summary>Adds an audio clip restoring its source offset/length/gain. Returns clip index or -1.</summary>
    public int AddAudioClipEx(int trackId, string path, double startBeat, double sourceOffsetFrames, long lengthFrames, float gain)
    {
        ThrowIfDisposed();
        int c = NativeMethods.AddAudioClipEx(_handle, trackId, path, startBeat, sourceOffsetFrames, lengthFrames, gain);
        RememberClipSource(trackId, c, path);
        return c;
    }

    /// <summary>Decoded-sample metadata by id. False if the id isn't found in the live graph.</summary>
    public bool TryGetSampleInfo(long sampleId, out NotaSampleInfo info)
    { ThrowIfDisposed(); return NativeMethods.SampleGetInfo(_handle, sampleId, out info) != 0; }

    /// <summary>Reads a sample's full interleaved float data (empty if the id isn't found).</summary>
    public float[] ReadSample(long sampleId)
    {
        ThrowIfDisposed();
        long total = NativeMethods.SampleRead(_handle, sampleId, null, 0);
        if (total <= 0) return Array.Empty<float>();
        var buf = new float[total];
        NativeMethods.SampleRead(_handle, sampleId, buf, total);
        return buf;
    }

    /// <summary>Built-in Sampler settings. False if the track's instrument isn't a Sampler.</summary>
    public bool TryGetSamplerInfo(int trackId, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return NativeMethods.TrackSamplerInfo(_handle, trackId, out info) != 0; }

    /// <summary>Adds an instrument track with the built-in Nota Grain synth. Returns its id.</summary>
    public int AddGrainSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddGrainSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Grain synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Flux vector-morph synth. Returns its id.</summary>
    public int AddFluxSynthTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddFluxSynthTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Flux synth track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Rhythm drum machine. Returns its id.</summary>
    public int AddRhythmTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddRhythmTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Rhythm track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Monolith mono synth. Returns its id.</summary>
    public int AddMonolithTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddMonolithTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Monolith track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Pentad poly synth. Returns its id.</summary>
    public int AddPentadTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddPentadTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Pentad track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Consort paraphonic synth. Returns its id.</summary>
    public int AddConsortTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddConsortTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Consort track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Keys electric piano. Returns its id.</summary>
    public int AddKeysTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddKeysTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Keys track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Mosaic (empty until a program is set). Returns its id.</summary>
    public int AddMosaicTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddMosaicTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Mosaic track.");
        return id;
    }

    /// <summary>Adds an instrument track with the built-in Nota Twin morphing poly. Returns its id.</summary>
    public int AddTwinTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddTwinTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add Twin track.");
        return id;
    }

    public bool MosaicSetProgram(int trackId, string text, bool undoable = true)
    { ThrowIfDisposed(); return NativeMethods.MosaicSetProgram(_handle, trackId, text ?? "", undoable ? 1 : 0) != 0; }

    public unsafe string MosaicProgram(int trackId)
    {
        ThrowIfDisposed();
        int n = NativeMethods.MosaicProgram(_handle, trackId, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n];
        fixed (byte* p = buf) n = Math.Min(n, NativeMethods.MosaicProgram(_handle, trackId, p, buf.Length));
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }

    public bool TryGetMosaicStatus(int trackId, out NotaMosaicStatus status)
    { ThrowIfDisposed(); return NativeMethods.MosaicStatus(_handle, trackId, out status) != 0; }

    public long MosaicZoneSampleId(int trackId, int zone)
    { ThrowIfDisposed(); return NativeMethods.MosaicZoneSampleId(_handle, trackId, zone); }

    /// <summary>Sets a named root Nota Mosaic's sample references resolve against
    /// ("samples:Downloaded/x.wav" → &lt;root&gt;/Downloaded/x.wav). Process-wide.</summary>
    public static void SetPathRoot(string name, string path) => NativeMethods.PathRootSet(name, path ?? "");

    /// <summary>Decodes up to <paramref name="maxSeconds"/> of a file's head as mono; null on failure.</summary>
    public static unsafe float[]? DecodeMono(string path, double maxSeconds, out double sampleRate)
    {
        long n = NativeMethods.FileDecodeMono(path, maxSeconds, null, 0, out sampleRate);
        if (n <= 0 || n > int.MaxValue) return null;
        var buf = new float[n];
        fixed (float* p = buf) n = NativeMethods.FileDecodeMono(path, maxSeconds, p, buf.LongLength, out sampleRate);
        if (n <= 0) return null;
        if (n < buf.LongLength) Array.Resize(ref buf, (int)n);
        return buf;
    }

    // --- Nota Aurora custom wavetables (specs/053) ------------------------------

    public int AuroraTableBuild(string path, out nint table)
    {
        table = 0;
        if (string.IsNullOrEmpty(path)) return AuroraTableResult.ErrArgs;
        int r = NativeMethods.AuroraTableBuild(path, out var t);
        table = r == AuroraTableResult.Ok ? t : 0;
        return r;
    }

    public unsafe int AuroraTableFromFrames(float[] frames, int frameCount, string name, int origin, out nint table)
    {
        table = 0;
        if (frames is null || frameCount <= 0 || (long)frameCount * 2048 > frames.LongLength) return AuroraTableResult.ErrArgs;
        int r;
        IntPtr t;
        fixed (float* p = frames) r = NativeMethods.AuroraTableFromFrames(p, frameCount, name ?? "", origin, out t);
        table = r == AuroraTableResult.Ok ? t : 0;
        return r;
    }

    public AuroraTableInfo AuroraTableInfoOf(nint table)
    {
        if (table == 0 || NativeMethods.AuroraTableInfo(table, out var raw) == 0) return default;
        return ToInfo(raw);
    }

    public unsafe float[] AuroraTableFrames(nint table)
    {
        if (table == 0) return [];
        long n = NativeMethods.AuroraTableFrames(table, null, 0);
        if (n <= 0 || n > int.MaxValue) return [];
        var buf = new float[n];
        fixed (float* p = buf) n = NativeMethods.AuroraTableFrames(table, p, buf.LongLength);
        return n == buf.LongLength ? buf : [];
    }

    public void AuroraTableFree(nint table)
    {
        if (table != 0) NativeMethods.AuroraTableFree(table);
    }

    public bool AuroraSetTable(int trackId, int osc, nint table, bool undoable = true)
    { ThrowIfDisposed(); return table != 0 && NativeMethods.AuroraSetTable(_handle, trackId, osc, table, undoable ? 1 : 0) != 0; }

    public bool AuroraClearTable(int trackId, int osc)
    { ThrowIfDisposed(); return NativeMethods.AuroraClearTable(_handle, trackId, osc) != 0; }

    public bool AuroraSetSource(int trackId, int osc, bool useCustom, bool undoable = false)
    { ThrowIfDisposed(); return NativeMethods.AuroraSetSource(_handle, trackId, osc, useCustom ? 1 : 0, undoable ? 1 : 0) != 0; }

    public bool AuroraSetMissing(int trackId, int osc, string name)
    { ThrowIfDisposed(); return NativeMethods.AuroraSetMissing(_handle, trackId, osc, name ?? "") != 0; }

    public bool TryGetAuroraTableInfo(int trackId, int osc, out AuroraTableInfo info)
    {
        ThrowIfDisposed();
        info = default;
        if (NativeMethods.AuroraTrackTableInfo(_handle, trackId, osc, out var raw) == 0) return false;
        info = ToInfo(raw);
        return true;
    }

    public unsafe float[] AuroraTableRead(int trackId, int osc)
    {
        ThrowIfDisposed();
        long n = NativeMethods.AuroraTableRead(_handle, trackId, osc, null, 0);
        if (n <= 0 || n > int.MaxValue) return [];
        var buf = new float[n];
        fixed (float* p = buf) n = NativeMethods.AuroraTableRead(_handle, trackId, osc, p, buf.LongLength);
        return n == buf.LongLength ? buf : [];
    }

    public unsafe float[] AuroraTablePreview(int trackId, int osc, int repFrames, int gridFrames, int points)
    {
        ThrowIfDisposed();
        int n = NativeMethods.AuroraTablePreview(_handle, trackId, osc, repFrames, gridFrames, points, null, 0);
        if (n <= 0) return [];
        var buf = new float[n];
        fixed (float* p = buf) n = NativeMethods.AuroraTablePreview(_handle, trackId, osc, repFrames, gridFrames, points, p, buf.Length);
        return n == buf.Length ? buf : [];
    }

    public unsafe byte[] AuroraState(int trackId, bool includeTables)
    {
        ThrowIfDisposed();
        int n = NativeMethods.AuroraState(_handle, trackId, includeTables ? 1 : 0, null, 0);
        if (n <= 0) return [];
        var buf = new byte[n];
        fixed (byte* p = buf) n = NativeMethods.AuroraState(_handle, trackId, includeTables ? 1 : 0, p, buf.Length);
        return n == buf.Length ? buf : [];
    }

    private static unsafe AuroraTableInfo ToInfo(in NotaAuroraTableInfoRaw raw)
    {
        string hash, name;
        fixed (byte* h = raw.Hash) hash = Convert.ToHexString(new ReadOnlySpan<byte>(h, 16)).ToLowerInvariant();
        fixed (byte* n = raw.Name)
        {
            int len = 0;
            while (len < 255 && n[len] != 0) len++;
            name = System.Text.Encoding.UTF8.GetString(n, len);
        }
        return new AuroraTableInfo(raw.Frames, raw.Origin, raw.TruncatedLength != 0, raw.TruncatedFrames != 0,
            raw.UseCustom != 0, raw.Missing != 0, raw.Serial, hash, name);
    }

    /// <summary>UI editing channel for the track's instrument (e.g. Nota Rhythm step patterns).</summary>
    public void InstrumentAction(int trackId, int id, int iarg, float farg)
    { ThrowIfDisposed(); NativeMethods.InstrumentAction(_handle, trackId, id, iarg, farg); }

    public bool SetInstrumentStateUndoable(int trackId, byte[] data)
    { ThrowIfDisposed(); return NativeMethods.InstrumentSetStateUndoable(_handle, trackId, data, data.Length) != 0; }

    public bool SetTrackGrainSample(int trackId, string path, int rootNote = 60)
    {
        ThrowIfDisposed();
        bool ok = NativeMethods.SetTrackGrainSample(_handle, trackId, path, rootNote) != 0;
        if (ok && TryGetGrainInfo(trackId, out var info)) RememberSampleName(info.SampleId, path, keepBundleCopy: true);
        return ok;
    }

    public bool SetTrackGrainRoot(int trackId, int rootNote)
    { ThrowIfDisposed(); return NativeMethods.SetTrackGrainRoot(_handle, trackId, rootNote) != 0; }

    public bool TryGetGrainInfo(int trackId, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return NativeMethods.TrackGrainInfo(_handle, trackId, out info) != 0; }

    public bool SetRhythmVoiceSample(int trackId, int voice, string path)
    {
        ThrowIfDisposed();
        bool ok = NativeMethods.RhythmSetVoiceSample(_handle, trackId, voice, path) != 0;
        if (ok && TryGetRhythmVoiceInfo(trackId, voice, out var vi)) RememberSampleName(vi.SampleId, path);
        return ok;
    }
    public bool TryGetRhythmVoiceInfo(int trackId, int voice, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceInfo(_handle, trackId, voice, out info) != 0; }
    public int RhythmVoiceSource(int trackId, int voice)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceSource(_handle, trackId, voice); }

    public int RhythmVoiceDeviceCount(int trackId, int voice)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceCount(_handle, trackId, voice); }
    public int RhythmAddVoiceDevice(int trackId, int voice, int kind)
    { ThrowIfDisposed(); return NativeMethods.RhythmAddVoiceDevice(_handle, trackId, voice, kind); }
    public bool RhythmRemoveVoiceDevice(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return NativeMethods.RhythmRemoveVoiceDevice(_handle, trackId, voice, dev) != 0; }
    public void RhythmMoveVoiceDevice(int trackId, int voice, int from, int to)
    { ThrowIfDisposed(); NativeMethods.RhythmMoveVoiceDevice(_handle, trackId, voice, from, to); }
    public string RhythmVoiceDeviceName(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return System.Runtime.InteropServices.Marshal.PtrToStringUTF8(NativeMethods.RhythmVoiceDeviceName(_handle, trackId, voice, dev)) ?? ""; }
    public int RhythmVoiceDeviceBuiltinKind(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceBuiltinKind(_handle, trackId, voice, dev); }
    public int RhythmVoiceDeviceParamCount(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceParamCount(_handle, trackId, voice, dev); }
    public string RhythmVoiceDeviceParamName(int trackId, int voice, int dev, int param)
    { ThrowIfDisposed(); return System.Runtime.InteropServices.Marshal.PtrToStringUTF8(NativeMethods.RhythmVoiceDeviceParamName(_handle, trackId, voice, dev, param)) ?? ""; }
    public float RhythmVoiceDeviceParamMin(int trackId, int voice, int dev, int param)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceParamMin(_handle, trackId, voice, dev, param); }
    public float RhythmVoiceDeviceParamMax(int trackId, int voice, int dev, int param)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceParamMax(_handle, trackId, voice, dev, param); }
    public float RhythmVoiceDeviceParamGet(int trackId, int voice, int dev, int param)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceParamGet(_handle, trackId, voice, dev, param); }
    public void RhythmVoiceDeviceParamSet(int trackId, int voice, int dev, int param, float value)
    { ThrowIfDisposed(); NativeMethods.RhythmVoiceDeviceParamSet(_handle, trackId, voice, dev, param, value); }
    public bool RhythmVoiceDeviceBypassed(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceBypassed(_handle, trackId, voice, dev) != 0; }
    public void RhythmSetVoiceDeviceBypassed(int trackId, int voice, int dev, bool bypassed)
    { ThrowIfDisposed(); NativeMethods.RhythmSetVoiceDeviceBypassed(_handle, trackId, voice, dev, bypassed ? 1 : 0); }
    public float RhythmVoiceDeviceGainReduction(int trackId, int voice, int dev)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceGainReduction(_handle, trackId, voice, dev); }
    public int RhythmVoiceDeviceScope(int trackId, int voice, int dev, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceScope(_handle, trackId, voice, dev, outSamples, maxSamples); }
    public int RhythmVoiceDeviceLayerWave(int trackId, int voice, int dev, int layer, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return NativeMethods.RhythmVoiceDeviceLayerWave(_handle, trackId, voice, dev, layer, outSamples, maxSamples); }
    public void RhythmVoiceDeviceAction(int trackId, int voice, int dev, int id, int iarg, float farg)
    { ThrowIfDisposed(); NativeMethods.RhythmVoiceDeviceAction(_handle, trackId, voice, dev, id, iarg, farg); }
    public string RhythmVoiceDeviceText(int trackId, int voice, int dev, int id)
    {
        ThrowIfDisposed();
        int n = NativeMethods.RhythmVoiceDeviceText(_handle, trackId, voice, dev, id, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n + 1];
        NativeMethods.RhythmVoiceDeviceText(_handle, trackId, voice, dev, id, buf, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }
    public string RhythmKitName(int trackId)
    { ThrowIfDisposed(); return System.Runtime.InteropServices.Marshal.PtrToStringUTF8(NativeMethods.RhythmKitName(_handle, trackId)) ?? ""; }
    public void RhythmSetKitName(int trackId, string name)
    { ThrowIfDisposed(); NativeMethods.RhythmSetKitName(_handle, trackId, name ?? ""); }
    public string RhythmMacroName(int trackId, int macro)
    { ThrowIfDisposed(); return System.Runtime.InteropServices.Marshal.PtrToStringUTF8(NativeMethods.RhythmMacroName(_handle, trackId, macro)) ?? ""; }
    public void RhythmSetMacroName(int trackId, int macro, string name)
    { ThrowIfDisposed(); NativeMethods.RhythmSetMacroName(_handle, trackId, macro, name ?? ""); }
    public int RhythmAddMacroMapping(int trackId, int macro, int voice, int device, int param, float lo, float hi)
    { ThrowIfDisposed(); return NativeMethods.RhythmAddMacroMapping(_handle, trackId, macro, voice, device, param, lo, hi); }
    public int RhythmMacroMappingCount(int trackId)
    { ThrowIfDisposed(); return NativeMethods.RhythmMacroMappingCount(_handle, trackId); }
    public bool RhythmTryGetMacroMapping(int trackId, int index, out RackMacroMapping mapping, out int curve)
    {
        ThrowIfDisposed();
        bool ok = NativeMethods.RhythmMacroMappingInfo(_handle, trackId, index, out int m, out int v, out int d, out int p, out float lo, out float hi, out curve) != 0;
        mapping = ok ? new RackMacroMapping(m, v, d, p, lo, hi) : default;
        return ok;
    }
    public bool RhythmRemoveMacroMapping(int trackId, int index)
    { ThrowIfDisposed(); return NativeMethods.RhythmRemoveMacroMapping(_handle, trackId, index) != 0; }
    public bool RhythmSetMacroMappingRange(int trackId, int index, float lo, float hi)
    { ThrowIfDisposed(); return NativeMethods.RhythmSetMacroMappingRange(_handle, trackId, index, lo, hi) != 0; }
    public bool RhythmSetMacroMappingCurve(int trackId, int index, int curve)
    { ThrowIfDisposed(); return NativeMethods.RhythmSetMacroMappingCurve(_handle, trackId, index, curve) != 0; }
    public void RhythmClearMacros(int trackId)
    { ThrowIfDisposed(); NativeMethods.RhythmClearMacros(_handle, trackId); }

    public int GrainPlayPositions(int trackId, float[] outPos)
    { ThrowIfDisposed(); return NativeMethods.TrackGrainPlayPositions(_handle, trackId, outPos, outPos.Length); }

    public int InstrumentVoiceCount(int trackId)
    { ThrowIfDisposed(); return NativeMethods.TrackActiveVoices(_handle, trackId); }

    public int InstrumentHeldNotes(int trackId, int[] outNotes)
    { ThrowIfDisposed(); return NativeMethods.TrackHeldNotes(_handle, trackId, outNotes, outNotes.Length); }

    public int InstrumentScope(int trackId, float[] outv)
    { ThrowIfDisposed(); return NativeMethods.TrackInstrumentScope(_handle, trackId, outv, outv.Length); }

    public int InstrumentOutput(int trackId, float[] outv)
    { ThrowIfDisposed(); return NativeMethods.TrackInstrumentOutput(_handle, trackId, outv, outv.Length); }

    // ---- External MIDI (specs/115) -------------------------------------------------------------

    /// <summary>Adds an instrument track with External MIDI (no destination yet). Returns its id.</summary>
    public int AddExternalMidiTrack()
    {
        ThrowIfDisposed();
        var id = NativeMethods.AddExternalMidiTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to add External MIDI track.");
        return id;
    }

    public bool SetExternalMidi(int trackId, string outputUid, int channel, string outputName = "", string roleId = "")
    {
        ThrowIfDisposed();
        return NativeMethods.ExternalMidiSet(_handle, trackId, outputUid ?? "", outputName ?? "", roleId ?? "", channel)
               == NativeMethods.NotaResult.Ok;
    }

    public ExternalMidiDestination? GetExternalMidi(int trackId)
    {
        ThrowIfDisposed();
        int channel = NativeMethods.ExternalMidiChannel(_handle, trackId);
        if (channel < 0) return null;
        string Text(int field)
        {
            int n = NativeMethods.ExternalMidiText(_handle, trackId, field, null, 0);
            if (n <= 0) return "";
            var buf = new byte[n + 1];
            NativeMethods.ExternalMidiText(_handle, trackId, field, buf, buf.Length);
            return System.Text.Encoding.UTF8.GetString(buf, 0, n);
        }
        return new ExternalMidiDestination(Text(0), channel, Text(1), Text(2));
    }

    public int ExternalMidiStatus(int trackId)
    { ThrowIfDisposed(); return NativeMethods.ExternalMidiStatus(_handle, trackId); }

    public uint ExternalMidiDropped(int trackId)
    { ThrowIfDisposed(); return NativeMethods.ExternalMidiDropped(_handle, trackId); }

    public IReadOnlyList<MidiOutputRole> MidiRoles()
    {
        ThrowIfDisposed();
        int n = NativeMethods.MidiRoleCount(_handle);
        var list = new List<MidiOutputRole>(n);
        for (int i = 0; i < n; i++)
        {
            string Text(int field)
            {
                int len = NativeMethods.MidiRoleText(_handle, i, field, null, 0);
                if (len <= 0) return "";
                var buf = new byte[len + 1];
                NativeMethods.MidiRoleText(_handle, i, field, buf, buf.Length);
                return System.Text.Encoding.UTF8.GetString(buf, 0, len);
            }
            list.Add(new MidiOutputRole(Text(0), Text(1), Text(2), Text(3)));
        }
        return list;
    }

    public bool SetMidiRoles(IReadOnlyList<MidiOutputRole> roles)
    {
        ThrowIfDisposed();
        return NativeMethods.MidiRolesSet(_handle, roles.Select(r => r.Id).ToArray(), roles.Select(r => r.Name).ToArray(),
                   roles.Select(r => r.OutputUid ?? "").ToArray(), roles.Select(r => r.OutputName ?? "").ToArray(), roles.Count)
               == NativeMethods.NotaResult.Ok;
    }

    public bool RebindMidiRole(string roleId, string outputUid, string outputName)
    { ThrowIfDisposed(); return NativeMethods.MidiRoleRebind(_handle, roleId, outputUid ?? "", outputName ?? "") == NativeMethods.NotaResult.Ok; }
}
