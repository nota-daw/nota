// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Pattern grid's steps, every row, drawn as one control (specs/123). Rows have their own
// resolution, so steps are placed by time rather than in shared columns: one width spans the
// page for every row and a 1/8T step lines up with the 1/16 steps it covers. One control owns
// the pointer for a whole gesture — a paint stroke, a velocity drag or brush — and hit-tests
// by position, which is what makes a drag reach every step it crosses (a cell that captured
// the press used to swallow the rest of the stroke, #655). It draws; the view owns the notes.

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Presentation.Pattern;

namespace Nota.App.Pattern;

/// <summary>One row as the lane draws it.</summary>
internal sealed class LaneRow
{
    public required StepResolution Res { get; set; }
    public required StepCell[] Cells { get; set; }
    public required IBrush Solid { get; init; }
    public required IBrush Wash { get; init; }
    public required IBrush WashNow { get; init; }
}

/// <summary>The edits the lane asks the view for. <c>live</c> continues a gesture whose first
/// edit already took an undo checkpoint.</summary>
internal interface IPatternLaneHost
{
    /// <summary>Whether the step changed. One that did not has taken no undo step.</summary>
    bool PaintStep(int row, int step, bool on, bool live, float velocity = PatternNoteEdits.DefaultVelocity);
    void SetStepVelocity(int row, int step, float velocity, bool live, bool addWhenEmpty);
    void AccentStep(int row, int step);
    bool StepLit(int row, int step);
    float StepVelocity(int row, int step);
}

internal sealed class PatternLane : Control
{
    public const double RowGap = 3;
    private const double StepGap = 4;        // between steps: wide enough to read every step of a long one
    private const double BeatGap = 7;        // where a beat starts, so steps group by beat
    private const double MinFill = 0.08;
    private const double DragSlop = 3;
    private const float WheelStep = 4f / 127f;

    private static readonly IBrush NowBrush = NotaPalette.Derived(() => Mix(NotaPalette.SurfaceInset.Color, NotaPalette.TextPrimary.Color, 0.07));
    // A muted step keeps its shape and velocity, in grey.
    private static readonly IBrush MutedSolid = NotaPalette.Derived(() => NotaPalette.TextDisabled.Color);
    private static readonly IBrush MutedWash = NotaPalette.Derived(() => Mix(NotaPalette.SurfaceInset.Color, NotaPalette.TextDisabled.Color, 0.25));
    private static readonly IBrush NowBrushDeep = NotaPalette.Derived(() => Mix(NotaPalette.SurfaceDeep.Color, NotaPalette.TextPrimary.Color, 0.07));

    private readonly IPatternLaneHost _host;
    private IReadOnlyList<LaneRow> _rows = Array.Empty<LaneRow>();

