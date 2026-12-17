// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

/// <summary>What the browser calls the kinds of things it lists.</summary>
internal static class BrowserItemLabels
{
    public static string Kind(BrowserItem item) => item.Kind switch
    {
        BrowserItemKind.BuiltinInstrument or BrowserItemKind.PluginInstrument => Loc.T("common.instrument"),
        BrowserItemKind.BuiltinEffect or BrowserItemKind.PluginEffect => Loc.T("browser.audio_effect"),
        BrowserItemKind.BuiltinMidiEffect => Loc.T("browser.midi_effect"),
        BrowserItemKind.Sample => Loc.T("common.sample"),
        BrowserItemKind.MidiFile => Loc.T("browser.midi_file"),
        BrowserItemKind.Project => Loc.T("browser.project"),
        BrowserItemKind.Preset or BrowserItemKind.TrackTemplate => Loc.T("browser.preset"),
        BrowserItemKind.Folder => Loc.T("browser.folder"),
        BrowserItemKind.OtherFile => Loc.T("browser.file"),
        BrowserItemKind.ModularNode => Loc.T("browser.modular_node"),
        BrowserItemKind.SoundFont => Loc.T("browser.soundfont_kind"),
        _ => "",
    };
}
