// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The colours and corners a phone wears: the theme the window wears, or under Follow phone one
// of the user's two picks (spec 014). Built once per theme and once per change, so the hub's
// reference check costs nothing on the ticks in between.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Remote;
using Nota.Application.Themes;

namespace Nota.App;

internal sealed class PhoneLook
{
    // Keyed by the worn theme object: the same theme in another accent (spec 084) is another
    // entry, so an accent change re-sends the phone its colours.
    private readonly Dictionary<NotaColourTheme, RemoteTheme> _themes = new(ReferenceEqualityComparer.Instance);
    private RemoteAppearance? _look;
    private (NotaColourTheme, AppearanceChoice, AccentChoice)? _lookFor;

    public RemoteAppearance Current
    {
        get
        {
            var key = (NotaPalette.Theme ?? NotaThemes.Default, NotaThemeService.Choice, NotaThemeService.Accent);
            if (_look is null || !key.Equals(_lookFor))
            {
                // A new accent makes every cached theme stale; drop them rather than keep a
                // copy per colour a picker drag went through.
                if (_lookFor is { } was && was.Item3 != key.Item3) _themes.Clear();
                // The phone's own dark/light picks wear the accent too.
                RemoteTheme Of(NotaColourTheme? t) => ThemeOf(NotaThemeService.Worn(t ?? NotaThemes.Default));
                _look = new RemoteAppearance(Of(key.Item1), Of(NotaThemes.Find(key.Item2.Dark)), Of(NotaThemes.Find(key.Item2.Light)),
                    CssHex(NotaPalette.InkDark), CssHex(NotaPalette.InkLight));
                _lookFor = key;
            }
            return _look;
        }
    }

    private RemoteTheme ThemeOf(NotaColourTheme t)
    {
        if (!_themes.TryGetValue(t, out var r))
            _themes[t] = r = new RemoteTheme(t.Id, t.Name, t.IsDark, Enumerable.ToDictionary(t.Colors, c => c.Key, c => CssHex(c.Value)),
                t.Geometry.FontFamily, Radii(t.Geometry));
        return r;
    }

    // A skin's corners as the desktop draws them (spec 090): every step, or null when the
    // skin keeps the design scale, so a built-in theme's message is unchanged.
    private static IReadOnlyDictionary<string, double>? Radii(SkinGeometry g)
    {
        var steps = Enum.GetValues<RadiusStep>();
        if (steps.All(s => g.RadiusOf(s) == SkinGeometry.Design(s))) return null;
        return steps.ToDictionary(SkinGeometry.Key, g.RadiusOf);
    }

    // CSS order: #RRGGBB, or #RRGGBBAA when translucent (Avalonia writes #AARRGGBB).
    internal static string CssHex(Avalonia.Media.Color c) =>
        c.A == 0xFF ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
}
