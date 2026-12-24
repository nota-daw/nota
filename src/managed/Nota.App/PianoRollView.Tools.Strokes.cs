// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The note grid's Paint, Line, Split and Mute tools (specs/125, US4) and Keep drawn notes in
// the scale (US5). Paint lays one note per grid step along the drag, its pitches from the
// pattern; Line lays a note at each step from the press to the pointer, both ends placed. Both
// show the stroke while dragging and land on release under the replace-on-land rule, as one
// undo step. Split cuts the note under the pointer (⇧, or "Every note under the cut": every
// note the cut crosses); Mute mutes the notes a click or drag touches, or unmutes them when all
// were muted.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Midi;

namespace Nota.App;

public sealed partial class PianoRollView
{
    /// <summary>The scale the tools walk: the clip's scale when it is on, else every pitch.</summary>
    private ushort ToolScaleMask => _scaleOn ? ScaleMasks[_scaleIndex] : MidiScales.Chromatic;

    /// <summary>A placed pitch, moved to the nearest in-scale pitch when Keep drawn notes in
    /// the scale is on and the clip has a scale. Never used for moving or resizing.</summary>
    private int KeepPitch(int pitch) =>
        ClipToolPrefs.KeepInScale && _scaleOn ? ScaleSnap.Nearest(pitch, ScaleMasks[_scaleIndex], _scaleRoot) : pitch;

    private sealed partial class NoteGrid
    {
        private EditTool _strokeTool;
        private int _strokeSlot = -1, _strokeSeed, _strokeHeard;
        private readonly List<(double Beat, int Pitch)> _strokePath = new();
        private readonly HashSet<int> _muting = new();
        private (double Beat, double Row) _muteLast;

        // ---- Paint and Line -----------------------------------------------------------------

        private void BeginStroke(PointerPressedEventArgs e, Point p, EditTool tool)
        {
            e.Handled = true;
            if (!new Rect(Bounds.Size).Contains(p)) return;
            double raw = XToBeat(p.X);
            if (raw < _o.TimelineStartBeat - 1e-9) return;
            int slot = _o.DrawTarget(Math.Max(_o.TimelineStartBeat, raw));
            if (slot < 0) return;
            if (slot != _o._set.Active) _o.SetActiveClip(slot);
            _strokeTool = tool;
            _strokeSlot = slot;
            _strokeSeed = Environment.TickCount;
            _strokeHeard = 0;
            _preDrag.Clear(); _preDrag.AddRange(_o._notes);
            _preDragOwners.Clear(); _preDragOwners.AddRange(_o._owner);
            _strokePath.Clear();
            _strokePath.Add((raw, YToPitch(p.Y)));
            _drag = Mode.Stroke;
            _lastGrid = p;
            Cursor = this.EditCursor(tool == EditTool.Paint ? EditIcon.Brush : EditIcon.Line);
            e.Pointer.Capture(this);
            RebuildStroke();
        }

        private void StrokeMove(Point p)
        {
            var s = (XToBeat(p.X), YToPitch(p.Y));
            if (_strokeTool == EditTool.Line)
            {
                if (_strokePath.Count > 1) _strokePath[1] = s; else _strokePath.Add(s);
            }
            else _strokePath.Add(s);
            RebuildStroke();
            _lastGrid = p;   // the auto-scroll tick continues from here
            _edgeScroll.Evaluate(p.Y);
        }

        // The tool's Step sets a stroke note's length, not the grid: only a sliver is too short.
        private const double StrokeMinLen = 1.0 / 128;

        // The notes as they were before the press, plus the stroke's notes, selected.
        private void RebuildStroke()
        {
            _o.ReplaceAll(_preDrag, _preDragOwners);
            _o._selection.Clear();
            var placed = _strokeTool == EditTool.Paint ? PaintNotes(out double len, out float vel) : LineNotes(out len, out vel);
            // Without Auto expand the stroke stays inside its own clip, both ends.
            double first = _o.AutoExpand ? _o.TimelineStartBeat : Math.Max(_o.TimelineStartBeat, _o._set.EditorStart(_strokeSlot));
            double end = _o._set.EditorEnd(_strokeSlot);
            foreach (var (beat, pitch) in placed)
            {
                if (beat < first - 1e-9 || (!_o.AutoExpand && beat >= end - 1e-9)) continue;
                double l = _o.AutoExpand ? len : Math.Min(len, end - beat);
                _o.AddNote(new MidiNote(Math.Clamp(pitch, MinPitch, MaxPitch), beat, Math.Max(StrokeMinLen, l), vel), _strokeSlot);
                _o._selection.Add(_o._notes.Count - 1);
            }
            // Hear: each newly painted note sounds once.
            if (placed.Count > _strokeHeard && placed.Count > 0)
            {
                _o.Audition(placed[^1].Pitch, vel, slot: _strokeSlot);
                _strokeHeard = placed.Count;
            }
            _o.Invalidate(); _o.Changed?.Invoke();
        }

