// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Application;

/// <summary>Catalog metadata used by the browser and the plug-in availability rules.</summary>
public interface IPluginCatalog
{
    int Count { get; }
    string? Id(int index);
    int IndexOfId(string identifier);
    PluginEntry? Entry(int index);
    IReadOnlyList<PluginFormat> Formats { get; }
}
