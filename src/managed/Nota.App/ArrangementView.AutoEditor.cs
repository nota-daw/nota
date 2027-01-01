// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · automation lane editor (specs/045-return-master-lanes). One editor for every
// row that shows an automation lane — the scrolling track lanes and the pinned return rows in
// the footer — so a return's lane edits exactly like a track's: target pill, points, snap,
// fine drag, curve bends, range selection and its clipboard. The editor owns the gesture state
// and drawing; the control hosting it supplies the rows through IAutoRows.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Presentation;
using Nota.Presentation.Arrangement;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ArrangementView
{
    /// <summary>The rows an <see cref="AutoEditor"/> edits, in its owner's coordinates.</summary>
    private interface IAutoRows
    {
        Control Owner { get; }
        int RowAtY(double y);               // row under y, or -1
        TrackVM TrackAt(int i);
        int IndexOf(TrackVM t);             // -1 when the track is no longer a row here
        double Top(int i);
        double Height(int i);
        bool Editable(int i);               // false for a row with no room for an envelope
        (int lo, int hi) VisibleRange { get; }
    }

    private sealed class AutoEditor
    {
        private readonly ArrangementView _o;
        private readonly IAutoRows _rows;
        private readonly Control _owner;
        private readonly LaneAxis _axis;
        private readonly AutoRangeMove _range;   // a selected range moving up or down (#264)
        internal LaneAxis Axis => _axis;
        public AutoEditor(ArrangementView o, IAutoRows rows, LaneAxis? axis = null) { _o = o; _rows = rows; _owner = rows.Owner; _axis = axis ?? o._axis; _range = new AutoRangeMove(o, rows, this); }

        /// <summary>A point drag, curve bend or range selection is live.</summary>
        private bool _timeMapping;
        private TrackVM? _mappingTrack;
        private IPointer? _mappingPointer;
        private static readonly Cursor MappingCursor = new(StandardCursorType.SizeWestEast);
        internal bool IsActive => _timeMapping || _autoDrag is not null || _bendLeft is not null || _rangeTrack is not null || _range.IsActive;
        internal bool IsMappingCursor => ReferenceEquals(_owner.Cursor, MappingCursor);

        /// <summary>Drop a live gesture (capture lost / cancel). False when nothing was live.</summary>
        internal bool Cancel()
        {
            if (!IsActive) return false;
            if (_timeMapping) EndTimeMapping(false);
            _rangeTrack = null;
            _range.Cancel();   // before the hold goes: it asks whether its lane is still shown
            EndPointEdit();
            return true;
        }

        // Automation editing (M9-A3).
        private AutoPt? _autoDrag;
        private TrackVM? _autoDragTrack;
        private double _autoDragLo, _autoDragHi;   // neighbour beats — a point can't be dragged past them (req 8.2.3)
        private float _autoDragStartVal;           // value at grab (for Shift fine-mode, req 8.2.2)
        private AutoPt? _bendLeft, _bendRight;   // segment being bent (M9-D)
        private TrackVM? _bendTrack;
        // The lane the live gesture writes. The engine lane is updated live (no undo) so the device
        // follows in real time; the first update checkpoints undo once, the rest are raw.
        internal LaneHold<AutomationAddress> Hold { get; } = new();
        private AutoPt? _hoverPoint;             // point / segment-left under the cursor (hover feedback)
        private AutoPt? _hoverSegLeft;
        private TrackVM? _hoverTrack;
        private TrackVM? _rangeTrack;            // Shift-drag time-range selection in progress (Phase 2)
        private double _rangeAnchor;
        internal bool IsEditingPoint => _autoDrag != null || _bendLeft != null || _range.IsActive;   // M9-C/D: don't clobber a hand-edit
        /// <summary>The point being dragged on <paramref name="t"/>, else the one hovered there.</summary>
        internal AutoPt? ActivePoint(TrackVM t)
            => ReferenceEquals(_autoDragTrack, t) && _autoDrag is { } d ? d
             : ReferenceEquals(_hoverTrack, t) ? _hoverPoint : null;

        // Target-selector pill: width fits its label so nothing clips.
        private const double PillH = 16;
        private static double PillWidth(string label)
        {
            var ft = new NotaFormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 9, NotaPalette.TextPrimary);
            return Math.Clamp(Math.Ceiling(ft.Width) + 12, 34, 180);
        }
        // A lane with a header of its own (Modular's timeline) picks its target there.
        internal bool OnPill(int row, Point p) => !_rows.TrackAt(row).OwnLane && PillRect(row, PillWidth(_rows.TrackAt(row).AutoLabel)).Contains(p);
        private Rect PillRect(int i, double w) => new(4, _rows.Top(i) + 3, w, PillH);
        private double ValueToY(TrackVM t, int row, float v)
        {
            var (min, max) = _o.AutoRange(t);
            double top = _rows.Top(row) + 8, bot = _rows.Top(row) + _rows.Height(row) - 8;
            double frac = max > min ? Math.Clamp((v - min) / (max - min), 0, 1) : 0.5;
            return bot - frac * (bot - top);
        }
        private float YToValue(TrackVM t, int row, double py)
        {
            var (min, max) = _o.AutoRange(t);
            double top = _rows.Top(row) + 8, bot = _rows.Top(row) + _rows.Height(row) - 8;
            double frac = Math.Clamp((bot - py) / (bot - top), 0, 1);
            return (float)(min + frac * (max - min));
        }
        // A stepped target (specs/100) takes only its levels: a point snaps to the nearest one when
        // it is placed or moved (a curve bend reads the pointer height unsnapped).
        private float Level(TrackVM t, float v) => _o.AutoSteps(t) is var n and >= 2 ? Quantize(v, StepsOf(t, n)) : v;
        private readonly record struct Steps(float Min, float Max, int Count)
        {
            public float At(int k) => Min + (Max - Min) * k / (Count - 1);
            public int Of(float v) => (int)Math.Round((Math.Clamp(v, Min, Max) - Min) / (Max - Min) * (Count - 1), MidpointRounding.AwayFromZero);   // as the engine rounds (lround)
        }
        private Steps StepsOf(TrackVM t, int n) { var (min, max) = _o.AutoRange(t); return new(min, max, n); }
        private static float Quantize(float v, Steps s) => s.At(s.Of(v));

        // --- automation editing (M9-A3) ------------------------------------
        internal void AutoPointerPressed(PointerPressedEventArgs e)
        {
            var pt = e.GetCurrentPoint(_owner);
            var pos = pt.Position;
            int i = _rows.RowAtY(pos.Y);
            if (i < 0) return;
            var t = _rows.TrackAt(i);

            if (OnPill(i, pos)) { _o.ShowAutoTargetMenu(_owner, t); return; }
            if (pt.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                _o.IsTempoMappingTarget(t) && _o.BeginTimeMapping(_o.MappingBoundary(pos.X), pos.X))
            {
                _timeMapping = true;
                _mappingTrack = t;
                _mappingPointer = e.Pointer;
                _owner.Cursor = MappingCursor;
                e.Pointer.Capture(_owner);
                e.Handled = true;
                return;
            }

            if (_range.Press(e, t, i, pos)) return;

            double curBeat = Math.Max(0, _axis.SnapMaybe(_axis.XToBeat(pos.X), e.KeyModifiers));

            // Point under the cursor? (7px grab radius). Detected first so Shift can mean
            // "fine-drag this point" (req 8.2.2) rather than always starting a range select.
            var hit = PointAt(t, i, pos);

            bool right = pt.Properties.IsRightButtonPressed;
            bool dbl = e.ClickCount == 2;

            // Shift + left-drag authors a time-range selection (Phase 2) — including when the
            // drag starts on a point, so a range bounded by points is selectable. Fine-drag of a
            // point is still available by holding Shift *during* an already-started drag.
            if ((e.KeyModifiers & KeyModifiers.Shift) != 0 && !right)
            {
                _rangeTrack = t; _rangeAnchor = curBeat;
                _o.SetAutoSelection(t, curBeat, curBeat);
                e.Pointer.Capture(_owner);
                return;
            }

            if (hit is not null)
            {
                // On a point: right-click or double-click removes it; a single press grabs it to drag.
                if (right || dbl) { t.AutoPoints.Remove(hit); _o.CommitAuto(t); _owner.InvalidateVisual(); return; }
                // else: grab the existing point (drag logic below).
            }
            else
            {
                var seg = HitSegment(t, i, pos);
                // Right-click resets a segment's curve, else opens the range menu.
                if (right)
                {
                    if (seg is { } sr) { sr.left.Curve = 0f; _o.CommitAuto(t); _owner.InvalidateVisual(); }
                    else ShowAutoMenu(t, curBeat);
                    return;
                }
                // Alt+drag on a segment bends it (M9-D).
                if (seg is { } sg && (e.KeyModifiers & KeyModifiers.Alt) != 0)
                {
                    _bendLeft = sg.left; _bendRight = sg.right; _bendTrack = t;
                    Hold.Press(t.AutoAddress);
                    e.Pointer.Capture(_owner);
                    return;
                }
                if (dbl)
                {
                    // Double-click adds a breakpoint at the cursor, then grabs it for immediate drag.
                    _o.ClearAutoSelection();
                    hit = new AutoPt { Beat = curBeat, Value = Level(t, YToValue(t, i, pos.Y)) };
                    t.AutoPoints.Add(hit);
                }
                else
                {
                    // Single click: behave like the arrangement — move the playhead when stopped, the
                    // edit cursor while playing. Points come from double-clicking, never a single click.
                    _o.ClearAutoSelection();
                    _o.EditCursor.Click(_axis.XToBeat(pos.X), e.KeyModifiers, _axis.Snap);
                    return;
                }
            }

            // Grab the point (existing on a single press, or the one just double-click-added) to drag.
            _autoDrag = hit;
            _autoDragTrack = t;
            _autoDragStartVal = hit!.Value;
            Hold.Press(t.AutoAddress);
            // Neighbour bounds: the point can't be dragged past its neighbours in time (req 8.2.3).
            _autoDragLo = 0; _autoDragHi = double.MaxValue;
            foreach (var p in t.AutoPoints)
            {
                if (ReferenceEquals(p, hit)) continue;
                if (p.Beat <= hit.Beat) _autoDragLo = Math.Max(_autoDragLo, p.Beat);
                else _autoDragHi = Math.Min(_autoDragHi, p.Beat);
            }
            e.Pointer.Capture(_owner);
            _owner.InvalidateVisual();
        }

        /// <summary>Where a point is drawn.</summary>
        internal Point PointOf(TrackVM t, int row, AutoPt p) => new(_axis.BeatToX(p.Beat), ValueToY(t, row, p.Value));

        // The point within the 7 px grab radius, or null.
        private AutoPt? PointAt(TrackVM t, int row, Point pos)
        {
            foreach (var p in t.AutoPoints)
                if (PointOf(t, row, p) - pos is var d && d.X * d.X + d.Y * d.Y <= 49) return p;
            return null;
        }

        // The (left,right) points of the segment whose curve line is under `pos`, or null.
        internal (AutoPt left, AutoPt right)? HitSegment(TrackVM t, int row, Point pos)
        {
            var ordered = t.AutoPoints.OrderBy(p => p.Beat).ToList();
            if (_o.AutoSteps(t) < 2)
            {
                // A smooth target: the hit test every curve editor shares (SegmentBend, FR-028b).
                var pts = ordered.ConvertAll(q => new Nota.Application.Editing.BendPoint(q.Beat, q.Value, q.Curve));
                int s = Nota.Application.Editing.SegmentBend.Hit(pts, pos.X, pos.Y, _axis.BeatToX, _axis.XToBeat, v => ValueToY(t, row, (float)v));
                return s >= 0 ? (ordered[s], ordered[s + 1]) : null;
            }
            double beat = _axis.XToBeat(pos.X);
            for (int k = 1; k < ordered.Count; k++)
            {
                var a = ordered[k - 1]; var b = ordered[k];
                if (beat < a.Beat || beat > b.Beat) continue;
                double span = b.Beat - a.Beat;
                if (span <= 0) return null;
                double tt = (beat - a.Beat) / span;
                double vy = a.Value + (b.Value - a.Value) * Shape(tt, a.Curve);
                if (_o.AutoSteps(t) is var levels and >= 2 && a.Value != b.Value)
                {
                    var n = StepsOf(t, levels);
                    // A stepped target: the stair under the pointer, or one of its risers.
                    if (Math.Abs(ValueToY(t, row, Quantize((float)vy, n)) - pos.Y) <= 6) return (a, b);
                    foreach (var (ct, from, to) in Risers(a, b, n))
                    {
                        double x = _axis.BeatToX(a.Beat + (b.Beat - a.Beat) * ct), y0 = ValueToY(t, row, from), y1 = ValueToY(t, row, to);
                        if (Math.Abs(x - pos.X) <= 6 && pos.Y >= Math.Min(y0, y1) - 6 && pos.Y <= Math.Max(y0, y1) + 6) return (a, b);
                    }
                    return null;
                }
                double cy = ValueToY(t, row, (float)vy);
                return Math.Abs(cy - pos.Y) <= 6 ? (a, b) : null;
            }
            return null;
        }

        private void AutoBendMoved(Point pos)
        {
            if (_bendLeft is null || _bendRight is null || _bendTrack is null) return;
            int i = _rows.IndexOf(_bendTrack);
            if (i < 0) return;
            // The curve whose midpoint reaches the pointer (#591, SegmentBend).
            _bendLeft.Curve = Nota.Application.Editing.SegmentBend.Bend(_bendLeft.Value, _bendRight.Value, YToValue(_bendTrack, i, pos.Y));
            CommitAutoDuringDrag(_bendTrack);   // engine follows the curve bend live
            _owner.InvalidateVisual();
        }

        // Hover feedback (M9-D): highlight the point or segment under the cursor.
        private bool MappingHover(Point pos, int row, KeyModifiers keys)
        {
            bool mapping = row >= 0 && keys.HasFlag(KeyModifiers.Control) &&
                _o.IsTempoMappingTarget(_rows.TrackAt(row)) && _o.MappingBoundary(pos.X) > 0 && !OnPill(row, pos);
            if (mapping) _owner.Cursor = MappingCursor;
            else _owner.Cursor = null;
            return mapping;
        }

        internal void UpdateHover(Point pos, KeyModifiers keys)
        {
            int row = _rows.RowAtY(pos.Y);
            bool mapping = MappingHover(pos, row, keys);
            AutoPt? pt = null, seg = null; TrackVM? tr = null;
            int i = _range.Hover(pos, keys) ? -1 : row;   // a range lights as a whole
            if (i >= 0)
            {
                var t = _rows.TrackAt(i);
                pt = PointAt(t, i, pos);
                if (pt is null && HitSegment(t, i, pos) is { } sg) seg = sg.left;
                if (pt is not null || seg is not null) tr = t;
                if (!mapping && seg != null && keys.HasFlag(KeyModifiers.Alt) && !keys.HasFlag(KeyModifiers.Shift) && !OnPill(i, pos))
                    _owner.Cursor = _owner.EditCursor(EditIcon.Curve);
            }
            if (!ReferenceEquals(pt, _hoverPoint) || !ReferenceEquals(seg, _hoverSegLeft) || !ReferenceEquals(tr, _hoverTrack))
            {
                _hoverPoint = pt; _hoverSegLeft = seg; _hoverTrack = tr;
                _owner.InvalidateVisual();
            }
        }

        private IBrush ScrimFor(TrackVM t) => !t.OwnLane && _o.AutoShown.Shows(t.Id) ? AutoScrim : Brushes.Transparent;   // a hidden lane leaves its clips bright

        /// <summary>The row under <paramref name="p"/> shows its lane (specs/138: per track).</summary>
        internal bool ShowsAt(Point p) => _rows.RowAtY(p.Y) is var i and >= 0 && _o.ShowsLane(_rows.TrackAt(i));

        /// <summary>This pointer event is the lane's: a gesture is live or the row under it shows
        /// its lane. Otherwise the clips take it, and a hover left from a shown row clears.</summary>
        internal bool Owns(PointerEventArgs e)
        {
            if (IsActive) return true;
            // A clip gesture keeps capture while crossing a row with automation.
            if (ReferenceEquals(e.Pointer.Captured, _owner) && e is not PointerPressedEventArgs) return false;
            if (ShowsAt(e.GetPosition(_owner))) return true;
            ClearHover();
            return false;
        }

        internal void ClearHover()
        {
            _range.ClearHover();
            if (!_timeMapping && (IsMappingCursor || _hoverSegLeft != null)) _owner.Cursor = null;
            if (_hoverPoint is null && _hoverSegLeft is null) return;
            _hoverPoint = null; _hoverSegLeft = null; _hoverTrack = null;
            _owner.InvalidateVisual();
        }

        internal void AutoPointerMoved(PointerEventArgs e)
        {
            if (_timeMapping)
            {
                if (_mappingTrack is not { } track || !_o.IsTempoMappingTarget(track) ||
                    !_o.UpdateTimeMapping(e.GetPosition(_owner).X, e.KeyModifiers))
                {
                    EndTimeMapping(false);
                }
                e.Handled = true;
                return;
            }
            if (_range.Moved(e)) return;
            if (_rangeTrack is not null)
            {
                double beat = Math.Max(0, _axis.Snap(_axis.XToBeat(e.GetPosition(_owner).X)));
                _o.SetAutoSelection(_rangeTrack, _rangeAnchor, beat);
                return;
            }
            if (PointEditTrack is { } edited && !Hold.Holds(edited.AutoAddress))
            {
                // The row shows another lane by now (a control being written brings up its own): what
                // was written stays, and nothing more is.
                EndPointEdit();
                e.Pointer.Capture(null);
                return;
            }
            if (_bendLeft is not null) { AutoBendMoved(e.GetPosition(_owner)); return; }
            if (_autoDrag is null || _autoDragTrack is null)
            {
                var p = e.GetPosition(_owner);
                UpdateHover(p, e.KeyModifiers);
                return;
            }
            int i = _rows.IndexOf(_autoDragTrack);
            if (i < 0) return;
            var pos = e.GetPosition(_owner);
            // Time: snapped (Alt bypasses), clamped between neighbour points — no reordering (8.2.3).
            double cand = Math.Max(0, _axis.SnapMaybe(_axis.XToBeat(pos.X), e.KeyModifiers));
            _autoDrag.Beat = Math.Clamp(cand, _autoDragLo, _autoDragHi);
            // Value: free, but Shift = fine-mode (quarter sensitivity, anchored at the grab value, 8.2.2).
            float full = YToValue(_autoDragTrack, i, pos.Y);
            _autoDrag.Value = Level(_autoDragTrack, (e.KeyModifiers & KeyModifiers.Shift) != 0
                ? _autoDragStartVal + (full - _autoDragStartVal) * 0.25f
                : full);
            CommitAutoDuringDrag(_autoDragTrack);   // engine follows live (device updates at the playhead)
            _owner.InvalidateVisual();
        }

        // First push of a drag checkpoints undo (CommitAuto); the rest are raw (CommitAutoLive),
        // so a whole drag is one undo step while the device follows in real time.
        internal void CommitAutoDuringDrag(TrackVM t)
        {
            if (Hold.FirstWrite())
            {
                _o.BeginAutoDrag(t);   // a Tempo drag holds the axis from before its first write
                _o.CommitAuto(t);
            }
            else _o.CommitAutoLive(t);
        }

        // The row whose point is dragged or whose curve is bent.
        private TrackVM? PointEditTrack => _bendTrack ?? _autoDragTrack;

        // The pressed row can be a replaced one, whose address is out of date: ask the track's current row.
        private bool StillShown(TrackVM t)
        {
            var row = _rows.IndexOf(t) >= 0 ? t : t.OwnLane ? null : _o._tracks.Concat(_o._returns).FirstOrDefault(r => r.Id == t.Id);
            return row is not null && Hold.Holds(row.AutoAddress);
        }

        private void EndPointEdit()
        {
            _autoDrag = null; _autoDragTrack = null; _bendLeft = _bendRight = null; _bendTrack = null;
            Hold.Release();
            _o.ThawTempoAxis();   // however the drag ended, the axis follows the new tempo again
            _owner.InvalidateVisual();
        }

        internal void AutoPointerReleased(PointerReleasedEventArgs e)
        {
            if (_timeMapping)
            {
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                EndTimeMapping(_mappingTrack is { } track && _o.IsTempoMappingTarget(track));
                e.Handled = true;
                return;
            }
            if (_range.Released(e)) return;
            if (_rangeTrack is not null)
            {
                // A zero-width drag (Shift-click, no move) is a deselect, not a selection.
                if (_o._autoSelEnd - _o._autoSelStart <= 1e-6) _o.ClearAutoSelection();
                _rangeTrack = null;
                e.Pointer.Capture(null);
                return;
            }
            if (PointEditTrack is not { } t) return;
            // A press with no move still commits (a double-click added its point), with an undo step,
            // also when the rows were rebuilt meanwhile, but only if the track's row still shows the
            // lane. After a write, a rebuilt row has nothing left to say.
            if (Hold.HasWritten ? _rows.IndexOf(t) >= 0 && Hold.Holds(t.AutoAddress) : StillShown(t))
            {
                if (Hold.HasWritten) _o.CommitAutoLive(t); else _o.CommitAuto(t);
            }
            EndPointEdit();
            e.Pointer.Capture(null);
        }

        internal void CancelTimeMapping() { if (_timeMapping) EndTimeMapping(false); }

        private void EndTimeMapping(bool commit)
        {
            _timeMapping = false;
            _mappingTrack = null;
            var pointer = _mappingPointer;
            _mappingPointer = null;
            if (ReferenceEquals(_owner.Cursor, MappingCursor)) _owner.Cursor = null;
            _o.FinishTimeMapping(commit);
            if (ReferenceEquals(pointer?.Captured, _owner)) pointer?.Capture(null);
        }

        // Automation-mode right-click: copy/cut/delete the selected time range and paste the
        // range clipboard at the cursor (Phase 2). Copy/Cut/Delete need a selection on this
        // track; Paste needs a filled clipboard.
        private void ShowAutoMenu(TrackVM t, double beat)
        {
            bool hasSel = _o.HasAutoSelection && ReferenceEquals(_o._autoSelTrack, t);
            var flyout = new MenuFlyout();
            var copy = MenuKit.Item(Loc.T("arrangement.auto_editor.copy_automation"), GlyphKind.Copy, () => _o.CopyAutoSelection(), MenuKit.CopyKey, hasSel);
            var cut = MenuKit.Item(Loc.T("arrangement.auto_editor.cut_automation"), GlyphKind.Cut, () => _o.CutAutoSelection(), MenuKit.CutKey, hasSel);
            var paste = MenuKit.Item(Loc.T("arrangement.auto_editor.paste_automation"), GlyphKind.Paste, () => _o.PasteAutoAt(t, _axis.Snap(beat)), MenuKit.PasteKey, _o.HasAutoClip);
            var del = MenuKit.Danger(Loc.T("arrangement.auto_editor.delete_automation"), GlyphKind.Trash, () => _o.DeleteAutoSelection(), MenuKit.DeleteKey, hasSel);
            MenuKit.AddGroups(flyout.Items, new Control[] { copy, cut, paste }, new Control[] { del });
            flyout.ShowAt(_owner, showAtPointer: true);
        }

        private static readonly IPen AutoCurvePen = new Pen(NotaPalette.VizInk, 1.6);

        // A stepped target's levels (specs/100): a faint guide per level, named at the right edge
        // ("A" … "D") when the row has room, so a point lands where a bank or a pattern is.
        private void DrawLevels(DrawingContext ctx, TrackVM t, int row, double w, int n)
        {
            double gap = (_rows.Height(row) - 16) / (n - 1);
            bool named = gap >= 9;
            var steps = StepsOf(t, n);
            for (int k = 0; k < n; k++)
            {
                double y = ValueToY(t, row, steps.At(k));
                ctx.DrawLine(AutoLevelPen, new Point(0, y), new Point(w, y));
                if (!named || _o.AutoStepText(t, k) is not { Length: > 0 } label) continue;
                var ft = new NotaFormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    NotaFonts.SansMedium, 8, NotaPalette.TextTertiary);
                ctx.DrawText(ft, new Point(w - ft.Width - 6, y - ft.Height / 2));
            }
        }

        // A segment of a stepped target as it plays: the engine interpolates the points and the
        // instrument takes the nearest level, so the line holds a level and jumps where the
        // interpolated value crosses half-way to the next one.
        private void DrawStairs(DrawingContext ctx, IPen pen, TrackVM t, int row, AutoPt a, AutoPt b, double ax, double bx, Steps n)
        {
            double x0 = ax, y0 = ValueToY(t, row, Quantize(a.Value, n));
            foreach (var (ct, _, to) in Risers(a, b, n))
            {
                // In beats, then to X: on a tempo axis (specs/099) X isn't even in beats.
                double x = _axis.BeatToX(a.Beat + (b.Beat - a.Beat) * ct), y = ValueToY(t, row, to);
                ctx.DrawLine(pen, new Point(x0, y0), new Point(x, y0));
                ctx.DrawLine(pen, new Point(x, y0), new Point(x, y));
                x0 = x; y0 = y;
            }
            ctx.DrawLine(pen, new Point(x0, y0), new Point(bx, y0));
        }

        // Where a segment between two levels of an n-level target changes level: the interpolated
        // value crosses half-way between neighbouring levels at most n − 1 times, at a fraction the
        // curve's inverse gives directly — so a long segment costs its crossings, not its length.
        private static IEnumerable<(double t, float from, float to)> Risers(AutoPt a, AutoPt b, Steps n)
        {
            int qa = n.Of(a.Value), qb = n.Of(b.Value);
            int dir = Math.Sign(qb - qa);
            for (int q = qa; q != qb; q += dir)
            {
                double mid = (n.At(q) + n.At(q + dir)) / 2.0;   // the value where q gives way to q + dir
                double frac = (mid - a.Value) / (b.Value - a.Value);
                yield return (Nota.Application.Editing.AutomationCurve.InverseShape(frac, a.Curve), n.At(q), n.At(q + dir));
            }
        }
        private static readonly IPen AutoLevelPen = new Pen(NotaPalette.Wash(NotaPalette.TextTertiary, 0x33), 1);

        /// <summary>An envelope's line with its end holds; an empty one is level at the value the
        /// parameter has now. The segment under the pointer takes the accent.</summary>
        internal void DrawEnvelope(DrawingContext ctx, TrackVM t, int row, double w, List<AutoPt> ordered, IPen pen)
        {
            if (ordered.Count == 0)
            {
                double y = ValueToY(t, row, _o.AutoCurrent(t));
                ctx.DrawLine(pen, new Point(0, y), new Point(w, y));
                return;
            }
            var first = PointOf(t, row, ordered[0]);
            ctx.DrawLine(pen, new Point(0, first.Y), first);
            for (int k = 1; k < ordered.Count; k++)
                DrawSegment(ctx, ReferenceEquals(ordered[k - 1], _hoverSegLeft) ? AutoHoverPen : pen, t, row, ordered[k - 1], ordered[k]);
            var last = PointOf(t, row, ordered[^1]);
            ctx.DrawLine(pen, last, new Point(w, last.Y));
        }

        private void DrawSegment(DrawingContext ctx, IPen pen, TrackVM t, int row, AutoPt a, AutoPt b)
        {
            Point from = PointOf(t, row, a), to = PointOf(t, row, b);
            if (_o.AutoSteps(t) is var levels and >= 2 && a.Value != b.Value) { DrawStairs(ctx, pen, t, row, a, b, from.X, to.X, StepsOf(t, levels)); return; }
            // A lane moves evenly in beats; on a tempo axis X is seconds, so even a straight
            // segment bends on screen (specs/099) — sample it in beats like a curve.
            bool timeAxis = _o.TempoAxis;
            if (a.Curve == 0f && !timeAxis) { ctx.DrawLine(pen, from, to); return; }
            int steps = Nota.Application.Editing.AutomationCurve.DrawSteps(to.X - from.X);
            var prev = from;
            for (int s = 1; s <= steps; s++)
            {
                double tt = s / (double)steps;
                double value = a.Value + (b.Value - a.Value) * Shape(tt, a.Curve);
                double x = timeAxis ? _axis.BeatToX(a.Beat + (b.Beat - a.Beat) * tt) : from.X + (to.X - from.X) * tt;
                var cur = new Point(x, ValueToY(t, row, (float)value));
                ctx.DrawLine(pen, prev, cur);
                prev = cur;
            }
        }

        internal void DrawAutomation(DrawingContext ctx, double w)
        {
            var (rLo, rHi) = _rows.VisibleRange;
            for (int i = rLo; i <= rHi; i++)
            {
                var t = _rows.TrackAt(i);
                double y = _rows.Top(i);
                ctx.FillRectangle(ScrimFor(t), new Rect(0, y, w, _rows.Height(i)));
                if (!_rows.Editable(i)) continue;   // a slim group bar has no room for an envelope
                using var dim = ctx.PushOpacity(AutomationMarkers.LaneOpacity(t.AutoAddress));   // overridden: dimmed (specs/138)

                // Automation: the curve and its points in neutral viz ink; only the
                // point or segment under the pointer takes the accent.
                var content = NotaPalette.VizInk;
                var pen = AutoCurvePen;

                var ordered = _o.IsTempoMappingTarget(t) && _o._mappingPoints is { } points
                    ? points.ToList() : t.AutoPoints.OrderBy(p => p.Beat).ToList();
                int levels = _o.AutoSteps(t);
                if (levels >= 2) DrawLevels(ctx, t, i, w, levels);
                DrawEnvelope(ctx, t, i, w, ordered, ordered.Count == 0 ? AutoBasePen : pen);
                foreach (var p in ordered)
                {
                    var at = PointOf(t, i, p);
                    if (at.X < -4 || at.X > w + 4) continue;
                    bool ptHover = ReferenceEquals(t, _hoverTrack) && ReferenceEquals(p, _hoverPoint);
                    ctx.DrawEllipse(ptHover ? PlayheadBrush : content, null, at, ptHover ? 4.5 : 3.5, ptHover ? 4.5 : 3.5);
                    if (ptHover) ctx.DrawEllipse(null, AutoHoverRing, at, 7, 7);
                }

                _range.Draw(ctx, t, i, w);
                if (t.OwnLane) continue;

                // Target-selector pill (top-left) — width fits the label, text centred.
                double pillW = PillWidth(t.AutoLabel);
                var pill = PillRect(i, pillW);
                ctx.DrawRectangle(NotaPalette.SurfaceRaised, null, pill, NotaRadius.FieldValue, NotaRadius.FieldValue);
                var ft = new NotaFormattedText(t.AutoLabel, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, NotaFonts.SansMedium, 9, NotaPalette.TextPrimary);
                using (ctx.PushClip(pill))
                    ctx.DrawText(ft, new Point(pill.X + 6, pill.Y + (PillH - ft.Height) / 2));
            }
        }
    }
}
