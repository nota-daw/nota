// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Mixer · the marks in a strip's header: a group's fold triangle and the dots for what it hides.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal static class MixerStripParts
{
    public static Border Dot(IBrush fill, string tip)
    {
        const double size = 6;
        var d = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = fill, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        ToolTip.SetTip(d, tip);
        return d;
    }
}

/// <summary>A group's fold triangle: the Arrangement's disclosure glyph; click, Space or Enter folds the
/// group in both views (GroupFold). View state — no undo step.</summary>
internal sealed class MixerFoldKey : Border
{
    private readonly Glyph _glyph = new(GlyphKind.ChevronDown, 8) { Foreground = NotaPalette.TextSecondary };
    private readonly string _group;

    public MixerFoldKey(string group, Action toggle)
    {
        _group = group;
        Width = 12;
        Height = 14;
        Margin = new Thickness(0, 0, 3, 0);
        Background = Brushes.Transparent;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        VerticalAlignment = VerticalAlignment.Center;
        Child = _glyph;
        PointerPressed += (_, e) => { if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; e.Handled = true; toggle(); };
        KeyDown += (_, e) => { if (e.Key is Key.Space or Key.Enter) { e.Handled = true; toggle(); } };
        Paint(folded: false);
    }

    public void Paint(bool folded)
    {
        _glyph.Kind = folded ? GlyphKind.ChevronRight : GlyphKind.ChevronDown;
        string tip = folded ? Loc.F("mixer.unfold_group", _group) : Loc.F("mixer.fold_group", _group);
        ToolTip.SetTip(this, tip);
        Avalonia.Automation.AutomationProperties.SetName(this, tip);
    }
}
