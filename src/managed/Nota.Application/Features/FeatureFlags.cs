// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Experimental features (specs/127 FR-040): large new features that ship off and are turned
// on in Settings › Experimental. Each flag is read once when Nota starts and holds for the
// run, so every part of a feature agrees on it; a change in Settings applies at the next start.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Localization;

namespace Nota.Application.Features;

/// <summary>One experimental feature: its stable id (the settings key), what Settings shows.</summary>
public sealed record FeatureFlag(string Id, string Title, string Description);

public static class FeatureFlags
{
    /// <summary>Scripts, user tools, tool patches and custom devices (specs/127).</summary>
    public const string Scripting = "scripting";

    /// <summary>Every experimental feature, in the order Settings lists them.</summary>
    public static IReadOnlyList<FeatureFlag> All { get; } =
    [
        new(Scripting, Loc.T("preferences.experimental.scripting"), Loc.T("preferences.experimental.scripting_description")),
    ];

    private static HashSet<string> _on = new(StringComparer.Ordinal);

    /// <summary>Whether a feature is on for this run (its value when Nota started).</summary>
    public static bool IsOn(string? id) => id is null || _on.Contains(id);

    /// <summary>Fix the flags for this run from the stored settings. Unknown ids are ignored.</summary>
    public static void Start(Settings settings) =>
        _on = All.Where(f => settings.ExperimentalFeatures.TryGetValue(f.Id, out bool on) && on)
            .Select(f => f.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>Set a flag for this run only: tests, and the headless tools.</summary>
    public static void Override(string id, bool on)
    {
        var next = new HashSet<string>(_on, StringComparer.Ordinal);
        if (on) next.Add(id); else next.Remove(id);
        _on = next;
    }
}
