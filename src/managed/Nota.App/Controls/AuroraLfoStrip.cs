// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The shape window under Nota Aurora's two LFO rows draws the engine's preview.
// Read the trace on the next visible paint after the selected LFO changes.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

internal sealed class AuroraLfoStrip : Control
{
    private static readonly Pen Curve = new(NotaPalette.VizInk, 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen Zero = new(NotaGraph.Grid, 1);
    private readonly Func<int, float[], int> _read;
    private readonly float[] _samples = new float[181];
    private (int Lfo, float Shape, float Rate, float Sync, float Depth) _settings = (-1, 0, 0, 0, 0);
    private int _count;
    private bool _dirty;

    public AuroraLfoStrip(Func<int, float[], int> read)
    {
        _read = read;
        ClipToBounds = true;
        MinHeight = 22;
    }

    public void Set(int lfo, float shape, float rate, float sync, float depth)
    {
        var settings = (lfo, shape, rate, sync, depth);
        if (_settings == settings) return;
        _settings = settings;
        _dirty = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (!IsEffectivelyVisible || w <= 2 || h <= 2 || _settings.Lfo < 0) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        double mid = h / 2, amp = h / 2 - 3;
        ctx.DrawLine(Zero, new Point(2, mid), new Point(w - 2, mid));
        if (amp * _settings.Depth < 0.5) return;
        if (_dirty)
        {
            _count = _read(_settings.Lfo, _samples);
            _dirty = false;
        }
        if (_count < 2) return;

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (int i = 0; i < _count; i++)
            {
                var p = new Point(2 + (w - 4) * i / (_count - 1), mid - _samples[i] * amp);
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
            }
        }
        ctx.DrawGeometry(null, Curve, geo);
    }
}
