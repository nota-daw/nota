// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Lays a window title out across the whole title bar: centred on the window when it fits
// clear of the window-button insets (macOS traffic lights on the left, Windows caption
// buttons on the right), otherwise slid away from them, and trimmed only when even the
// space between the insets is too narrow.

using System;
using Avalonia;
using Avalonia.Controls;

namespace Nota.App;

public sealed class TitleCenterPanel : Panel
{
    public static readonly StyledProperty<double> LeftInsetProperty =
        AvaloniaProperty.Register<TitleCenterPanel, double>(nameof(LeftInset));

    public static readonly StyledProperty<double> RightInsetProperty =
        AvaloniaProperty.Register<TitleCenterPanel, double>(nameof(RightInset));

    static TitleCenterPanel() =>
        AffectsMeasure<TitleCenterPanel>(LeftInsetProperty, RightInsetProperty);

    /// <summary>Room kept free on the left edge (the macOS traffic lights).</summary>
    public double LeftInset
    {
        get => GetValue(LeftInsetProperty);
        set => SetValue(LeftInsetProperty, value);
    }

    /// <summary>Room kept free on the right edge (the Windows caption buttons).</summary>
    public double RightInset
    {
        get => GetValue(RightInsetProperty);
        set => SetValue(RightInsetProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double room = Math.Max(0, availableSize.Width - LeftInset - RightInset);
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(room, availableSize.Height));
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width + LeftInset + RightInset, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double room = Math.Max(0, finalSize.Width - LeftInset - RightInset);
        foreach (var child in Children)
        {
            double w = Math.Min(child.DesiredSize.Width, room);
            double x = (finalSize.Width - w) / 2;                                   // centred on the window
            x = Math.Clamp(x, LeftInset, Math.Max(LeftInset, finalSize.Width - RightInset - w));
            child.Arrange(new Rect(x, 0, w, finalSize.Height));
        }
        return finalSize;
    }
}