    public PatternLane(IPatternLaneHost host)
    {
        _host = host;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    // ---- layout inputs (set by the view) ------------------------------------------------

    public IReadOnlyList<LaneRow> Rows { get => _rows; set { _rows = value; InvalidateMeasure(); InvalidateVisual(); } }
    public double PageStart { get; set; }
    public double PageBeats { get; set; } = 4;
    public double ClipLength { get; set; } = 4;
    public double StepHeight { get; set; } = 18;
    /// <summary>Clip-local playhead in beats, or negative when stopped.</summary>
    public double Playhead { get; private set; } = -1;

    public double RowPitch => StepHeight + RowGap;

    /// <summary>A gesture owns the grid: a refresh that brings nothing new leaves it alone.</summary>
    public bool Busy => _mode != Mode.None;

    public void SetPlayhead(double beat)
    {
        if (Math.Abs(beat - Playhead) < 1e-9) return;
        Playhead = beat;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
        => new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, _rows.Count * RowPitch);

    // ---- geometry -----------------------------------------------------------------------

    private double XOf(double beat) => (beat - PageStart) / Math.Max(1e-9, PageBeats) * Bounds.Width;
    private double BeatAt(double x) => PageStart + x / Math.Max(1, Bounds.Width) * PageBeats;

    private (int First, int Last) StepsOnPage(LaneRow r)
    {
        int first = Math.Max(0, (int)Math.Floor(PageStart / r.Res.Beats + 1e-9));
        int last = Math.Min(r.Cells.Length - 1, (int)Math.Ceiling((PageStart + PageBeats) / r.Res.Beats - 1e-9) - 1);
        return (first, last);
    }

    private Rect StepRect(int row, LaneRow r, int step)
    {
        double b0 = r.Res.BeatOf(step), b1 = Math.Min(ClipLength, b0 + r.Res.Beats);
        b0 = Math.Max(b0, PageStart);
        b1 = Math.Min(b1, PageStart + PageBeats);
        double x0 = XOf(b0) + GapAt(b0) / 2, x1 = XOf(b1) - GapAt(b1) / 2;
        double y = row * RowPitch + RowGap / 2;
        return new Rect(x0, y, Math.Max(1, x1 - x0), StepHeight);
    }

    private static double GapAt(double beat) => Math.Abs(beat - Math.Round(beat)) < 1e-6 ? BeatGap : StepGap;

    private (int Row, int Step) HitTest(Point p, bool clampRow = false)
    {
        if (_rows.Count == 0) return (-1, -1);
        int row = (int)Math.Floor(p.Y / RowPitch);
        if (clampRow) row = Math.Clamp(row, 0, _rows.Count - 1);
        if (row < 0 || row >= _rows.Count) return (-1, -1);
        double beat = BeatAt(Math.Clamp(p.X, 0, Bounds.Width - 0.01));
        if (beat < 0 || beat >= ClipLength) return (-1, -1);
        var r = _rows[row];
        int step = Math.Clamp(r.Res.StepOf(beat), 0, r.Cells.Length - 1);
        return (row, step);
    }

    // The step of one given row under p's x, whichever row p is over: a brush stays on its row's
    // own grid even when the pointer drifts onto a row with another step size.
    private int StepInRow(int row, Point p)
    {
        if (row < 0 || row >= _rows.Count) return -1;
        double beat = BeatAt(Math.Clamp(p.X, 0, Bounds.Width - 0.01));
        if (beat < 0 || beat >= ClipLength) return -1;
        var r = _rows[row];
        return Math.Clamp(r.Res.StepOf(beat), 0, r.Cells.Length - 1);
    }

    // ---- drawing ------------------------------------------------------------------------

    private int _hoverRow = -1, _hoverStep = -1;

    public override void Render(DrawingContext ctx)
    {
        double radius = NotaRadius.CellValue;
        for (int ri = 0; ri < _rows.Count; ri++)
        {
            var r = _rows[ri];
            var (first, last) = StepsOnPage(r);
            for (int s = first; s <= last; s++)
            {
                var rect = StepRect(ri, r, s);
                double b0 = r.Res.BeatOf(s);
                bool now = Playhead >= 0 && Playhead >= b0 && Playhead < Math.Min(ClipLength, b0 + r.Res.Beats);
                bool even = ((int)Math.Floor(b0 + 1e-9)) % 2 == 0;
                var cell = r.Cells[s];
                bool hover = ri == _hoverRow && s == _hoverStep && _mode == Mode.None;
                IBrush ground = hover ? NotaPalette.SurfaceHover
                              : now ? (even ? NowBrush : NowBrushDeep)
                              : even ? NotaPalette.SurfaceInset : NotaPalette.SurfaceDeep;
                var rr = new RoundedRect(rect, radius);
                using (ctx.PushClip(rr))
                {
                    ctx.FillRectangle(ground, rect);
                    if (cell.On && cell.Notes.Length > 0 && !OnlyOffGrid(r, cell))
                    {
                        ctx.FillRectangle(cell.Muted ? MutedWash : now ? r.WashNow : r.Wash, rect);
                        double h = Math.Max(MinFill, cell.Velocity) * rect.Height;
                        ctx.FillRectangle(cell.Muted ? MutedSolid : r.Solid, new Rect(rect.X, rect.Bottom - h, rect.Width, h));
                    }
                    foreach (double b in cell.OffGridBeats)
                    {
                        double x = XOf(b);
                        ctx.FillRectangle(r.Solid, new Rect(Math.Clamp(x - 1, rect.X, rect.Right - 2), rect.Y + 3, 2, Math.Max(2, rect.Height - 6)));
                    }
                }
            }
        }

        if (Playhead >= 0 && Playhead >= PageStart && Playhead < PageStart + PageBeats)
        {
            double x = Math.Round(XOf(Playhead)) + 0.5;
            ctx.DrawLine(new Pen(NotaPalette.Accent, 1), new Point(x, 0), new Point(x, Bounds.Height));
        }

        if (_tip is { } tip) DrawTip(ctx, tip.Text, tip.At);
    }

    // A step whose notes all start between steps shows only its marks, not a lit fill.
    private static bool OnlyOffGrid(LaneRow r, StepCell cell) => cell.OffGrid && cell.OffGridBeats.Length == cell.Notes.Length;

    private (string Text, Point At)? _tip;

    private void DrawTip(DrawingContext ctx, string text, Point at)
    {
        var ft = new NotaFormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                                       NotaFonts.Sans, NotaType.Caption, NotaPalette.TooltipText, this);
        double w = ft.Width + 12, h = ft.Height + 6;
        double x = Math.Clamp(at.X + 12, 0, Math.Max(0, Bounds.Width - w));
        double y = Math.Clamp(at.Y - h - 6, 0, Math.Max(0, Bounds.Height - h));
        var box = new RoundedRect(new Rect(x, y, w, h), NotaRadius.CellValue);
        ctx.DrawRectangle(NotaPalette.TooltipBg, new Pen(NotaPalette.Seam, 1), box);
        ctx.DrawText(ft, new Point(x + 6, y + 3));
    }

