// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Localization;

namespace Nota.Infrastructure;

/// <summary>What the app says about a project's missing audio files and plug-ins. The text is only
/// shown: the code that writes projects has no translated text, so the language never gets into them.</summary>
internal static class MissingContentText
{
    public static string Audio(string relative) => Loc.F("project.missing_audio", relative);
    public static string AudioNotSaved(BundleSamples.Missing missing) =>
        Loc.F("project.missing_audio_not_saved", missing.Relative, missing.Path);
    public static string Instrument(string name) => Loc.F("project.missing_instrument", name);
}
