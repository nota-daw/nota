// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Nota.App.OnScreenController;

/// <summary>What the strip over the keys and the place beside them have lost at this size (FR-023):
/// the wheels, octave, velocity, sustain and key letters.</summary>
internal sealed class PerformSection : Border
{
    private const double WheelsGap = 16, Gap = 14, RowGap = 10;

    private readonly ControllerSession _session;
    private readonly OctaveKeys _octave;
    private readonly VelocityBar _velocity;
    private readonly WordToggle _letters;

    public PerformSection(ControllerSession session, Action changed)
    {
        _session = session;
        Wheels = new WheelPair(session.Expression, WheelsGap);
        _octave = new(session.Typed);
        _velocity = new(session.Typed);
        _letters = PlayControls.Letters(session, changed);
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new SustainKey(session.Expression), _letters } };
        var column = new StackPanel { Spacing = RowGap, VerticalAlignment = VerticalAlignment.Center, Children = { _octave, _velocity, words } };
        Grid.SetColumn(column, 1);
        Child = new Grid { ColumnDefinitions = new("Auto,Auto"), ColumnSpacing = Gap, HorizontalAlignment = HorizontalAlignment.Center, Children = { Wheels, column } };
    }

    internal WheelPair Wheels { get; }

    public void Sync()
    {
        _octave.Sync();
        _velocity.Sync();
        _letters.Set(_session.Settings.Current.ControllerKeyLetters);
    }
}
