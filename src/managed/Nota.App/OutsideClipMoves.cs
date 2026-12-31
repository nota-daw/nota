// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

/// <summary>An edit from outside the window can shift clip indices without saying so. The Arrangement's rows
/// still show the clips as they were, so the open editors can follow theirs, or close with it.</summary>
internal static class OutsideClipMoves
{
    /// <summary>Refresh the Arrangement and pass on where the clips of <paramref name="tracks"/> went, as a
    /// block move, so an undo of the edit takes the editors back too.</summary>
    public static void Refresh(ArrangementView timeline, IEnumerable<int> tracks)
    {
        var before = tracks.Where(t => t > 0).Distinct().ToDictionary(t => t, t => Faces(timeline, t));
        timeline.Refresh();
        var moved = new Dictionary<(int Track, int Clip), (int Track, int Clip)?>();
        var starts = new Dictionary<int, IReadOnlyList<double>>();
        foreach (var (track, faces) in before)
        {
            var to = ClipFollow.Map(faces, Faces(timeline, track));
            if (ClipFollow.IsIdentity(to)) continue;
            for (int c = 0; c < to.Length; c++) moved[(track, c)] = to[c] is { } i ? (track, i) : null;
            starts[track] = faces.Select(f => f.Start).ToList();
        }
        if (moved.Count > 0) timeline.RaiseClipsMoved(new ClipBlockMove(moved, starts, timeline.ClipStartsOf(starts.Keys)));
    }

    /// <summary>The clip starts the Arrangement shows now, kept for after its next refresh.</summary>
    public static StartsOf Shown(ArrangementView timeline)
    {
        var shown = timeline.ClipsAsShown;
        return tracks => tracks.ToDictionary(t => t, t => (IReadOnlyList<double>)(shown.TryGetValue(t, out var clips) ? [.. clips.Select(c => c.StartBeat)] : []));
    }

    private static ClipFace[] Faces(ArrangementView timeline, int track)
        => timeline.ClipsAsShown.TryGetValue(track, out var clips) ? [.. clips.Select(Face)] : [];

    private static ClipFace Face(ArrangementView.ClipVM clip)
    {
        var content = new HashCode();
        content.Add(clip.IsMidi);
        if (clip.IsMidi) foreach (var note in clip.Notes ?? []) content.Add(note);
        else { content.Add(clip.PeakSource); content.Add(clip.Name); }
        return new ClipFace(clip.StartBeat, clip.LengthBeats, content.ToHashCode());
    }

    public static IReadOnlyList<double> StartsOf(Engine.Engine? engine, int track)
    {
        var starts = new List<double>();
        while (engine?.Tracks.TryGetClipSnapshot(track, starts.Count, out var clip) == true) starts.Add(clip.StartBeat);
        return starts;
    }

    /// <summary>An open preview is taken back out of the clips it went into, at the indices they have now.</summary>
    public static void CancelPreview(PianoRollView roll, Func<int, int, (int Track, int Clip)?> where)
    {
        if (!roll.Previewing) return;
        roll.Clips.Reindex(where);
        roll.PreviewClipsMoved?.Invoke(where);
        roll.CancelPreview();
    }

    /// <summary>Index −1, which no clip has, stands for one that is gone.</summary>
    public static void Reindex(List<(int Track, int Clip, ulong Source, MidiNote[] Original, MidiNote[] Preview)> kept, Func<int, int, (int Track, int Clip)?> where)
    {
        foreach (ref var k in CollectionsMarshal.AsSpan(kept)) (k.Track, k.Clip) = where(k.Track, k.Clip) ?? (k.Track, -1);
    }

    /// <summary>Whether an audio editor's clip, in the Arrangement or a Session slot, is still there.</summary>
    public static bool HasAudio(Engine.Engine engine, int trackId, int clip)
        => Session.AudioClipScene(clip) is >= 0 and var scene
            ? engine.Tracks.FindById(trackId) is { } track && engine.Session.TryGetAudioSlot(track, scene, out _)
            : engine.Tracks.TryGetClipSnapshot(trackId, clip, out var info) && info.Kind != ClipKind.Midi;

    /// <summary>Read a Session slot again without dropping the picked notes or the place in view.</summary>
    public static void ReloadSlot(PianoRollView roll, MidiNote[] notes, double length, ISolidColorBrush brush)
    {
        var slot = roll.Clips.Clips[0];
        roll.Clips.UpdateGeometry(slot.TrackId, slot.ClipIndex, slot.StartBeat, length);
        roll.SetClips(roll.Clips, [new ClipNotes(slot.TrackId, slot.ClipIndex, notes)], _ => brush, keepSelection: true, preserveView: true);
    }
}
