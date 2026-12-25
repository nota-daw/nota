// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The track header's automation key (specs/138, #456): there when the track has automation
// or shows its lane; a click shows or hides that track's lane alone. Accent-filled while the
// lane shows (like Link); an orange glyph while a hand move has taken one of its lanes over.

using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class AutomationHeaderKey
{
    /// <summary>Put the key first among a header's keys, when the track has one.</summary>
    public static void Insert(Avalonia.Controls.Controls keys, int trackId, TrackCollection? tracks, AutomationLaneVisibility shown, Func<Control, Border> key)
    {
        if (Create(trackId, tracks, shown, key) is { } chip) keys.Insert(0, chip);
    }

    /// <summary>The key for <paramref name="trackId"/>, or null when it has nothing to show.
    /// <paramref name="key"/> wraps the glyph in the header's own key shape.</summary>
    public static Border? Create(int trackId, TrackCollection? tracks, AutomationLaneVisibility shown, Func<Control, Border> key)
    {
        bool on = shown.Shows(trackId);
        if (!on && !HasPoints(tracks?.FindById(trackId)?.Automation)) return null;
        int overridden = AutomationMarkers.Overridden.Count(o => o.TrackId == trackId);
        var glyph = new Glyph(GlyphKind.Automation, 10)
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Foreground = on ? NotaPalette.TextOnAccent : overridden > 0 ? NotaPalette.AccentBright : NotaPalette.TextSecondary,
        };
        var chip = key(glyph);
        chip.Background = on ? NotaPalette.Accent : NotaPalette.Well;
        string tip = on ? Loc.T("automation.lane.hide") : Loc.T("automation.menu.show");
        ToolTip.SetTip(chip, overridden > 0 ? Loc.F("automation.lane.overridden", tip, overridden) : tip);
        chip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            shown.Toggle(trackId);
        };
        return chip;
    }

    private static bool HasPoints(AutomationLanes? lanes)
    {
        for (int i = 0; lanes is not null && i < lanes.Count; i++)
            if (lanes.TryGetInfo(i, out var info) && info.PointCount > 0) return true;
        return false;
    }
}