    private static Color Mix(Color a, Color b, double t)
        => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // ---- gestures -----------------------------------------------------------------------

    private enum Mode { None, Paint, ShiftPending, Velocity, Brush }

    private Mode _mode;
    private bool _paintOn;
    private int _gRow = -1, _gStep = -1;     // where the gesture started
    private Point _pressAt, _lastAt;
    private bool _gestureWrote;               // the first write took the undo checkpoint
    private IPointer? _pointer;               // the one that holds the gesture

    /// <summary>The clip is no longer the one the last edit wrote. The next edit takes its own undo
    /// checkpoint, and a gesture ends here unless it may <paramref name="goOn"/> over the new notes.</summary>
    internal void ClipChanged(bool goOn)
    {
        EndWheelGesture();
        _gestureWrote = false;
        if (!goOn && Busy && _pointer is { } p) EndGesture(p);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        if (!pt.Properties.IsLeftButtonPressed) return;
        var (row, step) = HitTest(pt.Position);
        if (row < 0) return;
        e.Handled = true;
        e.Pointer.Capture(this);
        _pointer = e.Pointer;
        EndWheelGesture();   // a press is its own undo step, never part of a wheel nudge
        _gRow = row; _gStep = step;
        _pressAt = _lastAt = pt.Position;
        _gestureWrote = false;
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
        {
            _mode = Mode.ShiftPending;   // a click toggles the accent; a drag sets velocity
            return;
        }
        _mode = Mode.Paint;
        _paintOn = !_host.StepLit(row, step);
        PaintAt(step, pt.Position);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_mode == Mode.None)
        {
            var (hr, hs) = HitTest(p);
            if (hr != _hoverRow || hs != _hoverStep) { _hoverRow = hr; _hoverStep = hs; InvalidateVisual(); }
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndGesture(e.Pointer); return; }

