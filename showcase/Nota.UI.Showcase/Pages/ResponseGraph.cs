// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Media;

namespace Nota.UI.Showcase.Pages;

/// <summary>A low-pass filter's response. The page shows this class as its code.</summary>
internal sealed class ResponseGraph : FilterGraphBase
{
    public double Cutoff { get; set { field = value; InvalidateVisual(); } } = 1200;
    public double Resonance { get; set { field = value; InvalidateVisual(); } } = 2;

    protected override double CutoffHz => Cutoff;

    protected override double ResponseDb(double hz)
    {
        double x = hz / Cutoff, real = 1 - x * x, imaginary = x / Resonance;
        return -10 * Math.Log10(real * real + imaginary * imaginary);
    }

    public override void Render(DrawingContext context)
    {
        double y = YOf(ResponseDb(Cutoff));
        DrawBack(context);
        DrawCurve(context, ResponseDb);
        DrawFront(context, y);
        DrawHandle(context, new Point(XOf(Cutoff), y));
    }
}
