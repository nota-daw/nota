// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.IO;
using Nota.Infrastructure;

namespace Nota.App;

/// <summary>The user's own themes (spec 087): files in the Nota data folder.</summary>
internal static class UserThemes
{
    /// <summary>Themes in the Nota data folder (NOTA_DATA_DIR moves it).</summary>
    public static string Folder => Path.Combine(NotaPaths.DataDir, "Themes");

    /// <summary>Read the folder again.</summary>
    public static void Reload() => NotaThemes.LoadFolder(Folder);
}
