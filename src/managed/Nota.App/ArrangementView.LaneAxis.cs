// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The horizontal axis an automation editor draws on. The tracks and the footer rows share the
// Arrangement's; Modular's timeline (specs/164) has a zoom and scroll of its own over the same
// tempo and meter.

using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Presentation.Arrangement;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private sealed class LaneAxis(ArrangementView view, TimelineViewport viewport)
    {
        private bool Shared => ReferenceEquals(viewport, view._viewport);

        public TimelineViewport Viewport => viewport;
        public ResolvedGrid Grid => SnapGrid.Resolve(EditorGrids.Shared.Get(EditorKind.Arrangement), viewport.PixelsPerBeat, view.GridBarLength);

        public double BeatToX(double beat) => Shared ? view.BeatToX(beat)
            : view.TempoAxis ? (view.TempoSeconds(beat) - view.TempoSeconds(viewport.ScrollBeats)) * viewport.PixelsPerSecond
            : (beat - viewport.ScrollBeats) * viewport.PixelsPerBeat;

        public double XToBeat(double x) => Shared ? view.XToBeat(x) : viewport.BeatAfter(viewport.ScrollBeats, x);

        public double Snap(double beat)
        {
            var g = Grid;
            if (!g.SnapOn) return beat;
            return view._meterGrid?.Snap(beat, g.Snap) ?? SnapGrid.SnapBeat(beat, g.Snap.Beats(view.GridBarLength), view.GridBarLength);
        }

        public double SnapMaybe(double beat, KeyModifiers keys) => keys.HasFlag(KeyModifiers.Alt) ? beat : Snap(beat);

        /// <summary>The vertical grid over a lane-wide canvas on this axis; see the view's DrawGrid.</summary>
        public void DrawGrid(DrawingContext ctx, double w, double h)
        {
            if (viewport.PixelsPerBeat <= 0) return;
            var draw = Grid.Draw;
            double step = draw.Beats(view.GridBarLength);
            double bar = view.TempoAxis ? view.TempoBarLength : view._beatsPerBar > 0 ? view._beatsPerBar : 4;
            double first = XToBeat(0), last = XToBeat(w);
            var lines = view._meterGrid?.Lines(first, last, region => draw.Beats(region.BarLength))
                ?? SnapGrid.GridLines(first, last, step, view.GridBarLength);
            foreach (double b in lines)
            {
                double x = BeatToX(b);
                IPen pen;
                if (view._meterGrid is { } meter)
                {
                    var region = meter.AtBeat(b);
                    double offset = b - region.StartBeat;
                    bool barLine = IsWhole(offset / region.BarLength);
                    pen = barLine && PhraseLines.StartsPhrase(meter.BarAtBeat(b), view._phraseBars) ? PhrasePen
                        : barLine ? BarPen : IsWhole(offset / region.BeatLength) ? BeatPen : SubBeatPen;
                }
                else
                    pen = PhraseLines.IsPhraseLine(b, view._phraseBars, view.GridBarLength) ? PhrasePen
                        : IsWhole(b / bar) ? BarPen : IsWhole(b) ? BeatPen : SubBeatPen;
                ctx.DrawLine(pen, new Point(x, 0), new Point(x, h));
            }

            if (view._meterGrid is { } accents)
                foreach (double beat in accents.AccentLines(first, last, viewport.PixelsPerBeat))
                {
                    double x = BeatToX(beat);
                    ctx.DrawLine(GridAccentPen, new Point(x, 0), new Point(x, h));
                }

            static bool IsWhole(double v) => Math.Abs(v - Math.Round(v)) < 1e-6;
        }
    }
}
