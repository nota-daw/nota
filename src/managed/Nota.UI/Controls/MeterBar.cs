// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Stereo level meter (style guide, spec 038):
//   · each channel 3px wide, 1.5 apart, corner 2, on the well — narrower hosts scale both
//     down in the same proportion;
//   · three zones in dBFS, bottom to top: safe green below −6 dB, hot amber to 0 dBFS,
//     over red at and above 0 dBFS, so red always means a clip;
//   · no animation: the level is set the moment a reading arrives (a meter that eases
//     lies about the sound), and the peak mark neither blinks nor falls on its own —
//     it holds until the meter is clicked or reset.
// Works vertical (mixer strips, track headers) or horizontal (master in the transport).

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A level meter: green below −6 dB, amber up to 0 dB, red from there on. It shows a reading at once
/// and holds the highest one until it is clicked.</summary>
public sealed class MeterBar : Control
{
    /// <summary>The left peak.</summary>
    public static readonly DirectProperty<MeterBar, double> LeftProperty = AvaloniaProperty.RegisterDirect<MeterBar, double>(
        nameof(Left), m => m.Left, (m, v) => m.Left = v);

    /// <summary>The right peak.</summary>
    public static readonly DirectProperty<MeterBar, double> RightProperty = AvaloniaProperty.RegisterDirect<MeterBar, double>(
        nameof(Right), m => m.Right, (m, v) => m.Right = v);

    private bool _horizontal, _mono;
    private double _left, _right;          // the reading, 1 at 0 dBFS
    private double _levelL, _levelR;       // 0..1 on the meter scale
    private double _holdL, _holdR;         // peak hold, 0..1

    /// <summary>An upright meter at silence.</summary>
    public MeterBar() : this(false) { }

    internal MeterBar(bool horizontal)
    {
        _horizontal = horizontal;
        if (horizontal) { Height = MeterScale.StereoWidth; MinWidth = 80; }
        else { Width = MeterScale.StereoWidth; MinHeight = 40; }
        ToolTip.SetTip(this, UiText.Get("control.clear_the_peak_hold"));
    }

    /// <summary>The left peak as a gain, 1 at 0 dBFS.</summary>
    public double Left { get => _left; set => Push((float)value, (float)_right); }

    /// <summary>The right peak as a gain, 1 at 0 dBFS.</summary>
    public double Right { get => _right; set => Push((float)_left, (float)value); }

    /// <summary>One channel, the left one, instead of two.</summary>
    public bool Mono { get => _mono; set { _mono = value; InvalidateVisual(); } }

    /// <summary>Lies on its side, louder to the right. A size the app gave stays.</summary>
    public bool Horizontal
    {
        get => _horizontal;
        set
        {
            if (_horizontal == value) return;
            _horizontal = value;
            var (across, along) = value ? (WidthProperty, HeightProperty) : (HeightProperty, WidthProperty);
            if (GetValue(across) == MeterScale.StereoWidth) ClearValue(across);
            if (double.IsNaN(GetValue(along))) SetValue(along, MeterScale.StereoWidth);
            if (value) { if (MinHeight == 40) MinHeight = 0; if (MinWidth == 0) MinWidth = 80; }
            else { if (MinWidth == 80) MinWidth = 0; if (MinHeight == 0) MinHeight = 40; }
            InvalidateVisual();
        }
    }

    /// <summary>Show a new reading, both peaks as gains, 1 at 0 dBFS. The peak marks keep the highest.</summary>
    public void Push(float peakL, float peakR)
    {
        SetAndRaise(LeftProperty, ref _left, peakL);
        SetAndRaise(RightProperty, ref _right, peakR);
        double l = MeterScale.Norm(peakL), r = MeterScale.Norm(peakR);
        double hl = Math.Max(_holdL, l), hr = Math.Max(_holdR, r);
        // Readings arrive at the UI clock even in silence: repaint only when something moved,
        // or every meter redraws ~30×/s while idle (#55).
        if (l == _levelL && r == _levelR && hl == _holdL && hr == _holdR) return;
        _levelL = l; _levelR = r; _holdL = hl; _holdR = hr;
        InvalidateVisual();
    }

