// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The note grid's edit tools (specs/125, US3): which tool a gesture uses (resolved at the
// press from the shared tool state, so a hold that starts mid-drag changes nothing), and the
// gestures Select does not have. Draw places a note with one click at the snapped position —
// the Draw options give its length and velocity — and the drag that follows sets its length
// (⌘/Ctrl: velocity, ⇧: move); a press on a note draws pitch in Bend mode or moves it otherwise. Erase collects every
// note its drag touches (shown faint) and removes them on release, in one undo step. In every
// tool but Select a right-click deletes the note under the pointer (Select keeps the
// articulation menu there, specs/085). Select's Lasso shape selects the notes a drawn loop
// takes in. Select itself keeps today's code path in PianoRollView.cs untouched.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.App.Input;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;

namespace Nota.App;

public sealed partial class PianoRollView
{
    /// <summary>The tool a gesture starting now uses in the piano roll (grid and lanes).</summary>
    internal static EditTool ActiveTool => ClipToolPrefs.State.ActiveFor(ToolEditor.Midi);

    // Erase's preview: the notes its drag touched so far, drawn faint until the release.
    private const double ErasingOpacity = 0.3;

    /// <summary>The pointer is over a lane under the grid (velocity, expression, controllers):
    /// the status line shows the tool's lane gestures there.</summary>
    internal bool PointerInLanes { get; private set; }
    internal event Action? LaneHoverChanged;

    private void TrackLaneHover(Control lane)
    {
        lane.PointerEntered += (_, _) => SetLaneHover(true);
        lane.PointerExited += (_, _) => SetLaneHover(false);
    }

    private void SetLaneHover(bool over)
    {
        if (PointerInLanes == over) return;
        PointerInLanes = over;
        LaneHoverChanged?.Invoke();
    }

