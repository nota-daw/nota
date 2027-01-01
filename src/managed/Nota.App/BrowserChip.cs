// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

/// <summary>A filter chip of the browser. It remembers what it stands for, so the overflow
/// menu can offer the same choice the chip would have.</summary>
internal sealed class BrowserChip : Border
{
    // Style guide: 24 high, 10 padding, corner 7, one line of 12. A dot carries the category
    // colour in place of an icon.
    private readonly TextBlock _text = new() { FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center };

    public BrowserChip(string text, string? colorHex, bool active, Action onClick)
    {
        Label = text;
        ColorHex = colorHex;
        Active = active;
        OnClick = onClick;
        Height = NotaSize.Chip;
        CornerRadius = NotaRadius.Group;
        Padding = new Thickness(10, 0);
        Cursor = new Cursor(StandardCursorType.Hand);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        if (colorHex is not null)
            content.Children.Add(new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center, Fill = BrowserView.BrushFromHex(colorHex) });
        content.Children.Add(_text);
        Child = content;
        Paint(text, active);
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            onClick();
            e.Handled = true;
        };
    }

    public string Label { get; }
    public string? ColorHex { get; }
    public bool Active { get; }
    public Action OnClick { get; }

    /// <summary>The well with ink 2; on, the soft tint with orange text (a filter is picked, not live).</summary>
    public void Paint(string text, bool active)
    {
        _text.Text = text;
        _text.BindResource(TextBlock.ForegroundProperty, active ? "Brush.AccentBright" : "Brush.TextSecondary");
        this.BindResource(BackgroundProperty, active ? "Brush.AccentSoft" : "Brush.Well");
    }
}
