// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The row over the keys: Keys / Scale / Chords, key letters, velocity,
/// sustain and octave. What has no room leaves, letters first (<see cref="KeyboardStripFit"/>).</summary>
internal sealed class KeyboardStrip : Grid
{
    private static readonly string[] Modes = ["keys", "scale", "chords"];

    private readonly ControllerSession _session;
    private readonly Action _paintModes;
    private readonly TextBlock _key;
    private readonly WordToggle _letters;
    private readonly VelocityBar _velocity;
    private readonly SustainKey _sustain;
    private readonly OctaveKeys _octave;

    public KeyboardStrip(ControllerSession session, Action changed)
    {
        _session = session;
        Height = 24;
        ColumnDefinitions = new("Auto,*,Auto,Auto,Auto,Auto");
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
        _key = PlayControls.Caption("");
        Control[] row = [modes, _key, _letters = PlayControls.Letters(session, changed), _velocity = new(session.Typed), _sustain = new(session.Expression), _octave = new(session.Typed)];
        for (int column = 0; column < row.Length; column++)
        {
            SetColumn(row[column], column);
            row[column].VerticalAlignment = VerticalAlignment.Center;
            Children.Add(row[column]);
        }
        Sync();
    }

    public void Fit(KeyboardStripFit fit)
    {
        _letters.IsVisible = fit.Letters;
        _velocity.IsVisible = fit.Velocity;
        _sustain.IsVisible = fit.Sustain;
    }

    public void Sync()
    {
        _paintModes();
        bool named = _session.Playable && _session.Settings.Current.ControllerMode != "keys";
        _key.Text = named ? Loc.F("controller.in_key", Application.Midi.KeyChords.PlayedKey(_session.ProjectKey).Long) : "";
        _letters.Set(_session.Settings.Current.ControllerKeyLetters);
        _velocity.Sync();
        _octave.Sync();
    }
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