        private List<(double Beat, int Pitch)> PaintNotes(out double len, out float vel)
        {
            var o = ClipToolPrefs.Paint;
            len = o.Step.Beats(_o._beatsPerBar);
            vel = o.Velocity / 127f;
            var notes = PaintStroke.Notes(_strokePath, len, o.Pattern, _o.ToolScaleMask, _o._scaleRoot, _strokeSeed);
            return notes.ConvertAll(n => (n.Beat, o.Pattern == PaintPattern.Repeat ? _o.KeepPitch(n.Pitch) : n.Pitch));
        }

        private List<(double Beat, int Pitch)> LineNotes(out double len, out float vel)
        {
            var o = ClipToolPrefs.Line;
            len = o.Step.Beats(_o._beatsPerBar);
            vel = ClipToolPrefs.Draw.Velocity / 127f;
            var a = _strokePath[0];
            var b = _strokePath[^1];
            double sa = _free ? a.Beat : _o.SnapBeat(a.Beat), sb = _free ? b.Beat : _o.SnapBeat(b.Beat);
            return LineStroke.Notes((sa, a.Pitch), (sb, b.Pitch), len).ConvertAll(n => (n.Beat, _o.KeepPitch(n.Pitch)));
        }

        private void EndStroke(bool commit)
        {
            _edgeScroll.End();
            _drag = Mode.None;
            Cursor = ArrowCursor;
            if (!commit)
            {
                _o.ReplaceAll(_preDrag, _preDragOwners);
                _o._selection.Clear();
            }
            else if (_o._selection.Count > 0)
            {
                // Replace-on-land: what the new notes cover is cut away; one undo step either way.
                _o._placementPending = true;
                if (!_o.SettlePlacement()) _o.CommitNotes();
            }
            _strokePath.Clear();
            _o.Invalidate(); _o.Changed?.Invoke();
        }

        // ---- Split -----------------------------------------------------------------------------

        private (double Beat, bool All) CutPosition(Point p, KeyModifiers mods)
        {
            double raw = XToBeat(p.X);
            double at = ClipToolPrefs.Split.CutAt == CutAt.Grid && !mods.HasFlag(KeyModifiers.Alt) ? _o.SnapBeat(raw) : raw;
            return (at, ClipToolPrefs.Split.AllUnderCut || mods.HasFlag(KeyModifiers.Shift));
        }

        private void SplitAt(PointerPressedEventArgs e, Point p, int hit)
        {
            e.Handled = true;
            var (at, all) = CutPosition(p, e.KeyModifiers);
            _hover.CutGuide(null);
            Cursor = ArrowCursor;
            var spans = _o._notes.Select((n, i) => Touchable(i) ? (n.StartBeat, n.LengthBeats) : (double.NaN, 0.0)).ToList();
            var targets = NoteSplit.Targets(spans, hit >= 0 && Touchable(hit) ? hit : -1, at, all);
            if (targets.Count > 0) _o.SplitNotes(targets, at);
        }

        // ---- Mute ------------------------------------------------------------------------------

        private void BeginMute(PointerPressedEventArgs e, Point p)
        {
            e.Handled = true;
            _muting.Clear();
            _drag = Mode.MuteSweep;
            Cursor = this.EditCursor(EditIcon.Mute);
            _muteLast = GridPoint(p);
            _lastGrid = p;
            HitSet.AddSegment(_muting, _muteLast, _muteLast, Boxes(), Touchable);
            e.Pointer.Capture(this);
        }

        private void MuteMove(Point p)
        {
            var at = GridPoint(p);
            HitSet.AddSegment(_muting, _muteLast, at, Boxes(), Touchable);
            _muteLast = at;
            _lastGrid = p;
            _edgeScroll.Evaluate(p.Y);
        }

        private void EndMute(bool commit)
        {
            _edgeScroll.End();
            _drag = Mode.None;
            var touched = _muting.Where(i => i >= 0 && i < _o._notes.Count).ToList();
            _muting.Clear();
            if (commit && touched.Count > 0)
                _o.SetMute(touched, NoteMute.Target(touched.Select(i => _o._notes[i].IsMuted)));
        }
    }
}
