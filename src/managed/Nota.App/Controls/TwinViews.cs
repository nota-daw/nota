// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — Nota Twin's own views (specs/055).
//
// TwinExpressionPad: the three-axis expression pad (FR-031), a mouse player's stand-in for a
// pressure-sensitive surface. Drag moves X (left → right) and Y (bottom → top); holding the
// button down raises Z — the "press" — over half a second, and letting go lets it fall back over
// a quarter. The axes are ordinary params (pad X / Y / Z), so they automate and learn like any
// knob; the card names what each one drives. It is a graph window (NotaGraph): well, hairline,
// crosshair in the grid colour; the point is neutral ink at rest and the accent while held, with
// a ring that grows with Z. Left button only; double-click centres X / Y.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Nota.Presentation.Devices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Engine;

namespace Nota.App;

internal sealed class TwinExpressionPad : Control
{
    private const double RiseSec = 0.5, FallSec = 0.25;
    private double _x = 0.5, _y = 0.5, _z, _restZ;
    private readonly ValueGrab _grab;
    private readonly DispatcherTimer _tick;
    private DateTime _last;

    /// <summary>X and Y moved by hand (0..1, Y up).</summary>
    public Action<double, double>? XyChanged;
    /// <summary>Z moved by the hold (0..1).</summary>
    public Action<double>? ZChanged;
    public Action? GestureBegin;
    public Action? GestureEnd;
    /// <summary>Double-click: X and Y back to the centre.</summary>
    public Action? Reset;

    public TwinExpressionPad()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        DoubleTapped += (_, e) => { Reset?.Invoke(); e.Handled = true; };
        _grab = new ValueGrab(this, InvalidateVisual);
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Input, (_, _) => Step());
    }

    public bool Dragging => _grab.Held || _tick.IsEnabled;

    /// <summary>Follow the params (automation, another view) without firing anything.</summary>
    public void SetValues(double x, double y, double z)
    {
        var (px, py, pz) = (Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1), Math.Clamp(z, 0, 1));
        if (Dragging || (px, py, pz) == (_x, _y, _z)) return;
        (_x, _y, _z) = (px, py, pz);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.ClickCount > 1) return;                      // DoubleTapped resets
        var (x, y) = (_x, _y);
        if (!_grab.Take(e, () => PutBack(x, y))) return;   // right-click bubbles
        if (!_tick.IsEnabled) { _restZ = _z; GestureBegin?.Invoke(); }
        Apply(e.GetPosition(this));
        _last = DateTime.UtcNow;
        _tick.Start();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_grab.Held) Apply(e.GetPosition(this));
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    // Z does not fall back by itself then: it is where the gesture found it at once.
    private void PutBack(double x, double y)
    {
        _tick.Stop();
        Tell(x, y);
        _z = _restZ;
        ZChanged?.Invoke(_z);
        GestureEnd?.Invoke();
    }

    // Z rises while held and falls once let go; the gesture ends when it has settled at 0.
    private void Step()
    {
        var now = DateTime.UtcNow;
        double dt = (now - _last).TotalSeconds;
        _last = now;
        double z = _grab.Held ? Math.Min(1, _z + dt / RiseSec) : Math.Max(0, _z - dt / FallSec);
        if (z != _z) { _z = z; ZChanged?.Invoke(z); InvalidateVisual(); }
        if (!_grab.Held && _z <= 0)
        {
            _tick.Stop();
            GestureEnd?.Invoke();
        }
    }

    private void Apply(Point p)
    {
        double w = Math.Max(1, Bounds.Width), h = Math.Max(1, Bounds.Height);
        Tell(Math.Clamp(p.X / w, 0, 1), 1 - Math.Clamp(p.Y / h, 0, 1));
    }
    private void Tell(double x, double y)
    {
        (_x, _y) = (x, y);
        InvalidateVisual();
        XyChanged?.Invoke(x, y);
    }

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 8 || r.Height < 8) return;
        NotaGraph.Window(ctx, r);
        ctx.DrawLine(NotaGraph.GridPen, new Point(Math.Round(r.Width / 2) + 0.5, 1), new Point(Math.Round(r.Width / 2) + 0.5, r.Height - 1));
        ctx.DrawLine(NotaGraph.GridPen, new Point(1, Math.Round(r.Height / 2) + 0.5), new Point(r.Width - 1, Math.Round(r.Height / 2) + 0.5));
        Label(ctx, "X", r.Width - 6, r.Height / 2 + 2, true);
        Label(ctx, "Y", r.Width / 2 + 4, 3, false);

        var p = new Point(_x * r.Width, (1 - _y) * r.Height);
        bool live = _grab.Held || _z > 0;
        if (_z > 0.001)
            ctx.DrawEllipse(null, new Pen(NotaPalette.Accent, 1.5), p, 7 + 12 * _z, 7 + 12 * _z);
        ctx.DrawEllipse(live ? NotaPalette.Accent : NotaPalette.VizInk, new Pen(NotaPalette.BgSunken, 2), p, 6, 6);
    }

    private void Label(DrawingContext ctx, string text, double x, double y, bool rightAlign)
    {
        var ft = new NotaFormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NotaFonts.SansMedium, NotaType.KnobLabel, NotaPalette.TextTertiary, NotaTextSize.InCard);
        ctx.DrawText(ft, new Point(rightAlign ? x - ft.Width : x, y));
    }
}

