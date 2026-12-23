// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Preferences;

/// <summary>A missing worker or failed scan leaves the current catalogue intact.</summary>
public static class PluginRescan
{
    public static async Task<int?> RunAsync(Func<Task<int>>? scan, Action refresh)
    {
        if (scan is null) return null;
        int count = await scan();
        refresh();
        return count;
    }
}
