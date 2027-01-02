// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · moving a selected automation range up or down (specs/145, #264). A press inside
// the range holds it; the first real change opens an undo group, so the drag is heard live and
// is one step, and a cancel leaves none. A press without a drag is still a click: it clears the
// selection and moves the playhead. The maths is AutomationRangeShift.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private sealed class AutoRangeMove(ArrangementView o, IAutoRows rows, AutoEditor lane)
    {
        private const double ClickPx = 3;        // less than this is a click
        private const double Fine = 0.25;        // as a point drag with Shift
        private static readonly Cursor UpDown = new(StandardCursorType.SizeNorthSouth);
        // Teal, so it never reads as the brass loop band.
        private static readonly IBrush Band = NotaPalette.Wash(NotaPalette.Ink("#4CC2B0"), 0x30);
        private static readonly IBrush BandHot = NotaPalette.Wash(NotaPalette.Ink("#4CC2B0"), 0x45);
        private static readonly IPen Edge = new Pen(NotaPalette.Wash(NotaPalette.Ink("#4CC2B0"), 0xC0), 1);
        private static readonly IPen GhostPen = new Pen(NotaPalette.TextDisabled, 1.2) { DashStyle = new DashStyle([3, 3], 0) };

        private TrackVM? _track, _hover;
        private AutomationRangeShift? _range;
        private List<AutoPt> _before = [];
        private Point _press;
        private double _lastY, _travel, _shift;
        private bool _dragged, _writing;

        internal bool IsActive => _track is not null;

        /// <summary>Takes a plain press inside the selected range.</summary>
        internal bool Press(PointerPressedEventArgs e, TrackVM t, int row, Point pos)
        {
            bool left = e.GetCurrentPoint(rows.Owner).Properties.IsLeftButtonPressed;
            if (!left || e.ClickCount == 2 || !Movable(t, row, pos, e.KeyModifiers)) return false;
            var points = t.AutoPoints.Select(p => new AutomationPoint(p.Beat, p.Value, p.Curve));
            _range = new AutomationRangeShift(points, o._autoSelStart, o._autoSelEnd, SpaceOf(t));
            (_track, _before, _press, _lastY) = (t, t.AutoPoints, pos, pos.Y);
            (_travel, _shift, _dragged, _writing) = (0, 0, false, false);
            lane.Hold.Press(t.AutoAddress);
            e.Pointer.Capture(rows.Owner);
            rows.Owner.InvalidateVisual();
            return true;
        }

        internal bool Moved(PointerEventArgs e)
        {
            if (_track is not { } t || _range is not { } range) return false;
            if (!lane.Hold.Holds(t.AutoAddress))
            {
                Cancel();
                e.Pointer.Capture(null);
                return true;
            }
            int row = rows.IndexOf(t);
            double y = e.GetPosition(rows.Owner).Y;
            if (row < 0 || (!_dragged && Math.Abs(y - _press.Y) < ClickPx)) return true;
            _dragged = true;
            // Added up step by step, so pressing or letting go of Shift never jumps.
            _travel += (_lastY - y) * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? Fine : 1);
            _lastY = y;
            var (min, max) = o.AutoRange(t);
            double shift = range.Clamp(_travel / Math.Max(1, rows.Height(row) - 16) * (max - min));
            if (shift != _shift) Write(t, range.At(_shift = shift));
            rows.Owner.InvalidateVisual();
            return true;
        }

        internal bool Released(PointerReleasedEventArgs e)
        {
            if (_track is null) return false;
            if (e.InitialPressMouseButton != MouseButton.Left) return true;
            bool click = !_dragged;
            if (_shift == 0) Cancel(); else Finish(keep: true);
            e.Pointer.Capture(null);
            if (click)
            {
                o.ClearAutoSelection();
                o.EditCursor.Click(lane.Axis.XToBeat(_press.X), e.KeyModifiers, lane.Axis.Snap);
            }
            rows.Owner.InvalidateVisual();
            return true;
        }

        /// <summary>Puts the lane back as it was before the press, with no undo step. If the row
        /// shows another lane by now (a control being written brings up its own), that one is left
        /// alone and the move stays as far as it got: taking it back would take the write too.</summary>
        internal void Cancel()
        {
            bool same = _track is { } t && lane.Hold.Holds(t.AutoAddress);
            if (same) _track!.AutoPoints = _before;
            Finish(keep: !same);
        }

        private void Finish(bool keep)
        {
            _track = null;
            _range = null;
            lane.Hold.Release();
            if (!_writing) return;
            _writing = false;
            if (keep) o._engine?.History.EndGroup();
            else { o._engine?.History.CancelGroup(); o.Refresh(); }
            o.ThawTempoAxis();   // a move of a Tempo range held the axis still
        }

        private void Write(TrackVM t, AutomationPoint[] points)
        {
            if (!_writing) { o._engine?.History.BeginGroup(); _writing = true; }
            t.AutoPoints = points.Select(p => new AutoPt { Beat = p.Beat, Value = p.Value, Curve = p.Curve }).ToList();
            lane.CommitAutoDuringDrag(t);
        }

        // The Tempo lane shows a part of what it takes (FR-003a).
        private AutomationValueSpace SpaceOf(TrackVM t)
        {
            var (min, max) = o.AutoRange(t);
            bool tempo = t.AutoTarget == AutomationTarget.Tempo;
            return new(tempo ? TempoMin : min, tempo ? TempoMax : max, o.AutoSteps(t), o.AutoCurrent(t));
        }

        private bool HasRange(TrackVM t) => ReferenceEquals(o._autoSelTrack, t) && o.HasAutoSelection;

        // Shift starts a new range and Alt on a segment bends it, inside a range too.
        private bool Movable(TrackVM t, int row, Point p, KeyModifiers keys)
        {
            if (!HasRange(t) || p.X < lane.Axis.BeatToX(o._autoSelStart) || p.X > lane.Axis.BeatToX(o._autoSelEnd)) return false;
            if (keys.HasFlag(KeyModifiers.Shift)) return false;
            return !keys.HasFlag(KeyModifiers.Alt) || lane.HitSegment(t, row, p) is null;
        }

        // ---- hover ----

        /// <summary>Lights the range under the pointer and shows that it moves up and down.</summary>
        internal bool Hover(Point p, KeyModifiers keys)
        {
            int row = rows.RowAtY(p.Y);
            var t = row >= 0 ? rows.TrackAt(row) : null;
            if (t is null || lane.OnPill(row, p) || lane.IsMappingCursor || !Movable(t, row, p, keys)) { ClearHover(); return false; }
            if (!ReferenceEquals(_hover, t)) { _hover = t; rows.Owner.InvalidateVisual(); }
            rows.Owner.Cursor = UpDown;
            return true;
        }

        internal void ClearHover()
        {
            if (ReferenceEquals(rows.Owner.Cursor, UpDown)) rows.Owner.Cursor = null;
            if (_hover is null) return;
            _hover = null;
            rows.Owner.InvalidateVisual();
        }

        // ---- drawing ----

        /// <summary>The selected span: a teal wash and edges. Under the pointer its line takes the
        /// accent; while it moves, the old line stays dashed and the shift is written beside it.</summary>
        internal void Draw(DrawingContext ctx, TrackVM t, int row, double w)
        {
            if (!HasRange(t)) return;
            double x0 = lane.Axis.BeatToX(o._autoSelStart), x1 = lane.Axis.BeatToX(o._autoSelEnd), y = rows.Top(row), h = rows.Height(row);
            if (Math.Min(w, x1) <= Math.Max(0, x0)) return;
            var band = new Rect(new Point(Math.Max(0, x0), y), new Point(Math.Min(w, x1), y + h));
            bool moving = _dragged && ReferenceEquals(_track, t);
            bool hot = ReferenceEquals(_track, t) || ReferenceEquals(_hover, t);
            ctx.FillRectangle(hot ? BandHot : Band, band);
            if (x0 >= 0) ctx.DrawLine(Edge, new Point(x0, y), new Point(x0, y + h));
            if (x1 <= w) ctx.DrawLine(Edge, new Point(x1, y), new Point(x1, y + h));
            if (!hot) return;
            using (ctx.PushClip(band))
            {
                if (moving) lane.DrawEnvelope(ctx, t, row, w, Sorted(_before), GhostPen);
                lane.DrawEnvelope(ctx, t, row, w, Sorted(t.AutoPoints), AutoHoverPen);
            }
            if (!moving) return;
            foreach (var p in t.AutoPoints)
                if (p.Beat >= o._autoSelStart - 1e-6 && p.Beat <= o._autoSelEnd + 1e-6)
                    ctx.DrawEllipse(NotaPalette.Accent, null, lane.PointOf(t, row, p), 3.5, 3.5);
            // Beside the line, not over it: a short row has room only above or below.
            double middle = (o._autoSelStart + o._autoSelEnd) / 2;
            double value = AutomationRangeShift.ValueAt([.. Sorted(t.AutoPoints).Select(p => new AutomationPoint(p.Beat, p.Value, p.Curve))], middle);
            bool below = lane.PointOf(t, row, new AutoPt { Beat = middle, Value = (float)value }).Y < band.Center.Y;
            DrawShift(ctx, band, below);
        }

        private static List<AutoPt> Sorted(IEnumerable<AutoPt> points) => points.OrderBy(p => p.Beat).ToList();

        private void DrawShift(DrawingContext ctx, Rect band, bool below)
        {
            var ft = new NotaFormattedText(ShiftText(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, TooltipText);
            var chip = new Rect(band.Center.X - ft.Width / 2 - 5, below ? band.Bottom - ft.Height - 9 : band.Y + 3, ft.Width + 10, ft.Height + 6);
            ctx.DrawRectangle(TooltipBg, null, chip, NotaRadius.SwitchValue, NotaRadius.SwitchValue);
            ctx.DrawText(ft, new Point(chip.X + 5, chip.Y + 3));
        }

        /// <summary>"+18 %" of the parameter's range, or "−1 level" for a stepped one.</summary>
        internal string ShiftText()
        {
            if (_range is not { } range) return "";
            var (amount, levels) = range.Describe(_shift);
            if (!levels) return NotaNum.Str(amount * 100, "+0;\u22120;0") + "\u2009%";
            string sign = amount > 0 ? "+" : amount < 0 ? "\u2212" : "";
            return sign + Loc.Plural("arrangement.auto_range.levels", (long)Math.Abs(amount));
        }
    }
}