// A graph on Twin params: reads and writes them by id (the card binds them to the side being
// edited) and frames each drag as an automation-write gesture.
internal abstract class TwinParamGraph : Control
{
    public Func<string, float> Get = _ => 0f;
    public Action<string, float>? Set;
    public Action<string>? Begin, End;
    protected string Prefix = "";
    private readonly DrawnFrom<string> _drawn;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();

    protected TwinParamGraph()
    {
        ClipToBounds = true;
        _drawn = new DrawnFrom<string>(id => Get(id));
        _grab = new ValueGrab(this, () => { _hold.Close(); InvalidateVisual(); });
    }

    public void Bind(string prefix) { Prefix = prefix; InvalidateVisual(); }
    public void Refresh() { if (Moved() || _drawn.Changed()) InvalidateVisual(); }
    /// <summary>What it shows besides its params has changed since it was drawn.</summary>
    protected virtual bool Moved() => false;

    public sealed override void Render(DrawingContext ctx) => _drawn.Draw(() => Paint(ctx));
    protected abstract void Paint(DrawingContext ctx);

    public bool Dragging => _grab.Held;
    protected float P(string id) => _drawn.Get(Prefix + id);
    protected void Write(string id, double v) { Set?.Invoke(Prefix + id, (float)Math.Clamp(v, 0, 1)); InvalidateVisual(); }

    // Which params a press at `p` grabs (none = not interactive there).
    protected virtual string[] Grab(Point p) => Array.Empty<string>();
    protected virtual void Drag(Point p) { }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this);
        if (Set is not { } set || Grab(p) is not { Length: > 0 } ids || !_grab.Take(e, _hold.PutBack)) return;
        foreach (var part in ids)
        {
            string id = Prefix + part;
            float found = Get(id);
            _hold.Add(() => Begin?.Invoke(id), () => set(id, found), () => End?.Invoke(id));
        }
        Drag(p);
    }
    protected override void OnPointerMoved(PointerEventArgs e) { if (_grab.Held) Drag(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();
    protected static StreamGeometry Path(Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], false);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(false);
        return g;
    }
}

// One cycle of an oscillator as the voice makes it: triangle → saw → square by Wave, the pulse
// width, Metal folding the triangle share. Drag sideways to move Wave.
internal sealed class TwinWaveView : TwinParamGraph
{
    private readonly string _o;
    public TwinWaveView(int osc) { _o = $"o{osc}"; Cursor = new Cursor(StandardCursorType.SizeWestEast); }
    protected override string[] Grab(Point p) => new[] { _o + "wave" };
    protected override void Drag(Point p) => Write(_o + "wave", p.X / Math.Max(1, Bounds.Width));

    public static double Sample(double ph, double w, double pw, double metal)
    {
        double gt = Math.Max(0, 1 - 2 * w), gs = 1 - Math.Abs(2 * w - 1), gp = 0.6 * Math.Max(0, 2 * w - 1);
        double duty = 0.05 + 0.9 * pw;
        double tri = ph < 0.5 ? 4 * ph - 1 : 3 - 4 * ph, saw = 2 * ph - 1, pul = (ph < duty ? 1 : -1) - (2 * duty - 1);
        double y = gt * tri + gs * saw + gp * pul;
        double m = metal * gt;
        if (m > 0) y += m * (Math.Sin(Math.PI / 2 * (1 + 3 * m) * y) - y);
        return y;
    }

    protected override void Paint(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 8) return;
        NotaGraph.Window(ctx, r);
        double w = P(_o + "wave"), pw = P(_o + "pw"), mt = P(_o + "metal");
        int n = (int)r.Width;
        var pts = new Point[n];
        for (int i = 0; i < n; i++)
        {
            double y = Sample(i / (double)(n - 1), w, pw, mt);
            pts[i] = new Point(i, r.Height / 2 - y * (r.Height / 2 - 3) / 1.2);
        }
        ctx.DrawGeometry(null, Dragging ? NotaGraph.SecondaryPen(NotaPalette.Accent, 1.4) : NotaGraph.SecondaryPen(NotaPalette.VizInk, 1.2), Path(pts));
    }
}

// The two filters' combined response, as the route and Osc 1's balance put them together: the
// multimode (teal) and the ladder (rose) faint, their sum in viz ink. Drag sets the ladder's
// cutoff (x) and resonance (y).
internal sealed class TwinFilterView : FilterGraphBase
{
    // The side-bound param access of TwinParamGraph (this graph sits on the shared filter
    // graph base instead, #531): the card binds it to the side being edited.
    public Func<string, float> Get = _ => 0f;
    public Action<string, float>? Set;
    public Action<string>? Begin, End;
    private string _prefix = "";
    private readonly DrawnFrom<string> _drawn;
    private readonly ValueGrab _grab;

