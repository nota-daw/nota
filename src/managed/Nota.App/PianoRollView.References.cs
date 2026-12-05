// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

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
    internal double? DisplayPlayheadBeat => HasReferenceTimeline ? _referencePlayheadBeat : _playheadBeat >= 0 ? _playheadBeat : null;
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

    private void DrawReferenceNotes(DrawingContext ctx, double width, double? velocityLaneHeight = null)
    {
        if (_referenceClips.Count == 0) return;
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
            foreach (var note in notes)
            {
                double noteStart = clip.StartBeat + note.StartBeat;
                double start = Math.Max(clip.StartBeat, noteStart), end = Math.Min(clipEnd, noteStart + note.LengthBeats);
                if (end <= left || start >= right || start >= end) continue;
                double x = BeatToX(start - Origin);
                if (velocityLaneHeight is { } height)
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
    }
}
