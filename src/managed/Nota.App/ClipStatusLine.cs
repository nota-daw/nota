// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The status line under the clip editor (specs/125, FR-002): what the pointer does here on the
// left — the edit hint that used to fill the header — and on the right the selection (MIDI) or
// the file and "Snap needs Warp" (audio). A flat 26 px bar on the panel grey under a seam; both
// texts are ink 3, trimmed, and readable in full in their tooltips.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

internal sealed class ClipStatusLine : Border
{
    public const double LineH = 26;

    private readonly TextBlock _left = Text(), _right = Text();

    public ClipStatusLine()
    {
        Height = LineH;
        Background = NotaPalette.Panel;
        BorderBrush = NotaPalette.Seam;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Padding = new Thickness(14, 0, 12, 0);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        row.Children.Add(_left);
        _right.MaxWidth = 520;
        Grid.SetColumn(_right, 1);
        row.Children.Add(_right);
        Child = row;
    }

    private static TextBlock Text() => new()
    {
        FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
        Background = Brushes.Transparent,   // hit-testable across its box, for the tooltip
    };

    /// <summary>The current gestures (left).</summary>
    public string Hint
    {
        get => _left.Text ?? "";
        set { _left.Text = value; ToolTip.SetTip(_left, string.IsNullOrEmpty(value) ? null : value); }
    }

    /// <summary>The selection or the file (right).</summary>
    public string Info
    {
        get => _right.Text ?? "";
        set { _right.Text = value; ToolTip.SetTip(_right, string.IsNullOrEmpty(value) ? null : value); }
    }
}
