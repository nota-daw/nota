// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The app's side of the output setup (specs/089): the playback device's entry in the
// settings, stored back with a save and pushed to the engine — Main and Cue pairs, and where
// the click goes. Pushed at start, after every audio restart (the device may be another one
// now, with its own setup) and after every edit. Outside the running app there is no setup:
// Main on 1/2, no Cue, as before this feature.

using Nota.Application;

namespace Nota.App;

internal static class OutputSetupAccess
{
    private static ISettingsService? Settings
        => App.Services?.GetService(typeof(ISettingsService)) as ISettingsService;

    private static string? _key;

    // The backend that actually runs: after a failed ASIO start Nota plays on WASAPI's
    // default device, whose setup must not be the ASIO driver's (or overwrite it).
    private static string KeyOf(Nota.Engine.AudioIo audio)
        => _key ??= OutputSetups.KeyOf(audio.ActiveBackend, audio.EffectiveOutputUid, audio.AsioDriver);

    /// <summary>The setup of the device the engine plays on now (defaults when never set up;
    /// under ASIO Main starts on the output pair chosen before, FR-005).</summary>
    public static OutputSetup Current(Nota.Engine.AudioIo audio)
    {
        if (Settings is { } s && s.Current.OutputSetups.TryGetValue(KeyOf(audio), out var v)) return v;
        return OutputSetups.Default(audio.ActiveBackend == Nota.Engine.AudioBackend.Asio ? audio.GetAsioPair(false) : 0);
    }

    public static void Store(Nota.Engine.AudioIo audio, Nota.Engine.Transport transport, OutputSetup setup)
    {
        if (Settings is { } s)
        {
            s.Current.OutputSetups[KeyOf(audio)] = setup;
            s.Save();
        }
        Send(audio, transport, setup);
        OutputSetups.NotifyChanged();
    }

    /// <summary>Find the device's key again and tell the engine its setup.</summary>
    public static void Push(Nota.Engine.AudioIo audio, Nota.Engine.Transport transport)
    {
        _key = null;
        Send(audio, transport, Current(audio));
        OutputSetups.NotifyChanged();
    }

    private static void Send(Nota.Engine.AudioIo audio, Nota.Engine.Transport transport, OutputSetup s)
    {
        int cueFirst = s.CueFirst is int c ? c - 1 : -1;
        if (!audio.TrySetOutputRouting(s.MainFirst - 1, s.MainWidth, cueFirst, s.CueWidth))
            audio.TrySetOutputRouting(0, 2, -1, 2); // a hand-edited settings file: back to the default
        var click = s.HasCue ? s.Click : ClickDestination.Main;
        transport.SetClickDestination((Nota.Engine.ClickDestination)(int)click);
        transport.SetClickVolume(OutputSetups.ClickGain(s));
    }
}
