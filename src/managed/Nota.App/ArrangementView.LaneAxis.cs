// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The horizontal axis an automation editor draws on. The tracks and the footer rows share the
// Arrangement's; Modular's timeline (specs/164) has a zoom and scroll of its own over the same
// tempo and meter.

using Avalonia.Input;
using Nota.Application.Editing;
using Nota.Presentation.Arrangement;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private sealed class LaneAxis(ArrangementView view, TimelineViewport viewport)
    {
        private bool Shared => ReferenceEquals(viewport, view._viewport);

        public TimelineViewport Viewport => viewport;
        public ResolvedGrid Grid => view.GridAt(viewport.PixelsPerBeat);

        public double BeatToX(double beat) => Shared ? view.BeatToX(beat)
            : view.TempoAxis ? (view.TempoSeconds(beat) - view.TempoSeconds(viewport.ScrollBeats)) * viewport.PixelsPerSecond
            : (beat - viewport.ScrollBeats) * viewport.PixelsPerBeat;

        public double XToBeat(double x) => Shared ? view.XToBeat(x) : viewport.BeatAfter(viewport.ScrollBeats, x);

        public double Snap(double beat) => view.Snap(beat, Grid);
        public double SnapMaybe(double beat, KeyModifiers keys) => keys.HasFlag(KeyModifiers.Alt) ? beat : Snap(beat);
    }
}
