// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;

namespace Nota.App;

/// <summary>The built-in themes' classic palettes (spec 091): 0.59's colours, same id, name and
/// kind. Never listed; the Look switch puts one on in place of the built-in.</summary>
internal static class ClassicThemes
{
    private static readonly List<string> Errors = new();
    private static Dictionary<string, NotaColourTheme>? _byId;

    /// <summary>Why a classic palette was left out, if any was. Logged at startup.</summary>
    public static IReadOnlyList<string> LoadErrors { get { _byId ??= Load(); return Errors; } }

    /// <summary>The classic palette of a built-in theme. Null for a user theme or an id without one.</summary>
    public static NotaColourTheme? Find(string id) => (_byId ??= Load()).GetValueOrDefault(id);

    private static Dictionary<string, NotaColourTheme> Load()
    {
        var catalogue = new HashSet<string>(NotaThemes.Catalogue);
        var map = new Dictionary<string, NotaColourTheme>();
        foreach (var id in NotaThemes.BuiltInOrder)
        {
            using var s = typeof(ClassicThemes).Assembly.GetManifestResourceStream($"Nota.Themes.Classic.{id}.json");
            if (s is null) { Errors.Add($"{id}: no classic palette"); continue; }
            using var r = new StreamReader(s);
            var theme = NotaThemes.Parse(r.ReadToEnd(), catalogue, out var error);
            if (theme is null) { Errors.Add($"{id}: {error}"); continue; }
            if (theme.Id != id) { Errors.Add($"{id}: file declares id '{theme.Id}'"); continue; }
            map[id] = theme with { Warnings = Array.Empty<ThemeWarning>() };
        }
        return map;
    }
}
