// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SidechainRoutingTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using (var e = new NotaEngine())
        {
            int source = e.AddAudioTrack(), target = e.AddAudioTrack();
            int effect = e.AddBuiltinDevice(target, 1), utility = e.AddBuiltinDevice(target, 2);
            int midiKey = e.AddBuiltinDevice(target, 27);
            yield return (e.RoutingSidechainKind(target, -1, -1, 1, effect) == 1
                && e.RoutingSidechainKind(target, -1, -1, 1, midiKey) == 2
                && e.RoutingSidechainKind(target, -1, -1, 1, utility) == 0,
                "addressed capability distinguishes audio detectors, MIDI keys and incompatible devices");
            ulong identity = e.RoutingObjectId(target, -1, -1, 1, effect);
            var route = new RoutingSidechain(source, -1, true, 3.5f, 0.4f);
            e.ClearUndoHistory();
            yield return (e.SetRoutingSidechain(target, -1, -1, 1, effect, route) == 0
                && e.TryGetRoutingSidechain(target, -1, -1, 1, effect, out var value) && value == route
                && e.DeviceSidechainKey(target, effect) == new SidechainKey(source, -1)
                && e.DeviceSidechainTapPre(target, effect) && e.DeviceSidechainGain(target, effect) == 3.5f,
                "addressed sidechain connect publishes complete settings and existing controls read the same route");
            yield return (e.Undo() && !e.CanUndo && e.DeviceSidechainKey(target, effect) == SidechainKey.None
                && e.DeviceSidechainGain(target, effect) == 0 && !e.DeviceSidechainTapPre(target, effect)
                && e.RoutingObjectId(target, -1, -1, 1, effect) == identity,
                "one sidechain undo restores key/tap/gain without replacing the DSP instance identity");
            yield return (e.Redo() && e.TryGetRoutingSidechain(target, -1, -1, 1, effect, out value) && value == route,
                "sidechain redo restores all connection settings");
            e.ClearUndoHistory();
            yield return (e.SetRoutingSidechain(target, -1, -1, 1, effect, route) == 0 && !e.CanUndo
                && e.SetRoutingSidechain(target, -1, -1, 1, utility, route) == -1
                && e.SetRoutingSidechain(target, -1, -1, 2, 0, route) == -1
                && e.SetRoutingSidechain(target, -1, -1, 1, effect, route with { Source = int.MaxValue }) == -1
                && e.SetRoutingSidechain(target, -1, -1, 1, effect, route with { GainDb = float.NaN }) == -1 && !e.CanUndo,
                "duplicate sidechain connect and invalid type/source/nonfinite settings do not add history");
            int copy = e.DuplicateDevice(target, effect);
            yield return (e.DeviceSidechainKey(target, copy) == new SidechainKey(source, -1)
                && e.DeviceSidechainGain(target, copy) == 3.5f,
                "a duplicated device copies its effective graph-owned sidechain settings");
            e.SetDeviceSidechainGain(target, effect, -6); e.SetDeviceSidechainTapPre(target, effect, false);
            yield return (e.TryGetRoutingSidechain(target, -1, -1, 1, effect, out value)
                && value.GainDb == -6 && !value.TapPre && value.Source == source,
                "legacy gain/tap controls update the authoritative sidechain instead of a hidden device copy");
        }
        using (var e = new NotaEngine())
        {
            e.SetBpm(120); e.SetMetronome(false);
            int source = e.AddAudioTrack(), flux = e.AddFluxSynthTrack();
            var buffer = new float[512];
            float Peak()
            {
                float peak = 0;
                for (int n = 0; n < 16; ++n) { e.RenderOffline(buffer, 256, 48000); peak = Math.Max(peak, buffer.Max(Math.Abs)); }
                return peak;
            }
            e.TrackNoteOn(flux, 60, 0.8f); float before = Peak(); e.ClearUndoHistory();
            int result = e.SetRoutingSidechain(flux, -1, -1, 0, -1, new(source, -1, false, 0, 1));
            float after = Peak(); bool undo = e.Undo(); float restored = Peak();
            yield return (result == 0 && undo && before > 0.005f && after > 0.005f && restored > 0.005f,
                $"editing and undoing a listening instrument's sidechain preserves its sounding voice ({before:F3}/{after:F3}/{restored:F3})");
        }
        using (var e = new NotaEngine())
        {
            int source = e.AddInstrumentRackTrack(), part = e.RackAddChain(source, 0);
            int target = e.AddInstrumentRackTrack(), outer = e.RackAddChain(target, 4);
            int nested = RackMacroMapping.NestedRackBase - outer;
            int pad = e.RackDevAddChain(target, nested, 0);
            int effect = e.RackDevAddChainDevice(target, nested, pad, 1);
            ulong identity = e.RoutingObjectId(target, nested, pad, 1, effect);
            var route = new RoutingSidechain(source, part, true, -4, 0.75f);
            e.ClearUndoHistory();
            yield return (e.SetRoutingSidechain(target, nested, pad, 1, effect, route) == 0
                && e.TryGetRoutingSidechain(target, nested, pad, 1, effect, out var value) && value == route
                && e.SidechainRouteInUse(source, part),
                "nested Drum Rack detector accepts a part key and claims its prepared source slot");
            yield return (e.Undo() && !e.CanUndo && !e.SidechainRouteInUse(source, part)
                && e.TryGetRoutingSidechain(target, nested, pad, 1, effect, out value) && value.Source == -1
                && e.RoutingObjectId(target, nested, pad, 1, effect) == identity && e.Redo(),
                "nested sidechain undo/redo preserves the actual child instance and releases/reclaims its route slot");
            int duplicate = e.RackDevDuplicateChain(target, nested, pad);
            yield return (duplicate >= 0 && e.TryGetRoutingSidechain(target, nested, duplicate, 1, effect, out value)
                && value == route && e.Undo(),
                "duplicating a nested pad copies effective graph-owned keys before its children are published");
            e.RackRemoveChain(source, part);
            yield return (e.TryGetRoutingSidechain(target, nested, pad, 1, effect, out value) && value.Part == -2
                && e.Undo() && e.TryGetRoutingSidechain(target, nested, pad, 1, effect, out value) && value == route,
                "a graph-owned nested part key keeps stable identity through source-part deletion and undo");
        }
        using (var e = new NotaEngine())
        {
            string path = Path.Combine(Path.GetTempPath(), "nota-nested-key-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                using (var writer = new Nota.Infrastructure.WavWriter(path, 48000, 2, WavBitDepth.Float32)) writer.WriteFrames(new float[96000], 48000);
                e.SetBpm(120); e.SetMetronome(false);
                int source = e.AddInstrumentTrack(); e.SetTrackBuiltinInstrument(source, 0); e.SetTrackVolume(source, 0);
                int target = e.AddInstrumentRackTrack(), outer = e.RackAddChain(target, 4);
                int nested = RackMacroMapping.NestedRackBase - outer;
                int pad = e.RackDevAddSamplerChain(target, nested, path, 36, true);
                e.RackDevSetChainTriggerNote(target, nested, pad, 36);
                int comp = e.RackDevAddChainDevice(target, nested, pad, 1);
                e.RackDevChainDeviceParamSet(target, nested, pad, comp, 0, -50);
                e.RackDevChainDeviceParamSet(target, nested, pad, comp, 1, 10);
                e.RackDevChainDeviceParamSet(target, nested, pad, comp, 2, 1);
                e.RackDevChainDeviceParamSet(target, nested, pad, comp, 3, 1);
                var route = new RoutingSidechain(source, -1, true, 0, 1);
                e.SetRoutingSidechain(target, nested, pad, 1, comp, route);
                var buffer = new float[512];
                float Reduction()
                {
                    for (int i = 0; i < 96; ++i) e.RenderOffline(buffer, 256, 48000);
                    return e.RackDevChainDeviceGainReduction(target, nested, pad, comp);
                }
                e.TrackNoteOn(target, 36, 1); float silent = Reduction();
                e.TrackNoteOn(source, 60, 0.8f); float keyed = Reduction(); e.ClearUndoHistory();
                int result = e.SetRoutingSidechain(target, nested, pad, 1, comp, route with { GainDb = -120 });
                float trimmed = Reduction(); bool undo = e.Undo(); float restored = Reduction();
                yield return (silent < 0.1f && keyed > 3 && result == 0 && trimmed < 0.1f && undo && restored > 3,
                    $"nested Drum Rack detector processes actual pre-fader audio and undo restores its gain ({silent:F1}/{keyed:F1}/{trimmed:F1}/{restored:F1} dB)");
            }
            finally { File.Delete(path); }
        }
        using (var e = new NotaEngine())
        {
            int target = e.AddAudioTrack();
            int[] sources = Enumerable.Range(0, 17).Select(_ => e.AddAudioTrack()).ToArray();
            int[] effects = Enumerable.Range(0, 17).Select(_ => e.AddBuiltinDevice(target, 1)).ToArray();
            for (int n = 0; n < 16; ++n) e.SetRoutingSidechain(target, -1, -1, 1, effects[n], new(sources[n], -1, false, 0, 1));
            e.SetRoutingSidechain(target, -1, -1, 1, effects[16], new(sources[0], -1, false, -2, 0.5f));
            e.ClearUndoHistory();
            var replacement = new RoutingSidechain(sources[16], -1, true, 6, 0.25f);
            yield return (e.SidechainRoutesFree() == 0 && e.SetRoutingSidechain(target, -1, -1, 1, effects[0], replacement) == -2
                && e.TryGetRoutingSidechain(target, -1, -1, 1, effects[0], out var value)
                && value == new RoutingSidechain(sources[0], -1, false, 0, 1) && !e.CanUndo
                && sources.Take(16).All(id => e.SidechainRouteInUse(id, -1)),
                "full-pool reconnect rejects the complete transaction and preserves every existing listener/settings/history");
            yield return (e.SetRoutingSidechain(target, -1, -1, 1, effects[1], replacement) == 0
                && !e.SidechainRouteInUse(sources[1], -1) && e.SidechainRouteInUse(sources[16], -1)
                && e.Undo() && e.SidechainRouteInUse(sources[1], -1) && !e.SidechainRouteInUse(sources[16], -1),
                "full-pool reconnect can reuse the old key's sole slot and undo restores its allocation");
        }
    }
}
