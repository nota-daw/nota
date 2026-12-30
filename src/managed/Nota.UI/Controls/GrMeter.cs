// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A gain reduction meter: a bar that falls from the top as a compressor turns the sound down.</summary>
public sealed class GrMeter : Control
{
    /// <summary>The reduction in dB.</summary>
    public static readonly StyledProperty<double> ReductionProperty = AvaloniaProperty.Register<GrMeter, double>(nameof(Reduction));

    /// <summary>The reduction that fills the meter, in dB.</summary>
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<GrMeter, double>(nameof(Maximum), 12);

    static GrMeter() => AffectsRender<GrMeter>(ReductionProperty, MaximumProperty);

    /// <summary>A meter without any reduction.</summary>
    public GrMeter()
    {
        Width = 6;
        MinHeight = 40;
    }

    /// <summary>How far the gain is turned down, in dB: 4.2 for −4.2 dB.</summary>
    public double Reduction { get => GetValue(ReductionProperty); set => SetValue(ReductionProperty, value); }

    /// <summary>The reduction that fills the meter, in dB.</summary>
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        var area = new RoundedRect(new Rect(Bounds.Size), Math.Min(NotaRadius.FineValue, Bounds.Width / 2));
        ctx.DrawRectangle(NotaPalette.Well, null, area);
        double part = Maximum > 0 ? Math.Clamp(Reduction / Maximum, 0, 1) : 0;   // not a number draws nothing
        if (!(part > 0)) return;
        using (ctx.PushClip(area)) ctx.FillRectangle(NotaPalette.Accent, new Rect(0, 0, Bounds.Width, Bounds.Height * part));
    }
}
