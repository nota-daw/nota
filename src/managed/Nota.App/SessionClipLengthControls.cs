// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>The Session controls that set a MIDI slot's loop length (#315, specs/144): the
/// inspector's Length field and the slot menu's Double / Halve length. Every change is one
/// engine edit, so one undo step; <c>refresh</c> redraws the slot afterwards.</summary>
internal static class SessionClipLengthControls
{
    // The Length presets: 1 and 2 beats, then 1 to 64 bars of the project's meter.
    private static IEnumerable<(double Beats, string Label)> Presets()
    {
        foreach (double b in SessionClipLength.Presets(Meter.BeatsPerBar)) yield return (b, SessionView.FormatLength(b));
    }

    private static bool Apply(Session session, Track track, int scene, double beats, Action refresh)
    {
        if (!track.IsAvailable || !SessionClipLength.InRange(beats, Meter.BeatsPerBar)) return false;
        try { session.SetSlotLength(track, scene, beats); }
        catch (EngineException) { return false; }
        refresh();
        return true;
    }

    /// <summary>The inspector's Length: the well drags by a beat (Shift: a 16th) and takes a
    /// typed bars.beats.16ths on double-click, as the clip editor's Length does; the chevron
    /// beside it opens the presets.</summary>
    internal static Control Field(Session session, Track track, int scene, Action refresh)
    {
        double Current() => track.IsAvailable ? session.GetSlotLength(track, scene) : 0;
        var field = new ClipBeatField(Current, SessionView.FormatLength, t => BeatText.ParseDuration(t, Meter.BeatsPerBar),
            b => Apply(session, track, scene, b, refresh), SessionClipLength.MinBeats, Loc.T("common.length"));
        var well = field.Control;
        well.Height = NotaSize.Shell;
        well.Background = NotaPalette.BgSunken;
        well.CornerRadius = NotaRadius.Left(NotaRadius.Cell.TopLeft);
        var presets = new Button
        {
            Height = NotaSize.Shell, Width = 22, Padding = new Thickness(0), Background = NotaPalette.BgSunken,
            CornerRadius = NotaRadius.Right(NotaRadius.Cell.TopRight),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Glyph(GlyphKind.ChevronDown, 7) { Foreground = NotaPalette.TextTertiary },
        };
        ToolTip.SetTip(presets, Loc.T("session.inspector.length_presets"));
        AutomationProperties.SetName(presets, Loc.T("session.inspector.length_presets"));
        presets.Click += (_, _) =>
        {
            double len = Current();
            SessionView.Pick(presets, Presets(), b => Math.Abs(b - len) < 1e-6,
                b => { if (Apply(session, track, scene, b, refresh)) field.Refresh(); });
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 1 };
        row.Children.Add(well);
        Grid.SetColumn(presets, 1);
        row.Children.Add(presets);
        return new StackPanel
        {
            Spacing = 4,
            Children = { new TextBlock { Text = Loc.T("common.length"), FontSize = 8.5, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextTertiary }, row },
        };
    }

    /// <summary>Double / Halve length for a MIDI slot: the loop only, the notes stay where they
    /// are; greyed out where the result would leave a quarter beat … 256 bars. None for an
    /// audio slot or a non-instrument column.</summary>
    internal static Control[] MenuItems(Session session, Track track, int scene, bool instrument, Action refresh)
    {
        if (!instrument || session.TryGetAudioSlot(track, scene, out _)) return Array.Empty<Control>();
        double len = session.GetSlotLength(track, scene);
        Control Item(string label, GlyphKind glyph, double? to) => MenuKit.Item(label, glyph,
            () => { if (to is { } beats) Apply(session, track, scene, beats, refresh); }, enabled: to is not null);
        return new[]
        {
            Item(Loc.T("session.grid.double_length"), GlyphKind.Plus, SessionClipLength.Doubled(len, Meter.BeatsPerBar)),
            Item(Loc.T("session.grid.halve_length"), GlyphKind.Minus, SessionClipLength.Halved(len, Meter.BeatsPerBar)),
        };
    }
}
