// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

internal static class MidiCardsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var factory = new MidiDeviceCardFactory();
        (int Kind, Type Editor)[] editors =
        [
            (0, typeof(ArpMidiBody)), (1, typeof(ChordMidiBody)), (2, typeof(ScaleMidiBody)),
            (3, typeof(LengthMidiBody)), (4, typeof(VelocityMidiBody)), (5, typeof(RandomMidiBody)),
            (7, typeof(Nota.App.CustomDevices.CustomMidiBody)),
        ];
        foreach (var (kind, editor) in editors)
            check(factory.Resolve(kind).GetType() == editor, $"MIDI kind {kind} keeps {editor.Name}");

        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int index = track.Devices.AddMidiEffect(0);
        var context = new DeviceCardContext(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
            targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);
        float[] Values() => Enumerable.Range(0, track.Devices.GetMidiEffectParameterCount(index))
            .Select(i => track.Devices.GetMidiEffectParameter(index, i)).ToArray();
        engine.History.Clear();
        var before = Values();
        foreach (int unknown in new[] { -1, 6, 999 })
        {
            var fallback = factory.Resolve(unknown);
            var root = fallback.Build(context, index);
            check(fallback is GenericMidiBody && before.Length > 0
                && root.GetVisualDescendants().OfType<Knob>().Count() == Math.Min(10, before.Length)
                && before.SequenceEqual(Values()) && !engine.History.CanUndo,
                $"Unmapped MIDI kind {unknown} displays generic parameters without editing them");
        }
    }
}
