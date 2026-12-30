// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A numeric field that edits by vertical drag or double-click-to-type
// (HANDOFF §4: "all numerics editable by drag (vertical) and double-click-type;
// mono font keeps width stable"). Shows a mono read-out; drag up/down nudges the
// value, double-click swaps in a flat text box that commits on Enter / blur. The typed text
// goes through the shared value parser (ValueText: sign, decimal comma, fractions) and is
// written as one gesture, so it is one undo step like a drag (specs/035).

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A number that is dragged up or down, or typed after a double-click.</summary>
public sealed class DragNumber : UserControl, IInlineReadout
{
    /// <summary>The number.</summary>
    public static readonly DirectProperty<DragNumber, double> ValueProperty = AvaloniaProperty.RegisterDirect<DragNumber, double>(
        nameof(Value), c => c.Value, (c, v) => c.Value = v, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The lowest number.</summary>
    public static readonly DirectProperty<DragNumber, double> MinimumProperty = AvaloniaProperty.RegisterDirect<DragNumber, double>(
        nameof(Minimum), c => c.Minimum, (c, v) => c.Minimum = v);

    /// <summary>The highest number.</summary>
    public static readonly DirectProperty<DragNumber, double> MaximumProperty = AvaloniaProperty.RegisterDirect<DragNumber, double>(
        nameof(Maximum), c => c.Maximum, (c, v) => c.Maximum = v, 100);

    /// <summary>The number that the menu restores.</summary>
    public static readonly DirectProperty<DragNumber, double> DefaultProperty = AvaloniaProperty.RegisterDirect<DragNumber, double>(
        nameof(Default), c => c.Default, (c, v) => c.Default = v, double.NaN);

    /// <summary>What the number is called.</summary>
    public static readonly DirectProperty<DragNumber, string?> LabelProperty = AvaloniaProperty.RegisterDirect<DragNumber, string?>(
        nameof(Label), c => c.Label, (c, v) => c.Label = v);

    /// <summary>How the number is written.</summary>
    public static readonly DirectProperty<DragNumber, string> StringFormatProperty = AvaloniaProperty.RegisterDirect<DragNumber, string>(
        nameof(StringFormat), c => c.StringFormat, (c, v) => c.StringFormat = v, "0");

    private readonly TextBlock _display = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _editor;
    private double _min, _max = 100, _step = 1, _dragSnap;
    private string _format = "0";
    private double _value, _asked, _default = double.NaN;   // _asked: as it was given, for a range that is set after it
    private string? _label;
    private bool _loading;
    private readonly ValueGrab _grab;
    private bool _editing;
    private double _startY, _startValue;

    /// <summary>The user changed the number; the argument is the new one.</summary>
    public event Action<double>? ValueChanged;

    /// <summary>The user starts to change the number.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has finished changing the number.</summary>
    public event EventHandler? ChangeCompleted;

    /// <summary>A drag starts / ends — callers bracket an undo group or automation write.</summary>
    internal event Action? GestureBegin;
    internal event Action? GestureEnd;

    private void Begin() { GestureBegin?.Invoke(); ChangeStarted?.Invoke(this, EventArgs.Empty); }
    private void End() { GestureEnd?.Invoke(); ChangeCompleted?.Invoke(this, EventArgs.Empty); }

    /// <summary>A number from 0 to 100, at 0.</summary>
    public DragNumber()
    {
        _grab = new ValueGrab(this, End);
        _display.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        _display.BindResource(TextBlock.ForegroundProperty, "Brush.TextPrimary");

        _editor = new TextBox
        {
            Classes = { "value" }, IsVisible = false,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        _editor.Bind(FontSizeProperty, _display.GetObservable(TextBlock.FontSizeProperty));
        _editor.Bind(FontWeightProperty, _display.GetObservable(TextBlock.FontWeightProperty));
        _editor.BindResource(TextBox.FontFamilyProperty, "Font.Measure");
        _editor.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitEditor(); else if (e.Key == Key.Escape) CancelEditor(); };
        _editor.LostFocus += (_, _) => CommitEditor();

        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        Content = new Panel { Children = { _display, _editor } };
        Refresh();
    }

    internal DragNumber(double value, double min, double max, double step, string format = "0", double fontSize = 12, double dragSnap = 0) : this()
    {
        (_min, _max, _step, _format, _dragSnap) = (min, max, step, format, dragSnap);
        _display.FontSize = fontSize;
        if (fontSize >= NotaType.Readout) _display.FontWeight = FontWeight.Medium;   // a toolbar value: 17 / 500
        Value = value;
    }

    /// <summary>The number. Setting it does not raise <see cref="ValueChanged"/>.</summary>
    public double Value
    {
        get => _value;
        set { if (!double.IsNaN(value)) { _asked = value; Put(Limit(value)); } }
    }

    /// <summary>The lowest number.</summary>
    public double Minimum { get => _min; set { if (SetAndRaise(MinimumProperty, ref _min, value)) Put(Limit(_asked)); } }

    /// <summary>The highest number.</summary>
    public double Maximum { get => _max; set { if (SetAndRaise(MaximumProperty, ref _max, value)) Put(Limit(_asked)); } }

    /// <summary>The number that the menu restores; NaN for none.</summary>
    public double Default { get => _default; set => SetAndRaise(DefaultProperty, ref _default, value); }

    /// <summary>What the number is called: its name for a screen reader and the heading of its menu. Without it there
    /// is no menu.</summary>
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

    /// <summary>How the number is written, as a .NET number format: "0.00", "0.0 dB".</summary>
    public string StringFormat { get => _format; set { if (SetAndRaise(StringFormatProperty, ref _format, value)) Refresh(); } }

    /// <summary>What one pixel of a drag adds.</summary>
    public double Step { get => _step; set => _step = value; }

    /// <summary>Above 0, a drag stops only at multiples of this. Typing stays exact.</summary>
    public double DragSnap { get => _dragSnap; set => _dragSnap = value; }

    /// <summary>Whether the user drags it now.</summary>
    public bool Dragging => _grab.Held;

    private double Limit(double value) => _loading ? value : Math.Clamp(value, _min, Math.Max(_min, _max));

    private void Put(double value) { SetAndRaise(ValueProperty, ref _value, value); Refresh(); }

    /// <inheritdoc/>
    public override void BeginInit() { base.BeginInit(); _loading = true; }

    /// <inheritdoc/>
    public override void EndInit() { _loading = false; Put(Limit(_asked)); base.EndInit(); }

    bool IInlineReadout.ReadoutAt(Point p) => true;

    // With a label ValueEntry takes the double-click and gives the menu.
    private void TakeTyping()
    {
        if (_label is null || TopLevel.GetTopLevel(this) is null || ValueEntry.IsAttached(this)) return;
        double Place(double v) => _max > _min ? (v - _min) / (_max - _min) : 0;
        double At(double n) => _min + n * (_max - _min);
        ValueEntry.Attach(this, new ValueField(_label, () => Place(_value), n => Written(At(n)), n => Drag(At(n)), Begin, End)
        {
            NameNow = () => _label ?? "",
            DefaultNow = () => double.IsNaN(_default) ? null : Math.Clamp(Place(_default), 0, 1),
            CommitTyped = CommitExact,   // a fraction that the format does not show still counts
        }, _display);
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TakeTyping();
    }

    /// <summary>Shown instead of the number when the value sits at the bottom of the range —
    /// "−∞" for a gain whose floor means silence. Typing it ("-inf") lands there too.</summary>
    public string? FloorText { get => _floorText; set { _floorText = value; Refresh(); } }
    private string? _floorText;

    private string Shown => Written(_value);

    private string Written(double value) => _floorText is { } floor && value <= _min ? floor : value.ToString(_format, NotaNum.Culture);

    private void Refresh() => _display.Text = Shown;

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        ControlMark.Draw(context, this);   // automated / overridden (specs/138)
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (_editing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) { BeginEditor(); e.Handled = true; return; }
        if (!_grab.Take(e, () => Drag(_startValue))) return;
        _startY = e.GetPosition(this).Y;
        _startValue = _value;
        Begin();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double dy = _startY - e.GetPosition(this).Y;   // up = increase
        double v = _startValue + dy * _step;
        if (_dragSnap > 0)
        {
            // Hold a typed-in fraction until the drag has travelled half a snap, so a
            // click's jitter doesn't round it away.
            if (Math.Abs(dy * _step) < _dragSnap / 2) return;
            v = Math.Round(v / _dragSnap) * _dragSnap;
        }
        Drag(Math.Clamp(v, _min, _max));
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    private void Move(double v) { _asked = v; Put(v); }

    private void Drag(double v)
    {
        if (Math.Abs(v - _value) < 1e-9) return;
        Move(v); ValueChanged?.Invoke(_value);
    }

    /// <summary>Open the type-in box, as a double-click does.</summary>
    internal void BeginEdit() { if (!_editing) BeginEditor(); }

    private void BeginEditor()
    {
        _editing = true;
        _editor.Text = Shown;
        _editor.IsVisible = true;
        _display.IsVisible = false;
        _editor.Focus();
        _editor.SelectAll();
    }

    private void CommitEditor()
    {
        if (!_editing) return;
        _editing = false;
        _editor.IsVisible = false;
        _display.IsVisible = true;
        CommitExact(_editor.Text ?? "");
    }

    private void CommitExact(string typed)
    {
        // The field's own unit: a number typed with a unit word ("12ms") keeps the number as written.
        if (ValueText.Read(typed, out double mul, out _) is not { } read || double.IsNaN(read)) return;
        double v = Math.Clamp(read / mul / FormatScale(), _min, _max);
        if (Math.Abs(v - _value) < 1e-12) return;
        Begin();   // before the value moves, so an app can still save the old one for undo
        Move(v);
        ValueChanged?.Invoke(_value);
        End();
    }

    // A percent format writes 0.5 as 50.
    private double FormatScale()
        => ValueText.Read(100.0.ToString(_format, NotaNum.Culture), out double mul, out _) is { } shown && shown / mul / 100 is var scale
           && scale is 100 or 1000 ? scale : 1;

    private void CancelEditor()
    {
        _editing = false;
        _editor.IsVisible = false;
        _display.IsVisible = true;
    }
}