        switch (_mode)
        {
            case Mode.Paint:
                // Walk the segment since the last move so a fast drag leaves no gaps. The stroke
                // stays on the row it started on, whatever row the pointer drifts over.
                foreach (var (step, at) in CrossedInRow(_gRow, _lastAt, p))
                    PaintAt(step, at);
                break;
            case Mode.ShiftPending:
                var (r0, _) = HitTest(p, clampRow: true);
                if (r0 == _gRow && StepInRow(_gRow, p) != _gStep) { _mode = Mode.Brush; Brush(_pressAt, p); }
                else if (Math.Abs(p.Y - _pressAt.Y) > DragSlop) { _mode = Mode.Velocity; ApplyVelocity(p); }
                break;
            case Mode.Velocity:
                ApplyVelocity(p);
                break;
            case Mode.Brush:
                Brush(_lastAt, p);
                break;
        }
        _lastAt = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // A Shift-click that never moved: a lit step toggles its accent; an empty one takes a
        // note at the velocity the pointer's height in the step gives (FR-014 / FR-015).
        if (_mode == Mode.ShiftPending && _gRow >= 0)
        {
            if (_host.StepLit(_gRow, _gStep)) _host.AccentStep(_gRow, _gStep);
            else
            {
                _mode = Mode.Velocity;
                ApplyVelocity(e.GetPosition(this));
            }
        }
        EndGesture(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _mode = Mode.None; _tip = null; InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverRow < 0) return;
        _hoverRow = _hoverStep = -1;
        InvalidateVisual();
    }

    private void EndGesture(IPointer pointer)
    {
        _mode = Mode.None;
        _tip = null;
        if (ReferenceEquals(pointer.Captured, this)) pointer.Capture(null);
        InvalidateVisual();
    }

    private void Write(Action edit)
    {
        edit();
        _gestureWrote = true;
    }

    // The velocity the pointer's height gives inside a row's steps (bottom ~1 %, top 100 %).
    private float VelocityAt(int row, int step, Point p)
    {
        var rect = StepRect(row, _rows[row], step);
        return (float)Math.Clamp(1 - (p.Y - rect.Y) / Math.Max(1, rect.Height), PatternNoteEdits.MinVelocity, 1);
    }

    // Velocity of the gesture's own step from the pointer's height; an empty step gets a note.
    private void ApplyVelocity(Point p)
    {
        int row = _gRow, step = _gStep;
        float v = VelocityAt(row, step, p);
        Write(() => _host.SetStepVelocity(row, step, v, _gestureWrote, addWhenEmpty: true));
        ShowTip(p, v);
    }

    // The brush: every lit step of the gesture's row between the last pointer position and this
    // one takes the velocity of the pointer's current height, so a fast sweep skips none. Steps
    // are counted on that row's own grid; empty steps are left alone.
    private void Brush(Point from, Point to)
    {
        int row = _gRow;
        int s0 = StepInRow(row, from), s1 = StepInRow(row, to);
        if (s0 < 0 || s1 < 0) return;
        float v = VelocityAt(row, s1, to);
        bool any = false;
        for (int s = Math.Min(s0, s1); s <= Math.Max(s0, s1); s++)
        {
            if (!_host.StepLit(row, s)) continue;
            int step = s;
            Write(() => _host.SetStepVelocity(row, step, v, _gestureWrote, addWhenEmpty: false));
            any = true;
        }
        ShowTip(to, any || _host.StepLit(row, s1) ? v : null);
    }

    private void ShowTip(Point p, float? v)
    {
        _tip = v is { } vel ? (Loc.F("pattern.velocity_n", (int)Math.Round(vel * 127)), p) : null;
        InvalidateVisual();
    }

    // One step of the paint stroke. Painting on places the note at the velocity the pointer's
    // height in the step gives (high = loud), so a click sets both; a step already lit is left
    // as it is. Painting off clears the step.
    private void PaintAt(int step, Point at)
    {
        int row = _gRow;
        if (step < 0) return;
        if (!_paintOn) { _gestureWrote |= _host.PaintStep(row, step, false, _gestureWrote); return; }
        if (_host.StepLit(row, step)) return;
        float v = VelocityAt(row, step, at);
        // Paint adds the on-grid hit even where only off-grid notes sit, and leaves those alone.
        _gestureWrote |= _host.PaintStep(row, step, true, _gestureWrote, v);
        ShowTip(at, v);
    }

    // The steps of one row a straight move from a to b passes over, in order, without repeats,
    // with the point where each was reached (its height sets a painted note's velocity).
    private IEnumerable<(int Step, Point At)> CrossedInRow(int row, Point a, Point b)
    {
        double dist = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        int n = Math.Max(1, (int)Math.Ceiling(dist / 2));
        int last = StepInRow(row, a);
        for (int i = 1; i <= n; i++)
        {
            var p = new Point(a.X + (b.X - a.X) * i / n, a.Y + (b.Y - a.Y) * i / n);
            int s = StepInRow(row, p);
            if (s < 0 || s == last) continue;
            last = s;
            yield return (s, p);
        }
    }

    // Ctrl / ⌘ + wheel over a lit step nudges its velocity; notches within 400 ms are one undo step.
    private DispatcherTimer? _wheelTimer;
    private bool _wheelWrote;

    private void EndWheelGesture()
    {
        _wheelWrote = false;
        _wheelTimer?.Stop();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        bool fine = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (!fine || _mode != Mode.None) { base.OnPointerWheelChanged(e); return; }
        var p = e.GetPosition(this);
        var (row, step) = HitTest(p);
        if (row < 0 || !_host.StepLit(row, step)) { base.OnPointerWheelChanged(e); return; }
        e.Handled = true;
        float v = Math.Clamp(_host.StepVelocity(row, step) + (e.Delta.Y > 0 ? WheelStep : -WheelStep), PatternNoteEdits.MinVelocity, 1f);
        _host.SetStepVelocity(row, step, v, _wheelWrote, addWhenEmpty: false);
        _wheelWrote = true;
        _wheelTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) =>
        {
            EndWheelGesture();
            _tip = null;
            InvalidateVisual();
        });
        _wheelTimer.Stop();
        _wheelTimer.Start();
        ShowTip(p, v);
    }
}
