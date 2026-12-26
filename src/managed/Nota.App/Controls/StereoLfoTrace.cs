// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Engine;
using Nota.Presentation.Devices;

namespace Nota.App;

/// <summary>Reusable sample buffers and geometry for a two-cycle stereo preview.</summary>
internal sealed class StereoLfoTrace(Func<float[], float[], StereoLfoPreview> read)
{
    private readonly float[] _left = new float[257], _right = new float[257];
    private StereoLfoPreview _preview;

    // A graph may be drawn before it is first asked whether it changed.
    private StereoLfoPreview Preview => _preview.Count > 0 ? _preview : _preview = read(_left, _right);
    public float Phase => Preview is { Count: > 0 } shape ? shape.Phase : -1;

    /// <summary>Reads the shape again, unless its graph is out of sight, and adds it to what the graph draws.</summary>
    public LastInputs AddTo(LastInputs inputs, Control on)
    {
        if (LivePreview.Shown(on)) _preview = read(_left, _right);
        int count = Math.Clamp(_preview.Count, 0, _left.Length);
        return inputs.Add(_preview.Phase).Add(_left.AsSpan(0, count)).Add(_right.AsSpan(0, count));
    }

    public void Draw(DrawingContext ctx, bool right, IPen pen, Func<double, double> x, Func<double, double> y)
    {
        int count = Preview.Count;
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
