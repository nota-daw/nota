// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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
        private static readonly Cursor DrawCursor = new(StandardCursorType.Cross);
        private static readonly Cursor EraseCursor = new(StandardCursorType.Hand);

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
            Cursor = EraseCursor; _cursorKind = 5;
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
            EvaluateAutoScroll(p);
        }

        private void EndErase(bool commit)
        {
            StopAutoScroll();
            _autoMinViewY = _autoMaxViewY = double.NaN;
            _drag = Mode.None;
            var doomed = _erasing.Where(i => i >= 0 && i < _o._notes.Count).OrderByDescending(i => i).ToList();
            _erasing.Clear();
            if (commit && doomed.Count > 0)
            {
                foreach (int i in doomed) _o.RemoveNoteAt(i);
                _o._selection.Clear();
                _o.CommitNotes();
            }
            _cursorKind = 0; Cursor = EraseCursor;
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

        /// <summary>Draw shows a cross over empty grid, Erase a hand everywhere; Select (and
        /// Draw over a note) keep the usual hover. True when the tool set the cursor.</summary>
        private bool ToolHover(Point p)
        {
            var tool = ActiveTool;
            if (tool is EditTool.Erase or EditTool.Split or EditTool.Mute or EditTool.Paint or EditTool.Line)
            {
                // Erase, Split and Mute act on what they touch (a hand); Paint and Line draw (a cross).
                bool draws = tool is EditTool.Paint or EditTool.Line;
                if (_cursorKind != (draws ? 4 : 5)) { _cursorKind = draws ? 4 : 5; Cursor = draws ? DrawCursor : EraseCursor; }
                if (_hoverNote >= 0) { _hoverNote = -1; _o.Invalidate(); }
                return true;
            }
            if (tool == EditTool.Erase)
            {
                if (_cursorKind != 5) { _cursorKind = 5; Cursor = EraseCursor; }
                if (_hoverNote >= 0) { _hoverNote = -1; _o.Invalidate(); }
                return true;
            }
            if (tool == EditTool.Draw && (_o.Lane == LaneMode.Bend && _o.CreateExpression is not null
                || HitTest(p, out _) < 0 && !_o.OnPlayheadLine(p.X, PlayheadGrabPx)))
            {
                if (_cursorKind != 4) { _cursorKind = 4; Cursor = DrawCursor; }
                if (_hoverNote >= 0) { _hoverNote = -1; _o.Invalidate(); }
                return true;
            }
            return false;
        }
    }
}