    public TwinFilterView()
    {
        Cursor = new Cursor(StandardCursorType.Hand); ClipToBounds = true;
        _drawn = new DrawnFrom<string>(id => Get(id));
        _grab = new ValueGrab(this, () => { Dragging = false; End?.Invoke(_prefix + "ldcut"); End?.Invoke(_prefix + "ldres"); InvalidateVisual(); });
    }
    public void Bind(string prefix) { _prefix = prefix; InvalidateVisual(); }
    public void Refresh() { if (_drawn.Changed()) InvalidateVisual(); }
    private float P(string id) => _drawn.Get(_prefix + id);
    private void Write(string id, double v) { Set?.Invoke(_prefix + id, (float)Math.Clamp(v, 0, 1)); InvalidateVisual(); }

    // The shared filter graph over 20 Hz … 20 kHz: the sum of both filters as the curve, the
    // multimode and the ladder as thin lines; the axis lights the ladder's cutoff (the handle).
    protected override (double Lo, double Hi) Span => (20.0, 20000.0);
    protected override (double Top, double Bottom) DbSpan => (18.0, -36.0);
    protected override double CutoffHz => new LogAxis(20, 20000).Hz(P("ldcut"));
    private static double Xn(double hz) => new LogAxis(20, 20000).At(hz);
    private static double Db(double m) => 20 * Math.Log10(Math.Max(m, 1e-6));
    protected override double ResponseDb(double hz) => Db(At(Xn(hz)).Sum);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        float cut = P("ldcut"), reso = P("ldres");
        if (Set is null || !_grab.Take(e, () => { Write("ldcut", cut); Write("ldres", reso); })) return;
        Dragging = true;
        Begin?.Invoke(_prefix + "ldcut"); Begin?.Invoke(_prefix + "ldres");
        Drag(e.GetPosition(this));
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); if (_grab.Held) Drag(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();
    private void Drag(Point p)
    {
        var r = PlotRect;
        Write("ldcut", (p.X - r.X) / Math.Max(1, r.Width));
        Write("ldres", 1 - (p.Y - r.Y) / Math.Max(1, r.Height));
    }

    // Magnitudes at a frequency (normalized 0..1 on the 20 Hz … 20 kHz axis).
    private (double Mm, double Ld, double Sum) At(double x)
    {
        double f = 20 * Math.Pow(1000, x);
        double fm = 20 * Math.Pow(1000, P("mmcut")), fl = 20 * Math.Pow(1000, P("ldcut"));
        // Multimode: the 2-pole state-variable core, its mode a blend of LP / BP / HP / notch.
        var s = new System.Numerics.Complex(0, f / fm);
        double k = 2 - 2.04 * P("mmres");
        var den = s * s + k * s + 1;
        System.Numerics.Complex lp = 1 / den, bp = s / den, hp = s * s / den;
        double m = Math.Clamp(P("mmmode"), 0, 1) * 3;
        System.Numerics.Complex hm = m < 1 ? lp * (1 - m) + bp * (1.6 * m)
            : m < 2 ? bp * (1.6 * (2 - m)) + hp * (m - 1) : hp + lp * (m - 2);
        // Ladder: four one-poles in a resonant loop; the 12 dB tap after the second.
        var g = 1 / (1 + new System.Numerics.Complex(0, f / fl));
        double kl = 4 * Math.Clamp(P("ldres"), 0, 1);
        var g4 = g * g * g * g;
        var hl = (P("ldslope") >= 0.5f ? g4 : g * g) / (1 + kl * g4);
        double b = P("o1bal"), rt = P("route");
        var sum = hl * (b + (1 - rt) * (1 - b) * hm) + rt * (1 - b) * hm;
        return (hm.Magnitude, hl.Magnitude, sum.Magnitude);
    }

    public override void Render(DrawingContext ctx) => _drawn.Draw(() => Paint(ctx));

    private void Paint(DrawingContext ctx)
    {
        if (Bounds.Width < 16) return;
        DrawBack(ctx);
        DrawCurve(ctx, hz => Db(At(Xn(hz)).Mm), NotaPalette.TextTertiary, fill: false, width: 1.0);
        DrawCurve(ctx, hz => Db(At(Xn(hz)).Ld), NotaPalette.TextSecondary, fill: false, width: 1.0);
        DrawCurve(ctx, ResponseDb);
        var at = new Point(XOf(CutoffHz), YOf(Db(At(Xn(CutoffHz)).Ld)));
        DrawFront(ctx, at.Y);
        DrawHandle(ctx, at);
    }
}

// One cycle of an LFO's shape, with where it is now (the instrument's live phase).
internal sealed class TwinLfoView : TwinParamGraph
{
    private readonly LivePreview _lfo;

    public TwinLfoView(Func<float[], InstrumentLfoPreview> readLfo) => _lfo = new LivePreview(readLfo, 240);
    protected override bool Moved() => _lfo.Moved(this);

