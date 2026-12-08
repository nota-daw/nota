// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Nota.App;

public sealed partial class PianoRollView
{
    internal ArrangementView? FollowTimeline { get; init; }
    private IPointer? _navigationPointer;
    private bool _showArrangementPlayhead;
    private double _followTimelineEnd;

    // The recording range belongs to the view. Keep the reached space available after
    // stopping, including when no notes were played and the clip never grew.
    private double VisibleRulerStart => _followTimelineEnd > 0 ? -Origin : ReferenceRulerStart;
    private double VisibleRulerEnd => Math.Max(ReferenceRulerEnd, _followTimelineEnd - Origin);

    internal void SetArrangementPlayhead(double projectBeat, bool playing, bool recording, bool reveal = false)
    {
        var timeline = FollowTimeline;
        bool follow = timeline?.FollowPlayhead == true;
        double beat = projectBeat - Origin;
        SetPlayhead(beat, true, follow);
        if (!follow || timeline is null || ViewportBeats <= 0) return;

        double end = Math.Max(_followTimelineEnd, timeline.TimelineEndBeat);
        if (playing && recording && projectBeat + ViewportBeats / 2 > end)
            end = Math.Ceiling(projectBeat + ViewportBeats);
        bool rangeChanged = end != _followTimelineEnd;
        _followTimelineEnd = end;

        double target = _scrollBeats;
        bool editing = _navigationPointer?.Captured is Visual captured && this.IsVisualAncestorOf(captured);
        if ((playing || reveal) && !timeline.FollowSuspended && !editing)
            target = Math.Clamp(beat - ViewportBeats / 2, MinScrollBeats, MaxScrollBeats);
        if (!rangeChanged && Math.Abs(target - _scrollBeats) < 1e-6) return;

        _scrollBeats = target;
        SyncScroll();
        InvalidateTimeAxis();
    }
}
