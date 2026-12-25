// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;

namespace Nota.App;

/// <summary>What can be seen: shown, in the main window or its own, with that window not minimized. The
/// tick follows only these views (#1247).</summary>
internal static class VisibleViews
{
    internal static bool Has(Control? view)
        => view is { IsEffectivelyVisible: true } && TopLevel.GetTopLevel(view) is Window { WindowState: not WindowState.Minimized };

    internal static bool HasAny(params ReadOnlySpan<Control?> views)
    {
        foreach (var view in views)
            if (Has(view)) return true;
        return false;
    }
}
