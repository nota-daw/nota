// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One end of a mapping's range as a whole percentage (specs/154): dragged up and down like a
// knob, or typed after a double-click. Grey at rest; orange only while it is being set.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

internal sealed class PercentValue : Border, IInlineReadout
{
    internal const double TextSize = NotaType.Value;

    private readonly ValueField _field;
    private readonly TextBlock _number = new() { FontSize = TextSize, Foreground = NotaPalette.TextPrimary };
    private readonly TextBlock _unit = new() { FontSize = TextSize, Foreground = NotaPalette.TextTertiary, Text = NotaNum.Thin + "%" };
    private readonly ValueGrab _grab;
    private Point _last;
    private bool _live;

    public bool Dragging => _grab.Held;

    /// <summary>The number as shown, without its unit.</summary>
    public string Number => _number.Text ?? "";

    public PercentValue(ValueField field, string tip)
    {
        _field = field;
        _grab = new ValueGrab(this, () => _field.End?.Invoke());
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        Child = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _number, _unit } };
        ToolTip.SetTip(this, tip);
        ValueEntry.Attach(this, field, _number);
        Show();
    }

    // A double-click anywhere on it types, also on the unit.
    bool IInlineReadout.ReadoutAt(Point p) => true;

    internal static string Text(double norm) => NotaNum.Str(norm * 100, "0");

    /// <summary>Its end is being set, here or on the bar.</summary>
    public bool Live
    {
        set
        {
            if (_live == value) return;
            _live = value;
            _number.Foreground = value ? NotaPalette.AccentBright : NotaPalette.TextPrimary;
        }
    }

    public void Show() => _number.Text = Text(_field.Get());

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        double start = _field.Get();
        if (e.Handled || !_grab.Take(e, () => _field.Set(start))) return;
        _last = e.GetPosition(this);
        _field.Begin?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_grab.Held) return;
        var now = e.GetPosition(this);
        var (_, dy) = ValueDrag.Delta(_last, now);
        _last = now;
        if (dy != 0) _field.Set(Math.Clamp(_field.Get() + ValueDrag.Step(0, dy, 1, ValueDrag.IsFine(e.KeyModifiers)), 0, 1));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab.LetGo();
    }
}
