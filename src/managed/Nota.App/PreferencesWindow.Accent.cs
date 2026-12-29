// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Settings → Appearance → Accent (spec 084, #311): a row of preset swatches, then Custom,
// which opens a colour picker. One accent for the whole app, worn in whichever theme is
// active and tuned to it (Nota.UI.AccentColours). A pick applies at once and is
// saved; in the picker every accepted step applies live, closing keeps it, Esc puts back the
// accent worn before it opened. A colour that cannot be readable in every theme is shown
// with the reason and never worn. Layout and copy: specs/084 contracts/ui-contract.md.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private const double SwatchSize = 22, SwatchFill = 14;

    private static Control AccentPicker()
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var rings = new List<(string Id, Border Ring, Border Fill)>();

        // The colour a choice wears in the theme on screen.
        static IBrush Worn(AccentChoice c) =>
            new ImmutableSolidColorBrush(NotaAccent.AccentIn(NotaPalette.Theme ?? NotaThemes.Default, c));

        void Choose(AccentChoice c)
        {
            if (c == NotaThemeService.Accent) return;
            AccentSettings.Store(settings.Current, c);
            settings.Save();
            NotaThemeService.SetAccent(c);
        }

        foreach (var preset in Accent.Presets)
        {
            var choice = new AccentChoice(preset.Id);
            var fill = new Border { Width = SwatchFill, Height = SwatchFill, CornerRadius = NotaRadius.Field };
            var ring = Ring(fill, SwatchSize);
            ToolTip.SetTip(ring, AccentName(preset.Id));
            // Reachable from the keyboard too: Tab to a swatch, Return or Space picks it, the
            // arrows move along the row. Screen readers read its name.
            ring.Focusable = true;
            ring.IsTabStop = true;
            AutomationProperties.SetName(ring, AccentName(preset.Id));
            ring.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(ring).Properties.IsLeftButtonPressed) return;
                ring.Focus(NavigationMethod.Pointer);
                Choose(choice);
                e.Handled = true;
            };
            int index = rings.Count;
            ring.KeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space) { Choose(choice); e.Handled = true; }
                else if (e.Key is Key.Left or Key.Right)
                {
                    int next = index + (e.Key == Key.Left ? -1 : 1);
                    if (next >= 0 && next < rings.Count) { rings[next].Ring.Focus(NavigationMethod.Directional); e.Handled = true; }
                }
            };
            rings.Add((preset.Id, ring, fill));
            row.Children.Add(ring);
        }

        // Custom: a button with the custom colour's chip; its ring marks it chosen like a swatch.
        var customChip = new Border { Width = SwatchFill, Height = SwatchFill, CornerRadius = NotaRadius.Field };
        var custom = new Button
        {
            Height = 22, FontSize = 12, CornerRadius = NotaRadius.Group, Padding = new Thickness(4, 0, 8, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children =
                {
                    customChip,
                    new TextBlock { Text = Loc.T("preferences.accent_custom"), VerticalAlignment = VerticalAlignment.Center },
                    new Glyph(GlyphKind.Edit, 10) { Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        var customRing = Ring(custom, null);
        customRing.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(customRing);

        var readout = new TextBlock { FontSize = 12, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        var readoutHex = new TextBlock { FontSize = 12, Foreground = TextMuted, FontFamily = NotaFonts.ValuesFamily, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { readout, readoutHex } });

        void Show()
        {
            var now = NotaThemeService.Accent;
            foreach (var (id, ring, fill) in rings)
            {
                fill.Background = Worn(new AccentChoice(id));
                // Chosen: the primary ink. Hovered or focused: the rule. Colour only, never size.
                ring.BorderBrush = id == now.Preset ? NotaPalette.TextPrimary
                    : ring.IsPointerOver || ring.IsFocused ? NotaPalette.Rule : Brushes.Transparent;
            }
            var remembered = now.Custom ?? AccentSettings.RememberedCustom(settings.Current);
            customChip.Background = remembered is { } rgb ? Worn(new AccentChoice(Accent.Custom, rgb)) : NotaPalette.SurfaceHover;
            customRing.BorderBrush = now.Preset == Accent.Custom ? NotaPalette.TextPrimary : Brushes.Transparent;
            bool isCustom = now.Preset == Accent.Custom && now.Custom is not null;
            readout.Text = isCustom ? Loc.T("preferences.accent_custom") + " · " : AccentName(now.Preset);
            readoutHex.Text = isCustom ? Accent.Hex(now.Custom!.Value) : "";
        }

        // Hover and keyboard focus show the ring slot in the rule colour.
        foreach (var (_, ring, _) in rings)
        {
            ring.PointerEntered += (_, _) => Show();
            ring.PointerExited += (_, _) => Show();
            ring.GotFocus += (_, _) => Show();
            ring.LostFocus += (_, _) => Show();
        }

        custom.Click += (_, _) => new Features.Preferences.AccentPopover(settings).Open(custom);

        Show();
        var listening = false;
        void OnChanged() => Show();
        row.AttachedToVisualTree += (_, _) => { Show(); if (!listening) { listening = true; NotaThemeService.Changed += OnChanged; } };
        row.DetachedFromVisualTree += (_, _) => { if (listening) { listening = false; NotaThemeService.Changed -= OnChanged; } };
        return row;
    }

    // A 2 px ring slot around a swatch or the Custom button: transparent at rest, so choosing
    // changes only its colour.
    private static Border Ring(Control child, double? size)
    {
        var ring = new Border
        {
            BorderThickness = new Thickness(2), CornerRadius = NotaRadius.Group, Padding = new Thickness(size is null ? 1 : 2),
            BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Child = child,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (size is { } s) { ring.Width = s; ring.Height = s; ring.Cursor = new Cursor(StandardCursorType.Hand); }
        return ring;
    }

    // The preset's name (spec 084 contracts § Preset names).
    private static string AccentName(string id) => id switch
    {
        "lime" => Loc.T("accent.lime"),
        "aqua" => Loc.T("accent.aqua"),
        "sky" => Loc.T("accent.sky"),
        "violet" => Loc.T("accent.violet"),
        "magenta" => Loc.T("accent.magenta"),
        "pink" => Loc.T("accent.pink"),
        _ => Loc.T("accent.orange"),
    };
}
