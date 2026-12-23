// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Preferences;

using Nota.Application.Localization;

public static class LanguageSelection
{
    public static string Stored(string? language) => (language ?? UiLanguage.Default).Trim().ToLowerInvariant();

    public static bool RequiresRestart(string stored, string running, bool installed, bool updated)
        => installed && (stored != running || updated);
}
