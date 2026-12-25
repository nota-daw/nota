// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation.Devices;

internal static class EffectsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddAudio();
        var empty = engine.Tracks.AddAudio();
        track.Devices.AddAudioEffect(7);
        track.Devices.AddAudioEffect(11);
        var chain = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
            midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var window = new Window { Width = 1600, Height = 460, Content = chain };
        window.Show();
        engine.History.Clear();
        CardRefresh[] Hooks() => CardContextChecks.Cards(chain);
        chain.Show(track.Id);
        pump();
        var initial = Hooks();
        chain.Show(empty.Id);
        pump();
        check(initial.Length >= 2 && !Hooks().Intersect(initial).Any() && initial.All(c => c.IsRetired), "Effects detach refreshers on track change");
        chain.Show(track.Id);
        pump();
        check(Hooks().Length == initial.Length && !Hooks().Intersect(initial).Any() && !engine.History.CanUndo,
            "Effects reopen with fresh refreshers and no edit");
        window.Close();
        pump();
    }
}