    protected override void Paint(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is null || r.Width < 16) return;
        NotaGraph.Window(ctx, r);
        double mid = r.Height / 2;
        ctx.DrawLine(NotaGraph.GridPen, new Point(1, Math.Round(mid) + 0.5), new Point(r.Width - 1, Math.Round(mid) + 0.5));
        var preview = _lfo.Read();
        if (preview.Count < 2) return;
        var pts = new Point[preview.Count];
        for (int i = 0; i < pts.Length; i++)
            pts[i] = new Point(i * r.Width / pts.Length, mid - _lfo.Samples[i] * (mid - 4));
        ctx.DrawGeometry(null, NotaGraph.PrimaryPen, Path(pts));
        if (preview.Phase >= 0)
        {
            double x = Math.Round(preview.Phase * (r.Width - 1)) + 0.5;
            ctx.DrawLine(new Pen(NotaPalette.Accent, 1), new Point(x, 2), new Point(x, r.Height - 2));
        }
    }
}

// The part's morph as it sounds now (the accent mark) and each sounding voice's own morph (dots),
// on a strip from A (left) to B (right).
internal sealed class TwinMorphStrip : Control
{
    private double _part = -1;
    private readonly double[] _voices = new double[12];
    public void Set(double part, ReadOnlySpan<float> voices)
    {
        bool moved = part != _part;
        _part = part;
        for (int i = 0; i < _voices.Length; i++)
        {
            double at = i < voices.Length ? voices[i] : -1;
            moved |= at != _voices[i];
            _voices[i] = at;
        }
        if (moved) InvalidateVisual();
    }
    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 8) return;
        double y = r.Height / 2;
        ctx.DrawLine(new Pen(NotaPalette.BgSunken, 3, lineCap: PenLineCap.Round), new Point(3, y), new Point(r.Width - 3, y));   // the groove
        foreach (var v in _voices)
            if (v >= 0) ctx.DrawEllipse(NotaPalette.VizInk, null, new Point(3 + v * (r.Width - 6), y), 2, 2);
        if (_part >= 0)
        {
            double x = 3 + _part * (r.Width - 6);
            ctx.DrawLine(new Pen(NotaPalette.Accent, 2, lineCap: PenLineCap.Round), new Point(x, 1), new Point(x, r.Height - 1));
        }
    }
}

// The sequencer's steps, a page of sixteen: each cell shows its notes, a velocity bar (drag up /
// down) and a gate bar along the bottom (drag sideways; past the edge it ties into the next step).
// A drag edits a preview and commits once, on release — one undo step per gesture. The playing
// step is marked in the accent, the step-record cursor and the selection in ink; a motion lane's
// values ride as teal ticks.
internal sealed class TwinStepGrid : Control
{
    public Nota.Application.Twin.TwinPatterns.Pattern? Pattern;
    public int Page, PlayStep = -1, RecStep = -1, Selected = -1, Lane = 0;
    public Action<int>? SelectStep;
    public Action<int, int>? CommitVelocity; // step, 1..127
    public Action<int, int>? CommitGate;     // step, 1..100 or GateTie

    private (object?, int, int, int, int, int) _drawn;

    /// <summary>Draws it again when the pattern, the page or a marked step has changed.</summary>
    public void Refresh() { if (Shown != _drawn) InvalidateVisual(); }
    private (object?, int, int, int, int, int) Shown => (Pattern, Page, PlayStep, RecStep, Selected, Lane);

    private int _drag = -1;
    private bool _gate;
    private int _vel, _gt;

    private readonly ValueGrab _grab;

