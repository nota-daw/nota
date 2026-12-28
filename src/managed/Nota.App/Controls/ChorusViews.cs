// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Chorus views (device kind 25) — the pictures on the Chorus card:
//   ChorusVoicesView — each voice over two LFO cycles: its delay τ (0 … 2 × the mode's centre)
//                      or its instantaneous detune in cents, with a running head and the dot
//                      where each voice is now. Drag up / down for Amount; double-click resets it.
//   ChorusFieldView  — the stereo field of the voices: where each one sits (Width) and how far
//                      it is detuned right now.
// ChorusMath mirrors Chorus.h so the picture matches the sound.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Presentation.Devices;

namespace Nota.App;

internal static class ChorusMath
{
    public static readonly string[] Modes = { "Classic", "Ensemble", "Vibrato" };
    // Per mode: the centre delay and the swing at Amount 100 %, ms (Chorus::kBaseMs / kDepMs).
    public static readonly double[] BaseMs = { 8, 12, 3 };
    public static readonly double[] DepMs = { 5, 6, 2.5 };
    // Sync divisions, slowest → fastest (Chorus::kDivBeats / kDivNames).
    public static readonly double[] DivBeats = { 16, 8, 4, 2, 1, 2.0 / 3, 0.5, 1.0 / 3, 0.25 };
    public static readonly string[] DivNames = { "4/1", "2/1", "1/1", "1/2", "1/4", "1/4T", "1/8", "1/8T", "1/16" };
    public const double FbMax = 0.9;

    public static int ModeIndex(double v) => Math.Clamp((int)Math.Round(v * 2), 0, 2);
    public static int DivIndex(double v) => Math.Clamp((int)Math.Round(v * (DivBeats.Length - 1)), 0, DivBeats.Length - 1);
    public static double DivNorm(int i) => (double)Math.Clamp(i, 0, DivBeats.Length - 1) / (DivBeats.Length - 1);
    public static double FreeHz(double v) => 0.02 * Math.Pow(400, Math.Clamp(v, 0, 1));
    public static double HpHz(double v) => v < 0.01 ? 0 : 20 * Math.Pow(100, Math.Clamp(v, 0, 1));
    public static double Fb(double v) => (Math.Clamp(v, 0, 1) - 0.5) * 2 * FbMax;
    public static double FbNorm(double fb) => Math.Clamp(0.5 + fb / (2 * FbMax), 0, 1);
    public static double WidthPct(double v) => Math.Clamp(v, 0, 1) * 200;
    public static double Dep(int mode, double amount) => DepMs[mode] * Math.Clamp(amount, 0, 1);

    public static ReadOnlySpan<double> VoiceSides(int mode) => mode == 1 ? [-1, 0, 1] : [-1, 1];

    public static double MaxCents(double dep, double rateHz) => 1200 * Math.Log2(1 + dep / 1000 * 2 * Math.PI * rateHz);
    /// <summary>The cents axis' half-range: a bit beyond the sweep, never under 4 ct.</summary>
    public static double CentsRange(double maxCents) => Math.Max(maxCents * 1.3, 4);

    public static IBrush VoiceInk(int i) => i switch { 0 => NotaPalette.VizInk, 1 => NotaPalette.TextSecondary, _ => NotaPalette.TextTertiary };

    public static string Ms(double t) => t >= 10 ? NotaNum.F($"{t:0.0}") : NotaNum.F($"{t:0.00}");
    public static string HzF(double f) => f >= 1000 ? NotaNum.F($"{f / 1000:0.00}k") : NotaNum.F($"{f:0}");
    public static string Ct(double c) => NotaNum.F($"{c:0.0}");
}

internal sealed class ChorusVoicesView : Control
{
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;
    private const int Samples = 257;
    private readonly Func<bool, float[], int> _read;
    private readonly float[] _trace = new float[Samples * 3];
    private readonly double[] _live = new double[3];
    private double _baseMs = 8, _centsRange = 4, _head, _periodMs = 1250;
    private bool _on = true, _cents, _drag;
    private double _y0, _a0;
    private int _voices;

