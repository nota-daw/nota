// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a device picked on a Mixer strip opens (specs/142): a plug-in its editor, a built-in the
// Devices panel with the device selected, the Add device slot (Index -2) the panel alone.

using System;
using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.App;

internal static class MixerDeviceOpener
{
    public static void Open(TrackCollection tracks, DeviceAddress a, Action<int> showDevices, Action<DeviceAddress> select)
    {
        if (a.TrackId <= 0) return;
        if (a.Index != -2 && OpenedPlugin(tracks, a)) return;
        showDevices(a.TrackId);
        if (a.Index != -2) select(a);
    }

    // The address is read from the chain again, so a device removed under the double-click
    // falls back to the panel.
    private static bool OpenedPlugin(TrackCollection tracks, DeviceAddress a)
    {
        if (tracks.FindById(a.TrackId)?.Devices is not { } devices) return false;
        try
        {
            string pluginId = a.Section switch
            {
                FocusSection.Audio => a.Index >= 0 && a.Index < devices.AudioEffectCount ? devices.GetAudioEffectPluginId(a.Index) : "",
                FocusSection.Instrument => devices.InstrumentPluginId,
                _ => "",   // MIDI effects are built-in only
            };
            if (pluginId.Length == 0) return false;
            devices.OpenPluginEditor(a.Index);
            return devices.IsPluginEditorOpen(a.Index);   // a waiting or failed plug-in has no editor: its card says why
        }
        catch { return false; }
    }
}
