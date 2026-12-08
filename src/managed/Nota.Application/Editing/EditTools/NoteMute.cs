// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Mute (specs/125, US4, FR-019): the notes a gesture touches all go muted if any of them was
// playing, else all play again — the rule the note menu's Mute uses.

using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing.EditTools;

public static class NoteMute
{
    /// <summary>The muted state every touched note takes: muted when any is unmuted.</summary>
    public static bool Target(IEnumerable<bool> muted) => muted.Any(m => !m);
}
