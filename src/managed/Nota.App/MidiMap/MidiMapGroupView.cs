// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A group in the MIDI Map tab (specs/154): a heading with the track's colour, the name and the
// count, then its rows. The heading stays at the top of the list while its rows scroll under it.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

internal sealed class MidiMapGroupView : StackPanel
{
    internal const double HeadingH = 28;
    private const double Swatch = 8;

    private readonly Border _heading, _colour;
    private readonly TextBlock _name, _count;
    private readonly TranslateTransform _stick = new();

    public string Heading => _name.Text ?? "";

    public string CountText => _count.Text ?? "";

    /// <summary>The mappings, without the heading.</summary>
    public StackPanel Rows { get; } = new();

    public MidiMapGroupView()
    {
        _colour = new Border { Width = Swatch, Height = Swatch, CornerRadius = NotaRadius.Fine, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        _name = new TextBlock
        {
            FontSize = NotaType.Body, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextSecondary,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        _count = new TextBlock { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = new DockPanel { Children = { _colour, _count, _name } };
        DockPanel.SetDock(_count, Dock.Right);
        _heading = new Border
        {
            Height = HeadingH, Background = NotaPalette.SurfaceInset, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0),
            Child = line, ZIndex = 1, RenderTransform = _stick,
        };
        Children.Add(_heading);
        Children.Add(Rows);
    }

    public void Show(MidiMapGroup group)
    {
        _name.Text = group.Name;
        ToolTip.SetTip(_name, group.Name);
        _count.Text = NotaNum.Str(group.Rows.Count, "0");
        _colour.IsVisible = group.ColorIndex is not null;
        if (group.ColorIndex is { } index) _colour.Background = ArrangementView.TrackBrush(index);
    }

    public void SetLayout(MidiMapLayout layout) =>
        _heading.Padding = new Thickness(layout == MidiMapLayout.Tight ? 8 : 12, 0, 12, 0);

    /// <summary>Keep the heading at <paramref name="top"/>, the first visible pixel of the list, while
    /// this group is there.</summary>
    public void Stick(double top) =>
        _stick.Y = Math.Clamp(top - Bounds.Y, 0, Math.Max(0, Bounds.Height - HeadingH));
}
