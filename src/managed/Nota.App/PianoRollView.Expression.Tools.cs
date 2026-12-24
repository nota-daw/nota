// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The edit tools in the expression lanes — Bend, Pressure, Slide (specs/125, US8). Select
// box-selects a note's points and moves them together, kept inside their note and the lane's
// range; Draw draws freehand (today's drag), over points too; Erase removes the points its
// drag crosses, and a curve left empty returns to neutral. A gesture that starts where no note
// sounds does nothing, and the status line says so while the pointer is there. Today's
// gestures stay under every tool: ⌥-drag draws a straight line, a double-click adds or
// deletes a point, a right-click opens Clear. Each gesture stores the new curves once: one
// undo step.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Presentation.Piano;

namespace Nota.App;

public sealed partial class PianoRollView
{
    /// <summary>Where the pointer is in an expression lane: null when it is not there, true
    /// over a note it can edit, false where no note sounds (the status line says so).</summary>
    internal bool? ExpressionHover { get; private set; }

    private void SetExpressionHover(bool? over)
    {
        if (ExpressionHover == over) return;
        ExpressionHover = over;
        LaneHoverChanged?.Invoke();
    }

    private sealed partial class ExpressionLane
    {
        private readonly HashSet<(int Note, int Idx)> _selPts = new();
        // The note and curve each picked point belongs to, so a pick is let go when its note
        // is gone, another note has taken its index, or its curve gained or lost points (an
        // index would then name another point).
        private readonly Dictionary<int, (int Pitch, double Start, (float Beat, float Value)[] Points)> _selOf = new();

        private void Pick((int Note, int Idx) pt)
        {
            _selPts.Add(pt);
            var n = _o._notes[pt.Note];
            var c = _work.TryGetValue(pt.Note, out var w) ? w : Curve(pt.Note);   // a move's points as they land
            _selOf[pt.Note] = (n.Pitch, n.StartBeat, c.ToArray());
        }

        private bool DropStalePoints()
        {
            if (_selPts.Count == 0) return false;
            bool Stale(int i) => i >= _o._notes.Count || !_selOf.TryGetValue(i, out var key)
                || key.Pitch != _o._notes[i].Pitch || key.Start != _o._notes[i].StartBeat
                || !Curve(i).SequenceEqual(key.Points);
            return _selPts.RemoveWhere(s => Stale(s.Note)) > 0;
        }

        /// <summary>Lets go of every picked point (another lane is shown).</summary>
        internal void ForgetPoints() { _selPts.Clear(); _selOf.Clear(); }

        /// <summary>Lets go of picked points whose note was removed or replaced.</summary>
        internal void ForgetStalePoints()
        {
            if (DropStalePoints()) InvalidateVisual();
        }

        private bool _inline;   // the stroke is drawn on a note in the grid, which checks its own note

        /// <summary>Ends a gesture without writing it and lets go of the picked points.</summary>
        internal void ResetGesture()
        {
            ForgetPoints();
            CancelDrag();
        }

        private void CancelDrag()
        {
            _drag = Drag.None;
            _inline = false;
            _orig.Clear(); _work.Clear(); _stroke.Clear();
            _ptNote = _ptIdx = -1;
            Refresh();
        }

        // ---- a reload under the pointer (#1247) ----------------------------------------------
        // The curves of a gesture are kept by note index, and a reload renumbers the notes.

        /// <summary>A gesture taken off the notes for the length of a reload.</summary>
        internal sealed record LiveEdit(HeldNotes Notes, HashSet<int> Selected, (int Note, int Idx)[] Points);

        internal LiveEdit? BeforeReload()
        {
            if (_drag == Drag.None || _inline) return null;
            var edit = new LiveEdit(_o.Hold(_work.Keys), _o._selection.Where(_work.ContainsKey).ToHashSet(), _selPts.ToArray());
            _selPts.Clear();   // else the reload would check them against the notes that took their indices
            return edit;
        }

        /// <summary>Puts the gesture back on the notes it was started on, or ends it when they are
        /// not all there as they were.</summary>
        internal void NotesReloaded(LiveEdit? edit)
        {
            if (edit is null) return;
            _hoverPt = (-1, -1);
            if (edit.Notes.Find(_o._notes.Count, _o.KeyOf) is not { } now) { ResetGesture(); return; }
            Renumber(_orig, now);
            Renumber(_work, now);
            Renumber(_selOf, now);
            if (_ptNote >= 0) _ptNote = now[_ptNote];
            foreach (var (note, idx) in edit.Points)
                if (now.TryGetValue(note, out int index)) _selPts.Add((index, idx));
            foreach (int note in edit.Selected) _o._selection.Add(now[note]);
        }

