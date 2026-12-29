// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace Nota.UI;

/// <summary>What the app has on screen: its windows on a desktop, its one view in a browser or on a phone.</summary>
internal static class OpenRoots
{
    public static IReadOnlyList<Visual> All => Application.Current?.ApplicationLifetime switch
    {
        IClassicDesktopStyleApplicationLifetime desktop => desktop.Windows.ToList<Visual>(),
        ISingleViewApplicationLifetime { MainView: { } view } => [TopLevel.GetTopLevel(view) ?? (Visual)view],
        _ => [],
    };
}