    /// <summary>Amount (normalized 0..1) at the start of a drag.</summary>
    public Func<double>? Value { get; set; }
    public event Action? GestureBegin;
    public event Action? GestureEnd;
    public event Action<double>? Changed;
    public event Action? ResetRequested;

    public ChorusVoicesView(Func<bool, float[], int> read)
    {
        _grab = new ValueGrab(this, Ended);
        _read = read;
        ClipToBounds = true;
        MinHeight = 40;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    public void Set(double baseMs, double centsRange, double head, double periodMs, bool cents, bool on, double[] live)
    {
        _baseMs = baseMs;
        _centsRange = centsRange;
        _head = head;
        _periodMs = periodMs;
        _cents = cents;
        _on = on;
        live.CopyTo(_live, 0);
        if (LivePreview.Shown(this)) _voices = _read(_cents, _trace);
        if (_last.Start().Add(_baseMs).Add(_centsRange).Add(_head).Add(_periodMs).Add(_cents).Add(_on).Add(_live).Add(_voices)
            .Add(_trace).Changed) InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)) { ResetRequested?.Invoke(); e.Handled = true; return; }
        if (!_grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
        InvalidateVisual();
        _a0 = Value?.Invoke() ?? 0.4; _y0 = e.GetPosition(this).Y; _drag = true;
        GestureBegin?.Invoke();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drag) return;
        bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        double k = fine ? 0.2 : 1;
        Changed?.Invoke(Math.Clamp(_a0 - (e.GetPosition(this).Y - _y0) * k / Math.Max(60, Bounds.Height), 0, 1));
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
    private void Ended()
    {
        _drag = false; InvalidateVisual(); GestureEnd?.Invoke();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        double baseMs = _baseMs;
        double cR = _centsRange;
        double X(double p) => p / 2 * w;
        double YTau(double t) => h * (186 - t / (baseMs * 2) * 172) / 200;
        double YCt(double c) => h * (100 - c / cR * 80) / 200;
        Func<double, double> y = _cents ? YCt : YTau;

        double gTop = _cents ? YCt(cR * 0.75) : YTau(baseMs * 2), gBot = _cents ? YCt(-cR * 0.75) : YTau(0), gMid = _cents ? YCt(0) : YTau(baseMs);
        var dash = new Pen(NotaPalette.GridBeat, 1, new DashStyle(new double[] { 2, 3 }, 0));
        ctx.DrawLine(dash, new Point(X(1), 0), new Point(X(1), h));
        ctx.DrawLine(NotaGraph.GridPen, new Point(0, gTop), new Point(w, gTop));
        ctx.DrawLine(NotaGraph.GridPen, new Point(0, gBot), new Point(w, gBot));
        ctx.DrawLine(new Pen(NotaPalette.BorderDefault, 1, new DashStyle(new double[] { 3, 3 }, 0)), new Point(0, gMid), new Point(w, gMid));

        if (_on) DrawVoices(ctx, X, y);
        else ctx.DrawLine(NotaGraph.SecondaryPen(NotaPalette.TextDisabled), new Point(0, gMid), new Point(w, gMid));

        // The scale: its two ends, under the top line and over the bottom one, and the dashed
        // centre line named just above it (0 ct, or the base delay).
        var topL = NotaGraph.AxisText(_cents ? "+" + ChorusMath.Ct(cR * 0.75) + " ct" : ChorusMath.Ms(baseMs * 2) + " ms");
        ctx.DrawText(topL, new Point(5, Math.Max(1, gTop + 2)));
        var botL = NotaGraph.AxisText(_cents ? "−" + ChorusMath.Ct(cR * 0.75) + " ct" : "0 ms");
        ctx.DrawText(botL, new Point(5, Math.Min(h - botL.Height - 1, gBot - botL.Height - 1)));
        var midL = NotaGraph.AxisText(_cents ? "0\u2009ct" : ChorusMath.Ms(baseMs) + "\u2009ms");
        ctx.DrawText(midL, new Point(5, Math.Clamp(gMid - midL.Height - 1, 1, h - midL.Height - 1)));
        string span = "2 × " + (_periodMs >= 1000 ? NotaNum.F($"{_periodMs / 1000:0.0} s") : NotaNum.F($"{_periodMs:0} ms"));
        var br = NotaGraph.AxisText(span);
        ctx.DrawText(br, new Point(w - 5 - br.Width, h - 3 - br.Height));
    }

