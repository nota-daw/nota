// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The points of one clip envelope, as the audio and the MIDI clip editors show and drag them
// (specs/145, #117): drag a point, drag a segment to bend it, right-click or double-click to
// remove or straighten, and the Line and Erase tools. A drag plays while it lasts and is one
// undo step (LiveEnvelopeEdit); Esc or a lost pointer puts the envelope back. The host maps
// beats and values to its axes (EnvelopeFrame), says what to write and repaints.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;

namespace Nota.App;

/// <summary>Where an envelope is drawn: its beat axis, and a value axis from Top (Max) to Bottom (Min).</summary>
internal readonly record struct EnvelopeFrame(Func<double, double> X, Func<double, double> Beat, double Top, double Bottom,
    double Min, double Max, double ClipBeats)
{
    public double Y(double value) => Top + (Max - Math.Clamp(value, Min, Max)) / (Max - Min) * Math.Max(1, Bottom - Top);
    public double Value(double y) => Min + Math.Clamp((Bottom - y) / Math.Max(1, Bottom - Top), 0, 1) * (Max - Min);
    public Point At(AutomationPoint p) => new(X(p.Beat), Y(p.Value));
}

/// <summary>An audio clip's volume or pan envelope, for a drag to read and write.</summary>
internal sealed class AudioClipEnvelope(EditHistory history, Track track, Func<int> index, Func<bool> pan)
{
    /// <summary>The envelope and the clip it belongs to: a drag stops when either is another one.</summary>
    public (object Owner, AutomationPoint[] Points)? Read()
        => track.IsAvailable && track.Clips.TryGetSnapshot(index(), out var clip)
            ? (clip, pan() ? track.Clips.GetPanEnvelope(index()) : track.Clips.GetVolumeEnvelope(index())) : null;

    public LiveEnvelopeEdit? Hold() => track.IsAvailable ? new LiveEnvelopeEdit(history, Read, Write) : null;

    private void Write(AutomationPoint[] points)
    {
        if (pan()) track.Clips.SetPanEnvelope(index(), points);
        else track.Clips.SetVolumeEnvelope(index(), points);
    }
}

internal sealed class ClipEnvelopeEditor(Avalonia.Controls.Control owner, Func<EnvelopeFrame> frame, Func<LiveEnvelopeEdit?> hold)
{
    private const double GrabPx = 7;
    private static readonly IBrush NodeFill = NotaPalette.TextSecondary;
    private static readonly IBrush NodeHot = NotaPalette.Accent;
    private static readonly IPen NodeRing = new Pen(NotaPalette.BgSunken, 2);
    private static readonly IPen ChipEdge = new Pen(NotaPalette.BorderBrass, 1);

    private enum Grab { None, Point, Bend, Line }

    private List<AutomationPoint> _points = [];   // in time order, always
    private Grab _grab;
    private int _held = -1, _hover = -1;          // a point, or the left point of the bent segment
    private LiveEnvelopeEdit? _live;
    private IPointer? _pointer;
    private (double Beat, double Value) _lineFrom;
    private bool _erased;

    /// <summary>Puts a dragged point on the grid.</summary>
    public Func<double, double> Snap { get; init; } = beat => beat;
    /// <summary>A Line from a clip edge starts silent: a fade.</summary>
    public bool FadeEdges { get; set; }
    /// <summary>The held point's value in the envelope's unit.</summary>
    public Func<double, string> ValueText { get; set; } = v => NotaNum.Pct(v);
    /// <summary>A gesture ended (true: it changed the clip).</summary>
    public Action<bool>? Ended { get; init; }

    public bool IsEmpty => _points.Count == 0;
    public bool IsDragging => _grab != Grab.None;

    /// <summary>Shows an envelope read from the clip. A drag in progress keeps its own points.</summary>
    public void Load(IEnumerable<AutomationPoint> points)
    {
        if (IsDragging) return;
        _points = points.OrderBy(p => p.Beat).ToList();
        _hover = -1;
        owner.InvalidateVisual();
    }

    // ---- pointer ----

    /// <summary>A press: grabs or removes a point, bends or straightens a segment, or adds a point
    /// and grabs it. False when a right-click hit nothing.</summary>
    public bool Press(PointerPressedEventArgs e, bool right, bool removes)
    {
        var f = frame();
        var p = e.GetPosition(owner);
        if (HitPoint(p, f) is var hit and >= 0)
        {
            if (right || removes) Apply(_points.Where((_, i) => i != hit));
            else Hold(e, Grab.Point, hit);
            return true;
        }
        if (HitSegment(p, f) is var segment and >= 0)
        {
            if (right || e.ClickCount == 2) Apply(_points.Select((q, i) => i == segment ? q with { Curve = 0 } : q));
            else Hold(e, Grab.Bend, segment);
            return true;
        }
        if (right) return false;
        var added = new AutomationPoint(Snap(f.Beat(p.X)), (float)f.Value(p.Y));
        int at = _points.FindIndex(q => q.Beat > added.Beat);
        Hold(e, Grab.Point, at < 0 ? _points.Count : at);
        if (_live is null) return true;
        _points.Insert(_held, added);
        Play(_points);
        return true;
    }

