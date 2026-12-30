// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.UI.Showcase.Pages;

/// <summary>A sound that dies away. The page shows this class as its code.</summary>
internal sealed class WaveformGraph : Control
{
    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        NotaGraph.Window(context, area, () =>
        {
            var pen = new Pen(NotaGraph.Chroma(0));
            double middle = (NotaGraph.PlotTop + area.Height - NotaGraph.PlotFloor) / 2;
            double room = middle - NotaGraph.PlotTop;
            for (double x = 2; x < area.Width; x += 3)
            {
                double beat = Math.Abs(Math.Sin(x * 1.7) * Math.Cos(x * 0.37));
                double level = Math.Exp(-3 * x / area.Width) * (1 + beat) / 2 * room;
                context.DrawLine(pen, new Point(x, middle - level), new Point(x, middle + level));
            }
        });
        NotaGraph.Title(context, area, "Waveform");
        NotaGraph.Axis(context, area, NotaGraph.Corner.BottomLeft, "0");
        NotaGraph.Axis(context, area, NotaGraph.Corner.BottomRight, "2.4 s");
    }
}
