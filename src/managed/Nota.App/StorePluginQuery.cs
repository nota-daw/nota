// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Nota.Application;

namespace Nota.App;

/// <summary>What the plug-in list in Downloads is narrowed to: a kind segment, a format segment and the search text.</summary>
internal readonly record struct StorePluginQuery(int Kind, int Format, string Search)
{
    /// <summary>The kind segment that lists what is installed.</summary>
    internal const int InstalledKind = 3;

    /// <summary>The picked format; null with every format shown.</summary>
    internal string? FormatName => Format == 0 ? null : PluginStoreFormats.All[Format - 1];

    /// <summary>The Installed segment with every format and no search: an empty list then means nothing is installed.</summary>
    internal bool NothingInstalled => Kind == InstalledKind && Format == 0 && Search.Length == 0;

    /// <summary>In the picked kind and format, whatever the search: what the segments count.</summary>
    internal bool InSegments(StorePlugin plugin, IReadOnlyDictionary<string, InstalledStorePlugin> installed) =>
        InKind(plugin, installed) && (Format == 0 || plugin.Format == FormatName);

    internal bool Matches(StorePlugin plugin, IReadOnlyDictionary<string, InstalledStorePlugin> installed) =>
        InSegments(plugin, installed) && Found(plugin);

    private bool InKind(StorePlugin plugin, IReadOnlyDictionary<string, InstalledStorePlugin> installed) => Kind switch
    {
        1 => plugin.Kind is "instrument",
        2 => plugin.Kind is "effect" or "midi" or "bundle",
        InstalledKind => installed.ContainsKey(plugin.Id),
        _ => true,
    };

    private bool Found(StorePlugin plugin)
    {
        if (Search.Length == 0) return true;
        foreach (var text in (string[])[plugin.Name, plugin.Developer, plugin.Description, .. plugin.Tags])
            if (text.Contains(Search, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
