// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia.Automation;
using Avalonia.Controls;
using Nota.Presentation.Preferences;

namespace Nota.App.Features.Preferences;

/// <summary>A row of equal-width selectable cards — a title over an optional one-line
/// description — of which exactly one is picked (Settings › Layout, specs/138). The cards are
/// radio buttons in one group, so arrow keys move the pick and assistive tech reads the title
/// and its checked state. A pick asks the owner; <see cref="Cards{T}.Show"/> repaints from it.</summary>
internal static class ChoiceCards
{
    internal sealed record Cards<T>(Control Control, Action Show);

    internal static Cards<T> Build<T>(IReadOnlyList<(T Value, string Title, string? Caption)> items,
        Func<T> current, Action<T> choose)
    {
        string group = "choice-" + Guid.NewGuid().ToString("N");
        var grid = new Grid { ColumnSpacing = 14 };
        var cards = new List<(T Value, RadioButton Card)>();
        bool painting = false;

        void Show()
        {
            painting = true;
            var now = current();
            foreach (var (v, card) in cards) card.IsChecked = EqualityComparer<T>.Default.Equals(v, now);
            painting = false;
        }

        for (int i = 0; i < items.Count; i++)
        {
            var (value, title, caption) = items[i];
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var text = new StackPanel { Spacing = 4 };
            text.Children.Add(new TextBlock { Text = title, Classes = { "card-title" } });
            if (!string.IsNullOrEmpty(caption)) text.Children.Add(new TextBlock { Text = caption, Classes = { "card-caption" } });
            var card = new RadioButton { GroupName = group, Classes = { "choice-card" }, Content = text };
            AutomationProperties.SetName(card, title);
            card.IsCheckedChanged += (_, _) =>
            {
                if (painting || card.IsChecked != true) return;
                choose(value);
                Show();
            };
            Grid.SetColumn(card, i);
            grid.Children.Add(card);
            cards.Add((value, card));
        }
        Show();
        return new Cards<T>(grid, Show);
    }

    /// <summary>Points the preview at <paramref name="block"/> while the pointer is over the
    /// section or focus is inside it; back to the Detail panel when both leave.</summary>
    internal static void Highlights(Control section, LayoutViewModel model, LayoutBlock block)
    {
        void Sync() => model.Highlight = section.IsPointerOver || section.IsKeyboardFocusWithin ? block
            : model.Highlight == block ? LayoutBlock.Detail : model.Highlight;
        section.PointerEntered += (_, _) => Sync();
        section.PointerExited += (_, _) => Sync();
        section.GotFocus += (_, _) => Sync();
        section.LostFocus += (_, _) => Sync();
    }
}
