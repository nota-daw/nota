// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The app's side of the Audio I/O setup (specs/086): the current capture device's entry in
// the settings, stored back with a save, the engine told which inputs are switched off (a take
// skips a track on one), and every picker told to refresh. Outside the running app (smoke
// tests, headless harnesses) there are no services and no setup: every input is on.

using Nota.Application;

namespace Nota.App;

internal static class InputSetupAccess
{
    private static ISettingsService? Settings
        => App.Services?.GetService(typeof(ISettingsService)) as ISettingsService;

    // The key of the device the engine captures from, looked up once per device change (Push)
    // rather than on every label: the device the config opens, not the uid it names — under
    // "System default" (uid "") or with the chosen device unplugged that is another device.
    private static string? _key;

    public static string KeyOf(Nota.Engine.AudioIo audio)
        => _key ??= InputSetups.KeyOf(audio.Backend, audio.EffectiveInputUid, audio.AsioDriver);

    /// <summary>The setup of the device the engine captures from now; null = all defaults.</summary>
    public static InputSetup? Current(Nota.Engine.AudioIo audio)
        => Settings is { } s && s.Current.InputSetups.TryGetValue(KeyOf(audio), out var v) ? v : null;

    public static void Store(Nota.Engine.AudioIo audio, InputSetup? setup)
    {
        if (Settings is not { } s) return;
        string key = KeyOf(audio);
        if (setup is null) s.Current.InputSetups.Remove(key);
        else s.Current.InputSetups[key] = setup;
        s.Save();
        audio.SetDisabledInputs(InputSetups.OffChannels(Current(audio)));
        InputSetups.NotifyChanged();
    }

    /// <summary>Tell the engine which inputs of the current device are switched off — at
    /// start, after a device change and after every edit.</summary>
    public static void Push(Nota.Engine.AudioIo audio)
    {
        _key = null;
        audio.SetDisabledInputs(InputSetups.OffChannels(Current(audio)));
        InputSetups.NotifyChanged(); // pickers and labels show the device's own names
    }
}
