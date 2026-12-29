// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;

namespace Nota.UI;

/// <summary>What a menu item shows on the right, before its shortcut: a current value or a switch.</summary>
public static class MenuTrailing
{
    /// <summary>The content of the right-hand column.</summary>
    public static readonly AttachedProperty<object?> ContentProperty =
        AvaloniaProperty.RegisterAttached<MenuItem, object?>("Content", typeof(MenuTrailing));

    /// <summary>What <paramref name="item"/> shows on the right.</summary>
    public static object? GetContent(MenuItem item) => item.GetValue(ContentProperty);

    /// <summary>Show <paramref name="value"/> on the right of <paramref name="item"/>.</summary>
    public static void SetContent(MenuItem item, object? value) => item.SetValue(ContentProperty, value);
}