    public TwinStepGrid()
    {
        ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Hand);
        _grab = new ValueGrab(this, () => { _drag = -1; InvalidateVisual(); });
    }

    private double CellW => Bounds.Width / 16.0;
    private int StepAt(Point p) => Page * 16 + Math.Clamp((int)(p.X / CellW), 0, 15);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (_grab.Held || Pattern is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        int st = StepAt(p);
        if (st >= Pattern.Length) return;
        Selected = st;
        SelectStep?.Invoke(st);
        var s = Pattern.Steps[st];
        _gate = p.Y > Bounds.Height - 14;
        _vel = s.Velocity;
        _gt = s.Gate;
        // The step is written on release, so a drag that ends any other way has changed nothing.
        if (!s.IsRest && _grab.Take(e, () => { })) { _drag = st; Move(p); }
        InvalidateVisual();
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e) { if (_drag >= 0) Move(e.GetPosition(this)); }
    private void Move(Point p)
    {
        double x0 = (_drag - Page * 16) * CellW;
        if (_gate)
        {
            double f = (p.X - x0) / CellW;
            _gt = f > 1.05 ? Nota.Application.Twin.TwinPatterns.GateTie : Math.Clamp((int)Math.Round(f * 100), 1, 100);
        }
        else
        {
            double top = 18, h = Bounds.Height - 18 - 16;
            _vel = Math.Clamp((int)Math.Round((1 - (p.Y - top) / h) * 127), 1, 127);
        }
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag < 0) return;
        int st = _drag;
        _grab.LetGo();
        if (_gate) CommitGate?.Invoke(st, _gt); else CommitVelocity?.Invoke(st, _vel);
    }

    public override void Render(DrawingContext ctx)
    {
        _drawn = Shown;
        var r = new Rect(Bounds.Size);
        if (r.Width < 32) return;
        NotaGraph.Window(ctx, r);
        if (Pattern is null) return;
        double cw = CellW, top = 18, barH = r.Height - top - 16;
        var mono = NotaFonts.Measure;
        for (int c = 0; c < 16; c++)
        {
            int st = Page * 16 + c;
            double x = c * cw;
            if (c > 0) ctx.DrawLine(NotaGraph.GridPen, new Point(Math.Round(x) + 0.5, 2), new Point(Math.Round(x) + 0.5, r.Height - 2));
            if (st >= Pattern.Length) { ctx.FillRectangle(NotaPalette.SurfaceAbyss, new Rect(x + 1, 1, cw - 1, r.Height - 2)); continue; }
            var s = Pattern.Steps[st];
            bool dragging = st == _drag;
            int vel = dragging && !_gate ? _vel : s.Velocity, gate = dragging && _gate ? _gt : s.Gate;
            if (st == PlayStep) ctx.FillRectangle(NotaPalette.Accent, new Rect(x + 2, 2, cw - 4, 2));
            if (!s.IsRest)
            {
                string label = Nota.Application.Twin.TwinPatterns.NoteName(s.Notes[0]) + (s.Notes.Count > 1 ? $"+{s.Notes.Count - 1}" : "");
                var ft = new NotaFormattedText(label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, mono, 7.5, NotaPalette.TextSecondary, this);
                ctx.DrawText(ft, new Point(x + Math.Max(1, (cw - ft.Width) / 2), 5));
                double vh = barH * vel / 127.0;
                ctx.FillRectangle(dragging ? NotaPalette.Accent : NotaPalette.VizInk, new Rect(x + cw * 0.3, top + barH - vh, cw * 0.4, vh));
                bool tie = gate >= Nota.Application.Twin.TwinPatterns.GateTie;
                double gw = tie ? cw : cw * gate / 100.0;
                ctx.FillRectangle(tie ? NotaPalette.Teal : NotaPalette.TextTertiary, new Rect(x + 1, r.Height - 9, Math.Max(2, gw - 1), 4));
            }
            var lane = Pattern.Lanes[Math.Clamp(Lane, 0, 3)];
            if (lane.Target >= 0 && lane.Values[st] != Nota.Application.Twin.TwinPatterns.MotionUnset)
            {
                double y = top + barH * (1 - lane.Values[st] / 65534.0);
                ctx.DrawLine(new Pen(NotaPalette.Teal, 1.5), new Point(x + 3, y), new Point(x + cw - 3, y));
            }
            if (st == RecStep || st == Selected)
                ctx.DrawRectangle(null, new Pen(st == RecStep ? NotaPalette.Accent : NotaPalette.TextSecondary, 1), new Rect(x + 1.5, 1.5, cw - 3, r.Height - 3));
        }
    }
}

// How the two filters are wired, as the route puts them: series (multi → ladder) on the left
// of the slider, parallel (both side by side, summed) on the right; between, the share that runs
// in parallel. Read-only — the route slider above it moves it.
internal sealed class TwinRouteView : TwinParamGraph
{
    protected override void Paint(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 40 || r.Height < 30) return;
        NotaGraph.Window(ctx, r);
        double rt = P("route");
        NotaGraph.Axis(ctx, r, NotaGraph.Corner.TopLeft, rt <= 0.01 ? "series" : rt >= 0.99 ? "parallel" : $"{NotaNum.Pct((float)rt)} parallel");
        var pen = NotaGraph.SecondaryPen(NotaPalette.VizInk, 1.0);
        const double bw = 30, bh = 13;
        double mid = Math.Round(r.Height / 2 + 4) + 0.5, cx = Math.Round(r.Width / 2);
        void Box(double x, double y, string name)
        {
            var b = new Rect(Math.Round(x) + 0.5, Math.Round(y) + 0.5, bw, bh);
            ctx.DrawRectangle(null, pen, b, NotaRadius.FineValue, NotaRadius.FineValue);
            var ft = NotaGraph.AxisText(name, NotaPalette.TextSecondary);
            ctx.DrawText(ft, new Point(b.X + (bw - ft.Width) / 2, b.Y + (bh - ft.Height) / 2));
        }
        if (rt >= 0.5)
        {
            double top = mid - 10, bot = mid + 10, l = 8, rr = r.Width - 8;
            ctx.DrawLine(pen, new Point(4, mid), new Point(l, mid));
            ctx.DrawLine(pen, new Point(l, top), new Point(l, bot));
            ctx.DrawLine(pen, new Point(rr, top), new Point(rr, bot));
            ctx.DrawLine(pen, new Point(rr, mid), new Point(r.Width - 4, mid));
            foreach (var y in new[] { top, bot })
            {
                ctx.DrawLine(pen, new Point(l, y), new Point(cx - bw / 2, y));
                ctx.DrawLine(pen, new Point(cx + bw / 2, y), new Point(rr, y));
            }
            Box(cx - bw / 2, top - bh / 2, "multi");
            Box(cx - bw / 2, bot - bh / 2, "ladder");
        }
        else
        {
            double a = cx - bw - 4, b = cx + 4;
            ctx.DrawLine(pen, new Point(4, mid), new Point(a, mid));
            ctx.DrawLine(pen, new Point(a + bw, mid), new Point(b, mid));
            ctx.DrawLine(pen, new Point(b + bw, mid), new Point(r.Width - 4, mid));
            Box(a, mid - bh / 2, "multi");
            Box(b, mid - bh / 2, "ladder");
        }
    }
}

