// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SidechainRoutingTests
{
    private static IEnumerable<(bool, string)> MasterAudio()
    {
        const int rate = 48000, split = 256;
        string id = Guid.NewGuid().ToString("N");
        string bed = Path.Combine(Path.GetTempPath(), $"nota-master-bed-{id}.wav");
        string key = Path.Combine(Path.GetTempPath(), $"nota-master-key-{id}.wav");
        WavWriter.WriteStereo(bed, 2, rate, i => (0.05 * Math.Sin(2 * Math.PI * 337 * i / rate), 0));
        WavWriter.WriteStereo(key, 2, rate, i => (i < split ? 0.9 * Math.Sin(2 * Math.PI * 400 * i / rate) : 0, 0));
        try
        {
            (float[] Pcm, bool Route) Render(bool nested, bool joined, bool pre, bool realtime)
            {
                using var e = new NotaEngine { HybridBuffering = HybridBufferMode.Off };
                int master = e.MasterTrackId, music = e.AddAudioTrack(), detector = e.AddAudioTrack();
                e.SetTrackPan(music, -1); e.SetTrackPan(detector, -1);
                e.SetTrackVolume(detector, 0); e.SetMetronome(false);
                e.AddAudioClip(music, bed, 0); e.AddAudioClip(detector, key, 0);
                if (nested) e.SetTrackMainOutput(detector, -1); // exercise the custom renderer too
                int rack = -1, chain = -1, comp;
                if (nested)
                {
                    rack = e.AddBuiltinDevice(master, 5);
                    while (e.RackDevChainCount(master, rack) > 0) e.RackDevRemoveChain(master, rack, 0);
                    chain = e.RackDevAddChain(master, rack, -1);
                    comp = e.RackDevAddChainDevice(master, rack, chain, 1);
                    e.RackDevSetDryWet(master, rack, 1);
                    e.RackDevChainDeviceParamSet(master, rack, chain, comp, 0, -28);
                    e.RackDevChainDeviceParamSet(master, rack, chain, comp, 1, 10);
                    e.RackDevChainDeviceParamSet(master, rack, chain, comp, 2, 0.2f);
                }
                else
                {
                    comp = e.AddBuiltinDevice(master, 1);
                    e.DeviceSetParam(master, comp, 0, -28);
                    e.DeviceSetParam(master, comp, 1, 10);
                    e.DeviceSetParam(master, comp, 2, 0.2f);
                }
                e.ClearUndoHistory();
                var route = new RoutingSidechain(detector, -1, pre, 0, 1);
                bool routed = e.RoutingSidechainKind(master, rack, chain, 1, comp) == 1
                    && e.SetRoutingSidechain(master, rack, chain, 1, comp, route) == 0
                    && e.SidechainRouteInUse(detector, -1) && e.Undo() && !e.CanUndo
                    && !e.SidechainRouteInUse(detector, -1) && e.Redo()
                    && e.TryGetRoutingSidechain(master, rack, chain, 1, comp, out var restored) && restored == route;
                e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(split / 24000.0, 90)]);
                e.RenderOffline(new float[2], 1, rate);
                e.Seek(0); e.Play();
                float[] Step(int frames)
                {
                    var pcm = new float[frames * 2];
                    if (realtime) e.RenderDeviceBlock(pcm, frames);
                    else e.RenderOffline(pcm, frames, rate);
                    return pcm;
                }
                return (joined ? Step(split * 2) : Step(split).Concat(Step(split)).ToArray(), routed);
            }

            foreach (bool nested in new[] { false, true })
            {
                var first = Render(nested, true, true, false);
                var separate = Render(nested, false, true, false);
                var live = Render(nested, true, true, true);
                var post = Render(nested, true, false, false);
                float splitDiff = first.Pcm.Zip(separate.Pcm, (a, b) => Math.Abs(a - b)).Max();
                float liveDiff = first.Pcm.Zip(live.Pcm, (a, b) => Math.Abs(a - b)).Max();
                double Power(float[] pcm) => pcm.Skip(split).Take(split).Sum(x => (double)x * x);
                yield return (first.Route && separate.Route && live.Route && post.Route && splitDiff < 1e-6f
                    && liveDiff < 1e-6f && Power(post.Pcm) > 0.001 && Power(first.Pcm) < Power(post.Pcm) * 0.5,
                    $"Master {(nested ? "rack child" : "root detector")} receives aligned pre/post taps with undo (split delta {splitDiff:G3}, live delta {liveDiff:G3}, power {Power(first.Pcm):G3}/{Power(post.Pcm):G3})");
            }
        }
        finally { File.Delete(bed); File.Delete(key); }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in MasterAudio()) yield return result;
        using (var e = new NotaEngine())
        {
            int source = e.AddInstrumentRackTrack(), pad = e.RackAddChain(source, 0);
            int master = e.MasterTrackId, comp = e.AddBuiltinDevice(master, 1);
            e.SetTrackMainOutput(source, -1);
            e.DeviceSetParam(master, comp, 0, -42);
            e.DeviceSetParam(master, comp, 1, 10);
            e.DeviceSetParam(master, comp, 15, 1); // Compressor key listen outputs the actual detector signal
            var key = new RoutingSidechain(source, pad, true, 0, 1);
            bool routed = e.SetRoutingSidechain(master, -1, -1, 1, comp, key) == 0;
            var pcm = new float[512];
            e.RenderOffline(pcm, 256, 48000);
            float before = pcm.Max(Math.Abs);
            e.TrackNoteOn(source, 60, 0.8f);
            for (int i = 0; i < 4; ++i) e.RenderOffline(pcm, 256, 48000);
            float heard = pcm.Max(Math.Abs);
            yield return (routed && before == 0 && heard > 0.001f && e.SidechainRouteInUse(source, pad),
                $"Master detector receives an individual rack part from stopped live input (peak {heard:G3})");
        }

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
            int master = e.MasterTrackId, masterComp = e.AddBuiltinDevice(master, 1);
            var existingKey = new RoutingSidechain(sources[0], -1, true, 0, 1);
            e.ClearUndoHistory();
            yield return (e.SetRoutingSidechain(master, -1, -1, 1, masterComp, replacement) == -2 && !e.CanUndo
                && e.SetRoutingSidechain(master, -1, -1, 1, masterComp, existingKey) == 0 && e.SidechainRoutesFree() == 0
                && e.Undo() && !e.CanUndo,
                "Master detectors share the same key capacity, reject a new key in a full pool and can reuse an existing tap");
            yield return (e.SetRoutingSidechain(target, -1, -1, 1, effects[1], replacement) == 0
                && !e.SidechainRouteInUse(sources[1], -1) && e.SidechainRouteInUse(sources[16], -1)
                && e.Undo() && e.SidechainRouteInUse(sources[1], -1) && !e.SidechainRouteInUse(sources[16], -1),
                "full-pool reconnect can reuse the old key's sole slot and undo restores its allocation");
        }
    }
}
