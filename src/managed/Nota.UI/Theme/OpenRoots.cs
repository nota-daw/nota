// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;

namespace Nota.UI;

/// <summary>What the app has on screen: its windows on a desktop, its one view in a browser or on a phone.</summary>
internal static class OpenRoots
{
    // Android makes a view for each activity and keeps none of them, so they are noted as they get a size.
    private static readonly List<TopLevel> Activities = [];

    static OpenRoots() => TopLevel.ClientSizeProperty.Changed.AddClassHandler<TopLevel>((top, _) =>
    {
        if (Application.Current?.ApplicationLifetime is not IActivityApplicationLifetime || top is PopupRoot || Activities.Contains(top)) return;
        Activities.Add(top);
        top.Closed += (_, _) => Activities.Remove(top);
    });

    public static IReadOnlyList<Visual> All => Application.Current?.ApplicationLifetime switch
    {
        IClassicDesktopStyleApplicationLifetime desktop => desktop.Windows.ToList<Visual>(),
        IActivityApplicationLifetime => Activities.ToList<Visual>(),
        ISingleViewApplicationLifetime single when MainView(single) is { } view => [TopLevel.GetTopLevel(view) ?? (Visual)view],
        _ => [],
    };

    // The theme is put on while the app loads. In a browser there is no view to ask for yet, and asking throws.
    private static Control? MainView(ISingleViewApplicationLifetime single)
    {
        try { return single.MainView; }
        catch (InvalidOperationException) { return null; }
    }
}