// A read-only picture of one of the part's effects, from its own params: the mod-FX sweep
// (rate and depth; three phases for the ensemble), the delay's taps (time or division,
// feedback, ping-pong above / below the line for left / right) or the reverb's tail (size and
// damping). Off draws in the rule colour.
internal sealed class TwinFxView(TwinFxView.Kind kind, Func<float[], int>? readModFx = null) : TwinParamGraph
{
    public enum Kind { ModFx, Delay, Reverb }
    private static readonly double[] DivBeats = { 0.25, 1 / 3.0, 0.5, 0.75, 2 / 3.0, 1, 1.5, 2 };
    private const int ModFxSamples = 145;
    private readonly LivePreview? _modFx = readModFx is null ? null : new LivePreview(samples => new(readModFx(samples), 0, 0), ModFxSamples * 3);
    protected override bool Moved() => _modFx?.Moved(this) == true;

    public TwinFxView(InstrumentEdit instrument, int part, int side)
        : this(Kind.ModFx, samples => instrument.ReadModulationEffectPreview(samples, part, side))
    {
    }

    private void DrawModFx(DrawingContext ctx, Rect frame, double mid, IBrush ink, IPen pen)
    {
        if (_modFx is null) return;
        int voices = _modFx.Read().Count;
        float[] samples = _modFx.Samples;
        for (int voice = voices - 1; voice >= 0; voice--)
        {
            var points = new Point[ModFxSamples];
            for (int i = 0; i < points.Length; i++)
            {
                double x = i / (double)(points.Length - 1);
                points[i] = new Point(3 + x * (frame.Width - 6), mid - samples[i * 3 + voice] * (frame.Height / 2 - 4));
            }
            ctx.DrawGeometry(null, voice == 0 ? pen : NotaGraph.SecondaryPen(ink, 0.8), Path(points));
        }
    }

    protected override void Paint(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 24 || r.Height < 16) return;
        NotaGraph.Window(ctx, r);
        string on = kind switch { Kind.ModFx => "modfxon", Kind.Delay => "dlyon", _ => "revon" };
        IBrush ink = P(on) >= 0.5f ? NotaPalette.VizInk : NotaPalette.Rule;
        var pen = NotaGraph.SecondaryPen(ink, 1.2);
        double mid = Math.Round(r.Height / 2) + 0.5;
        switch (kind)
        {
            case Kind.ModFx:
            {
                ctx.DrawLine(NotaGraph.GridPen, new Point(1, mid), new Point(r.Width - 1, mid));
                DrawModFx(ctx, r, mid, ink, pen);
                NotaGraph.Axis(ctx, r, NotaGraph.Corner.TopRight, "sweep");
                break;
            }
            case Kind.Delay:
            {
                ctx.DrawLine(NotaGraph.GridPen, new Point(1, mid), new Point(r.Width - 1, mid));
                // Two seconds across, at 120 BPM for a synced division.
                double sec = P("dlysync") >= 0.5f ? DivBeats[Math.Clamp((int)Math.Round(P("dlydiv") * 7), 0, 7)] * 0.5 : Math.Max(0.001, P("dlytime") * 2.0);
                double step = Math.Max(4, sec / 2.0 * (r.Width - 8)), fb = P("dlyfb"), amp = 0.8, h = r.Height / 2 - 4;
                bool ping = P("dlypingpong") >= 0.5f;
                ctx.DrawRectangle(NotaPalette.TextFaint, null, new Rect(4, mid - h, 2, h), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
                for (int i = 1; 4 + i * step < r.Width - 4 && amp > 0.03; i++, amp *= Math.Max(0.05, fb))
                {
                    double x = Math.Round(4 + i * step), hh = Math.Max(1, amp * h);
                    bool up = !ping || i % 2 == 1;
                    ctx.DrawRectangle(ink, null, new Rect(x, up ? mid - hh : mid, 2, hh), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
                }
                NotaGraph.Axis(ctx, r, NotaGraph.Corner.TopRight, "L");
                NotaGraph.Axis(ctx, r, NotaGraph.Corner.BottomRight, "R");
                break;
            }
            default:
            {
                double size = 0.3 + 3 * P("revsize"), damp = P("revdamp");
                int n = Math.Max(2, (int)r.Width - 8);
                var pts = new Point[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)(n - 1) * 4;                       // four seconds across
                    double lvl = Math.Exp(-t * (1 + 1.5 * damp) / size);
                    pts[i] = new Point(4 + i, 4 + (1 - lvl) * (r.Height - 8));
                }
                ctx.DrawGeometry(null, pen, Path(pts));
                NotaGraph.Axis(ctx, r, NotaGraph.Corner.TopRight, "tail");
                break;
            }
        }
    }
}

