// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Media;
using Nota.Engine;

namespace Nota.App;

/// <summary>Reusable sample buffers and geometry for a two-cycle stereo preview.</summary>
internal sealed class StereoLfoTrace(Func<float[], float[], StereoLfoPreview> read)
{
    private readonly float[] _left = new float[257], _right = new float[257];
    private StereoLfoPreview _preview;

    public float Phase => _preview.Count > 0 ? _preview.Phase : -1;

    public void Refresh() => _preview = read(_left, _right);

    public void Draw(DrawingContext ctx, bool right, IPen pen, Func<double, double> x, Func<double, double> y)
    {
        int count = _preview.Count;
        if (count < 2) return;
        var samples = right ? _right : _left;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(new Point(x(0), y(samples[0])), false);
            for (int i = 1; i < count; i++)
                path.LineTo(new Point(x(2.0 * i / (count - 1)), y(samples[i])));
            path.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, geometry);
    }
}
