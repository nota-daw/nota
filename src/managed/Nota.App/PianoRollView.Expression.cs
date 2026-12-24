// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The piano roll's expression lanes: the lane under the notes switches between velocity and a
// note's recorded MPE — Bend (semitones), Pressure and Slide (0..1). In an MPE lane each note's
// curve is drawn over its own time span; the selected notes' curves are editable:
//   drag on a note's span   draws the curve freehand (⌥ draws a straight line), replacing the
//                           stretch you drew over — on every selected note under the pointer;
//   drag a point            moves it (in time between its neighbours, and in value);
//   double-click            adds a point, or deletes the one under the pointer;
//   right-click             Clear <lane> / Clear All Expression on the selected notes;
//   click the ±N st label   (Bend) picks the lane's range, so a big bend can be drawn from
//                           scratch — the lane still widens to fit a bigger bend already there.
// A click on a note's span with nothing selected there selects it (the highest under the
// pointer; ⇧ adds). Curves are immutable in the engine's store, so an edit stores a new curve
// and repoints the note (one undo step per gesture, like the velocity lane).

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PianoRollView
{
    /// <summary>Stores an edited expression curve and returns its id (0 for none). Set by the
    /// host; without it the MPE lanes are view-only.</summary>
    public Func<ExpressionPoint[], int>? CreateExpression { get; set; }

    internal enum LaneMode { Velocity, Bend, Pressure, Slide, Controller }

    private const double ExprH = 112;   // the MPE lanes are taller: a curve needs the room
    private readonly ExpressionLane _expr;
    private readonly LaneTabs _laneTabs;
    private readonly Grid _laneRow;
    private LaneMode _laneMode;

    // The expression curve at rest is neutral viz ink; only the point under the pointer is the accent.
    private static readonly IPen CurvePen = new Pen(NotaPalette.VizInk, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen NeutralPen = new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0x70), 1, new DashStyle(new double[] { 3, 3 }, 0));
    private static readonly IPen ZeroPen = new Pen(NotaPalette.BorderStrong, 1);
    private static readonly IBrush SpanWash = NotaPalette.Wash(NotaPalette.VizInk, 0x14);
    private static readonly IBrush PointFill = NotaPalette.VizInk;
    private static readonly IBrush PointHot = NotaPalette.Accent;

    internal LaneMode Lane => _laneMode;

    // The Bend lane's picked range is remembered per clip for the session, like its scroll and
    // zoom (s_view): the roll is rebuilt for every clip it opens. A multi-clip view has no clip
    // identity and keeps its pick for as long as it is open. A clip index is not a lasting
    // identity (a moved clip goes to the end of its track), so a pick also holds the clip's
    // start and applies only while the clip at that index still starts there: a pick is then
    // lost by a moved clip rather than handed to the clip that took its index.
    private static readonly Dictionary<(int, int), (double Start, double Range)> s_bendPick = new();
    private double _bendPick = BendLaneRange.Default;

    /// <summary>Forgets every clip's picked Bend range: a load or new project reuses track ids,
    /// so another project's clip must not inherit a pick.</summary>
    internal static void ForgetBendPicks() => s_bendPick.Clear();

    private double BendPick
    {
        get => _clipKey.Item1 != int.MinValue && s_bendPick.TryGetValue(_clipKey, out var p)
               && Math.Abs(p.Start - _set.ActiveClip.StartBeat) < 1e-9 ? p.Range : _bendPick;
        set
        {
            _bendPick = value;
            if (_clipKey.Item1 != int.MinValue) s_bendPick[_clipKey] = (_set.ActiveClip.StartBeat, value);
        }
    }

    internal void SetLaneMode(LaneMode m)
    {
        if (m == _laneMode) return;
        _ctlLane.ResetGesture();
        _expr.ForgetPoints();
        _laneMode = m;
        if (m == LaneMode.Controller && _laneCtl < 0) _laneCtl = DefaultController();
        UpdateControllerPicker(_primaryControllerPicker, _laneCtl < 0 ? MidiController.Sustain : _laneCtl);
        _primaryControllerScale.IsVisible = m == LaneMode.Controller;
        _velHost.Child = m switch { LaneMode.Velocity => _vel, LaneMode.Controller => _primaryControllerBody, _ => _expr };
        FitControllerLanes();
        Invalidate();
        _laneTabs.InvalidateVisual();
    }

    private static ExpressionDimension DimOf(LaneMode m) => m switch
    {
        LaneMode.Bend => ExpressionDimension.Bend,
        LaneMode.Pressure => ExpressionDimension.Pressure,
        _ => ExpressionDimension.Slide,
    };

    private static float Neutral(ExpressionDimension d) => d == ExpressionDimension.Slide ? 0.5f : 0f;

    /// <summary>One dimension of a note's curve, (note-relative beat, value), sorted.</summary>
    private List<(float Beat, float Value)> CurveOf(MidiNote n, ExpressionDimension d)
    {
        var list = new List<(float, float)>();
        foreach (var p in ExprOf(n.ExpressionId)) if (p.Dimension == (int)d) list.Add((p.Beat, p.Value));
        return list;
    }

    /// <summary>The note with dimension <paramref name="d"/> replaced by <paramref name="curve"/>
    /// (the other dimensions kept): a new curve in the store, the note repointed at it.</summary>
    private MidiNote WithCurve(MidiNote n, ExpressionDimension d, IReadOnlyList<(float Beat, float Value)>? curve)
    {
        if (CreateExpression is null) return n;
        bool clearPitch = d == ExpressionDimension.Bend && (curve is null || curve.Count == 0);
        var pts = ExprOf(n.ExpressionId).Where(p => p.Dimension != (int)d && !(clearPitch && IsPitchData((ExpressionDimension)p.Dimension))).ToList();
        BendRouting.AddCurve(pts, d, curve);
        var arr = pts.ToArray();
        int id = arr.Length == 0 ? 0 : CreateExpression(arr);
        if (arr.Length != 0 && id <= 0) return n;
        if (id > 0) _exprCache[id] = arr;   // known already: skip the round trip
        n = n with { ExpressionId = id };
        return n;
    }

    private static bool IsPitchMetadata(ExpressionDimension dim) =>
        dim is ExpressionDimension.BendRoute or ExpressionDimension.LiltSettings;

    private static bool IsPitchData(ExpressionDimension dim) => IsPitchMetadata(dim) || dim is
        ExpressionDimension.Bend or ExpressionDimension.LiltVibrato or ExpressionDimension.LiltExpression
        or ExpressionDimension.LiltRelease or ExpressionDimension.LiltDrift;

    // Store once on release. Generated vibrato runs in seconds, ordinary drawn bends
    // retain the editor's proportional stretch behaviour.
    private MidiNote StretchDrawnPitch(MidiNote note, double oldLength)
    {
        if (oldLength == note.LengthBeats) return note;
        var points = ExprOf(note.ExpressionId);
        if (!points.Any(p => p.Dimension == (int)ExpressionDimension.Bend)) return note;
        var scaled = points.ToArray();
        double factor = note.LengthBeats / oldLength;
        for (int i = 0; i < scaled.Length; i++)
            if (IsPitchData((ExpressionDimension)scaled[i].Dimension) && !IsPitchMetadata((ExpressionDimension)scaled[i].Dimension))
                scaled[i] = scaled[i] with { Beat = (float)(scaled[i].Beat * factor) };
        return StorePitch(note, scaled);
    }

    private MidiNote StorePitch(MidiNote note, ExpressionPoint[] points)
    {
        if (CreateExpression is null) return note;
        int id = CreateExpression(points);
        if (id <= 0) return note;
        _exprCache[id] = points;
        return note with { ExpressionId = id };
    }

    // Ramer–Douglas–Peucker: a freehand stroke keeps the points that shape it.
    private static List<(float Beat, float Value)> Thin(List<(float Beat, float Value)> p, float tol)
    {
        if (p.Count <= 2) return p;
        var keep = new bool[p.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, p.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            if (b <= a + 1) continue;
            float worst = -1; int at = a;
            for (int i = a + 1; i < b; i++)
            {
                float span = p[b].Beat - p[a].Beat;
                float t = span > 0 ? (p[i].Beat - p[a].Beat) / span : 0;
                float dev = Math.Abs(p[i].Value - (p[a].Value + (p[b].Value - p[a].Value) * t));
                if (dev > worst) { worst = dev; at = i; }
            }
            if (worst > tol) { keep[at] = true; stack.Push((a, at)); stack.Push((at, b)); }
        }
        var outp = new List<(float, float)>();
        for (int i = 0; i < p.Count; i++) if (keep[i]) outp.Add(p[i]);
        return outp;
    }

    private static float ValueAt(List<(float Beat, float Value)> c, float beat, float neutral)
    {
        if (c.Count == 0) return neutral;
        if (beat <= c[0].Beat) return c[0].Value;
        if (beat >= c[^1].Beat) return c[^1].Value;
        for (int i = 1; i < c.Count; i++)
            if (beat <= c[i].Beat)
            {
                var (b0, v0) = c[i - 1]; var (b1, v1) = c[i];
                return b1 > b0 ? v0 + (v1 - v0) * (beat - b0) / (b1 - b0) : v1;
            }
        return c[^1].Value;
    }

    private bool SplitExpression(ref MidiNote left, ref MidiNote right, float cut)
    {
        if (left.ExpressionId == 0) return true;
        if (CreateExpression is null) return false;
        var before = new List<ExpressionPoint>();
        var after = new List<ExpressionPoint>();
        foreach (var dim in ExprOf(left.ExpressionId).Select(point => (ExpressionDimension)point.Dimension).Distinct())
        {
            if (IsPitchMetadata(dim))
            {
                foreach (var point in ExprOf(left.ExpressionId))
                {
                    if (point.Dimension != (int)dim) continue;
                    before.Add(point);
                    after.Add(point);
                }
                continue;
            }
            var curve = CurveOf(left, dim);
            float atCut = ValueAt(curve, cut, Neutral(dim));
            foreach (var (beat, value) in curve)
            {
                if (beat < cut) before.Add(new ExpressionPoint((int)dim, beat, value));
                if (beat > cut) after.Add(new ExpressionPoint((int)dim, beat - cut, value));
            }
            before.Add(new ExpressionPoint((int)dim, cut, atCut));
            after.Add(new ExpressionPoint((int)dim, 0, atCut));
        }
        int leftId = CreateExpression(before.ToArray());
        int rightId = CreateExpression(after.ToArray());
        if (leftId <= 0 || rightId <= 0) return false;
        left = left with { ExpressionId = leftId };
        right = right with { ExpressionId = rightId };
        return true;
    }

    // ---- the gutter: velocity, expression and controller modes ------------------------------

    private sealed class LaneTabs : Control
    {
        private static readonly (LaneMode Mode, string Label)[] Tabs =
            { (LaneMode.Velocity, Loc.T("piano_roll.expression.vel")), (LaneMode.Bend, Loc.T("piano_roll.expression.bend")), (LaneMode.Pressure, Loc.T("piano_roll.expression.pres")), (LaneMode.Slide, Loc.T("piano_roll.expression.slide")), (LaneMode.Controller, "CC") };
        private const double Top = 2, RowStep = 14, ChipH = 13;   // five rows end at 71, inside the 72 px velocity lane
        private readonly PianoRollView _o;
        private int _hover = -1;
        public LaneTabs(PianoRollView o) { _o = o; Cursor = new Cursor(StandardCursorType.Hand); }

        public override void Render(DrawingContext ctx)
        {
            ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            for (int i = 0; i < Tabs.Length; i++)
            {
                // Style guide: the lane shown sits on the well in ink 1, the others ink 3 (ink 1 on hover).
                bool on = Tabs[i].Mode == _o._laneMode;
                var ink = on || i == _hover ? NotaPalette.TextPrimary : NotaPalette.TextTertiary;
                // The gutter is narrow (the controller scale takes its right edge in CC mode) and the
                // rows are 14 apart: a label steps down until it fits, so Text size Larger and Largest
                // never run it into the scale or the next row.
                double pad = Bounds.Width < 40 ? 2 : 6, size = NotaType.Caption;
                NotaFormattedText ft;
                do
                {
                    ft = new NotaFormattedText(Tabs[i].Label, NotaNum.Culture, FlowDirection.LeftToRight,
                        on ? NotaFonts.SansMedium : NotaFonts.Sans, size, ink);
                    size -= 0.5;
                } while ((ft.Width > Bounds.Width - 2 * pad - 2 || ft.Height > ChipH + 1) && size >= 6);
                double y = Top + i * RowStep;
                if (on) ctx.DrawRectangle(NotaPalette.Well, null, new Rect(pad, y, Math.Max(0, Bounds.Width - 2 * pad), ChipH), NotaRadius.CellValue, NotaRadius.CellValue);
                ctx.DrawText(ft, new Point((Bounds.Width - ft.Width) / 2, y + (ChipH - ft.Height) / 2));
            }
        }

        private int RowAt(Point p)
        {
            int i = (int)Math.Floor((p.Y - Top + 1) / RowStep);
            return i >= 0 && i < Tabs.Length ? i : -1;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            int i = RowAt(e.GetPosition(this));
            if (i < 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _o.SetLaneMode(Tabs[i].Mode);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            int i = RowAt(e.GetPosition(this));
            if (i != _hover)
            {
                _hover = i;
                ToolTip.SetTip(this, i >= 0 && Tabs[i].Mode == LaneMode.Bend ? Loc.T("piano_roll.expression.inline_tip") : null);
                InvalidateVisual();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            ToolTip.SetTip(this, null);
            if (_hover != -1) { _hover = -1; InvalidateVisual(); }
        }
    }

    // ---- an MPE lane -----------------------------------------------------------------------

    private sealed partial class ExpressionLane : Control
    {
        private readonly PianoRollView _o;
        public ExpressionLane(PianoRollView o) { _o = o; this.WatchCursor((p, mods) => Hover.Update(this, p, mods)); }

        private enum Drag { None, Point, Draw, Box, Move, Erase, Shape }
        private Drag _drag;
        // The notes a gesture edits, and the curve each started with (of this lane's dim).
        private readonly Dictionary<int, List<(float Beat, float Value)>> _orig = new();
        private readonly Dictionary<int, List<(float Beat, float Value)>> _work = new();
        private readonly ExpressionStroke _stroke = new();   // absolute clip beats
        private bool _straight;
        private int _ptNote = -1, _ptIdx = -1;
        private (int Note, int Idx) _hoverPt = (-1, -1);
        private double _range = BendLaneRange.Default;    // bend lane: ± semitones shown
        private double _largestBend;                       // |bend| the notes reach, for the menu
        private Rect _rangeRect;                           // the ±N st label, a button
        private bool _rangeHot;

        private ExpressionDimension Dim => DimOf(_o._laneMode);
        private const double Pad = 6;

        /// <summary>The curve a gesture is reshaping right now (for the note grid's live view).</summary>
        internal List<(float Beat, float Value)>? EditingCurve(int i, ExpressionDimension d)
            => _drag != Drag.None && d == Dim && _work.TryGetValue(i, out var w) ? w
                : d == ExpressionDimension.Bend ? _o.PreviewBend(i) : null;
        internal bool Editing(int i) => _drag != Drag.None && _work.ContainsKey(i);

        private List<(float Beat, float Value)> Curve(int i)
            => EditingCurve(i, Dim) ?? _o.CurveOf(_o._notes[i], Dim);

        // ---- value ↔ y ----
        private double ValueToY(float v)
        {
            double h = Bounds.Height;
            if (Dim == ExpressionDimension.Bend) return h / 2 - v / _range * (h / 2 - Pad);
            return h - Pad - Math.Clamp(v, 0, 1) * (h - 2 * Pad);
        }

        private float YToValue(double y)
        {
            double h = Bounds.Height;
            if (Dim == ExpressionDimension.Bend)
            {
                double v = (h / 2 - y) / (h / 2 - Pad) * _range;
                return (float)Math.Clamp(v, -_range, _range);
            }
            return (float)Math.Clamp((h - Pad - y) / (h - 2 * Pad), 0, 1);
        }

        // The bend scale follows what is there — ±2, 12, 24, 48 or 96 semitones — but never
        // shows less than the range picked from the label.
        private void UpdateRange()
        {
            if (Dim != ExpressionDimension.Bend || _drag != Drag.None) return;
            double m = 0;
            for (int i = 0; i < _o._notes.Count; i++)
                foreach (var (_, v) in Curve(i)) m = Math.Max(m, Math.Abs(v));
            _largestBend = m;
            _range = BendLaneRange.Shown(_o.BendPick, m);
        }

        // The range menu under the label: every step, the shown one checked; a step too narrow
        // for a bend already on the notes is disabled rather than clipping it.
        private void ShowRangeMenu()
        {
            var f = new MenuFlyout();
            foreach (double r in BendLaneRange.Steps)
            {
                var it = MenuKit.Item(RangeLabel(r), enabled: BendLaneRange.Fits(r, _largestBend));
                it.ToggleType = MenuItemToggleType.Radio;
                it.IsChecked = r == _range;
                it.Click += (_, _) => { _o.BendPick = r; InvalidateVisual(); };
                f.Items.Add(it);
            }
            f.ShowAt(this, showAtPointer: true);
        }

        private static string RangeLabel(double r) => "±" + NotaNum.Unit(r, "0.#", "st");

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            if (_drag == Drag.None) DropStalePoints();   // a curve changed elsewhere: let its picks go
            _o.EnsurePpb(w);
            UpdateRange();
            ctx.FillRectangle(VelBg, new Rect(0, 0, w, h));
            double ppb = _o.PixelsPerBeat;
            _o.DrawGridLines(ctx, w, h);
            // Rest line: no bend / centred slide.
            if (Dim != ExpressionDimension.Pressure)
            {
                double y0 = Math.Round(ValueToY(Neutral(Dim))) + 0.5;
                ctx.DrawLine(ZeroPen, new Point(0, y0), new Point(w, y0));
            }

            var notes = _o._notes;
            // Unselected first, so the curves you edit sit on top.
            foreach (bool selPass in new[] { false, true })
                for (int i = 0; i < notes.Count; i++)
                {
                    bool sel = _o._selection.Contains(i);
                    if (sel != selPass || _o.IsGhost(i) || !CanEditNote(i)) continue;
                    var n = notes[i];
                    double x0 = _o.BeatToX(n.StartBeat), x1 = _o.BeatToX(n.StartBeat + n.LengthBeats);
                    if (x1 < 0 || x0 > w) continue;
                    if (sel) ctx.FillRectangle(SpanWash, new Rect(x0, 0, Math.Max(1, x1 - x0), h));
                    var c = Curve(i);
                    if (c.Count == 0)
                    {
                        if (sel)
                        {
                            double yn = ValueToY(Neutral(Dim));
                            ctx.DrawLine(NeutralPen, new Point(x0, yn), new Point(x1, yn));
                        }
                        continue;
                    }
                    var line = new StreamGeometry();
                    using (var g = line.Open())
                    {
                        g.BeginFigure(new Point(x0, ValueToY(c[0].Value)), false);
                        foreach (var (b, v) in c)
                            g.LineTo(new Point(Math.Clamp(x0 + b * ppb, x0, x1), ValueToY(v)));
                        g.LineTo(new Point(x1, ValueToY(c[^1].Value)));
                        g.EndFigure(false);
                    }
                    IPen pen = sel ? CurvePen : TrackPen(i);
                    using (ctx.PushClip(new Rect(x0, 0, Math.Max(1, x1 - x0), h))) ctx.DrawGeometry(null, pen, line);
                    if (!sel) continue;
                    for (int k = 0; k < c.Count; k++)
                    {
                        double px = x0 + c[k].Beat * ppb;
                        if (px > x1 + 0.5) continue;
                        bool hot = _hoverPt == (i, k) || (_drag == Drag.Point && _ptNote == i && _ptIdx == k) || _selPts.Contains((i, k));
                        double r = hot ? 3.5 : 2.5;
                        ctx.FillRectangle(hot ? PointHot : PointFill, new Rect(px - r, ValueToY(c[k].Value) - r, r * 2, r * 2), (float)NotaSkin.MapRadius(1));
                    }
                }

            if (Dim == ExpressionDimension.Bend)
            {
                // The range label doubles as a button; the caret says it opens a menu.
                var ink = _rangeHot ? KeyLabelHot : LabelText;
                var ft = new NotaFormattedText(RangeLabel(_range), NotaNum.Culture, FlowDirection.LeftToRight, NumFace, 9, ink);
                ctx.DrawText(ft, new Point(4, 3));
                Glyph.Draw(ctx, GlyphKind.CaretDown, new Rect(4 + ft.Width + 2, 3 + (ft.Height - 6) / 2, 6, 6), ink);
                _rangeRect = new Rect(0, 0, 4 + ft.Width + 2 + 6 + 4, 3 + ft.Height + 2);
            }
            else _rangeRect = default;
            DrawBox(ctx);
            _o.DrawOutsideClip(ctx, w, h);
        }

        private IPen TrackPen(int i)
        {
            var c = _o.ColorOf(i);
            return new Pen(new SolidColorBrush(Color.FromArgb(0x99, c.R, c.G, c.B)), 1.25);
        }

        // ---- hit testing ----
        private bool Spans(int i, double beat)
        {
            var n = _o._notes[i];
            return beat >= n.StartBeat - 1e-9 && beat <= n.StartBeat + n.LengthBeats + 1e-9;
        }

        private (int Note, int Idx) PointAt(Point p)
        {
            double best = 7; var hit = (-1, -1);
            foreach (int i in _o._selection)
            {
                if (!CanEditNote(i)) continue;
                var n = _o._notes[i];
                var c = Curve(i);
                for (int k = 0; k < c.Count; k++)
                {
                    double d = Math.Max(Math.Abs(_o.BeatToX(n.StartBeat + c[k].Beat) - p.X), Math.Abs(ValueToY(c[k].Value) - p.Y));
                    if (d < best) { best = d; hit = (i, k); }
                }
            }
            return hit;
        }

        // The selected notes under a beat; with none, the highest note there becomes the
        // selection (⇧ adds it). Empty when nothing sounds there.
        private bool CanEditNote(int i) =>
            i >= 0 && i < _o._notes.Count && !_o.IsLocked(i) && !_o.IsHiddenGhost(i);

        private List<int> TargetsAt(double beat, bool shift)
        {
            var sel = _o._selection.Where(i => CanEditNote(i) && Spans(i, beat)).ToList();
            if (sel.Count > 0) return sel;
            _o.SettlePlacement();   // the selection changes below, and this lane never takes focus
            int pick = -1;
            for (int i = 0; i < _o._notes.Count; i++)
                if (CanEditNote(i) && Spans(i, beat) && (pick < 0 || _o._notes[i].Pitch > _o._notes[pick].Pitch)) pick = i;
            if (pick < 0) return sel;
            if (!shift) _o._selection.Clear();
            _o._selection.Add(pick);
            _o.Invalidate(); _o.Changed?.Invoke();
            return new List<int> { pick };
        }

        private float Rel(int i, double absBeat)
        {
            var n = _o._notes[i];
            return (float)Math.Clamp(absBeat - n.StartBeat, 0, n.LengthBeats);
        }

        // ---- gestures ----
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            DropStalePoints();
            var pt = e.GetCurrentPoint(this);
            var p = e.GetPosition(this);
            double beat = _o.XToBeat(p.X);
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

            // The range label: a point sitting under it stays grabbable.
            if (pt.Properties.IsLeftButtonPressed && _rangeRect.Contains(p) && PointAt(p).Note < 0)
            {
                ShowRangeMenu();
                e.Handled = true;
                return;
            }
            if (pt.Properties.IsRightButtonPressed)
            {
                if (TargetsAt(beat, shift).Count == 0 && _o._selection.Count == 0) return;
                ShowClearMenu();
                e.Handled = true;
                return;
            }
            if (!pt.Properties.IsLeftButtonPressed || _o.CreateExpression is null) return;

            var hit = PointAt(p);
            var tool = ActiveTool;
            ClipToolKeys.GestureStarted();
            if (e.ClickCount == 2 && tool != EditTool.Erase)
            {
                if (hit.Note >= 0) { EditOne(hit.Note, c => c.RemoveAt(hit.Idx)); }
                else
                {
                    var targets = TargetsAt(beat, shift);
                    if (targets.Count == 0) return;
                    int i = targets[0];
                    float v = YToValue(p.Y), rb = Rel(i, beat);
                    EditOne(i, c =>
                    {
                        int at = c.FindIndex(q => q.Beat > rb);
                        c.Insert(at < 0 ? c.Count : at, (rb, v));
                    });
                }
                e.Handled = true;
                return;
            }
            if (ToolPress(e, p, beat, shift, tool, ref hit)) return;

            _orig.Clear(); _work.Clear(); _stroke.Clear();
            if (hit.Note >= 0)
            {
                _drag = Drag.Point;
                _ptNote = hit.Note; _ptIdx = hit.Idx;
                _orig[hit.Note] = Curve(hit.Note);
                _work[hit.Note] = new List<(float, float)>(_orig[hit.Note]);
            }
            else
            {
                var targets = TargetsAt(beat, shift);
                if (targets.Count == 0) return;
                _drag = Drag.Draw;
                _straight = (e.KeyModifiers & KeyModifiers.Alt) != 0;
                foreach (int i in targets) { _orig[i] = Curve(i); _work[i] = new List<(float, float)>(_orig[i]); }
                _stroke.Add((beat, YToValue(p.Y)));
                ApplyStroke();
            }
            e.Pointer.Capture(this);
            InvalidateVisual(); _o._gridControl.InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this);
            if (ToolMove(p)) return;
            if (_drag == Drag.None) TrackHover(p);
            if (_drag == Drag.Point)
            {
                var n = _o._notes[_ptNote];
                var c = _work[_ptNote];
                float lo = _ptIdx > 0 ? c[_ptIdx - 1].Beat : 0f;
                float hi = _ptIdx < c.Count - 1 ? c[_ptIdx + 1].Beat : (float)n.LengthBeats;
                c[_ptIdx] = ((float)Math.Clamp(_o.XToBeat(p.X) - n.StartBeat, lo, hi), YToValue(p.Y));
                Refresh();
                return;
            }
            if (_drag == Drag.Draw)
            {
                var s = (_o.XToBeat(p.X), YToValue(p.Y));
                if (_straight) _stroke.Straighten(s);
                else if (Math.Abs(_o.BeatToX(_stroke.Current.Beat) - p.X) >= 1) _stroke.Add(s);
                ApplyStroke();
                Refresh();
                return;
            }
            Hover.Update(this, p, e.KeyModifiers);
        }

        private static class Hover
        {
            internal static void Update(ExpressionLane lane, Point p, KeyModifiers mods)
            {
                if (lane._drag != Drag.None) return;
                var hv = lane.PointAt(p);
                bool rangeHot = hv.Note < 0 && lane._rangeRect.Contains(p);
                var tool = ActiveTool;
                bool drawing = tool is EditTool.Draw or EditTool.Line or EditTool.Paint;
                lane.Cursor = rangeHot ? HandCursorShared : lane._o.CreateExpression == null ? null
                    : drawing && lane.TargetsAt(lane._o.XToBeat(p.X), mods.HasFlag(KeyModifiers.Shift)).Count == 0
                        ? null : lane.LaneCursor(tool, hv.Note >= 0);
                if (hv == lane._hoverPt && rangeHot == lane._rangeHot) return;
                lane._hoverPt = hv;
                lane._rangeHot = rangeHot;
                lane.InvalidateVisual();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            _o.SetExpressionHover(null);
            if (_hoverPt.Note < 0 && !_rangeHot) return;
            _hoverPt = (-1, -1); _rangeHot = false; Cursor = null;
            InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_drag == Drag.None) return;
            if (ToolRelease()) { e.Pointer.Capture(null); return; }
            bool draw = _drag == Drag.Draw;
            _drag = Drag.None;
            e.Pointer.Capture(null);
            // Thin to what the eye can tell apart: a pixel and a half of the lane's scale.
            float tol = (float)Math.Abs(YToValue(Bounds.Height / 2) - YToValue(Bounds.Height / 2 + 1.5));
            foreach (var (i, c) in _work)
                if (CanEditNote(i)) _o._notes[i] = _o.WithCurve(_o._notes[i], Dim, c.Count == 0 ? null : draw && !_straight ? Thin(c, tol) : c);
            _orig.Clear(); _work.Clear(); _stroke.Clear(); _ptNote = _ptIdx = -1;
            _o.Invalidate();
            _o.CommitNotes(); _o.Changed?.Invoke();
        }

        private void Refresh() { InvalidateVisual(); _o._gridControl.InvalidateVisual(); }

        // The note grid supplies pitch-space coordinates, the lane supplies its existing
        // stroke and preview. Only the pressed note participates, even in a selected chord.
        internal void BeginInline(int index, bool straight)
        {
            ForgetPoints();
            _orig.Clear(); _work.Clear(); _stroke.Clear();
            _orig[index] = _o.CurveOf(_o._notes[index], ExpressionDimension.Bend);
            _straight = straight;
            _drag = Drag.Draw;
        }

        internal void DrawInline(double beat, float value)
        {
            var sample = (beat, value);
            if (_straight) _stroke.Straighten(sample);
            else _stroke.Add(sample);
            ApplyStroke();
            Refresh();
        }

        internal void EndInline(int index, bool commit)
        {
            _drag = Drag.None;
            var curve = _work.GetValueOrDefault(index);
            _orig.Clear(); _work.Clear(); _stroke.Clear();
            Refresh();
            if (!commit || curve is null || !CanEditNote(index)) return;
            var original = _o._notes[index];
            var updated = _o.WithCurve(original, ExpressionDimension.Bend, curve);
            if (original.ExpressionId == updated.ExpressionId) return;
            _o._notes[index] = updated;
            _o.CommitNotes();
            _o.Changed?.Invoke();
        }

        // The stroke replaces each target's curve over the stretch it covers; outside it the
        // curve keeps its old values (pinned at the stroke's edges, so nothing else moves); with nothing
        // of the old curve after it, the drawn value holds to the note's end.
        private void ApplyStroke()
        {
            if (_stroke.IsEmpty) return;
            var samples = _stroke.Samples();
            samples.Sort((a, b) => a.Beat.CompareTo(b.Beat));
            float neutral = Neutral(Dim);
            foreach (var (i, orig) in _orig)
            {
                var n = _o._notes[i];
                float a = Rel(i, samples[0].Beat), b = Rel(i, samples[^1].Beat);
                const float eps = 1e-3f;
                var outp = new List<(float Beat, float Value)>();
                foreach (var q in orig) if (q.Beat < a - eps) outp.Add(q);
                if (a > eps) outp.Add((a - eps, ValueAt(orig, a - eps, neutral)));
                float last = float.NegativeInfinity;
                foreach (var (sb, sv) in samples)
                {
                    float r = Rel(i, sb);
                    if (r <= last) { outp[^1] = (outp[^1].Beat, sv); continue; }
                    outp.Add((r, sv)); last = r;
                }
                // Past the stroke: the old curve resumes if there is one; otherwise the drawn
                // value holds to the note's end (a bend drawn up stays up).
                if (b < n.LengthBeats - eps && orig.Any(q => q.Beat > b + eps))
                {
                    outp.Add((b + eps, ValueAt(orig, b + eps, neutral)));
                    foreach (var q in orig) if (q.Beat > b + eps) outp.Add(q);
                }
                _work[i] = outp;
            }
        }

        // A one-shot edit of one note's curve (double-click add / delete): one undo step.
        private void EditOne(int i, Action<List<(float Beat, float Value)>> change)
        {
            var c = Curve(i);
            change(c);
            _o._notes[i] = _o.WithCurve(_o._notes[i], Dim, c);
            _o.Invalidate();
            _o.CommitNotes(); _o.Changed?.Invoke();
        }

        private void ShowClearMenu()
        {
            string lane = Dim switch { ExpressionDimension.Bend => Loc.T("piano_roll.expression.bend"), ExpressionDimension.Pressure => Loc.T("piano_roll.expression.pressure"), _ => Loc.T("piano_roll.expression.slide") };
            var items = new[] { Loc.F("piano_roll.clear", lane), Loc.T("piano_roll.expression.clear_all_expression") };
            ClipEditorKit.ShowMenu(this, items, -1, k =>
            {
                bool changed = false;
                foreach (int i in _o._selection.ToList())
                {
                    if (!CanEditNote(i) || _o._notes[i].ExpressionId == 0) continue;
                    var n = _o._notes[i];
                    if (k == 0) n = _o.WithCurve(n, Dim, null);
                    else n = n with { ExpressionId = 0 };
                    _o._notes[i] = n;
                    changed = true;
                }
                if (!changed) return;
                _o.Invalidate();
                _o.CommitNotes(); _o.Changed?.Invoke();
            });
        }
    }
}