// The noise source's colour as a spectral tilt across 20 Hz … 20 kHz: flat for white, falling
// for pink and red. Read-only — the Colour knob sets it.
internal sealed class TwinNoiseView : TwinParamGraph
{
    protected override void Paint(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        if (r.Width < 24 || r.Height < 16) return;
        NotaGraph.Window(ctx, r);
        double c = P("noisecolor"), y0 = 6, y1 = 6 + c * (r.Height - 14);
        ctx.DrawLine(NotaGraph.SecondaryPen(NotaPalette.VizInk, 1.2), new Point(4, y0), new Point(r.Width - 4, y1));
        NotaGraph.Axis(ctx, r, NotaGraph.Corner.BottomLeft, "20");
        NotaGraph.Axis(ctx, r, NotaGraph.Corner.BottomRight, "20k");
    }
}

// ---- the modulation matrix as a grid (Consort's patch matrix, specs/035 / 055) ------------
// Rows are sources, columns destinations, a cell is the route between them: its depth on the side
// being edited, with the other side's depth as a tick when the two differ. Drag a cell for the
// depth (an empty one gets a route, the same on both sides while that drag lasts); ⌥-click types
// it (−100…+100 %); double-click or the menu's Clear removes the route. A row or column name opens
// the list to put another source or destination there.
internal sealed class TwinPatchMatrix : Control, IValueEntryHost
{
    internal readonly record struct Cell(int Slot, int Src, int Dst, float Depth, float Other);

    private static Typeface Mono => NotaFonts.Measure;
    private static readonly Typeface Sans = NotaFonts.Sans;
    private static readonly Typeface SansMedium = NotaFonts.SansMedium;
    private int[] _rows = Array.Empty<int>(), _cols = Array.Empty<int>();
    private IReadOnlyList<Cell> _cells = Array.Empty<Cell>();
    private const double HeadH = 16, RowHdrW = 72;
    private readonly RouteDrag _drag;

    public Func<int, string> SourceName = _ => "";
    public Func<int, string> DestinationName = _ => "";
    public string Corner = "";
    public event Action<int, int, float>? DepthChanged; // (src, dst, depth −1..1) — creates the route when missing
    public event Action<int, int>? Removed;
    public event Action<int, int>? GestureBegin;
    public event Action<int, int>? GestureEnd;
    public event Action<bool, int>? HeaderClicked;      // (isRow, index)

