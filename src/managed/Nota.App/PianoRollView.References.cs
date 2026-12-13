// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Nota.Application;

namespace Nota.App;

public sealed partial class PianoRollView
{
    private const double GhostNoteOpacity = 0.25;
    private readonly HashSet<int> _hiddenGhostTracks = new();

    private bool IsHiddenGhost(int noteIndex)
    {
        int owner = _owner[noteIndex];
        return owner != _set.Active && _hiddenGhostTracks.Contains(_set.Clips[owner].TrackId);
    }

    internal void SetGhostTrackVisible(int trackId, bool visible)
    {
        if (visible) _hiddenGhostTracks.Remove(trackId);
        else
        {
            SettlePlacement();
            _hiddenGhostTracks.Add(trackId);
            _selection.RemoveWhere(i => i >= 0 && i < _owner.Count && IsHiddenGhost(i));
        }
        Invalidate();
        Changed?.Invoke();
    }
    internal double ReferenceTimelineEnd { get; set; }
    private bool HasReferenceTimeline => _referenceClips.Count > 0;
    private double ReferenceRulerStart => HasReferenceTimeline ? -Origin : TimelineStartBeat;
    private double ReferenceRulerEnd => HasReferenceTimeline ? Math.Max(_lengthBeats, ReferenceTimelineEnd - Origin) : _lengthBeats;
    internal double? DisplayPlayheadBeat => HasReferenceTimeline || _showArrangementPlayhead
        ? _referencePlayheadBeat : _playheadBeat >= 0 ? _playheadBeat : null;
    private IReadOnlyList<(ArrangementView.TrackVM Track, ArrangementView.ClipVM Clip)> _referenceClips =
        Array.Empty<(ArrangementView.TrackVM, ArrangementView.ClipVM)>();

    internal void SetReferenceClips(IReadOnlyList<(ArrangementView.TrackVM Track, ArrangementView.ClipVM Clip)> clips)
    {
        _referenceClips = clips;
        _strip.Relayout();
        UpdateReferenceView();
    }

    internal void UpdateReferenceView()
    {
        SyncScroll();
        Invalidate();
    }

    // References inside the open clips paint behind editable notes. References outside
    // paint after the trim wash, which dims retained notes but must not dim references.
    private void DrawReferenceNotes(DrawingContext ctx, double width, double height, bool outside, bool velocityLane = false)
    {
        if (_referenceClips.Count == 0) return;
        var region = new GeometryGroup();
        double leftEdge = 0;
        foreach (var (start, end) in CoveredSpans())
        {
            double x0 = Math.Clamp(BeatToX(start), 0, width);
            double x1 = Math.Clamp(BeatToX(end), 0, width);
            if (outside) AddRegion(leftEdge, x0);
            else AddRegion(x0, x1);
            leftEdge = x1;
        }
        if (outside) AddRegion(leftEdge, width);
        if (region.Children.Count == 0) return;
        using var coverage = ctx.PushGeometryClip(region);
        double left = Origin + ScrollBeats, right = left + width / _pixelsPerBeat;
        double top = _bodyScroll.Offset.Y, bottom = top + _bodyScroll.Viewport.Height;
        using var opacity = ctx.PushOpacity(GhostNoteOpacity);
        foreach (var (track, clip) in _referenceClips)
        {
            if (_hiddenGhostTracks.Contains(track.Id)) continue;
            double clipEnd = clip.StartBeat + clip.LengthBeats;
            if (clipEnd <= left || clip.StartBeat >= right || clip.Notes is not { } notes) continue;
            if (_set.IndexOf(track.Id, clip.ClipIndex) >= 0) continue;
            var brush = ArrangementView.TrackBrush(track.ColorIndex);
            foreach (var (note, noteBegin, noteEnd) in ReferenceSpans(clip, notes, left - clip.StartBeat, right - clip.StartBeat))
            {
                double start = clip.StartBeat + noteBegin, end = clip.StartBeat + noteEnd;
                if (end <= left || start >= right || start >= end) continue;
                double x = BeatToX(start - Origin);
                if (velocityLane)
                {
                    if (start >= left)
                        DrawVelocityMarker(ctx, brush, brush, x + 3, note.Velocity, height);
                    continue;
                }
                if (!HasRow(note.Pitch)) continue;
                double y = PitchY(note.Pitch);
                if (y + RowH <= top || y >= bottom) continue;
                double xEnd = BeatToX(end - Origin);
                ctx.FillRectangle(brush, new Rect(x, y, Math.Max(2, xEnd - x - 1), FilledRowHeight),
                    (float)NotaRadius.FineValue);
            }
        }

        void AddRegion(double x0, double x1)
        {
            if (x1 > x0) region.Children.Add(new RectangleGeometry(new Rect(x0, 0, x1 - x0, height)));
        }
    }

    // A reference clip's notes as clip-relative spans, cut to the clip. A looped Arrangement clip
    // repeats its source region [Begin, End) from Offset, as the Arrangement draws it.
    private static IEnumerable<(MidiNote Note, double Begin, double End)> ReferenceSpans(
        ArrangementView.ClipVM clip, MidiNote[] notes, double visibleFrom, double visibleTo)
    {
        if (clip.ArrangementLoop is { } loop && loop.End > loop.Begin)
        {
            double period = loop.End - loop.Begin;
            double phase = loop.Offset % period;
            if (phase < 0) phase += period;
            double from = Math.Max(0, visibleFrom), to = Math.Min(clip.LengthBeats, visibleTo);
            double origin = Math.Floor((from + phase) / period) * period - phase;
            for (int occurrence = 0; occurrence < 1024 && origin < to; ++occurrence, origin += period)
            {
                double begin = Math.Max(0, origin), end = Math.Min(clip.LengthBeats, origin + period);
                foreach (var note in notes)
                {
                    double noteBegin = Math.Max(begin, origin + note.StartBeat - loop.Begin);
                    double noteEnd = Math.Min(end, origin + note.StartBeat + note.LengthBeats - loop.Begin);
                    if (noteBegin < noteEnd) yield return (note, noteBegin, noteEnd);
                }
            }
            yield break;
        }
        foreach (var note in notes)
        {
            double noteBegin = Math.Max(0, note.StartBeat);
            double noteEnd = Math.Min(clip.LengthBeats, note.StartBeat + note.LengthBeats);
            if (noteBegin < noteEnd) yield return (note, noteBegin, noteEnd);
        }
    }
}