    // The tool keys: a number picks the primary tool, ⇧ + the number the secondary, and the
    // hold key makes the secondary active while it is down. Grid and lanes bubble up here.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Keys.Capturing && ClipToolKeys.KeyDown(e, ToolEditor.Midi)) return;
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (ClipToolKeys.KeyUp(e)) return;
        base.OnKeyUp(e);
    }

    private sealed partial class NoteGrid
    {
        private readonly HashSet<int> _erasing = new();
        private (double Beat, double Row) _eraseLast;
        private bool _drawPlaced;                                     // the Place drag began with a Draw click
        private readonly List<(int Index, int Offset)> _chordTones = new();   // the chord stamp's other notes
        private bool _lasso;
        private readonly List<Point> _lassoPath = new();

        private (double Beat, double Row) GridPoint(Point p) => (XToBeat(p.X), p.Y / RowH);

        private bool Touchable(int i)
        {
            if (i < 0 || i >= _o._notes.Count) return false;
            return !_o.IsLocked(i) && !_o.IsHiddenGhost(i) && !_o.IsGhost(i) && _o.HasRow(_o._notes[i].Pitch);
        }

        private HitSet.Box[] Boxes()
        {
            var boxes = new HitSet.Box[_o._notes.Count];
            for (int i = 0; i < boxes.Length; i++)
            {
                var n = _o._notes[i];
                // A note is at least 3 px wide on screen, as it is drawn.
                boxes[i] = new HitSet.Box(n.StartBeat, Math.Max(n.LengthBeats, 3 / Ppb), PitchToY(n.Pitch) / RowH);
            }
            return boxes;
        }

        // ---- right-click: delete ----------------------------------------------------------

        /// <summary>A right-click in any tool but Select deletes the note under it.</summary>
        private bool ToolRightPress(PointerPressedEventArgs e)
        {
            if (ActiveTool == EditTool.Select) return false;
            ClipToolKeys.GestureStarted();
            var p = e.GetPosition(this);
            int hit = HitTest(p, out _);
            if (hit >= 0 && _o.SettlePlacement()) hit = HitTest(p, out _);
            e.Handled = true;
            if (hit < 0 || _o.IsLocked(hit)) return true;
            _o.RemoveNoteAt(hit);
            _o._selection.Clear();
            _o.Invalidate(); _o.CommitNotes(); _o.Changed?.Invoke();
            return true;
        }

        // ---- Erase ---------------------------------------------------------------------------

        private void BeginErase(PointerPressedEventArgs e, Point p)
        {
            _erasing.Clear();
            _drag = Mode.Erase;
            _eraseLast = GridPoint(p);
            _lastGrid = p;
            if (ClipToolPrefs.Erase.Notes) HitSet.AddSegment(_erasing, _eraseLast, _eraseLast, Boxes(), Touchable);
            Cursor = ClipToolPrefs.Erase.Notes ? this.EditCursor(EditIcon.Eraser) : ArrowCursor;
            e.Pointer.Capture(this);
            e.Handled = true;
            _o.Invalidate();
        }

        private void EraseMove(Point p)
        {
            var at = GridPoint(p);
            if (ClipToolPrefs.Erase.Notes && HitSet.AddSegment(_erasing, _eraseLast, at, Boxes(), Touchable)) _o.Invalidate();
            _eraseLast = at;
            _lastGrid = p;   // the auto-scroll tick continues from here
            _edgeScroll.Evaluate(p.Y);
        }

        private void EndErase(bool commit)
        {
            _edgeScroll.End();
            _drag = Mode.None;
            var doomed = _erasing.Where(i => i >= 0 && i < _o._notes.Count).OrderByDescending(i => i).ToList();
            _erasing.Clear();
            if (commit && doomed.Count > 0)
            {
                foreach (int i in doomed) _o.RemoveNoteAt(i);
                _o._selection.Clear();
                _o.CommitNotes();
            }
            Cursor = ArrowCursor;
            _o.Invalidate(); _o.Changed?.Invoke();
        }

        // ---- Draw ----------------------------------------------------------------------------

        // What a Draw drag does: its length by default (FR-017), ⌘/Ctrl its velocity, ⇧ moves it.
        private static PlaceDragKind DrawPlaceKind(KeyModifiers m) =>
            (m & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? PlaceDragKind.Velocity
            : (m & KeyModifiers.Shift) != 0 ? PlaceDragKind.Move : PlaceDragKind.Length;

        /// <summary>A Draw press on empty grid: the note (or the chord) goes in at once at the
        /// snapped position and the held drag shapes it; the release commits it as one step.</summary>
        private void BeginDraw(PointerPressedEventArgs e, Point p)
        {
            e.Handled = true;
            if (!new Rect(Bounds.Size).Contains(p)) return;
            double raw = XToBeat(p.X), first = _o.TimelineStartBeat;
            if (raw < first - 1e-9) return;
            double at = Math.Max(first, _free ? raw : _o.SnapBeat(raw));
            int slot = _o.DrawTarget(at);
            if (slot < 0) return;
            if (slot != _o._set.Active) _o.SetActiveClip(slot);

            var options = ClipToolPrefs.Draw;
            double len = options.Length is { } step ? step.Beats(_o._beatsPerBar) : _o.NewNoteLen(at, slot);
            if (!_o.AutoExpand) len = Math.Max(_o.MinNoteLen, Math.Min(len, _o._set.EditorEnd(slot) - at));
            float vel = options.Velocity / 127f;
            int root = _o.KeepPitch(YToPitch(p.Y));

            _preDrag.Clear(); _preDrag.AddRange(_o._notes);
            _preDragOwners.Clear(); _preDragOwners.AddRange(_o._owner);
            _o._selection.Clear();
            _chordTones.Clear();
            _primary = -1;
            // Each chord tone lands in the scale too when Keep is on (a tone may then double up).
            foreach (int pitch in Chords.Pitches(options.Chord, root).Select(_o.KeepPitch).Distinct())
            {
                _o.AddNote(new MidiNote(pitch, at, len, vel), slot);
                int index = _o._notes.Count - 1;
                _o._selection.Add(index);
                if (_primary < 0) _primary = index;
                else _chordTones.Add((index, pitch - root));
            }
            if (_primary < 0) return;
            _o._placementPending = true;
            _createdOnFirstClick = false;
            _drawPlaced = true;
            _dragMoved = false;
            _liveStarted = false;
            _drag = Mode.Place;
            AnchorPlace(p, DrawPlaceKind(e.KeyModifiers));
            _lastGrid = p;
            _o.Audition(root, vel, slot: slot);
            e.Pointer.Capture(this);
            _o.Invalidate(); _o.Changed?.Invoke();
        }

        // The chord stamp's other notes follow the root while the drag shapes it.
        private void SyncChordTones()
        {
            if (_chordTones.Count == 0 || _primary < 0 || _primary >= _o._notes.Count) return;
            var root = _o._notes[_primary];
            foreach (var (index, offset) in _chordTones)
            {
                if (index < 0 || index >= _o._notes.Count) continue;
                var n = _o._notes[index];
                n = n with { Pitch = Math.Clamp(root.Pitch + offset, MinPitch, MaxPitch) };
                n = n with { StartBeat = root.StartBeat };
                n = n with { LengthBeats = root.LengthBeats };
                n = n with { Velocity = root.Velocity };
                _o._notes[index] = n;
                _o._owner[index] = _o._owner[_primary];   // a chord moved into another clip goes whole
            }
        }

        // ---- Select › Lasso ------------------------------------------------------------------

        private void BeginLasso(EditTool tool, Point p)
        {
            _lasso = tool == EditTool.Select && ClipToolPrefs.Select.Shape == SelectShape.Lasso;
            _lassoPath.Clear();
            if (_lasso) _lassoPath.Add(p);
        }

        private void RecomputeLasso()
        {
            _o._selection.Clear();
            if (_marqueeAdd) _o._selection.UnionWith(_selBase);
            if (_lassoPath.Count < 3) return;
            for (int i = 0; i < _o._notes.Count; i++)
            {
                if (_o.IsLocked(i) || _o.IsHiddenGhost(i)) continue;
                var n = _o._notes[i];
                var r = new Rect(BeatToX(n.StartBeat), PitchToY(n.Pitch), Math.Max(3, n.LengthBeats * Ppb), RowH);
                if (LassoTakes(r)) _o._selection.Add(i);
            }
        }

        // A note is in the loop when its middle is, or the loop's line runs through it.
        private bool LassoTakes(Rect r)
        {
            if (Inside(r.Center)) return true;
            foreach (var q in _lassoPath) if (r.Contains(q)) return true;
            return false;
        }

        private bool Inside(Point q)
        {
            bool inside = false;
            for (int i = 0, j = _lassoPath.Count - 1; i < _lassoPath.Count; j = i++)
            {
                var a = _lassoPath[i]; var b = _lassoPath[j];
                if ((a.Y > q.Y) != (b.Y > q.Y) && q.X < (b.X - a.X) * (q.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        private void DrawLasso(DrawingContext ctx)
        {
            if (_lassoPath.Count < 2) return;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(_lassoPath[0], isFilled: true);
                for (int i = 1; i < _lassoPath.Count; i++) c.LineTo(_lassoPath[i]);
                c.EndFigure(isClosed: true);
            }
            ctx.DrawGeometry(MarqueeFill, MarqueePen, g);
        }

        // ---- hover ---------------------------------------------------------------------------

        private readonly GridHover _hover;

        private sealed class GridHover(NoteGrid grid)
        {
            private static readonly Cursor LassoCursor = new(StandardCursorType.Cross);
            internal static readonly Cursor CopyCursor = new(StandardCursorType.DragCopy);
            private double? _cut;
            private PianoRollView Roll => grid._o;

            internal void DrawGuide(DrawingContext ctx, double height)
            {
                if (_cut is not double beat) return;
                double x = grid.BeatToX(beat);
                ctx.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, height));
            }

            internal void CutGuide(double? beat)
            {
                if (_cut == beat) return;
                _cut = beat;
                grid.InvalidateVisual();
            }

            private double? CutAt(Point p, KeyModifiers mods, int hit)
            {
                var (at, all) = grid.CutPosition(p, mods);
                if (!all && hit < 0) return null;
                int end = all ? Roll._notes.Count : hit + 1;
                for (int i = all ? 0 : hit; i < end; i++)
                {
                    var n = Roll._notes[i];
                    if (NoteSplit.Cuts(n.StartBeat, n.LengthBeats, at) && grid.Touchable(i)) return at;
                }
                return null;
            }

            private Cursor? ToolCursor(Point p, KeyModifiers mods, int hit)
            {
                var tool = ActiveTool;
                CutGuide(tool == EditTool.Split ? CutAt(p, mods, hit) : null);
                return tool switch
                {
                    EditTool.Split => _cut.HasValue ? grid.EditCursor(EditIcon.Scissors) : ArrowCursor,
                    EditTool.Erase => ClipToolPrefs.Erase.Notes && grid.Touchable(hit) ? grid.EditCursor(EditIcon.Eraser) : ArrowCursor,
                    EditTool.Mute => grid.Touchable(hit) ? grid.EditCursor(EditIcon.Mute) : ArrowCursor,
                    EditTool.Draw or EditTool.Paint or EditTool.Line => DrawingCursor(tool, p, mods, hit),
                    _ when hit < 0 && !Roll.OnPlayheadLine(p.X, PlayheadGrabPx) && ClipToolPrefs.Select.Shape == SelectShape.Lasso => LassoCursor,
                    _ => null
                };
            }

            private Cursor? DrawingCursor(EditTool tool, Point p, KeyModifiers mods, int hit)
            {
                if (tool == EditTool.Draw)
                {
                    if (hit >= 0) return Roll.Lane == LaneMode.Bend && Roll.CreateExpression != null && grid.Touchable(hit)
                        ? grid.EditCursor(EditIcon.Pencil) : null;
                    if (!mods.HasFlag(KeyModifiers.Shift) && Roll.OnPlayheadLine(p.X, PlayheadGrabPx)) return null;
                }
                double raw = grid.XToBeat(p.X), first = Roll.TimelineStartBeat;
                double at = tool == EditTool.Draw && !mods.HasFlag(KeyModifiers.Alt) ? Roll.SnapBeat(raw) : raw;
                if (raw < first - 1e-9 || Roll.DrawTarget(Math.Max(first, at)) < 0) return ArrowCursor;
                return grid.LaneCursor(tool, false);
            }

            internal void Update(Point p, KeyModifiers mods)
            {
                if (grid._drag != Mode.None) return;
                int hit = grid.HitTest(p, out int edge);
                var tool = ToolCursor(p, mods, hit);
                bool copy = (mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
                grid.Cursor = tool ?? (hit < 0 ? (Roll.OnPlayheadLine(p.X, PlayheadGrabPx) ? ResizeCursor : ArrowCursor)
                    : edge != 0 ? (mods.HasFlag(KeyModifiers.Alt) ? grid.EditCursor(EditIcon.Stretch) : ResizeCursor)
                    : copy ? CopyCursor : grid.IsVelocityZone(hit, p) ? VelocityCursor : MoveCursor);
                int hn = tool == null && edge != 0 ? hit : -1;
                bool left = edge < 0;
                if (hn != grid._hoverNote || left != grid._hoverLeft)
                {
                    grid._hoverNote = hn;
                    grid._hoverLeft = left;
                    Roll.Invalidate();
                }
                object? tip = hit >= 0 && Roll.HasMissingArticulation(hit) ? MissingArticulationTip : null;
                if (!Equals(ToolTip.GetTip(grid), tip)) ToolTip.SetTip(grid, tip);
            }
        }
    }
}
