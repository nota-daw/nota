// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip editor side panel's remembered state (specs/125, FR-007/FR-008): which side it is
// on, and per editor kind whether it shows and which section is picked. One app-wide copy
// like the piano roll's audition switch: every open editor follows a change made in another,
// and the main window writes it to the settings file.

using System;
using Nota.Application;

namespace Nota.App;

/// <summary>The two editors that carry the side panel.</summary>
internal enum ClipPanelKind { Midi, Audio }

internal static class ClipPanelPrefs
{
    private static bool _midiShown = true, _audioShown = true;
    private static string _midiSection = ClipPanelSections.Notes, _audioSection = ClipPanelSections.Clip;

    public static ClipPanelSide Side { get; private set; } = ClipPanelSide.Left;

    /// <summary>Audio clip editor: split stereo waveforms into stacked L/R channels (#462).</summary>
    public static bool AudioSplitChannels { get; private set; }

    /// <summary>Anything here changed (the main window saves the settings).</summary>
    public static event Action? Changed;

    /// <summary>The panel moved to the other side (open editors re-dock at once).</summary>
    public static event Action? SideChanged;

    /// <summary>The panel was shown or hidden for an editor kind.</summary>
    public static event Action<ClipPanelKind>? ShownChanged;

    /// <summary>The audio clip editor's split L/R channel view toggled.</summary>
    public static event Action? AudioSplitChannelsChanged;

    public static void Load(Settings s)
    {
        Side = s.ClipPanelSide;
        _midiShown = s.MidiClipPanelShown;
        _audioShown = s.AudioClipPanelShown;
        _midiSection = s.MidiClipPanelSection;
        _audioSection = s.AudioClipPanelSection;
        AudioSplitChannels = s.AudioClipSplitChannels;
    }

    public static void Store(Settings s)
    {
        s.ClipPanelSide = Side;
        s.MidiClipPanelShown = _midiShown;
        s.AudioClipPanelShown = _audioShown;
        s.MidiClipPanelSection = _midiSection;
        s.AudioClipPanelSection = _audioSection;
        s.AudioClipSplitChannels = AudioSplitChannels;
    }

    public static void SetSide(ClipPanelSide side)
    {
        if (Side == side) return;
        Side = side;
        SideChanged?.Invoke();
        Changed?.Invoke();
    }

    public static bool Shown(ClipPanelKind kind) => kind == ClipPanelKind.Midi ? _midiShown : _audioShown;

    public static void SetShown(ClipPanelKind kind, bool shown)
    {
        if (Shown(kind) == shown) return;
        if (kind == ClipPanelKind.Midi) _midiShown = shown; else _audioShown = shown;
        ShownChanged?.Invoke(kind);
        Changed?.Invoke();
    }

    public static string Section(ClipPanelKind kind) => kind == ClipPanelKind.Midi ? _midiSection : _audioSection;

    public static void SetSection(ClipPanelKind kind, string id)
    {
        if (Section(kind) == id) return;
        if (kind == ClipPanelKind.Midi) _midiSection = id; else _audioSection = id;
        Changed?.Invoke();
    }

    public static void SetAudioSplitChannels(bool split)
    {
        if (AudioSplitChannels == split) return;
        AudioSplitChannels = split;
        AudioSplitChannelsChanged?.Invoke();
        Changed?.Invoke();
    }
}
