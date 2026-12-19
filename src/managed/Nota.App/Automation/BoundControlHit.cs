// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Which control a right-click landed on, by its MIDI Learn binding — shared by the window-level
// menus that add to any control's own menu (Controller, specs/051; Automation, specs/138) so no
// card or mixer strip needs code of its own.

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Nota.App;

internal static class BoundControlHit
{
    /// <summary>Walk up from <paramref name="source"/> to the first control with a MIDI Learn
    /// binding. <paramref name="owner"/> is the first control on the way that has a menu of its
    /// own (null when none), so items can be added to it rather than opening a second menu.</summary>
    public static Control? Find(Visual source, out Control? owner)
    {
        owner = null;
        for (Visual? x = source; x is not null && x is not TopLevel; x = x.GetVisualParent())
        {
            if (x is not Control c) continue;
            if (owner is null && (c.ContextMenu is not null || c.ContextFlyout is not null)) owner = c;
            if (MidiLearn.GetBinding(c) is not null) return c;
        }
        return null;
    }
}
