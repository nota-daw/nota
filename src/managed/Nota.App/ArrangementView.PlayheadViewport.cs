// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;

namespace Nota.App;

public sealed partial class ArrangementView
{
    // A temporary range belongs to the viewport. It must never extend the project itself.
    private sealed class PlayheadViewport(ArrangementView view)
    {
        private double _followTimelineEnd;

        public void ResetExtension() => _followTimelineEnd = 0;

        public bool Reveal()
        {
            view.SetFollowSuspended(false);
            double laneWidth = view._lanes.Bounds.Width;
            if (laneWidth <= 0 || view._pixelsPerBeat <= 0) return false;
            double playheadX = view.BeatToX(view._displayPlayheadBeats), margin = laneWidth * 0.05;
            if (playheadX >= margin && playheadX <= laneWidth - margin) return false;
            ExtendTimelineForPlayhead(view._displayPlayheadBeats, laneWidth);
            double target = Math.Clamp(view.ScrollBeatForX(view._displayPlayheadBeats, laneWidth * 0.25), 0, Math.Max(0, view._hScroll.Maximum));
            if (Math.Abs(target - view._scrollBeats) < 1e-6) return false;
            view._scrollBeats = target;
            view._hScroll.Value = target;
            view.Redraw();
            return true;
        }

        // Keep the horizontal range ahead of the playhead when Follow Playhead or Show Playhead
        // tracks playback/recording beyond the last clip.
        private bool ExtendTimelineForPlayhead(double playheadBeats, double laneWidth)
        {
            if (laneWidth <= 0 || view._pixelsPerBeat <= 0) return false;
            double bar = Math.Max(1, view._beatsPerBar);
            double rightEdge = view.TempoAxis
                ? view.TempoBeat(view.TempoSeconds(playheadBeats) + laneWidth / (view._pixelsPerBeat * 2))
                : playheadBeats + laneWidth / view._pixelsPerBeat;
            if (rightEdge <= view._totalBeats) return false;
            double extended = Math.Ceiling((rightEdge + 16) / bar) * bar;
            _followTimelineEnd = Math.Max(_followTimelineEnd, extended);
            view._totalBeats = Math.Max(view._totalBeats, _followTimelineEnd);
            view.SyncScroll(laneWidth);
            if (view._overviewRow.IsVisible) view._overview.InvalidateVisual();
            return true;
        }

        // Recentre the horizontal scroll on the playhead (called each tick while following +
        // playing). Clamped to the scroll range, so near the start the playhead sits where it
        // lands; past the arrangement end the range extends so Follow keeps scrolling.
        // Returns true when the scroll actually moved, so the caller can repaint the lane
        // surface (a programmatic view._hScroll.Value change does NOT raise the Scroll event that
        // otherwise redraws the lanes).
        public bool Center()
        {
            double laneWidth = view._lanes.Bounds.Width;
            if (laneWidth <= 0 || view._pixelsPerBeat <= 0) return false;
            bool extended = ExtendTimelineForPlayhead(view._displayPlayheadBeats, laneWidth);
            double target = Math.Clamp(view.ScrollBeatForX(view._displayPlayheadBeats, laneWidth / 2.0), 0, Math.Max(0, view._hScroll.Maximum));
            if (Math.Abs(target - view._scrollBeats) < 1e-6)
            {
                if (extended) view.UpdateOverviewRange();
                return false;
            }
            view._scrollBeats = target;
            view._hScroll.Value = target;
            view.PositionMeterMarkers();
            view.UpdateOverviewRange();
            return true;
        }

        public void RecomputeTotalBeats()
        {
            double end = 0;
            foreach (var t in view._tracks)
                foreach (var c in t.Clips)
                    end = Math.Max(end, c.StartBeat + c.LengthBeats);
            double bar = Math.Max(1, view._beatsPerBar);
            double contentEnd = Math.Max(64, Math.Ceiling(end / bar) * bar + 16);
            if (_followTimelineEnd > 0
                && (contentEnd >= _followTimelineEnd
                    || (view._engine is not { Transport.IsPlaying: true }
                        && view._displayPlayheadBeats <= contentEnd
                        && view._scrollBeats + view.ViewportBeats <= contentEnd)))
                _followTimelineEnd = 0;
            view._totalBeats = Math.Max(contentEnd, _followTimelineEnd);
        }
    }
}