    private void DrawVoices(DrawingContext ctx, Func<double, double> x, Func<double, double> y)
    {
        if (_voices == 0) _voices = _read(_cents, _trace);   // drawn before it was first set in sight
        int voices = _voices;
        if (voices == 0) return;
        // The last voice first, so V1 / L reads on top where they cross.
        for (int voice = voices - 1; voice >= 0; voice--)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(new Point(x(0), y(_trace[voice])), false);
                for (int i = 1; i < Samples; i++)
                    path.LineTo(new Point(x(2.0 * i / (Samples - 1)), y(_trace[i * 3 + voice])));
                path.EndFigure(false);
            }
            ctx.DrawGeometry(null, NotaGraph.SecondaryPen(ChorusMath.VoiceInk(voice), voice == 0 ? 1.6 : 1.2), geometry);
        }

        double head = x(Math.Clamp(_head, 0, 2));
        ctx.DrawLine(new Pen(NotaPalette.TextAxis, 1), new Point(head, 0), new Point(head, Bounds.Height));
        for (int voice = voices - 1; voice >= 0; voice--)
        {
            bool first = voice == 0;
            double radius = first ? 4 : 3;
            ctx.DrawEllipse(first ? NotaPalette.Accent : ChorusMath.VoiceInk(voice), new Pen(NotaGraph.Ground, 2),
                new Point(head, y(_live[voice])), radius, radius);
        }
    }
}

internal sealed class ChorusFieldView : Control
{
    private readonly LastInputs _last = new();
    private int _mode;
    private double _width = 100, _cR = 4;
    private double[] _cents = new double[3];
    private bool _on = true;

    public ChorusFieldView() { ClipToBounds = true; Height = 34; }

    public void Set(int mode, double widthPct, double[] centsNow, double centsRange, bool on)
    {
        _mode = mode; _width = widthPct; _cR = centsRange; _on = on;
        for (int i = 0; i < 3; i++) _cents[i] = i < centsNow.Length ? centsNow[i] : 0;
        if (_last.Start().Add(_mode).Add(_width).Add(_cR).Add(_on).Add(_cents).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        var line = new Pen(NotaPalette.GraphBorder, 1);
        ctx.DrawLine(line, new Point(w * 0.05, h / 2), new Point(w * 0.95, h / 2));
        ctx.DrawLine(line, new Point(w / 2, 4), new Point(w / 2, h - 4));
        double spread = Math.Min(_width / 200, 1);
        ctx.DrawLine(new Pen(NotaPalette.BorderStrong, 1), new Point(w * (0.5 - spread * 0.45), h / 2 - 1), new Point(w * (0.5 + spread * 0.45), h / 2 - 1));

        var l = NotaGraph.AxisText("L");
        ctx.DrawText(l, new Point(5, h / 2 - l.Height / 2 + 5));
        var r = NotaGraph.AxisText("R");
        ctx.DrawText(r, new Point(w - 5 - r.Width, h / 2 - r.Height / 2 + 5));
        NotaGraph.Title(ctx, new Rect(0, 0, w, h), "Stereo · detune");
        string wt = NotaNum.F($"width {_width:0} %") + (_width > 100.5 ? NotaNum.F($" · side +{20 * Math.Log10(_width / 100):0.0} dB") : "");
        var wtt = NotaGraph.AxisText(wt);
        ctx.DrawText(wtt, new Point(w - 8 - wtt.Width, 4));

        var sides = ChorusMath.VoiceSides(_mode);
        for (int v = sides.Length - 1; v >= 0; v--)
        {
            double x = w * (0.5 + sides[v] * spread * 0.45);
            double y = h * (0.5 - (_on ? _cents[v] : 0) / _cR * 0.38);
            ctx.DrawEllipse(_on ? ChorusMath.VoiceInk(v) : NotaPalette.TextDisabled, null, new Point(x, y), 3, 3);
        }
    }
}
