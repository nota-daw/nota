// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.App.Input;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>What shapes the notes besides the keys (specs/151 US1, US5): each control stands in the
/// strip over the keys while there is room, and in the Perform tab otherwise.</summary>
internal static class PlayControls
{
    public static TextBlock Caption(string text) => new()
    {
        Text = text, FontSize = NotaType.Eyebrow, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    public static WordToggle Letters(ControllerSession session, Action changed) => new(Loc.T("controller.key_letters"), Loc.T("controller.key_letters_tip"), on =>
    {
        session.Settings.Current.ControllerKeyLetters = on;
        session.Settings.Save();
        changed();
    });
}

/// <summary>The octave that typed notes play, with its two arrows.</summary>
internal sealed class OctaveKeys : StackPanel
{
    private readonly TypedNotePlayer _typed;
    private readonly Button _down, _up;
    private readonly TextBlock _octave;

    public OctaveKeys(TypedNotePlayer typed)
    {
        _typed = typed;
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        _down = Stepper.Arrow(GlyphKind.Minus, "", () => typed.ShiftOctave(-1));
        _up = Stepper.Arrow(GlyphKind.Plus, "", () => typed.ShiftOctave(+1));
        Label(_down, Loc.T("controller.octave_down"), "notes.octaveDown");
        Label(_up, Loc.T("controller.octave_up"), "notes.octaveUp");
        _octave = new TextBlock { FontSize = NotaType.Value, MinWidth = 24, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Children.AddRange([PlayControls.Caption(Loc.T("controller.octave")), _down, _octave, _up]);
    }

    public void Sync()
    {
        _octave.Text = KeySurface.PitchName(KeySurface.OctaveStart(_typed.Octave));
        _down.IsEnabled = _typed.Octave > TypedNotePlayer.MinOctave;
        _up.IsEnabled = _typed.Octave < TypedNotePlayer.MaxOctave;
    }

    private static void Label(Button b, string text, string action)
    {
        AutomationProperties.SetName(b, text.IndexOf(" (", StringComparison.Ordinal) is > 0 and var i ? text[..i] : text);
        Input.Keys.SetTip(b, text, action);
    }
}

/// <summary>The velocity of typed notes, the keys and the pads.</summary>
internal sealed class VelocityBar : StackPanel
{
    private readonly TypedNotePlayer _typed;
    private readonly SliderTrack _bar;
    private readonly TextBlock _value;

    public VelocityBar(TypedNotePlayer typed)
    {
        _typed = typed;
        Orientation = Orientation.Horizontal;
        Spacing = 6;
        _bar = new SliderTrack { Width = 90, Reset = () => typed.SetVelocity(100) };
        _bar.Changed += n => typed.SetVelocity((int)Math.Round(1 + n * 126));
        _value = new TextBlock { FontSize = NotaType.Value, MinWidth = 22, VerticalAlignment = VerticalAlignment.Center };
        Children.AddRange([PlayControls.Caption(Loc.T("controller.velocity")), _bar, _value]);
        Input.Keys.SetTip(this, Loc.T("controller.velocity_tip"), "notes.velocityUp");
    }

    public void Sync()
    {
        if (!_bar.Dragging) _bar.Norm = (_typed.Velocity - 1) / 126.0;
        _value.Text = _typed.Velocity.ToString(NotaNum.Culture);
    }
}

/// <summary>Holds the notes until it is pressed again, as a pedal does. Lit like a transport key
/// while it is down.</summary>
internal sealed class SustainKey : ContentControl
{
    private readonly PlayExpression _expression;
    private readonly ControllerKey _key;

    public SustainKey(PlayExpression expression)
    {
        _expression = expression;
        VerticalAlignment = VerticalAlignment.Center;
        var word = new TextBlock { Text = Loc.T("common.sustain"), FontSize = NotaType.Body, Margin = new Thickness(9, 0) };
        Content = _key = new ControllerKey(word, Loc.T("common.sustain"), () => expression.SetSustain(!expression.Sustain)) { Height = 22 };
        ToolTip.SetTip(_key, Loc.T("controller.sustain_tip"));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _expression.Changed += Sync;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _expression.Changed -= Sync;
        base.OnDetachedFromVisualTree(e);
    }

