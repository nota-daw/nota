// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.Presentation.Shell;

/// <summary>What the window redraws after an edit made outside it, by an MCP client, the Assistant,
/// a script or a phone: each view that is shown, once (#1247, 053). A view that is not shown reads
/// the project when it is opened, and one that follows the engine by itself, as the Mixer does, is
/// not listed.</summary>
public sealed class OutsideEdits
{
    private readonly List<(bool ContentOnly, Func<bool> Shown, Action Refresh)> _views = new();

    /// <summary>A view of tracks and values, refreshed after every edit.</summary>
    public OutsideEdits Always(Func<bool> shown, Action refresh) => Add(false, shown, refresh);

    /// <summary>A view of notes, clips or devices, refreshed after an edit that can change those.</summary>
    public OutsideEdits OnContent(Func<bool> shown, Action refresh) => Add(true, shown, refresh);

    /// <summary>A tool or a script changed something: it can be anything.</summary>
    public void ContentChanged() => Run(content: true);

    /// <summary>A track's or a device's value changed, as from a phone.</summary>
    public void ValuesChanged() => Run(content: false);

    private OutsideEdits Add(bool contentOnly, Func<bool> shown, Action refresh)
    {
        _views.Add((contentOnly, shown, refresh));
        return this;
    }

    private void Run(bool content)
    {
        foreach (var view in _views)
            if ((content || !view.ContentOnly) && view.Shown()) view.Refresh();
    }
}
