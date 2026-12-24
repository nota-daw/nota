// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Preferences;

using Nota.Application.Input;

/// <summary>Return accepts an unambiguous proposal. Replacement always needs a decision.</summary>
public static class ShortcutConfirmation
{
    public static bool TryConfirm(KeyBindings bindings, string id, KeySlot slot, Shortcut? proposal,
        Shortcut pressed, bool refused, Action endEdit)
    {
        if (proposal is not { } chord || refused || pressed != Shortcut.None("Return") || chord == pressed)
            return false;
        if (bindings.FindConflicts(id, slot, chord).Count != 0) return false;
        endEdit();
        bindings.Set(id, slot, chord);
        return true;
    }
}
