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

/// <summary>The row over the keys: Keys / Scale / Chords, key letters, velocity and octave. What
/// has no room leaves, letters first (<see cref="KeyboardStripFit"/>).</summary>
internal sealed class KeyboardStrip : Grid
{
    private static readonly string[] Modes = ["keys", "scale", "chords"];

    private readonly ControllerSession _session;
    private readonly Action _paintModes;
    private readonly TextBlock _key, _velocity, _octave;
    private readonly Control _velocityGroup;
    private readonly WordToggle _letters;
    private readonly SliderTrack _bar;
    private readonly Button _down, _up;

    public KeyboardStrip(ControllerSession session, Action changed)
    {
        _session = session;
        Height = 24;
        ColumnDefinitions = new("Auto,*,Auto,Auto,Auto");
        ColumnSpacing = 10;
        var settings = session.Settings;

        var modes = DeviceCardKit.Segments([Loc.T("controller.mode_keys"), Loc.T("controller.mode_scale"), Loc.T("controller.mode_chords")],
            () => Math.Max(0, Array.IndexOf(Modes, settings.Current.ControllerMode)), i =>
            {
                session.ReleaseAll();
                settings.Current.ControllerMode = Modes[i];
                settings.Save();
                changed();
            }, out _paintModes, dim: () => !session.Playable, padX: 9, fontSize: NotaType.Caption);
        _key = Caption("");

        _letters = new WordToggle(Loc.T("controller.key_letters"), Loc.T("controller.key_letters_tip"), on =>
        {
            settings.Current.ControllerKeyLetters = on;
            settings.Save();
            changed();
        });

        _bar = new SliderTrack { Width = 90, Reset = () => session.Typed.SetVelocity(100) };
        _bar.Changed += n => session.Typed.SetVelocity((int)Math.Round(1 + n * 126));
        _velocity = new TextBlock { FontSize = NotaType.Value, MinWidth = 22, VerticalAlignment = VerticalAlignment.Center };
        _velocityGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Children = { Caption(Loc.T("controller.velocity")), _bar, _velocity },
        };
        Input.Keys.SetTip(_velocityGroup, Loc.T("controller.velocity_tip"), "notes.velocityUp");

        _down = Stepper.Arrow(GlyphKind.Minus, "", () => session.Typed.ShiftOctave(-1));
        _up = Stepper.Arrow(GlyphKind.Plus, "", () => session.Typed.ShiftOctave(+1));
        Label(_down, Loc.T("controller.octave_down"), "notes.octaveDown");
        Label(_up, Loc.T("controller.octave_up"), "notes.octaveUp");
        _octave = new TextBlock { FontSize = NotaType.Value, MinWidth = 24, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var octave = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { Caption(Loc.T("controller.octave")), _down, _octave, _up } };

        Place(modes, 0);
        Place(_key, 1);
        Place(_letters, 2);
        Place(_velocityGroup, 3);
        Place(octave, 4);
        Sync();
    }

    public void Fit(KeyboardStripFit fit)
    {
        _letters.IsVisible = fit.Letters;
        _velocityGroup.IsVisible = fit.Velocity;
    }

    public void Sync()
    {
        _paintModes();
        var typed = _session.Typed;
        bool named = _session.Playable && _session.Settings.Current.ControllerMode != "keys";
        _key.Text = named ? Loc.F("controller.in_key", Application.Midi.KeyChords.PlayedKey(_session.ProjectKey).Long) : "";
        _letters.Set(_session.Settings.Current.ControllerKeyLetters);
        if (!_bar.Dragging) _bar.Norm = (typed.Velocity - 1) / 126.0;
        _velocity.Text = typed.Velocity.ToString(NotaNum.Culture);
        _octave.Text = KeySurface.PitchName(KeySurface.OctaveStart(typed.Octave));
        _down.IsEnabled = typed.Octave > TypedNotePlayer.MinOctave;
        _up.IsEnabled = typed.Octave < TypedNotePlayer.MaxOctave;
    }

    private void Place(Control c, int column)
    {
        SetColumn(c, column);
        c.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(c);
    }

    private static void Label(Button b, string text, string action)
    {
        AutomationProperties.SetName(b, Shortcutless(text));
        Input.Keys.SetTip(b, text, action);
    }

    private static string Shortcutless(string text) => text.IndexOf(" (", StringComparison.Ordinal) is > 0 and var i ? text[..i] : text;

    private static TextBlock Caption(string text) => new()
    {
        Text = text, FontSize = NotaType.Eyebrow, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
}

/// <summary>A word that is on or off: the soft tint when on.</summary>
internal sealed class WordToggle : Avalonia.Controls.Primitives.ToggleButton
{
    protected override Type StyleKeyOverride => typeof(Avalonia.Controls.Primitives.ToggleButton);

    public WordToggle(string text, string tip, Action<bool> picked)
    {
        Classes.Add("seg");
        Content = text;
        ToolTip.SetTip(this, tip);
        Click += (_, _) => picked(IsChecked == true);
    }

    public void Set(bool on) => IsChecked = on;
}