        private static void Renumber<T>(Dictionary<int, T> byNote, Dictionary<int, int> now)
        {
            var kept = byNote.Where(p => now.ContainsKey(p.Key)).ToArray();
            byNote.Clear();
            foreach (var (note, value) in kept) byNote[now[note]] = value;
        }

        private Point _boxFrom, _boxTo, _eraseFrom;
        private (double Beat, float Value) _moveFrom;

        private const double EraseReach = 6;
        private EditTool _shapeTool;
        private readonly List<(double Beat, double Value)> _shapePath = new();

        /// <summary>Routes a left press by tool. True when the tool took the gesture; false to
        /// fall through to today's code (Draw clears <paramref name="hit"/> to draw over points).</summary>
        private bool ToolPress(PointerPressedEventArgs e, Point p, double beat, bool shift, EditTool tool, ref (int Note, int Idx) hit)
        {
            bool alt = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            switch (tool)
            {
                case EditTool.Erase:
                    _orig.Clear(); _work.Clear(); _stroke.Clear();
                    _drag = Drag.Erase;
                    _eraseFrom = p;
                    EraseAlong(p, p);
                    break;
                case EditTool.Draw:
                    hit = (-1, -1);   // Draw draws over points
                    return false;
                case EditTool.Split or EditTool.Mute:
                    e.Handled = true;   // they act on notes only: nothing happens in the lanes
                    return true;
                case EditTool.Paint or EditTool.Line:
                {
                    // Paint and Line: the shaped stroke over the notes under the press (US8, T083).
                    var targets = TargetsAt(beat, shift);
                    if (targets.Count == 0) { e.Handled = true; return true; }
                    _orig.Clear(); _work.Clear(); _stroke.Clear(); _shapePath.Clear();
                    foreach (int i in targets) { _orig[i] = Curve(i); _work[i] = new List<(float, float)>(_orig[i]); }
                    _shapeTool = tool;
                    _straight = false;
                    _shapePath.Add((beat, YToValue(p.Y)));
                    _drag = Drag.Shape;
                    ShapeStroke();
                    break;
                }
                default:
                    if (alt) return false;   // ⌥-drag: today's straight line
                    _orig.Clear(); _work.Clear(); _stroke.Clear();
                    if (hit.Note >= 0)
                    {
                        // Move: the picked points of every note together (one point picks itself).
                        if (!_selPts.Contains(hit)) { if (!shift) _selPts.Clear(); Pick(hit); }
                        foreach (int i in _selPts.Select(s => s.Note).Distinct().Where(CanEditNote))
                        {
                            _orig[i] = Curve(i);
                            _work[i] = new List<(float, float)>(_orig[i]);
                        }
                        _drag = Drag.Move;
                        _moveFrom = (beat, YToValue(p.Y));
                        break;
                    }
                    if (TargetsAt(beat, shift).Count == 0) { e.Handled = true; return true; }
                    if (!shift) _selPts.Clear();
                    _drag = Drag.Box;
                    _boxFrom = _boxTo = p;
                    break;
            }
            e.Pointer.Capture(this);
            Refresh();
            e.Handled = true;
            return true;
        }

        private bool ToolMove(Point p)
        {
            switch (_drag)
            {
                case Drag.Shape:
                {
                    var s = (_o.XToBeat(p.X), (double)YToValue(p.Y));
                    if (_shapeTool == EditTool.Line) { if (_shapePath.Count > 1) _shapePath[1] = s; else _shapePath.Add(s); }
                    else _shapePath.Add(s);
                    ShapeStroke();
                    Refresh();
                    return true;
                }
                case Drag.Erase:
                    EraseAlong(_eraseFrom, p);
                    _eraseFrom = p;
                    Refresh();
                    return true;
                case Drag.Box:
                    _boxTo = p;
                    InvalidateVisual();
                    return true;
                case Drag.Move:
                {
                    double db = _o.XToBeat(p.X) - _moveFrom.Beat;
                    float dv = YToValue(p.Y) - _moveFrom.Value;
                    foreach (var (i, orig) in _orig)
                    {
                        var n = _o._notes[i];
                        var c = new List<(float Beat, float Value)>(orig);
                        foreach (var s in _selPts.Where(s => s.Note == i && s.Idx < c.Count))
                        {
                            var q = orig[s.Idx];
                            c[s.Idx] = ((float)Math.Clamp(q.Beat + db, 0, n.LengthBeats), ClampValue(q.Value + dv));
                        }
                        _work[i] = c;
                    }
                    Refresh();
                    return true;
                }
            }
            return false;
        }

