// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a device's preset panel lists (specs/159): its presets by category, the user's own and the
// favorites, narrowed by a search. No UI, so the rules can be tested on their own.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Presets;

public enum PresetOrigin { Init, Factory, User }

/// <summary>One preset of a device. <paramref name="Id"/> is what its source applies it by.</summary>
/// <param name="FavoriteKey">Its key among the favorites; "" when it cannot be one (Init).</param>
/// <param name="Label">What the device's header and its tag call it, when that is more than the name
/// (a pack's preset: "Pack / Name").</param>
public sealed record PresetEntry(string Id, string Name, string Category, PresetOrigin Origin,
    string FavoriteKey = "", string Label = "")
{
    public string Title => Label.Length > 0 ? Label : Name;

    /// <summary>The factory presets of a built-in device, in library order.</summary>
    public static IEnumerable<PresetEntry> Factory(IFactoryPresets factory, PresetSurfaceKind surface, int kind) => factory.All()
        .Where(p => p.BuiltinKind == kind && p.IsMidiEffect == (surface == PresetSurfaceKind.MidiEffect)
            && p.IsInstrument == (surface == PresetSurfaceKind.Instrument))
        .Select(p => p.DisplayName == "Init"
            ? new PresetEntry(p.Id, p.DisplayName, "", PresetOrigin.Init)
            : new PresetEntry(p.Id, p.DisplayName, p.Category, PresetOrigin.Factory, UserPresets.FactoryKey(p.Id)));
}

public enum PresetView { All, Favorites, Mine, Category }

public sealed class PresetList(IReadOnlyList<PresetEntry> entries, Func<string, bool> isFavorite)
{
    /// <summary>Up to this many presets need no search and no categories.</summary>
    public const int ShortMax = 16;

    /// <summary>Init first, then the user's presets, then the device's in library order.</summary>
    public IReadOnlyList<PresetEntry> All { get; } = entries.OrderBy(e => e.Origin switch
    {
        PresetOrigin.Init => 0,
        PresetOrigin.User => 1,
        _ => 2,
    }).ToArray();

    /// <summary>How many presets there are; Init is not one.</summary>
    public int Count => All.Count(e => e.Origin != PresetOrigin.Init);
    public bool IsShort => Count <= ShortMax;
    public int MineCount => All.Count(e => e.Origin == PresetOrigin.User);
    public int FavoriteCount => All.Count(IsFavorite);

    public IReadOnlyList<(string Name, int Count)> Categories => All
        .Where(e => e.Origin == PresetOrigin.Factory && e.Category.Length > 0)
        .GroupBy(e => e.Category).Select(g => (g.Key, g.Count())).ToArray();

    public bool IsFavorite(PresetEntry entry) => entry.FavoriteKey.Length > 0 && isFavorite(entry.FavoriteKey);

    /// <summary>The entries to show. A search looks through all of them, whatever the view.</summary>
    public IReadOnlyList<PresetEntry> Rows(PresetView view, string category, string search)
    {
        search = search.Trim();
        if (search.Length > 0) return All.Where(e => MatchAt(e.Name, search) >= 0).ToArray();
        return view switch
        {
            PresetView.Favorites => All.Where(IsFavorite).ToArray(),
            PresetView.Mine => All.Where(e => e.Origin == PresetOrigin.User).ToArray(),
            PresetView.Category => All.Where(e => e.Origin == PresetOrigin.Factory && e.Category == category).ToArray(),
            _ => All,
        };
    }

    /// <summary>Where the search text starts in a name, or -1.</summary>
    public static int MatchAt(string name, string search) => name.IndexOf(search, StringComparison.OrdinalIgnoreCase);

    /// <summary>The entry after (1) or before (-1) the current one, round the ends. With the current
    /// one not among the rows, the first or the last.</summary>
    public static PresetEntry? Next(IReadOnlyList<PresetEntry> rows, PresetEntry? current, int direction)
    {
        if (rows.Count == 0) return null;
        int at = -1;
        for (int i = 0; i < rows.Count && at < 0; i++) if (rows[i] == current) at = i;
        if (at < 0) return direction > 0 ? rows[0] : rows[^1];
        return rows[(at + direction + rows.Count) % rows.Count];
    }
}
