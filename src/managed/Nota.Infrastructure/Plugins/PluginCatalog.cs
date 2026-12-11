// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>The catalog as shown by Nota, with normalized display names and vendors.</summary>
public sealed class PluginCatalog : IPluginCatalog
{
    public int Count => PluginHost.Count;
    public string? Id(int index) => PluginHost.GetId(index);
    public int IndexOfId(string identifier) => PluginHost.FindIndex(identifier);
    public IReadOnlyList<PluginFormat> Formats => PluginHost.GetFormats();

    public PluginEntry? Entry(int index)
    {
        if (PluginHost.GetEntry(index) is not { } entry) return null;
        string vendor = entry.Vendor.Trim();
        return entry with { Name = entry.Name.Trim(), Vendor = vendor == "?" ? "" : vendor };
    }
}
