// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · the small controls a track header is built from: its keys, type tag and meter, and
// the ruler corner's zoom keys. Each keeps only its own drawn state.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal static class TrackHeaderParts
{
    public static TextBlock TypeTag(string text) => new TextBlock
    {
        Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 1, 0, 0),
    };

    // The header keys (M / S / ● / monitor), 18 × 18, corner 5, on the well with no border
    // (style guide): on, a solid fill in the toggle's own colour (mute amber, solo blue, arm
    // red) with derived ink. Record-arm at rest is a red disc on the well.
    public const double ChipD = 18;

    public static Border HeaderKey(Control child) => new()
    {
        Width = ChipD, Height = ChipD, CornerRadius = NotaRadius.Cell, Child = child,
        Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
    };

    // onChanged(armed, modifiers): ⌘/Ctrl arms without disarming the others (#332), ⌥ bypasses a group Link (specs/076).
    public static Control ArmToggle(bool initial, Action<bool, KeyModifiers> onChanged)
    {
        bool state = initial;
        var disc = new Glyph(GlyphKind.Record, 8);
        var chip = HeaderKey(disc);
        ToolTip.SetTip(chip, TrackArming.Tip);
        void Paint()
        {
            chip.Background = state ? NotaPalette.Record : NotaPalette.Well;
            disc.Foreground = state ? NotaPalette.RecordInk : NotaPalette.Record;
        }
        Paint();
        chip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
            e.Handled = true; state = !state; Paint(); onChanged(state, e.KeyModifiers);
        };
        return chip;
    }

    public static Control ChipToggle(string text, bool initial, SolidColorBrush onFill, Action<bool> onChanged)
    {
        bool state = initial;
        var tb = new TextBlock
        {
            Text = text, FontSize = NotaType.KeyLetter, FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = HeaderKey(tb);
        void Paint()
        {
            chip.Background = state ? onFill : NotaPalette.Well;
            tb.Foreground = state ? NotaPalette.InkOn(onFill) : NotaPalette.TextSecondary;
        }
        Paint();
        chip.PointerPressed += (_, e) => { e.Handled = true; state = !state; Paint(); onChanged(state); };
        return chip;
    }

    // The header meter (specs/094): a vertical stereo bar at the right, inside the card on every
    // row height — MeterBar's 40 px floor is for the mixer, a Compact header has 18 px for it.
    public static MeterBar HeaderMeter(double rowInner)
    {
        double v = Math.Clamp((rowInner - 12) / 2, 3, 6);
        return new MeterBar { VerticalAlignment = VerticalAlignment.Stretch, Width = 7, MinHeight = 0, Margin = new Thickness(6, v, 4, v) };   // MeterW in all
    }

    // Small bordered "−"/"+" zoom chip (HANDOFF 1b ruler: 11px, bordered, radius 4).
    // Zoom out / in: bare 22px icon keys (shell controls stay flat; the hover grey shows them).
    public static Button ZoomChip(string text)
    {
        var b = new Button
        {
            Content = text, Width = 22, Height = 22, MinWidth = 0, FontSize = 13,
            Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        b.BindResource(Button.ForegroundProperty, "Brush.TextSecondary");
        ToolTip.SetTip(b, text == "+" ? Loc.T("arrangement.zoom_in") : Loc.T("arrangement.zoom_out"));
        return b;
    }
}
