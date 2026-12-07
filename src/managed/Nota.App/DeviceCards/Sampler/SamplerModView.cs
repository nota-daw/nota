// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class SamplerModView : Control
{
    private int _shape;
    private double _rateHz = 2.0, _divIdx, _lfoPitch, _lfoCut, _lfoVol, _lfoPan;
    private bool _sync, _retrig;
    private double _pAtt = 0.01, _pDec = 0.25, _pAmt;
    private double _spread, _panRnd;
    private double _phase;
    private long _lastTicks;

    public SamplerModView() { ClipToBounds = true; }

    public void Set(int shape, double rateHz, bool sync, int divIdx, bool retrig,
        double lfoPitch, double lfoCut, double lfoVol, double lfoPan,
        double pAttSec, double pDecSec, double pAmtSt,
        double spread, double panRnd, double bpm = 120.0)
    {
        long now = Environment.TickCount64;
        if (_lastTicks != 0)
        {
            double dt = Math.Clamp((now - _lastTicks) / 1000.0, 0, 0.1);
            double beatsPerSec = (bpm > 0 ? bpm : 120.0) / 60.0;
            double[] divs = { 8.0, 4.0, 2.0, 1.0, 0.5, 0.25, 0.125, 0.0625 };
            double hz = sync ? beatsPerSec / divs[Math.Clamp(divIdx, 0, divs.Length - 1)] : rateHz;
            _phase = (_phase + dt * hz) % 1.0;
        }
        _lastTicks = now;
        _shape = shape; _rateHz = rateHz; _sync = sync; _divIdx = divIdx; _retrig = retrig;
        _lfoPitch = lfoPitch; _lfoCut = lfoCut; _lfoVol = lfoVol; _lfoPan = lfoPan;
        _pAtt = pAttSec; _pDec = pDecSec; _pAmt = pAmtSt;
        _spread = spread; _panRnd = panRnd;
        InvalidateVisual();
    }

    private static double EvalShape(int shape, double ph)
    {
        ph -= Math.Floor(ph);
        return shape switch
        {
            0 => Math.Sin(2.0 * Math.PI * ph),
            1 => 1.0 - 4.0 * Math.Abs(ph - 0.5),
            2 => 1.0 - 2.0 * ph,
            3 => ph < 0.5 ? 1.0 : -1.0,
            _ => (((int)Math.Floor(ph * 8.0) * 1103515245 + 12345) & 0xFF) / 127.5 - 1.0,
        };
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 40 || h < 20) return;

        double gap = 6;
        double lw = Math.Floor((w - gap) * 0.55);
        double rw = w - gap - lw;
        var lr = new Rect(0, 0, lw, h);
        var rr = new Rect(lw + gap, 0, rw, h);

        RenderLfo(ctx, lr);
        RenderPitchEnv(ctx, rr);
    }

    private void RenderLfo(DrawingContext ctx, Rect r)
    {
        NotaGraph.Window(ctx, r);
        double padX = 8, padY = 14;
        double gx = r.X + padX, gw = Math.Max(10, r.Width - padX * 2);
        double cy = r.Y + r.Height / 2, amp = Math.Max(4, r.Height / 2 - padY);
        var grid = NotaGraph.GridPen;
        ctx.DrawLine(grid, new Point(gx, cy), new Point(gx + gw, cy));
        ctx.DrawLine(grid, new Point(gx + gw / 2, r.Y + 4), new Point(gx + gw / 2, r.Bottom - 4));

        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            const int N = 72;
            for (int i = 0; i <= N; i++)
            {
                double t = (double)i / N;
                double x = gx + t * gw;
                double y = cy - EvalShape(_shape, t) * amp;
                if (i == 0) gc.BeginFigure(new Point(x, y), false);
                else gc.LineTo(new Point(x, y));
            }
            gc.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(NotaPalette.Teal, 1.5), g);

        double px = gx + _phase * gw;
        double py = cy - EvalShape(_shape, _phase) * amp;
        ctx.DrawEllipse(NotaPalette.AccentBright, new Pen(NotaPalette.SurfaceCard, 1.5), new Point(px, py), 3.5, 3.5);

        string[] shapeLabels =
        [
            Loc.T("device.sampler.lfo_sine"), Loc.T("device.sampler.lfo_tri"),
            Loc.T("device.sampler.lfo_saw"), Loc.T("device.sampler.lfo_sqr"), Loc.T("device.sampler.lfo_sh"),
        ];
        string divLabel = SamplerModel.LfoDivNames[Math.Clamp((int)_divIdx, 0, SamplerModel.LfoDivNames.Length - 1)];
        string rateStr = _sync ? divLabel : NotaNum.Hz(_rateHz);
        string leftLabel = Loc.T("device.sampler.lfo_section") + " · " + shapeLabels[Math.Clamp(_shape, 0, 4)];
        string rightLabel = _retrig ? rateStr + " · " + Loc.T("device.sampler.lfo_retrig") : rateStr;
        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopLeft, leftLabel, NotaPalette.TextTertiary);
        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopRight, rightLabel, NotaPalette.Teal);
    }

    private void RenderPitchEnv(DrawingContext ctx, Rect r)
    {
        NotaGraph.Window(ctx, r);
        double padX = 8, padY = 14;
        double gx = r.X + padX, gw = Math.Max(10, r.Width - padX * 2);
        double cy = r.Y + r.Height / 2, amp = Math.Max(4, r.Height / 2 - padY);
        ctx.DrawLine(NotaGraph.GridPen, new Point(gx, cy), new Point(gx + gw, cy));

        double aFrac = Math.Clamp(Math.Log10(Math.Max(0.0005, _pAtt) / 0.0005) / Math.Log10(4.0 / 0.0005), 0.04, 0.9) * 0.45;
        double dFrac = Math.Clamp(Math.Log10(Math.Max(0.002, _pDec) / 0.002) / Math.Log10(6.0 / 0.002), 0.05, 0.95) * 0.50;
        double normAmt = Math.Clamp(_pAmt / 48.0, -1.0, 1.0);
        double peakY = cy - normAmt * amp;

        double x0 = gx, x1 = gx + aFrac * gw, x2 = Math.Min(gx + gw, x1 + dFrac * gw), x3 = gx + gw;
        bool active = Math.Abs(normAmt) > 0.01;
        var fillG = new StreamGeometry();
        using (var gc = fillG.Open())
        {
            gc.BeginFigure(new Point(x0, cy), true);
            gc.LineTo(new Point(x1, peakY));
            gc.LineTo(new Point(x2, cy));
            gc.LineTo(new Point(x3, cy));
            gc.EndFigure(true);
        }
        ctx.DrawGeometry(NotaPalette.Wash(active ? NotaPalette.AccentBright : NotaPalette.TextTertiary, 0x20), null, fillG);

        var lineG = new StreamGeometry();
        using (var gc = lineG.Open())
        {
            gc.BeginFigure(new Point(x0, cy), false);
            gc.LineTo(new Point(x1, peakY));
            gc.LineTo(new Point(x2, cy));
            gc.LineTo(new Point(x3, cy));
            gc.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(active ? NotaPalette.AccentBright : NotaPalette.TextSecondary, 1.5), lineG);

        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopLeft, Loc.T("device.sampler.pitch_env_section"), NotaPalette.TextTertiary);
        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopRight, NotaNum.Unit(_pAmt, "+0.0;−0.0;0", "st"),
            active ? NotaPalette.AccentBright : NotaPalette.TextTertiary);
    }
}