    public TwinPatchMatrix()
    {
        ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Hand); ValueEntry.AttachHost(this);
        _drag = new RouteDrag(this, (s, d) => Find(s, d)?.Depth, (s, d, v) => DepthChanged?.Invoke(s, d, v), (s, d) => Removed?.Invoke(s, d),
            (s, d) => GestureBegin?.Invoke(s, d), (s, d) => GestureEnd?.Invoke(s, d));
    }

    public void Set(int[] rows, int[] cols, IReadOnlyList<Cell> cells)
    {
        if (rows.AsSpan().SequenceEqual(_rows) && cols.AsSpan().SequenceEqual(_cols) && cells.SequenceEqual(_cells)) return;
        _rows = rows; _cols = cols; _cells = cells; InvalidateVisual();
    }

    private double RowH => _rows.Length == 0 ? 0 : (Bounds.Height - HeadH) / _rows.Length;
    private double ColW => _cols.Length == 0 ? 0 : (Bounds.Width - RowHdrW) / _cols.Length;
    private Cell? Find(int s, int d) { foreach (var c in _cells) if (c.Src == s && c.Dst == d) return c; return null; }

    // ---- typed entry ------------------------------------------------------------
    private readonly Dictionary<(int s, int d), ValueField> _fields = new();
    private ValueField FieldOf(int s, int d) => _fields.TryGetValue((s, d), out var f) ? f : _fields[(s, d)] =
        new ValueField($"{SourceName(s)} → {DestinationName(d)}", () => ((Find(s, d)?.Depth ?? 0) + 1) / 2,
            n => NotaNum.F($"{(n * 2 - 1) * 100:+0;−0;0}\u2009%"),
            n => DepthChanged?.Invoke(s, d, (float)Math.Round((Math.Clamp(n, 0, 1) * 2 - 1) * 100) / 100f),
            () => GestureBegin?.Invoke(s, d), () => GestureEnd?.Invoke(s, d))
        {
            Clear = () => { if (Find(s, d) != null) Removed?.Invoke(s, d); },
            After = InvalidateVisual,
        };

    private (int r, int c) CellAt(Point p)
    {
        if (p.X < RowHdrW || p.Y < HeadH || RowH <= 0 || ColW <= 0) return (-1, -1);
        int r = (int)((p.Y - HeadH) / RowH), c = (int)((p.X - RowHdrW) / ColW);
        return r < _rows.Length && c < _cols.Length ? (r, c) : (-1, -1);
    }
    public IReadOnlyList<ValueField>? FieldsAt(Point p)
        => CellAt(p) is var (r, c) && r >= 0 && Find(_rows[r], _cols[c]) != null ? [FieldOf(_rows[r], _cols[c])] : null;
    public Rect AnchorOf(ValueField field)
    {
        for (int r = 0; r < _rows.Length; r++)
            for (int c = 0; c < _cols.Length; c++)
                if (_fields.TryGetValue((_rows[r], _cols[c]), out var f) && ReferenceEquals(f, field))
                    return new Rect(RowHdrW + c * ColW + 2, HeadH + r * RowH + 2, ColW - 4, RowH - 4);
        return default;
    }
    public IReadOnlyList<ValueField> AllFields
    {
        get
        {
            var list = new List<ValueField>();
            for (int r = 0; r < _rows.Length; r++)
                for (int c = 0; c < _cols.Length; c++)
                    if (Find(_rows[r], _cols[c]) != null) list.Add(FieldOf(_rows[r], _cols[c]));
            return list;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
        var p = e.GetPosition(this);
        if (p.Y < HeadH && p.X >= RowHdrW)
        {
            int c = (int)((p.X - RowHdrW) / ColW);
            if (c >= 0 && c < _cols.Length) HeaderClicked?.Invoke(false, c);
            e.Handled = true;
            return;
        }
        if (p.X < RowHdrW && p.Y >= HeadH)
        {
            int r = (int)((p.Y - HeadH) / RowH);
            if (r >= 0 && r < _rows.Length) HeaderClicked?.Invoke(true, r);
            e.Handled = true;
            return;
        }
        var (ri, ci) = CellAt(p);
        if (ri < 0) return;
        _drag.Press(e, _rows[ri], _cols[ci]);
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); _drag.Move(e); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag.LetGo(); }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 40 || h < 30 || _rows.Length == 0 || _cols.Length == 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        double rh = RowH, cw = ColW;
        var corner = new NotaFormattedText(Corner, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SansMedium, NotaType.KnobLabel, NotaPalette.TextFaint, this);
        ctx.DrawText(corner, new Point(2, (HeadH - corner.Height) / 2));
        for (int c = 0; c < _cols.Length; c++)
        {
            var t = new NotaFormattedText(DestinationName(_cols[c]), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SansMedium, NotaType.KnobLabel, NotaPalette.TextSecondary, this)
                { MaxTextWidth = cw - 4, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            ctx.DrawText(t, new Point(RowHdrW + c * cw + (cw - t.Width) / 2, (HeadH - t.Height) / 2));
        }
        var rule = new Pen(NotaPalette.Rule, 1);
        var accent = NotaPalette.AccentColor;
        var fill = new SolidColorBrush(Color.FromArgb(0x30, accent.R, accent.G, accent.B));
        var edge = new Pen(NotaPalette.Accent, 1);
        var bar = new SolidColorBrush(Color.FromArgb(0x70, accent.R, accent.G, accent.B));
        var tick = new Pen(NotaPalette.TextSecondary, 1);
        for (int r = 0; r < _rows.Length; r++)
        {
            double y = HeadH + r * rh;
            ctx.DrawLine(rule, new Point(0, Math.Round(y) + 0.5), new Point(w, Math.Round(y) + 0.5));
            var t = new NotaFormattedText(SourceName(_rows[r]), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Sans, NotaType.RowLabel, NotaPalette.TextPrimary, this)
                { MaxTextWidth = RowHdrW - 6, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            ctx.DrawText(t, new Point(2, y + (rh - t.Height) / 2));
            for (int c = 0; c < _cols.Length; c++)
            {
                var cell = new Rect(RowHdrW + c * cw + 2, y + 2, cw - 4, rh - 4);
                if (Find(_rows[r], _cols[c]) is { } cb)
                {
                    ctx.DrawRectangle(fill, edge, cell, NotaRadius.FineValue, NotaRadius.FineValue);
                    double mid = cell.X + cell.Width / 2, half = cell.Width / 2 - 2;
                    double bw = half * Math.Abs(cb.Depth);
                    ctx.FillRectangle(bar, new Rect(cb.Depth >= 0 ? mid : mid - bw, cell.Bottom - 3, bw, 2));
                    if (Math.Abs(cb.Other - cb.Depth) > 1e-3)
                    {
                        double ox = Math.Round(mid + half * cb.Other) + 0.5;
                        ctx.DrawLine(tick, new Point(ox, cell.Bottom - 5), new Point(ox, cell.Bottom - 1));
                    }
                    var v = new NotaFormattedText($"{cb.Depth * 100:+0;−0;0}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, NotaType.KnobValue, NotaPalette.TextPrimary, this);
                    ctx.DrawText(v, new Point(cell.X + (cell.Width - v.Width) / 2, cell.Y + (cell.Height - 3 - v.Height) / 2));
                }
                else
                {
                    ctx.DrawRectangle(NotaPalette.BgSunken, null, cell, NotaRadius.FineValue, NotaRadius.FineValue);
                    var v = new NotaFormattedText("·", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, NotaType.KnobValue, NotaPalette.TextFaint, this);
                    ctx.DrawText(v, new Point(cell.X + (cell.Width - v.Width) / 2, cell.Y + (cell.Height - v.Height) / 2));
                }
            }
        }
    }
}
