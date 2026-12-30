// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The accent the user chose, as settings.json keeps it (spec 084). The colours themselves are
// worked out in Nota.UI.Core (AccentColours).

namespace Nota.Application;

public static class AccentSettings
{
    /// <summary>What settings.json says, or Orange: an empty, unknown or malformed value
    /// falls back without throwing, and nothing is written.</summary>
    public static AccentChoice Resolve(Settings s)
    {
        var id = s.Accent;
        if (id == Accent.Custom)
            return Accent.TryParseHex(s.CustomAccent, out var rgb) ? new AccentChoice(Accent.Custom, rgb) : AccentChoice.Default;
        return Accent.Find(id) is { } p ? new AccentChoice(p.Id) : AccentChoice.Default;
    }

    /// <summary>Write a choice. A custom colour is also remembered in <see cref="Settings.CustomAccent"/>,
    /// which picking a preset keeps, so Custom offers it again.</summary>
    public static void Store(Settings s, AccentChoice c)
    {
        s.Accent = c.IsDefault ? "" : c.Preset;
        if (c.Preset == Accent.Custom && c.Custom is { } rgb) s.CustomAccent = Accent.Hex(rgb);
    }

    /// <summary>The last custom colour, if one was ever chosen.</summary>
    public static uint? RememberedCustom(Settings s) => Accent.TryParseHex(s.CustomAccent, out var rgb) ? rgb : null;
}