        private bool ToolRelease()
        {
            switch (_drag)
            {
                case Drag.Box:
                {
                    var r = new Rect(_boxFrom, _boxTo).Normalize();
                    foreach (int i in _o._selection)
                    {
                        if (!CanEditNote(i)) continue;
                        var n = _o._notes[i];
                        var c = Curve(i);
                        for (int k = 0; k < c.Count; k++)
                            if (r.Contains(new Point(_o.BeatToX(n.StartBeat + c[k].Beat), ValueToY(c[k].Value)))) Pick((i, k));
                    }
                    _drag = Drag.None;
                    InvalidateVisual();
                    return true;
                }
                case Drag.Move:
                {
                    // Points keep their order in time: sort each moved curve, and keep the
                    // moved points picked where they landed.
                    var picked = new HashSet<(int, int)>();
                    foreach (var (i, c) in _work)
                    {
                        var moved = _selPts.Where(s => s.Note == i && s.Idx < c.Count).Select(s => c[s.Idx]).ToList();
                        var sorted = c.OrderBy(q => q.Beat).ToList();
                        foreach (var q in moved) picked.Add((i, sorted.IndexOf(q)));
                        _work[i] = sorted;
                    }
                    _selPts.Clear();
                    foreach (var s in picked) Pick(s);
                    return false;   // the shared release stores the curves
                }
            }
            return false;
        }

        // The stroke as points (absolute beats), laid on each target through the shared ApplyStroke,
        // which keeps it inside the note's span.
        private void ShapeStroke()
        {
            _stroke.Clear();
            if (_shapeTool == EditTool.Line)
            {
                var o = ClipToolPrefs.Line;
                var a = _shapePath[0]; var b = _shapePath[^1];
                foreach (var q in LineStroke.Ramp(a, b, o.Shape, o.Step.Beats(_o._beatsPerBar), storesCurves: false))
                    _stroke.Add((q.Beat, ClampValue((float)q.Value)));
            }
            else
            {
                double step = ClipToolPrefs.Paint.Step.Beats(_o._beatsPerBar);
                foreach (var (s, e, v) in PaintStroke.Values(_shapePath, step))
                {
                    _stroke.Add((s, ClampValue((float)v)));
                    _stroke.Add((e - Math.Min(1e-3, step / 8), ClampValue((float)v)));
                }
            }
            if (_stroke.Count > 0) ApplyStroke();
        }

        private float ClampValue(float v) => Dim == ExpressionDimension.Bend
            ? (float)Math.Clamp(v, -_range, _range)
            : Math.Clamp(v, 0f, 1f);

        // Erase: every editable note's points within reach of the pointer's path leave its curve.
        private void EraseAlong(Point a, Point b)
        {
            for (int i = 0; i < _o._notes.Count; i++)
            {
                if (!CanEditNote(i) || _o.IsGhost(i)) continue;
                var n = _o._notes[i];
                double x0 = _o.BeatToX(n.StartBeat), x1 = _o.BeatToX(n.StartBeat + n.LengthBeats);
                if (Math.Max(a.X, b.X) < x0 - EraseReach || Math.Min(a.X, b.X) > x1 + EraseReach) continue;
                var c = _work.TryGetValue(i, out var w) ? w : Curve(i);
                int before = c.Count;
                var kept = c.Where(q => Distance(new Point(_o.BeatToX(n.StartBeat + q.Beat), ValueToY(q.Value)), a, b) > EraseReach).ToList();
                if (kept.Count == before) continue;
                if (!_orig.ContainsKey(i)) _orig[i] = Curve(i);
                _work[i] = kept;
            }
            _selPts.Clear();
        }

        private static double Distance(Point q, Point a, Point b)
        {
            var d = b - a;
            double len2 = d.X * d.X + d.Y * d.Y;
            double t = len2 <= 1e-12 ? 0 : Math.Clamp(((q.X - a.X) * d.X + (q.Y - a.Y) * d.Y) / len2, 0, 1);
            double cx = a.X + t * d.X - q.X, cy = a.Y + t * d.Y - q.Y;
            return Math.Sqrt(cx * cx + cy * cy);
        }

        // The status line: over a note, the tool's expression gestures; elsewhere, why nothing happens.
        private void TrackHover(Point p)
        {
            double beat = _o.XToBeat(p.X);
            bool over = false;
            for (int i = 0; i < _o._notes.Count && !over; i++) over = CanEditNote(i) && !_o.IsGhost(i) && Spans(i, beat);
            _o.SetExpressionHover(over);
        }

        private void DrawBox(DrawingContext ctx)
        {
            if (_drag != Drag.Box) return;
            ctx.DrawRectangle(MarqueeFill, MarqueePen, new Rect(_boxFrom, _boxTo).Normalize());
        }
    }
}
