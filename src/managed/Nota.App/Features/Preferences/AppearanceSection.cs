// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Presentation.Preferences;

namespace Nota.App.Features.Preferences;

/// <summary>The track-header side (#72) and, on Windows / Linux, the in-window menu row (#518)
/// of Settings → Appearance. One view model per pane follows saved changes while the pane is
/// on screen, so a change from the View menu repaints an open pane. macOS keeps the system menu
/// bar, so <paramref name="hasMenuKey"/> leaves its selector out.</summary>
internal static class AppearanceSection
{
    internal static Control Build(AppearanceViewModel model, bool hasMenuKey,
        Func<string, Control, Control> row, Func<string, Control> caption)
    {
        var headers = Segmented(
            (false, Loc.T("preferences.left")), (true, Loc.T("preferences.right")),
            () => model.HeadersRight, model.ChooseHeadersRight);
        var tabs = Segmented(
            (false, Loc.T("preferences.detail_icons")), (true, Loc.T("preferences.detail_text")),
            () => model.DetailTabText, model.ChooseDetailTabText);
        var host = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                row(Loc.T("preferences.detail_tabs"), tabs.Control),
                row(Loc.T("preferences.track_headers"), headers.Control),
                row("", caption(Loc.T("preferences.which_side_of_the_arrangement"))),
            },
        };
        var pickers = new List<Segment> { headers, tabs };
        if (hasMenuKey)
        {
            var menu = Segmented(
                (false, Loc.T("preferences.menu_bar_hidden")), (true, Loc.T("preferences.menu_bar_shown")),
                () => model.MenuBarShown, model.ChooseMenuBar);
            host.Children.Add(row(Loc.T("preferences.menu_bar"), menu.Control));
            host.Children.Add(row("", caption(Loc.T("preferences.menu_bar_caption"))));
            pickers.Add(menu);
        }

        void Show() { foreach (var p in pickers) p.Show(); }
        void OnModel(object? _, PropertyChangedEventArgs e) => Show();
        host.AttachedToVisualTree += (_, _) =>
        {
            model.PropertyChanged -= OnModel;
            model.PropertyChanged += OnModel;
            model.Attach();
            Show();
        };
        host.DetachedFromVisualTree += (_, _) =>
        {
            model.Detach();
            model.PropertyChanged -= OnModel;
        };
        Show();
        return host;
    }

    private sealed record Segment(Control Control, Action Show);

    // A two-button segmented choice. A click asks the model, then repaints from it: a toggle
    // button flips itself, so a click on the current choice must be put back.
    private static Segment Segmented((bool Value, string Label) first, (bool Value, string Label) second,
        Func<bool> current, Action<bool> choose)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var buttons = new List<(bool Value, ToggleButton Button)>();
        void Show()
        {
            bool now = current();
            foreach (var (value, button) in buttons) button.IsChecked = value == now;
        }
        foreach (var (value, label) in new[] { first, second })
        {
            var button = new ToggleButton { Classes = { "seg" }, FontSize = 12, Content = label };
            button.Click += (_, _) => { choose(value); Show(); };
            buttons.Add((value, button));
            strip.Children.Add(button);
        }
        return new Segment(new Border { Classes = { "segmented" }, HorizontalAlignment = HorizontalAlignment.Left, Child = strip }, Show);
    }
}
