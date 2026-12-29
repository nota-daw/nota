// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How a menu writes a shortcut. Avalonia's own converter writes "⌘+G".

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace Nota.UI;

/// <summary>Writes a shortcut the way the platform does.</summary>
public static class KeySpelling
{
    /// <summary>"⌘G", "⇧⌘G", "⌫" on macOS (no separators), "Ctrl+G", "Ctrl+Shift+G", "Del" elsewhere.</summary>
    public static string Spell(KeyGesture? gesture) => Spell(gesture, OperatingSystem.IsMacOS());

    internal static string Spell(KeyGesture? gesture, bool mac)
    {
        if (gesture is null) return "";
        var km = gesture.KeyModifiers;
        var parts = new List<string>(5);
        if (mac)
        {
            if (km.HasFlag(KeyModifiers.Control)) parts.Add("⌃");
            if (km.HasFlag(KeyModifiers.Alt)) parts.Add("⌥");
            if (km.HasFlag(KeyModifiers.Meta)) parts.Add("⌘");
            if (km.HasFlag(KeyModifiers.Shift)) parts.Add("⇧");
        }
        else
        {
            if (km.HasFlag(KeyModifiers.Control) || km.HasFlag(KeyModifiers.Meta)) parts.Add("Ctrl");
            if (km.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
            if (km.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        }
        parts.Add(KeyName(gesture.Key, mac));
        return string.Join(mac ? "" : "+", parts);
    }

    private static string KeyName(Key key, bool mac) => key switch
    {
        >= Key.A and <= Key.Z => key.ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (key - Key.NumPad0))).ToString(),
        >= Key.F1 and <= Key.F24 => key.ToString(),
        Key.Back => mac ? "⌫" : "Del",
        Key.Delete => mac ? "⌦" : "Del",          // ⌦ forward delete
        Key.Enter => mac ? "↵" : "Enter",
        Key.Escape => "Esc",
        Key.Space => "Space",
        Key.Tab => "Tab",
        Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
        _ => Sign(key),
    };

    private static string Sign(Key key) => key switch
    {
        Key.OemPlus or Key.Add => "+",
        Key.OemMinus or Key.Subtract => "−",
        Key.OemComma => ",", Key.OemPeriod => ".",
        Key.OemOpenBrackets => "[", Key.OemCloseBrackets => "]",
        _ => key.ToString(),
    };
}

/// <summary>Turns a MenuItem's InputGesture into the platform spelling for the menu theme.</summary>
internal sealed class MenuGestureConverter : IValueConverter
{
    public static readonly MenuGestureConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => KeySpelling.Spell(value as KeyGesture);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
