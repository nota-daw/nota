// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The editing commands on automation, the same from the keys, the Edit menu and the command
// palette: a selected range of a lane comes before the clips.

using Nota.Application.Localization;

namespace Nota.App;

internal static class AutomationCommands
{
    /// <summary>Runs <paramref name="action"/> on the lanes and returns what the status line says,
    /// or null when it is not theirs to run.</summary>
    public static string? Run(ArrangementView view, string action)
    {
        if (!view.AutomationKeys && view.ModularLanes is not { HadKeys: true }) return null;
        return action switch
        {
            "edit.copy" when view.CopyAutoSelection() => Loc.T("main.input.copied_automation"),
            "edit.cut" when view.CutAutoSelection() => Loc.T("main.input.cut_automation"),
            "edit.paste" when view.PasteAuto() => Loc.T("main.input.pasted_automation"),
            "edit.delete" when view.DeleteAutoSelection() => Loc.T("main.input.deleted_automation"),
            "edit.duplicate" when view.DuplicateAutoSelection() => Loc.T("main.menu.duplicated_automation"),
            _ => null,
        };
    }
}
