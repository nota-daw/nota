// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Threading.Tasks;

namespace Nota.Presentation.Shell;

/// <summary>The answer to "Save your changes?" before New, Open or quitting.</summary>
public enum SaveChoice { Cancel, Save, DontSave }

/// <summary>The project save decisions, apart from the file panel and the prompt that ask them.</summary>
public static class ProjectSaves
{
    /// <summary>Save asks where to put the project only for Save As, or a project never saved.</summary>
    public static bool AsksWhere(bool saveAs, string? path) => saveAs || path is null;

    /// <summary>Whether to go on and leave the project after the unsaved-changes prompt.
    /// Cancel stays. Don't Save goes. Save goes once the project is written: the prompt
    /// already saved a named project in place (it closes with Cancel if that fails), and an
    /// unnamed one is saved through <paramref name="save"/>, which asks where. A cancelled
    /// or failed save stays, with the edits still unsaved.</summary>
    public static async Task<bool> LeaveAsync(SaveChoice choice, bool savedInPlace, Func<Task<bool>> save) => choice switch
    {
        SaveChoice.Cancel => false,
        SaveChoice.DontSave => true,
        _ => savedInPlace || await save(),
    };
}
