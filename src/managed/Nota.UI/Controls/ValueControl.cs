// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What every value control has: the value and what it may be, its label, its text, and the hold while it is
// dragged. How a drag moves the value and how it is drawn stays with each control.
//
// A control with a Label takes care of typing, its menu and its read-out itself. One without is wired by its
// owner through ValueEntry, as Nota's device cards do.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;

namespace Nota.UI;

/// <summary>A control that sets one number. Drag it up or down; hold Shift for fine steps. With a
/// <see cref="Label"/>, a double-click restores the default, Alt-click types a value and a right-click
/// opens a menu with both.</summary>
public abstract class ValueControl : Control
{
    /// <summary>The value.</summary>
    public static readonly DirectProperty<ValueControl, double> ValueProperty = AvaloniaProperty.RegisterDirect<ValueControl, double>(
        nameof(Value), c => c.Value, (c, v) => c.Value = v, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The value a double-click restores.</summary>
    public static readonly DirectProperty<ValueControl, double> DefaultProperty = AvaloniaProperty.RegisterDirect<ValueControl, double>(
        nameof(Default), c => c.Default, (c, v) => c.Default = v, double.NaN);

    /// <summary>What the value is called.</summary>
    public static readonly DirectProperty<ValueControl, string?> LabelProperty = AvaloniaProperty.RegisterDirect<ValueControl, string?>(
        nameof(Label), c => c.Label, (c, v) => c.Label = v);

    /// <summary>How the value is written.</summary>
    public static readonly DirectProperty<ValueControl, string?> StringFormatProperty = AvaloniaProperty.RegisterDirect<ValueControl, string?>(
        nameof(StringFormat), c => c.StringFormat, (c, v) => c.StringFormat = v);

    /// <summary>The text beside the control that shows the value.</summary>
    public static readonly DirectProperty<ValueControl, TextBlock?> ReadoutProperty = AvaloniaProperty.RegisterDirect<ValueControl, TextBlock?>(
        nameof(Readout), c => c.Readout, (c, v) => c.Readout = v);

    /// <summary>Drawn as inactive.</summary>
    public static readonly DirectProperty<ValueControl, bool> IsDimProperty = AvaloniaProperty.RegisterDirect<ValueControl, bool>(
        nameof(IsDim), c => c.IsDim, (c, v) => c.IsDim = v);

    private protected double _value, _min, _max = 1;
    private protected bool _dim, _hover;
    private protected readonly ValueGrab _grab;
    private double _asked;   // the value as it was given, for a range that is set after it
    private bool _loading;
    private double _default = double.NaN;
    private string? _label, _stringFormat;
    private Func<double, string>? _format;
    private TextBlock? _readout;

    private protected ValueControl() => _grab = new ValueGrab(this, LetGone);

    /// <summary>The value. Setting it does not raise <see cref="ValueChanged"/>.</summary>
    public double Value
    {
        get => _value;
        set
        {
            if (double.IsNaN(value)) return;
            _asked = value;
            Put(Limit(value));
        }
    }

    /// <summary>The value a double-click restores; NaN for none.</summary>
    public double Default { get => _default; set => SetAndRaise(DefaultProperty, ref _default, value); }

    /// <summary>What the value is called: the heading of its menu and its name for a screen reader.</summary>
    public string? Label
    {
        get => _label;
        set
        {
            if (!SetAndRaise(LabelProperty, ref _label, value)) return;
            AutomationProperties.SetName(this, value);
            TakeTyping();
        }
    }

    /// <summary>How the value is written, as a .NET number format: "0.0 dB", or "0 %" for a value from 0 to 1.</summary>
    public string? StringFormat
    {
        get => _stringFormat;
        set { if (SetAndRaise(StringFormatProperty, ref _stringFormat, value)) Rewritten(); }
    }

    /// <summary>Writes the value where <see cref="StringFormat"/> cannot say it. It must only format.</summary>
    public Func<double, string>? Format { get => _format; set { _format = value; Rewritten(); } }

    /// <summary>A text block that the control keeps at its value; a double-click on it types one.</summary>
    [ResolveByName]
    public TextBlock? Readout
    {
        get => _readout;
        set { if (SetAndRaise(ReadoutProperty, ref _readout, value)) { if (_typing) ValueEntry.MoveReadout(this, value); else TakeTyping(); Written(); } }
    }

    /// <summary>Drawn as inactive while it still takes input, for a part of a device that is switched off.</summary>
    public bool IsDim { get => _dim; set { if (SetAndRaise(IsDimProperty, ref _dim, value)) { InvalidateVisual(); Dimmed(); } } }

    /// <summary>Whether the user holds it now. Do not overwrite the value from elsewhere meanwhile.</summary>
    public bool Dragging => _grab.Held;

    /// <summary>The user changed the value; the argument is the new one.</summary>
    public event Action<double>? ValueChanged;

    /// <summary>The user starts to change the value.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has finished changing the value.</summary>
    public event EventHandler? ChangeCompleted;

    internal event Action? GestureBegin;
    internal event Action? GestureEnd;

    private protected void Begin() { GestureBegin?.Invoke(); ChangeStarted?.Invoke(this, EventArgs.Empty); }

    private protected void End() { GestureEnd?.Invoke(); ChangeCompleted?.Invoke(this, EventArgs.Empty); }

    /// <summary>A hold ended.</summary>
    private protected virtual void LetGone() { InvalidateVisual(); End(); }

    /// <summary>The value was set, by hand or not, also to what it already was.</summary>
    private protected virtual void Written()
    {
        if (_readout is { } text) text.Text = TextOf(_value);
    }

    private protected virtual void Dimmed() { }

    private void Rewritten() { InvalidateVisual(); Written(); }

    /// <summary>Change the value by hand to one within the range.</summary>
    private protected void Move(double value)
    {
        _asked = value;
        SetAndRaise(ValueProperty, ref _value, value);
        InvalidateVisual();
        ValueChanged?.Invoke(_value);
        Written();
    }

    /// <summary>One change by hand that is not a drag.</summary>
    private protected void InOne(Action change) { Begin(); change(); End(); }

    private void Put(double value)
    {
        SetAndRaise(ValueProperty, ref _value, value);
        InvalidateVisual();
        Written();
    }

    // While XAML loads, the range may come after the value.
    private double Limit(double value) => _loading ? value : Math.Clamp(value, _min, Math.Max(_min, _max));

    private protected void RangeChanged() => Put(Limit(_asked));

    /// <inheritdoc/>
    public override void BeginInit() { base.BeginInit(); _loading = true; }

    /// <inheritdoc/>
    public override void EndInit() { _loading = false; RangeChanged(); base.EndInit(); }

    // ---- text and typing --------------------------------------------------------------------

    private protected bool HasText => _format is not null || _stringFormat is not null;

    private protected string TextOf(double value) => _format?.Invoke(value) ?? value.ToString(_stringFormat ?? "0.##", NotaNum.Culture);

    /// <summary>Where a value stands on the control's travel, 0 to 1.</summary>
    private protected virtual double PlaceOf(double value) => _max > _min ? (value - _min) / (_max - _min) : 0;

    /// <summary>The value at a place on the travel.</summary>
    private protected virtual double ValueAt(double place) => _min + place * (_max - _min);

    /// <summary>Set the value by hand, by typing or a reset.</summary>
    private protected abstract void SetByHand(double value);

    private protected virtual ValueField LabelledField() => new(_label ?? "", () => PlaceOf(_value), n => TextOf(ValueAt(n)), n => SetByHand(ValueAt(n)), Begin, End)
    {
        NameNow = () => _label ?? "",
        DefaultNow = () => double.IsNaN(_default) ? null : Math.Clamp(PlaceOf(_default), 0, 1),
    };

    private bool _typing;   // the entry is the one made here, not one the app attached

    private void TakeTyping()
    {
        if (_label is null || TopLevel.GetTopLevel(this) is null || ValueEntry.IsAttached(this)) return;
        ValueEntry.Attach(this, LabelledField(), _readout);
        _typing = true;
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TakeTyping();
    }

    // ---- the pointer ------------------------------------------------------------------------

    /// <summary>Whether a press was a double-click or an Alt-click that restored the default. A ValueEntry takes
    /// those first; this is for a control without one.</summary>
    private protected bool ResetBy(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || double.IsNaN(_default)
            || (e.ClickCount != 2 && (e.KeyModifiers & KeyModifiers.Alt) == 0)) return false;
        InOne(() => SetByHand(_default));
        return e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();   // ValueEntry opens the menu

    /// <inheritdoc/>
    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); _hover = true; InvalidateVisual(); }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = false; InvalidateVisual(); }
}

/// <summary>A value control whose range the app chooses.</summary>
public abstract class RangedValueControl : ValueControl
{
    /// <summary>The lowest value.</summary>
    public static readonly DirectProperty<RangedValueControl, double> MinimumProperty = AvaloniaProperty.RegisterDirect<RangedValueControl, double>(
        nameof(Minimum), c => c.Minimum, (c, v) => c.Minimum = v);

    /// <summary>The highest value.</summary>
    public static readonly DirectProperty<RangedValueControl, double> MaximumProperty = AvaloniaProperty.RegisterDirect<RangedValueControl, double>(
        nameof(Maximum), c => c.Maximum, (c, v) => c.Maximum = v, 1);

    private protected RangedValueControl() { }

    /// <summary>The lowest value.</summary>
    public double Minimum { get => _min; set { if (SetAndRaise(MinimumProperty, ref _min, value)) RangeChanged(); } }

    /// <summary>The highest value.</summary>
    public double Maximum { get => _max; set { if (SetAndRaise(MaximumProperty, ref _max, value)) RangeChanged(); } }
}
