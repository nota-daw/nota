// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace Nota.App.OnScreenController;

/// <summary>Turns a knob or a wheel from the computer keyboard (specs/151 FR-028): Tab goes to it, the
/// up and right arrows raise the value, down and left lower it, with Shift in fine steps, and Delete
/// brings the default back. Each press is one gesture, as a drag is.</summary>
internal static class ValueKeys
{
    private const double Step = 0.02, Fine = 0.0025, Bend = 0.1;

    /// <param name="springs">The value goes back to its default when the key is let go.</param>
    public static void Attach(Control control, ValueField field, bool springs = false)
    {
        bool held = false;
        control.Focusable = true;
        control.FocusAdorner = new FuncTemplate<Control>(() => new Border
        {
            BorderBrush = NotaPalette.TextPrimary, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(NotaRadius.CellValue),
        });
        control.KeyDown += (_, e) =>
        {
            if (e.Handled || (e.KeyModifiers & ~KeyModifiers.Shift) != 0) return;
            int way = e.Key switch { Key.Up or Key.Right => 1, Key.Down or Key.Left => -1, _ => 0 };
            bool back = e.Key == Key.Delete && !springs && field.CurrentDefault is not null;
            if (way == 0 && !back) return;
            e.Handled = true;
            double step = springs ? Bend : e.KeyModifiers == KeyModifiers.Shift ? Fine : Step;
            double to = back ? field.CurrentDefault!.Value : Math.Clamp(field.Get() + way * step, 0, 1);
            if (!held) field.Begin?.Invoke();
            held = springs;
            field.Set(to);
            if (!held) field.End?.Invoke();
        };
        control.KeyUp += (_, e) =>
        {
            if (!held || e.Key is not (Key.Up or Key.Right or Key.Down or Key.Left)) return;
            e.Handled = true;
            LetGo();
        };
        control.LostFocus += (_, _) => LetGo();
        control.DetachedFromVisualTree += (_, _) => LetGo();

        void LetGo()
        {
            if (!held) return;
            held = false;
            field.Set(field.Default ?? 0);
            field.End?.Invoke();
        }
    }
}
