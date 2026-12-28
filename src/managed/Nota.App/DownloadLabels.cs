// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the kinds of downloadable things are called, in Preferences → Downloads and in the prompt
// that asks before an agent downloads one (specs/143).

using Nota.Application.Localization;

namespace Nota.App;

internal static class DownloadLabels
{
    internal static string PluginKind(string kind) => kind switch
    {
        "instrument" => Loc.T("common.instrument"),
        "effect" => Loc.T("preferences.store.effect"),
        "midi" => "MIDI",
        "bundle" => Loc.T("preferences.store.collection"),
        _ => NotaText.Label(kind.ToUpperInvariant()),
    };

    internal static string PackKind(string kind) => kind switch
    {
        "one-shots" => Loc.T("preferences.samples.one_shots"),
        "loops" => Loc.T("preferences.samples.loops"),
        "multisample" => Loc.T("common.instrument"),
        "mixed" => Loc.T("preferences.samples.mixed"),
        _ => NotaText.Label(kind.ToUpperInvariant()),
    };

    internal static string SkillKind(string kind) => kind switch
    {
        "device" => Loc.T("preferences.skills.kind_device"),
        "plugin" => Loc.T("preferences.skills.kind_plugin"),
        "genre" => Loc.T("preferences.skills.kind_genre"),
        "workflow" => Loc.T("preferences.skills.kind_workflow"),
        _ => "",
    };
}