    /// <summary>The Line tool: a ramp from the press to the pointer replaces what lies between.</summary>
    public void PressLine(PointerPressedEventArgs e)
    {
        var f = frame();
        var p = e.GetPosition(owner);
        bool atStart = Math.Abs(p.X - f.X(0)) <= GrabPx * 2, atEnd = Math.Abs(p.X - f.X(f.ClipBeats)) <= GrabPx * 2;
        double beat = atStart ? 0 : atEnd ? f.ClipBeats : Snap(f.Beat(p.X));
        _lineFrom = (beat, (atStart || atEnd) && FadeEdges ? f.Min : f.Value(p.Y));
        Hold(e, Grab.Line, -1);
        Moved(p);
    }

    /// <summary>Follows the pointer with whatever is held. False when nothing is.</summary>
    public bool Moved(Point p)
    {
        if (!IsDragging) return false;
        var f = frame();
        var next = _grab switch
        {
            Grab.Point => MovePoint(f, p),
            Grab.Bend => BendSegment(f, p),
            _ => LineTo(f, p),
        };
        if (next is not null) Play(next);
        return true;
    }

    /// <summary>Ends the gesture as one undo step. False when nothing was held.</summary>
    public bool Released(PointerReleasedEventArgs e)
    {
        if (!IsDragging) return false;
        var live = _live;
        LetGo();
        live?.Commit(_points.ToArray());
        e.Pointer.Capture(null);
        Ended?.Invoke(true);
        owner.InvalidateVisual();
        return true;
    }

    /// <summary>Drops the gesture: picture and sound go back to before the press.</summary>
    public bool Cancel()
    {
        if (!IsDragging || _live is not { } live) return false;
        var pointer = _pointer;
        LetGo();
        live.Cancel();
        _points = live.Before.ToList();
        pointer?.Capture(null);
        Ended?.Invoke(false);
        owner.InvalidateVisual();
        return true;
    }

    /// <summary>The pointer was taken away. On macOS this can come before the button-up, so the
    /// release gets its turn first.</summary>
    public void CaptureLost()
    {
        if (_live is not { } live) return;
        Dispatcher.UIThread.Post(() => { if (ReferenceEquals(_live, live)) Cancel(); });
    }

    public void Hover(Point? p)
    {
        int hover = p is { } at ? HitPoint(at, frame()) : -1;
        if (hover == _hover) return;
        _hover = hover;
        owner.InvalidateVisual();
    }

    /// <summary>A press here would take a point or a segment.</summary>
    public bool IsOver(Point p) => HitPoint(p, frame()) >= 0 || HitSegment(p, frame()) >= 0;

    // ---- the Erase tool ----

    /// <summary>Takes the points a stroke passes over; <see cref="EndErase"/> writes them as one step.</summary>
    public void Erase(Point from, Point to)
    {
        var f = frame();
        _erased |= _points.RemoveAll(p => SegmentDistance(f.At(p), from, to) <= GrabPx) > 0;
        _hover = -1;
        owner.InvalidateVisual();
    }

    public void EndErase()
    {
        if (_erased) Apply(_points);
        _erased = false;
    }

    // ---- editing ----

    private void Hold(PointerPressedEventArgs e, Grab grab, int index)
    {
        if (IsDragging) Cancel();
        if (hold() is not { } live) return;
        (_live, _grab, _held, _pointer) = (live, grab, index, e.Pointer);
        e.Pointer.Capture(owner);
        owner.InvalidateVisual();
    }

    private void LetGo() => (_live, _grab, _held, _pointer) = (null, Grab.None, -1, null);

    // One change with no drag.
    private void Apply(IEnumerable<AutomationPoint> points)
    {
        _points = points.ToList();
        _hover = -1;
        hold()?.Commit(_points.ToArray());
        Ended?.Invoke(true);
        owner.InvalidateVisual();
    }

    private void Play(List<AutomationPoint> points)
    {
        _points = points;
        owner.InvalidateVisual();
        if (_live is not { } live || live.Update(points.ToArray())) return;
        // The clip or its envelope changed elsewhere: it wins, and the editor reads it again.
        var pointer = _pointer;
        LetGo();
        pointer?.Capture(null);
        Ended?.Invoke(false);
    }

