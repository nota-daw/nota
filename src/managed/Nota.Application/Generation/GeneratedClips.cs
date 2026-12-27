// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Application.Generation;

/// <summary>Puts generated audio in the arrangement as an ordinary warped clip (specs/152 FR-008,
/// FR-013). Runs on the control thread.</summary>
public sealed class GeneratedClips(TrackCollection tracks, EditHistory history, SampleProvenance samples)
{
    /// <summary>A placed clip, found again by what it plays and where, because an index moves when
    /// other clips come and go.</summary>
    public sealed record Placed(Track Track, long SampleId, double StartBeat);

    /// <summary>Where a generation will land, kept while it runs. <see cref="Own"/>: the track was
    /// added for it.</summary>
    public sealed record Target(Track Track, double Start, bool Own, ulong Edits);

    /// <summary>Settles where the result goes, before it exists: <paramref name="track"/> if it is
    /// free there, otherwise a new audio track.</summary>
    public Target Begin(Track? track, double start, double length)
    {
        bool own = track is null || !tracks.Contains(track) || !IsFree(track, start, length);
        return new Target(own ? tracks.AddAudio() : track!, start, own, history.EditCount);
    }

    /// <summary>Places the result at its target. The step that added the track is taken back first
    /// when nothing was edited since, so that the track and its clip undo together.</summary>
    public Placed Finish(Target target, GeneratedAudio audio)
    {
        if (!target.Own) return Place(audio, target.Track, target.Start);
        if (TakeBack(target)) return Place(audio, null, target.Start);
        history.BeginGroup();
        try
        {
            var placed = Place(audio, target.Track, target.Start);
            if (placed.Track == target.Track) placed.Track.Name = audio.Name;
            return placed;
        }
        finally { history.EndGroup(); }
    }

    /// <summary>Nothing came of it: an added track goes, unless something was put on it.</summary>
    public void Abandon(Target target)
    {
        if (!target.Own || !tracks.Contains(target.Track) || TakeBack(target)) return;
        if (target.Track.TryGetSnapshot(out var info) && info.ClipCount == 0) tracks.Remove(target.Track);
    }

    private bool TakeBack(Target target)
        => tracks.Contains(target.Track) && history.EditCount == target.Edits && history.CanUndo && history.Undo();

    /// <summary>Whether <paramref name="track"/> can take a clip there without covering another.</summary>
    public static bool IsFree(Track track, double start, double length)
    {
        if (!track.TryGetSnapshot(out var info) || info.Kind != TrackKind.Audio) return false;
        for (int i = 0; i < info.ClipCount; i++)
            if (track.Clips.TryGetSnapshot(i, out var c) && c.StartBeat < start + length - 1e-6 && c.StartBeat + c.LengthBeats > start + 1e-6)
                return false;
        return true;
    }

    /// <summary>Places the clip on <paramref name="track"/> when it is still there and free, and on
    /// a new audio track otherwise. One undo step.</summary>
    public Placed Place(GeneratedAudio audio, Track? track, double start)
    {
        history.BeginGroup();
        try
        {
            if (track is null || !tracks.Contains(track) || !IsFree(track, start, audio.LengthBeats))
            {
                track = tracks.AddAudio();
                track.Name = audio.Name;
            }
            return Add(audio, track, start);
        }
        finally { history.EndGroup(); }
    }

    /// <summary>Puts <paramref name="audio"/> where the placed clip is, in one undo step. When that
    /// clip is gone it is placed as a new one at <paramref name="start"/>.</summary>
    public Placed Replace(Placed old, GeneratedAudio audio, double start)
    {
        int at = IndexOf(old);
        if (at < 0) return Place(audio, tracks.Contains(old.Track) ? old.Track : null, start);
        history.BeginGroup();
        try
        {
            old.Track.Clips.Remove(at);
            return Add(audio, old.Track, old.StartBeat);
        }
        finally { history.EndGroup(); }
    }

    public int IndexOf(Placed placed)
    {
        if (!tracks.Contains(placed.Track) || !placed.Track.TryGetSnapshot(out var info)) return -1;
        for (int i = 0; i < info.ClipCount; i++)
            if (placed.Track.Clips.TryGetAudioClipInfo(i, out var c) && c.SampleId == placed.SampleId && Math.Abs(c.StartBeat - placed.StartBeat) < 1e-6)
                return i;
        return -1;
    }

    private Placed Add(GeneratedAudio audio, Track track, double start)
    {
        int clip = track.Clips.AddAudio(audio.Path, start, 0, 0, 1f);
        if (clip < 0 || !track.Clips.TryGetAudioClipInfo(clip, out var info))
            throw new InvalidOperationException(Localization.Loc.F("main.audio_import.failed_to_load", audio.Name));
        samples.RememberSample(info.SampleId, audio.Path);
        track.Clips.SetName(clip, audio.Name);
        Shape(track.Clips, clip, audio);
        return new Placed(track, info.SampleId, start);
    }

    /// <summary>Warp markers on the bar lines, the warp mode of its kind and its shift, on a clip
    /// that plays the whole file: an arrangement clip or a Session slot's.</summary>
    public static void Shape(ClipCollection clips, int clip, GeneratedAudio audio)
    {
        clips.SetWarp(clip, true, audio.Kind switch
        {
            GenerationKind.Loop => WarpMode.Beats,
            GenerationKind.Melody => WarpMode.Complex,
            _ => WarpMode.ComplexPro,
        });
        // The markers a clip starts with stand on the file's two ends.
        double frames = clips.GetWarpMarkers(clip).SourceFrames[^1];
        if (audio.Semitones != 0) clips.SetPitch(clip, audio.Semitones);
        // The file is cut to its length, so its bars are even and only their number matters.
        var beats = new List<double>();
        for (double b = 0; b < audio.LengthBeats - 1e-6; b += audio.BeatsPerBar) beats.Add(b);
        beats.Add(audio.LengthBeats);
        clips.SetWarpMarkers(clip, beats.Select(b => b / audio.LengthBeats * frames).ToArray(), beats.ToArray());
    }
}
