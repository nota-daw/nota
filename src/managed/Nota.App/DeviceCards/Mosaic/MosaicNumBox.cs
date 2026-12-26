// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Nota.App;

/// <summary>A small number on Nota Mosaic's card: drag it up or down (Shift: finer), turn the wheel over it,
/// double-click for its default. Esc during a drag puts back what it started from.</summary>
internal sealed class MosaicNumBox : Border
{
    private readonly TextBlock _label;
    private readonly Func<string> _text;
    private readonly Action<int> _step;
    private readonly Action? _reset, _done;
    private readonly Func<Action> _begin;
    private readonly Action _shown;
    private readonly ValueGrab _grab;
    private double _y, _rest;

    /// <param name="begin">Runs before a change, and gives the way back to what was there.</param>
    /// <param name="shown">Runs after each step, to draw the rest of the card.</param>
    /// <param name="done">Runs once a change is over, also one that was taken back.</param>
    public MosaicNumBox(TextBlock label, Func<string> text, Action<int> step, Action? reset, Func<Action> begin, Action shown, Action? done)
    {
        (_label, _text, _step, _reset, _begin, _shown, _done) = (label, text, step, reset, begin, shown, done);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        (Height, CornerRadius, BorderThickness, Padding) = (17, NotaRadius.Cell, new Thickness(1), new Thickness(4, 0));
        (BorderBrush, Background, Child) = (NotaPalette.BorderDefault, NotaPalette.BgSunken, label);
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        _grab = new ValueGrab(this, () => { _done?.Invoke(); Show(); });
        Sync();
    }

    /// <summary>Show the value as it is now, unless the hand is on it.</summary>
    public void Sync() { if (!_grab.Held) _label.Text = _text(); }

    private void Show() { _label.Text = _text(); _shown(); }

    private void Once(Action change) { _begin(); change(); _done?.Invoke(); Show(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_reset is not null && !_grab.Held && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0))
        {
            Once(_reset);
            e.Handled = true;
            return;
        }
        Action? back = null;
        if (!_grab.Take(e, () => back?.Invoke())) return;
        back = _begin();
        (_y, _rest) = (e.GetPosition(this).Y, 0);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_grab.Held) return;
        double y = e.GetPosition(this).Y;
        _rest += (_y - y) / (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 12.0 : 4.0);
        _y = y;
        int n = (int)Math.Truncate(_rest);
        if (n == 0) return;
        _rest -= n;
        _step(n);
        Show();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab.LetGo();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (WheelInput.Step(e, this) is not { } s) return;
        e.Handled = true;
        if (s != 0 && !_grab.Held) Once(() => _step(s));
    }
}