    private List<AutomationPoint> MovePoint(EnvelopeFrame f, Point p)
    {
        var moved = _points[_held] with { Beat = Snap(f.Beat(p.X)), Value = (float)f.Value(p.Y) };
        var next = _points.ToList();
        next.RemoveAt(_held);
        // Past a neighbour in time it changes places with it; on the same beat it keeps its side.
        while (_held > 0 && next[_held - 1].Beat > moved.Beat) _held--;
        while (_held < next.Count && next[_held].Beat < moved.Beat) _held++;
        next.Insert(_held, moved);
        return next;
    }

    private List<AutomationPoint>? BendSegment(EnvelopeFrame f, Point p)
    {
        if (_held + 1 >= _points.Count) return null;
        var next = _points.ToList();
        next[_held] = next[_held] with { Curve = SegmentBend.Bend(next[_held].Value, next[_held + 1].Value, f.Value(p.Y)) };
        return next;
    }

    private List<AutomationPoint>? LineTo(EnvelopeFrame f, Point p)
    {
        var tool = ClipToolPrefs.Line;
        var ramp = LineStroke.Ramp(_lineFrom, (Math.Clamp(Snap(f.Beat(p.X)), 0, f.ClipBeats), f.Value(p.Y)), tool.Shape, tool.Step.Beats(4));
        return _live is { } live ? EnvelopeLine.Replace(live.Before, ramp, f.Min, f.Max) : null;
    }

    // ---- hit testing ----

    private int HitPoint(Point p, EnvelopeFrame f)
        => _points.FindIndex(q => f.At(q) - p is var d && Math.Abs(d.X) <= GrabPx && Math.Abs(d.Y) <= GrabPx);

    private int HitSegment(Point p, EnvelopeFrame f)
        => SegmentBend.Hit(_points.ConvertAll(q => new BendPoint(q.Beat, q.Value, q.Curve)), p.X, p.Y, f.X, f.Beat, f.Y);

    private static double SegmentDistance(Point q, Point a, Point b)
    {
        var d = b - a;
        double squared = d.X * d.X + d.Y * d.Y;
        double t = squared <= 1e-12 ? 0 : Math.Clamp(((q.X - a.X) * d.X + (q.Y - a.Y) * d.Y) / squared, 0, 1);
        var off = a + d * t - q;
        return Math.Sqrt(off.X * off.X + off.Y * off.Y);
    }

    // ---- drawing ----

    /// <summary>The line, level from <paramref name="left"/> to the first point and from the last
    /// to <paramref name="right"/>.</summary>
    public void DrawLine(DrawingContext ctx, IPen pen, double left, double right)
    {
        if (IsEmpty) return;
        var f = frame();
        var at = f.At(_points[0]);
        ctx.DrawLine(pen, new Point(left, at.Y), at);
        for (int i = 1; i < _points.Count; i++)
        {
            var (a, b) = (_points[i - 1], _points[i]);
            var end = f.At(b);
            double x0 = at.X;
            int steps = a.Curve == 0 ? 1 : AutomationCurve.DrawSteps(end.X - x0);
            for (int s = 1; s <= steps; s++)
            {
                double t = s / (double)steps;
                var next = new Point(x0 + (end.X - x0) * t, f.Y(AutomationCurve.Lerp(a.Value, b.Value, t, a.Curve)));
                ctx.DrawLine(pen, at, next);
                at = next;
            }
        }
        ctx.DrawLine(pen, at, new Point(right, at.Y));
    }

    /// <summary>The points, the one in hand or under the pointer in the accent; a held one says
    /// its value beside it.</summary>
    public void DrawPoints(DrawingContext ctx, Rect area)
    {
        var f = frame();
        for (int i = 0; i < _points.Count; i++)
        {
            bool hot = i == _hover || (_grab == Grab.Point && i == _held);
            ctx.DrawEllipse(hot ? NodeHot : NodeFill, NodeRing, f.At(_points[i]), 4.5, 4.5);
        }
        if (_grab != Grab.Point || _held >= _points.Count) return;
        var ft = new NotaFormattedText(ValueText(_points[_held].Value), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, 9, NotaPalette.AccentBright);
        var at = f.At(_points[_held]);
        double w = ft.Width + 12;
        double x = at.X + 10 + w <= area.Right ? at.X + 10 : at.X - 10 - w;
        double y = Math.Clamp(at.Y - 22, area.Top + 2, Math.Max(area.Top + 2, area.Bottom - 18));
        ctx.DrawRectangle(NotaPalette.AccentSubtle, ChipEdge, new Rect(x, y, w, 16).Deflate(0.5), NotaRadius.SwitchValue, NotaRadius.SwitchValue);
        ctx.DrawText(ft, new Point(x + 6, y + (16 - ft.Height) / 2));
    }
}
