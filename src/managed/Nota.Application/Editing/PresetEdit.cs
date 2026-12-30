// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Applying a preset to a device as one undo step that also tags the device with it
// (specs/048-preset-state): undo brings back the previous sound and the previous name.

using System;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class PresetEdit
{
    /// <summary>Runs <paramref name="apply"/> (it sets the device's parameters) and tags the
    /// device with the preset, as one undo step. <paramref name="presetId"/> "" = Init (no tag).
    /// A preset that didn't apply (a warning back) leaves the tag as it was.
    /// <paramref name="loaded"/>: the preset's own values when the sound applied has changed since; else the sound as applied.
    /// Returns what <paramref name="apply"/> returned (a warning, "" when fine).</summary>
    public static string Apply(Track track, Mixer mixer, EditHistory history, PresetSurfaceKind surface, int index,
        string presetId, string name, Func<string> apply, float[]? loaded = null)
    {
        var devices = track.Devices;
        int trackId = track.Id;
        int n = surface switch
        {
            PresetSurfaceKind.Instrument => devices.GetPluginParameterCount(-1),
            PresetSurfaceKind.MidiEffect => devices.GetMidiEffectParameterCount(index),
            _ => devices.GetAudioEffectParameterCount(index),
        };
        var targets = new MixGestureTarget[Math.Max(0, n) + 1];
        for (int i = 0; i < n; i++)
            targets[i] = surface switch
            {
                PresetSurfaceKind.Instrument => MixGestureTarget.PluginParameter(trackId, -1, i),
                PresetSurfaceKind.MidiEffect => MixGestureTarget.MidiDeviceParameter(trackId, index, i),
                _ => MixGestureTarget.DeviceParameter(trackId, index, i),
            };
        targets[^1] = MixGestureTarget.PresetTag(trackId, (int)surface, index);
        string warn = "";
        // A group around the gesture: what apply() changes beside the parameters (an EQ-8's band
        // labels, each its own undo entry) undoes with them however few parameters there are.
        history.BeginGroup();
        try
        {
            MixEdit.Step(mixer, history, () =>
            {
                warn = apply();
                if (warn.Length == 0) devices.SetPresetTag(surface, index, presetId, name, loaded);
            }, targets);
        }
        finally { history.EndGroup(); }
        return warn;
    }

    /// <summary>As <see cref="Apply"/>, for a preset that may be a plug-in's. The undo history can't hold a plug-in's
    /// state, and a step with only its parameters and name would undo to half of the old sound: then there is none.</summary>
    public static string ApplyWhole(Track track, Mixer mixer, EditHistory history, PresetSurfaceKind surface, int index,
        string presetId, string name, Func<string> apply, float[]? loaded = null)
    {
        var devices = track.Devices;
        bool plugin = surface == PresetSurfaceKind.Instrument ? devices.InstrumentKind == -1
            : surface == PresetSurfaceKind.Effect && devices.GetAudioEffectBuiltinKind(index) < 0;
        if (!plugin) return Apply(track, mixer, history, surface, index, presetId, name, apply, loaded);
        string warn = apply();
        if (warn.Length == 0) devices.SetPresetTag(surface, index, presetId, name, loaded);
        return warn;
    }

    /// <summary>Tags a device that a preset just landed on (a new track or device), as an undo step.</summary>
    public static void Tag(Track track, Mixer mixer, PresetSurfaceKind surface, int index, string presetId, string name)
        => MixEdit.Step(mixer, () => track.Devices.SetPresetTag(surface, index, presetId, name),
            MixGestureTarget.PresetTag(track.Id, (int)surface, index));

    /// <summary>The device's preset name, "" with no tag (Init) or no such device.</summary>
    public static string Name(Track track, PresetSurfaceKind surface, int index)
        => track.Devices.GetPresetTag(surface, index) is var t and > 0
            ? track.Devices.GetPresetTagInfo(t)?.Name ?? "" : "";
}