    private void Sync()
    {
        _key.IsEnabled = _expression.TrackId > 0;
        _key.Light = _expression.Sustain ? KeyLight.Live : KeyLight.Off;
    }
}

/// <summary>The pitch wheel, which springs back, and the mod wheel, which stays (FR-012).</summary>
internal sealed class WheelPair : Grid
{
    private const double Column = 30;

    private readonly PlayExpression _expression;
    private readonly PerformWheel _pitch, _mod;
    private readonly TextBlock _bend, _depth;
    private readonly Action _letGo;

    public WheelPair(PlayExpression expression, double spacing)
    {
        _expression = expression;
        ColumnDefinitions = new($"{Column},{Column}");
        RowDefinitions = new("Auto,*,Auto");
        ColumnSpacing = spacing;
        RowSpacing = 3;
        HorizontalAlignment = HorizontalAlignment.Center;
        _pitch = Wheel(Loc.T("controller.pitch_wheel"), new PerformWheel { Default = 0.5, Springs = true, Norm = 0.5 });
        _mod = Wheel(Loc.T("controller.mod_wheel"), new PerformWheel());
        _pitch.ValueChanged += v => expression.SetBend(v * 2 - 1);
        _mod.ValueChanged += expression.SetMod;
        Touched(_pitch, PlayExpression.PitchWheel);
        Touched(_mod, PlayExpression.Modulation);
        (_bend, _depth) = (Value(), Value());
        var mod = _mod.EntryField(Loc.T("controller.mod_wheel"), NotaNum.Pct);
        ValueEntry.Attach(_mod, mod);
        _letGo = ValueKeys.Attach(_mod, mod);
        _letGo += ValueKeys.Attach(_pitch, _pitch.EntryField(Loc.T("controller.pitch_wheel"), NotaNum.Pct), springs: true);
        _letGo += _pitch.LetGo;
        _letGo += _mod.LetGo;
        Put(0, Loc.T("common.pitch"), _pitch, _bend);
        Put(1, Loc.T("controller.mod"), _mod, _depth);
    }

    private void Touched(PerformWheel wheel, int controller)
    {
        wheel.GestureBegin += () => _expression.Touch(controller, true);
        wheel.GestureEnd += () => _expression.Touch(controller, false);
    }

    internal PerformWheel Pitch => _pitch;
    internal PerformWheel Mod => _mod;

    private static PerformWheel Wheel(string name, PerformWheel wheel)
    {
        wheel.HorizontalAlignment = HorizontalAlignment.Center;
        wheel.VerticalAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetName(wheel, name);
        ToolTip.SetTip(wheel, name);
        ToolTip.SetPlacement(wheel, PlacementMode.Top);   // not over the other wheel, where it would take the press
        return wheel;
    }

    private static TextBlock Value() => new() { FontSize = NotaType.Eyebrow, Foreground = NotaPalette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center };

    private void Put(int column, string caption, Control wheel, Control value)
    {
        var name = PlayControls.Caption(caption);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        Control[] stack = [name, wheel, value];
        for (int row = 0; row < stack.Length; row++)
        {
            SetColumn(stack[row], column);
            SetRow(stack[row], row);
            Children.Add(stack[row]);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _expression.Changed += Sync;
        _expression.Left += _letGo;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _expression.Changed -= Sync;
        _expression.Left -= _letGo;
        _expression.Touch(PlayExpression.PitchWheel, false);
        _expression.Touch(PlayExpression.Modulation, false);
        base.OnDetachedFromVisualTree(e);
    }

    private void Sync()
    {
        IsEnabled = _expression.TrackId > 0;
        if (!_pitch.Dragging) _pitch.Norm = (_expression.Bend + 1) / 2;
        if (!_mod.Dragging) _mod.Norm = _expression.Mod;
        _bend.Text = NotaNum.Unit(_expression.Bend * 100, "+0;−0;0", "%");
        _depth.Text = NotaNum.Pct(_expression.Mod);
        _bend.Foreground = _depth.Foreground = IsEnabled ? NotaPalette.TextSecondary : NotaPalette.TextDisabled;
    }
}
