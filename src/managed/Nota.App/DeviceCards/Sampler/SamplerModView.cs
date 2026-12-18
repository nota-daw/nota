// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class SamplerModView : Control
{
    private int _shape;
    private int _divIdx;
    private double _rateHz = 2.0;
    private bool _sync, _retrig;
    private double _pAtt = 0.01, _pDec = 0.25, _pAmt;
    private readonly Func<float[], InstrumentLfoPreview> _readLfo;
    private readonly float[] _lfo = new float[128];

    public SamplerModView(Func<float[], InstrumentLfoPreview> readLfo)
    {
        _readLfo = readLfo;
        ClipToBounds = true;
    }

    public void Set(int shape, double rateHz, bool sync, int divIdx, bool retrig,
        double pAttSec, double pDecSec, double pAmtSt)
    {
        _shape = shape; _rateHz = rateHz; _sync = sync; _divIdx = divIdx; _retrig = retrig;
        _pAtt = pAttSec; _pDec = pDecSec; _pAmt = pAmtSt;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is null || w < 40 || h < 20) return;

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

        var preview = _readLfo(_lfo);
        if (preview.Count > 1)
        {
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                gc.BeginFigure(new Point(gx, cy - _lfo[0] * amp), false);
                for (int i = 1; i < preview.Count; i++)
                    gc.LineTo(new Point(gx + gw * i / preview.Count, cy - _lfo[i] * amp));
                gc.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(NotaPalette.Teal, 1.5), g);
        }
        if (preview.Count > 0 && preview.Phase >= 0f)
            ctx.DrawEllipse(NotaPalette.AccentBright, new Pen(NotaPalette.SurfaceCard, 1.5),
                new Point(gx + preview.Phase * gw, cy - preview.Value * amp), 3.5, 3.5);

        string[] shapeLabels =
        [
            Loc.T("device.sampler.lfo_sine"), Loc.T("device.sampler.lfo_tri"),
            Loc.T("device.sampler.lfo_saw"), Loc.T("device.sampler.lfo_sqr"), Loc.T("device.sampler.lfo_sh"),
        ];
        string divLabel = SamplerModel.LfoDivNames[Math.Clamp(_divIdx, 0, SamplerModel.LfoDivNames.Length - 1)];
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
