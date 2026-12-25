// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App.OnScreenController;

/// <summary>◀ value ▶: steps through tracks (later devices and pages). A side with nowhere to go
/// is unavailable, so the ends of the list show (FR-017).</summary>
internal sealed class Stepper : Border
{
    private readonly Button _back, _next;
    private readonly TextBlock _text;
    private readonly Rectangle _dot = new() { Width = 8, Height = 8, RadiusX = NotaRadius.FineValue, RadiusY = NotaRadius.FineValue, VerticalAlignment = VerticalAlignment.Center };

    public Stepper(string previous, string next, Action<int> step)
    {
        Height = 24;
        Background = NotaPalette.Well;
        CornerRadius = NotaRadius.Group;
        _text = new TextBlock { FontSize = NotaType.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var value = new DockPanel { HorizontalAlignment = HorizontalAlignment.Center, HorizontalSpacing = 6 };
        value.Children.Add(_dot);
        value.Children.Add(_text);
        _back = Arrow(GlyphKind.ChevronLeft, previous, () => step(-1));
        _next = Arrow(GlyphKind.ChevronRight, next, () => step(+1));
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto") };
        Grid.SetColumn(value, 1);
        Grid.SetColumn(_next, 2);
        row.Children.AddRange([_back, value, _next]);
        Child = row;
    }

    internal static Button Arrow(GlyphKind kind, string tip, Action click)
    {
        var b = new Button
        {
            Classes = { "ghost" }, Width = 24, Height = 24, Padding = default, Content = new Glyph { Kind = kind, Size = 12 },
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(b, tip);
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    public void Show(string text, IBrush? colour, bool canBack, bool canNext)
    {
        _text.Text = text;
        _dot.Fill = colour;
        _dot.IsVisible = colour is not null;
        ToolTip.SetTip(_text, text);
        _back.IsEnabled = canBack;
        _next.IsEnabled = canNext;
    }
}
