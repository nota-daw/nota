// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The number fields of the envelope's side panel (specs/146, #116, FR-022): drag up or down
// (Shift, Ctrl or ⌘ finely), or double-click to type. Each drag is heard while it lasts and is
// one undo step. An amount changes the selection and reads "no change" again afterwards; a
// reading shows what the selected points have.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Editing;

namespace Nota.App;

internal abstract class EnvelopeField : Border
{
    private readonly Func<ClipEnvelopeEditor?> _editor;
    private readonly TextBlock _text;
    private IBrush? _ink;
    private double _lastY;
    private bool _held;

    protected EnvelopeField(Func<ClipEnvelopeEditor?> editor)
    {
        _editor = editor;
        (Height, Background, CornerRadius) = (ClipEditorKit.FieldH, NotaPalette.Well, NotaRadius.Field);
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        _text = new TextBlock
        {
            FontSize = NotaType.Body, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Child = _text;
    }

    protected ClipEnvelopeEditor? Editor => _editor();
    public string Text => _text.Text ?? "";

    protected void Types(ValueField field) => ValueEntry.Attach(this, field, _text);

    protected void Show(string text)
    {
        _text.Text = text;
        var ink = !IsEffectivelyEnabled ? NotaPalette.TextDisabled : _held ? NotaPalette.AccentBright : NotaPalette.TextPrimary;
        if (!ReferenceEquals(ink, _ink)) _text.Foreground = _ink = ink;   // a value being typed hides this one's ink
    }

    /// <summary>Starts a drag. False when there is nothing to set.</summary>
    protected abstract bool Begin();
    /// <summary>The pointer went on: 1 is a whole knob's way up.</summary>
    protected abstract void Drag(double by, bool fine);
    /// <summary>The drag is over, before its undo step is written.</summary>
    protected virtual void Ended() { }

    protected void LetGo()
    {
        _held = false;
        Show(Text);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsEffectivelyEnabledProperty && _text is not null) Show(Text);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Begin()) return;
        (_held, _lastY) = (true, e.GetPosition(this).Y);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_held) return;
        double y = e.GetPosition(this).Y;
        bool fine = ValueDrag.IsFine(e.KeyModifiers);
        double by = ValueDrag.Step(0, _lastY - y, 1, fine);
        _lastY = y;
        if (by != 0) Drag(by, fine);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_held) return;
        LetGo();
        Ended();
        Editor?.EndAmount();
        e.Pointer.Capture(null);
    }

    // As on the canvas: the release, if there is one, gets its turn first.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_held) Dispatcher.UIThread.Post(() =>
        {
            if (!_held) return;
            LetGo();
            Editor?.Cancel();
        });
    }
}

/// <summary>How much to stretch, tilt or scale.</summary>
internal sealed class EnvelopeAmountField : EnvelopeField
{
    private readonly EnvelopeAmount _what;
    private readonly double _rest, _min, _max;
    private readonly Func<double, string> _says;
    private double _value, _exact;   // whole percent, and where the drag really is

    public EnvelopeAmountField(Func<ClipEnvelopeEditor?> editor, EnvelopeAmount what, string name, double rest, double min, double max, Func<double, string> says)
        : base(editor)
    {
        (_what, _rest, _min, _max, _says) = (what, rest, min, max, says);
        Types(new ValueField(name, () => (_value - _min) / (_max - _min), n => _says(_min + n * (_max - _min)),
            n => Put(_min + n * (_max - _min)), () => Editor?.BeginAmount(), () => Editor?.EndAmount()) { After = Rest });
        Rest();
    }

    /// <summary>Reads "no change" again.</summary>
    public void Rest()
    {
        LetGo();
        Show(_says(_value = _rest));
    }

    private void Put(double value)
    {
        Show(_says(_value = Math.Clamp(Math.Round(value, 2), _min, _max)));
        Editor?.SetAmount(_what, _value);
    }

    protected override bool Begin()
    {
        _exact = _rest;
        return Editor?.BeginAmount() == true;
    }

    protected override void Drag(double by, bool fine)
    {
        _exact = Math.Clamp(_exact + by * (_what == EnvelopeAmount.Tilt ? 1 : 2), _min, _max);
        if (Math.Abs(_exact - _value) >= 0.005) Put(_exact);
    }

    protected override void Ended() => Rest();
}

/// <summary>A setting of what will be put in, from 0 to 1. The envelope itself does not change.</summary>
internal sealed class EnvelopeOptionField : EnvelopeField
{
    private readonly Func<double> _get;
    private readonly Action<double> _set;
    private double _exact;

    public EnvelopeOptionField(Func<ClipEnvelopeEditor?> editor, string name, Func<double> get, Func<double, string> says, Action<double> set) : base(editor)
    {
        (_get, _set) = (get, set);
        Types(new ValueField(name, get, says, set) { After = Ended });
    }

    public void Reads(string text) => Show(text);

    protected override bool Begin()
    {
        _exact = _get();
        return true;
    }

    protected override void Drag(double by, bool fine) => _set(_exact = Math.Clamp(_exact + by, 0, 1));

    // Esc drops the preview that the setting shows.
    protected override void Ended() => Editor?.TakeKeys();
}

/// <summary>What the selected points have: one reading, or the lowest and the highest.</summary>
internal sealed class EnvelopeReadingField : EnvelopeField
{
    /// <summary>What a drag of this length makes of the points it started from.</summary>
    public delegate EnvelopeChange Dragged(ClipEnvelopeEditor editor, EnvelopeItem[] items, double by, bool fine);

    private readonly Dragged _drag;
    private double _by;

    /// <param name="type">Takes a typed text.</param>
    public EnvelopeReadingField(Func<ClipEnvelopeEditor?> editor, string name, Dragged drag, Action<ClipEnvelopeEditor, string> type) : base(editor)
    {
        _drag = drag;
        Types(new ValueField(name, () => 0, _ => Text, _ => { }) { CommitTyped = typed => { if (Editor is { } on) type(on, typed); } });
    }

    public void Reads(string text) => Show(text);

    protected override bool Begin()
    {
        _by = 0;
        return Editor?.BeginAmount(alone: true) == true;
    }

    protected override void Drag(double by, bool fine)
    {
        _by += by;
        if (Editor is { } editor) editor.SetAmount(items => _drag(editor, items, _by, fine));
    }
}