    /// <summary>Clears the meter and its peak hold (e.g. on stop).</summary>
    public void Reset()
    {
        SetAndRaise(LeftProperty, ref _left, 0);
        SetAndRaise(RightProperty, ref _right, 0);
        _levelL = _levelR = _holdL = _holdR = 0;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _holdL = _levelL; _holdR = _levelR;
        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        double across = _horizontal ? h : w;
        if (_mono)
        {
            double one = Math.Min(MeterScale.ChannelW, across), at = (across - one) / 2;
            MeterScale.DrawChannel(ctx, _horizontal ? new Rect(0, at, w, one) : new Rect(at, 0, one, h), _levelL, _holdL, _horizontal);
            return;
        }
        var (ch, gap, off) = MeterScale.Channels(across);
        Rect A(double o) => _horizontal ? new Rect(0, o, w, ch) : new Rect(o, 0, ch, h);
        MeterScale.DrawChannel(ctx, A(off), _levelL, _holdL, _horizontal);
        MeterScale.DrawChannel(ctx, A(off + ch + gap), _levelR, _holdR, _horizontal);
    }
}

/// <summary>The shared meter scale and zones, so every level meter reads the same.</summary>
internal static class MeterScale
{
    public const double ChannelW = 3, Step = 1.5, StereoWidth = ChannelW * 2 + Step;
    public const double FloorDb = -60, CeilDb = 6;

    private static readonly IBrush Ground = NotaPalette.Well;

    public static double Norm(float amp)
    {
        if (amp <= 1e-5f) return 0;
        double db = AudioMath.LinToDb(amp);
        return Math.Clamp((db - FloorDb) / (CeilDb - FloorDb), 0, 1);
    }

    public static double NormDb(double db) => Math.Clamp((db - FloorDb) / (CeilDb - FloorDb), 0, 1);

    // Zones are tied to dBFS: amber from −6 dB, red only at and above 0 dBFS, so red always
    // means a clip (develop's meaning, kept through the style guide).
    public const double CautionDb = -6, AlertDb = 0;
    public static readonly double CautionAt = NormDb(CautionDb), AlertAt = NormDb(AlertDb);

    /// <summary>The zone colour at a point on the scale.</summary>
    public static IBrush Zone(double norm) => norm >= AlertAt ? NotaPalette.MeterOver : norm >= CautionAt ? NotaPalette.MeterHot : NotaPalette.MeterSafe;

    /// <summary>Channel width, gap and leading offset for a stereo meter <paramref name="across"/> wide.</summary>
    public static (double Ch, double Gap, double Offset) Channels(double across)
    {
        if (across >= StereoWidth) return (ChannelW, Step, (across - StereoWidth) / 2);
        double k = across / StereoWidth;
        double gap = Math.Max(1, Step * k);
        return ((across - gap) / 2, gap, 0);
    }

    /// <summary>One channel: ground, zone-coloured level, a 2px hold mark in its zone colour.
    /// A meter on its own dB scale passes where −6 dB and 0 dBFS fall on it (<paramref name="caution"/>,
    /// <paramref name="alert"/>, 0..1); otherwise the shared scale's zones apply.</summary>
    public static void DrawChannel(DrawingContext ctx, Rect area, double level, double hold, bool horizontal,
        double caution = double.NaN, double alert = double.NaN)
    {
        double cAt = double.IsNaN(caution) ? CautionAt : caution, aAt = double.IsNaN(alert) ? AlertAt : alert;
        double r = Math.Min(NotaRadius.FineValue, Math.Min(area.Width, area.Height) / 2);
        ctx.DrawRectangle(Ground, null, new RoundedRect(area, r));
        double len = horizontal ? area.Width : area.Height;
        if (len <= 0) return;

        void Seg(double from, double to, IBrush ink)
        {
            if (to <= from) return;
            var rect = horizontal
                ? new Rect(area.X + from * len, area.Y, (to - from) * len, area.Height)
                : new Rect(area.X, area.Bottom - to * len, area.Width, (to - from) * len);
            ctx.FillRectangle(ink, rect);
        }
        Seg(0, Math.Min(level, cAt), NotaPalette.MeterSafe);
        Seg(cAt, Math.Min(level, aAt), NotaPalette.MeterHot);
        Seg(aAt, level, NotaPalette.MeterOver);

        if (hold > 0.02)
        {
            const double t = 2;
            var mark = horizontal
                ? new Rect(area.X + Math.Clamp(hold * len - t, 0, len - t), area.Y, t, area.Height)
                : new Rect(area.X, area.Bottom - Math.Clamp(hold * len, t, len), area.Width, t);
            ctx.FillRectangle(hold >= aAt ? NotaPalette.MeterOver : hold >= cAt ? NotaPalette.MeterHot : NotaPalette.MeterSafe, mark);
        }
    }
}
