// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Saving a custom device from its card (specs/127 T137, T135, T136): the card menu's own
// section — Save (under the device's name, replacing that saved copy), Save as… (a new name,
// a new saved device), Export… (a .notadevice file), and Use the saved version when the saved
// copy has other text. Saved devices are listed in the browser's Patch section.

using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App.CustomDevices;

internal static class CustomDeviceSaveMenu
{
    /// <summary>Adds the section, and a separator after it, when the device is a custom one.</summary>
    /// <param name="index">The device's index on its chain (−1 for a track's instrument).</param>
    /// <param name="chain">0 the audio chain (and the instrument), 1 the MIDI chain.</param>
    public static void Add(MenuFlyout flyout, Nota.Engine.DeviceChain? devices, int track, int index, int chain, Control owner, Action<string> status)
    {
        if (!IsCustom(devices, index, chain) || CustomDeviceUi.Saved is not { } saved) return;
        flyout.Items.Add(MenuKit.Item(Loc.T("device_chain.save_device"), GlyphKind.Save, () =>
        {
            var d = saved.Save(track, index, chain);
            status(d is null ? Loc.T("device_chain.save_device_failed") : Loc.F("device_chain.saved_device", d.Name));
        }));
        flyout.Items.Add(MenuKit.Item(Loc.T("device_chain.save_device_as"), null, () => _ = SaveAsAsync(saved, track, index, chain, owner, status)));
        flyout.Items.Add(MenuKit.Item(Loc.T("browser.export_device"), null, () => _ = ExportAsync(saved, track, index, chain, owner, status)));
        if (saved.SavedDiffers(track, index, chain))
            flyout.Items.Add(MenuKit.Item(Loc.T("device_chain.use_saved_device"), null, () =>
                status(saved.UseSaved(track, index, chain) ? Loc.T("device_chain.used_saved_device") : Loc.T("device_chain.use_saved_failed"))));
        flyout.Items.Add(new Separator());
    }

    private static bool IsCustom(Nota.Engine.DeviceChain? devices, int index, int chain)
    {
        if (devices is null) return false;
        if (CustomDeviceKinds.KindAt(index, chain) == 2) return devices.InstrumentKind == CustomDeviceKinds.Instrument;
        return chain == CustomDeviceKinds.MidiChain
            ? devices.GetMidiEffectKind(index) == CustomDeviceKinds.Midi
            : devices.GetAudioEffectBuiltinKind(index) == CustomDeviceKinds.Audio;
    }

    private static async Task SaveAsAsync(ISavedDevices saved, int track, int index, int chain, Control owner, Action<string> status)
    {
        if (TopLevel.GetTopLevel(owner) is not Window window) return;
        var name = await new TextPromptWindow(Loc.T("device_chain.save_device_as_title"), Loc.T("device_chain.device_name"),
            saved.DeviceName(track, index, chain)).ShowDialog<string?>(window);
        if (string.IsNullOrWhiteSpace(name)) return;
        var d = saved.SaveAs(track, index, chain, name);
        status(d is null ? Loc.T("device_chain.save_device_failed") : Loc.F("device_chain.saved_device", d.Name));
    }

    private static async Task ExportAsync(ISavedDevices saved, int track, int index, int chain, Control owner, Action<string> status)
    {
        if (TopLevel.GetTopLevel(owner) is not { } top) return;
        string name = saved.DeviceName(track, index, chain);
        var file = await top.PickSaveFileAsync(SavedDeviceActions.ExportOptions(name));
        if (file?.TryGetLocalPath() is not { } path) return;
        string? error = saved.ExportDevice(track, index, chain, path);
        status(error is null ? Loc.F("main.saved_devices.exported", name) : Loc.F("main.saved_devices.couldnt_export", error));
    }
}
