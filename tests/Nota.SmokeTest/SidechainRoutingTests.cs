// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Engine;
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
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.Lookahead = LookaheadMode.Off;
                var master = e.Tracks.Master;
                var music = e.Tracks.AddAudio();
                var detector = e.Tracks.AddAudio();
                music.SetPan(-1); detector.SetPan(-1);
                detector.SetVolume(0); e.Transport.SetMetronome(false);
                music.Clips.AddAudio(bed, 0); detector.Clips.AddAudio(key, 0);
                if (nested) detector.DisconnectOutput(); // exercise the custom renderer too
                int rack = -1, chain = -1, comp;
                if (nested)
                {
                    rack = master.Devices.AddAudioEffectIndex(5);
                    var r = master.Devices.EffectRackAt(rack);
                    while (r.ChainCount > 0) r.RemoveChain(0);
                    chain = r.AddChain(-1);
                    comp = r.AddAudioEffect(chain, 1);
                    r.DryWet = 1;
                    r.SetChainDeviceParameter(chain, comp, 0, -28);
                    r.SetChainDeviceParameter(chain, comp, 1, 10);
                    r.SetChainDeviceParameter(chain, comp, 2, 0.2f);
                }
                else
                {
                    comp = master.Devices.AddAudioEffectIndex(1);
                    master.Devices.SetAudioEffectParameter(comp, 0, -28);
                    master.Devices.SetAudioEffectParameter(comp, 1, 10);
                    master.Devices.SetAudioEffectParameter(comp, 2, 0.2f);
                }
                e.History.Clear();
                var route = new SidechainSettings(detector.Id, -1, pre, 0, 1);
                bool routed = master.GetRoutingSidechainKind(rack, chain, 1, comp) == 1
                    && master.SetRoutingSidechain(rack, chain, 1, comp, route) == 0
                    && master.Devices.IsSidechainRouteInUse(detector.Id, -1) && e.History.Undo() && !e.History.CanUndo
                    && !master.Devices.IsSidechainRouteInUse(detector.Id, -1) && e.History.Redo()
                    && master.TryGetRoutingSidechain(rack, chain, 1, comp, out var restored) && restored == route;
                e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(split / 24000.0, 90)]);
                e.RenderOffline(new float[2], 1, rate);
                e.Transport.Seek(0); e.Transport.Play();
                float[] Step(int frames)
                {
                    var pcm = new float[frames * 2];
                    if (realtime) e.Diagnostics.RenderDeviceBlock(pcm, frames);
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

    private static IEnumerable<(bool, string)> MasterMidi()
    {
        const int rate = 48000, split = 4096;
        string wav = Path.Combine(Path.GetTempPath(), "nota-master-midi-key-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(wav, 2, rate, i =>
        {
            double sample = 0.12 * Math.Sin(Math.Tau * 277.18263 * i / rate);
            return (sample, sample);
        });
        try
        {
            (float[] Pcm, bool Route, int EndMask) Render(bool nested, bool joined, bool realtime, bool firstPitchChanged)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.Lookahead = LookaheadMode.Off;
                var master = e.Tracks.Master;
                var bed = e.Tracks.AddAudio();
                var source = e.Tracks.AddInstrument();
                e.Transport.SetMetronome(false); bed.Clips.AddAudio(wav, 0); source.SetMute(true);
                double boundary = split / 24000.0;
                int midi = source.Clips.AddMidi(0, 2);
                source.Clips.SetNotes(midi, [new MidiNote(firstPitchChanged ? 67 : 60, 0, boundary, 0.8f),
                    new MidiNote(62, boundary, 0.6, 0.8f)]);
                int rack = -1, chain = -1, color;
                if (nested)
                {
                    rack = master.Devices.AddAudioEffectIndex(5); chain = 0;
                    var r = master.Devices.EffectRackAt(rack);
                    color = r.AddAudioEffect(chain, 27);
                    r.SetChainDeviceParameter(chain, color, 3, 0);
                }
                else
                {
                    color = master.Devices.AddAudioEffectIndex(27);
                    master.Devices.SetAudioEffectParameter(color, 3, 0);
                }
                e.History.Clear();
                var key = new SidechainSettings(source.Id, -1, false, 0, 1);
                bool route = master.GetRoutingSidechainKind(rack, chain, 1, color) == 2
                    && master.SetRoutingSidechain(rack, chain, 1, color, key) == 0
                    && master.SetRoutingSidechain(rack, chain, 1, color, key with { Part = 0 }) == -1
                    && e.History.Undo() && !e.History.CanUndo && e.History.Redo();
                if (joined && !realtime && !firstPitchChanged)
                {
                    string bundle = Path.ChangeExtension(wav, ".nota");
                    try
                    {
                        var warnings = new List<string>();
                        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 0, false, false), warnings), bundle, e.Audio);
                        using var restored = new Nota.Engine.Engine();
                        warnings.AddRange(ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle));
                        var info = restored.Tracks.At(1)!;
                        route &= warnings.Count == 0
                            && restored.Tracks.Master.TryGetRoutingSidechain(rack, chain, 1, color, out var restoredKey)
                            && restoredKey == key with { Source = info.Id };
                    }
                    finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
                }
                int Mask()
                {
                    var scope = new float[1027];
                    int written = nested ? master.Devices.EffectRackAt(rack).ReadChainDeviceScope(chain, color, scope, scope.Length)
                        : master.Devices.ReadAudioEffectScope(color, scope, scope.Length);
                    return written == scope.Length ? (int)scope[^1] : -1;
                }
                e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(boundary, 90)]);
                e.RenderOffline(new float[split * 2], split, rate);
                e.Transport.Seek(0); e.Transport.Play();
                float[] Step(int frames)
                {
                    var pcm = new float[frames * 2];
                    if (realtime) e.Diagnostics.RenderDeviceBlock(pcm, frames);
                    else e.RenderOffline(pcm, frames, rate);
                    return pcm;
                }
                var output = joined ? Step(split * 2) : Step(split).Concat(Step(split)).ToArray();
                int held = Mask();
                e.Transport.Stop(); Step(256);
                e.Midi.NoteOn(source, 67, 0.9f); Step(256); bool stoppedLive = Mask() == 1 << 7;
                e.Midi.NoteOff(source, 67); Step(256);
                return (output, route && stoppedLive && Mask() == 0, held);
            }

            foreach (bool nested in new[] { false, true })
            {
                var joined = Render(nested, true, false, false);
                var separate = Render(nested, false, false, false);
                var live = Render(nested, true, true, false);
                var differentKey = Render(nested, true, false, true);
                float Delta(float[] other) => joined.Pcm.Zip(other, (a, b) => Math.Abs(a - b)).Max();
                float splitDiff = Delta(separate.Pcm), liveDiff = Delta(live.Pcm), keyDiff = Delta(differentKey.Pcm);
                yield return (joined.Route && separate.Route && live.Route && joined.EndMask == 1 << 2
                    && splitDiff < 1e-6f && liveDiff < 1e-6f && keyDiff > 0.001f,
                    $"Master {(nested ? "rack child" : "root device")} MIDI key changes the rendered audio at the right segment and survives save/load and stopped live input (mask {joined.EndMask}, split {splitDiff:G3}, live {liveDiff:G3}, pitch {keyDiff:G3})");
            }
        }
        finally { File.Delete(wav); }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in MasterAudio()) yield return result;
        foreach (var result in MasterMidi()) yield return result;
        using (var e = new Nota.Engine.Engine())
        {
            var source = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int pad = source.Rack.AddChain(0);
            var master = e.Tracks.Master;
            int comp = master.Devices.AddAudioEffectIndex(1);
            source.DisconnectOutput();
            master.Devices.SetAudioEffectParameter(comp, 0, -42);
            master.Devices.SetAudioEffectParameter(comp, 1, 10);
            master.Devices.SetAudioEffectParameter(comp, 15, 1); // Compressor key listen outputs the actual detector signal
            var key = new SidechainSettings(source.Id, pad, true, 0, 1);
            bool routed = master.SetRoutingSidechain(-1, -1, 1, comp, key) == 0;
            var pcm = new float[512];
            e.RenderOffline(pcm, 256, 48000);
            float before = pcm.Max(Math.Abs);
            e.Midi.NoteOn(source, 60, 0.8f);
            for (int i = 0; i < 4; ++i) e.RenderOffline(pcm, 256, 48000);
            float heard = pcm.Max(Math.Abs);
            yield return (routed && before == 0 && heard > 0.001f && master.Devices.IsSidechainRouteInUse(source.Id, pad),
                $"Master detector receives an individual rack part from stopped live input (peak {heard:G3})");
        }

        using (var e = new Nota.Engine.Engine())
        {
            var source = e.Tracks.AddAudio();
            var target = e.Tracks.AddAudio();
            int effect = target.Devices.AddAudioEffectIndex(1);
            int utility = target.Devices.AddAudioEffectIndex(2);
            int midiKey = target.Devices.AddAudioEffectIndex(27);
            yield return (target.GetRoutingSidechainKind(-1, -1, 1, effect) == 1
                && target.GetRoutingSidechainKind(-1, -1, 1, midiKey) == 2
                && target.GetRoutingSidechainKind(-1, -1, 1, utility) == 0,
                "addressed capability distinguishes audio detectors, MIDI keys and incompatible devices");
            ulong identity = target.GetRoutingObjectId(-1, -1, 1, effect);
            var route = new SidechainSettings(source.Id, -1, true, 3.5f, 0.4f);
            e.History.Clear();
            yield return (target.SetRoutingSidechain(-1, -1, 1, effect, route) == 0
                && target.TryGetRoutingSidechain(-1, -1, 1, effect, out var value) && value == route
                && target.Devices.GetAudioEffectSidechainKey(effect) == new SidechainKey(source.Id, -1)
                && target.Devices.GetAudioEffectSidechainTapPre(effect) && target.Devices.GetAudioEffectSidechainGain(effect) == 3.5f,
                "addressed sidechain connect publishes complete settings and existing controls read the same route");
            yield return (e.History.Undo() && !e.History.CanUndo && target.Devices.GetAudioEffectSidechainKey(effect) == new SidechainKey(-1, -1)
                && target.Devices.GetAudioEffectSidechainGain(effect) == 0 && !target.Devices.GetAudioEffectSidechainTapPre(effect)
                && target.GetRoutingObjectId(-1, -1, 1, effect) == identity,
                "one sidechain undo restores key/tap/gain without replacing the DSP instance identity");
            yield return (e.History.Redo() && target.TryGetRoutingSidechain(-1, -1, 1, effect, out value) && value == route,
                "sidechain redo restores all connection settings");
            e.History.Clear();
            yield return (target.SetRoutingSidechain(-1, -1, 1, effect, route) == 0 && !e.History.CanUndo
                && target.SetRoutingSidechain(-1, -1, 1, utility, route) == -1
                && target.SetRoutingSidechain(-1, -1, 2, 0, route) == -1
                && target.SetRoutingSidechain(-1, -1, 1, effect, route with { Source = int.MaxValue }) == -1
                && target.SetRoutingSidechain(-1, -1, 1, effect, route with { GainDb = float.NaN }) == -1 && !e.History.CanUndo,
                "duplicate sidechain connect and invalid type/source/nonfinite settings do not add history");
            int copy = target.Devices.DuplicateAudioEffect(effect);
            yield return (target.Devices.GetAudioEffectSidechainKey(copy) == new SidechainKey(source.Id, -1)
                && target.Devices.GetAudioEffectSidechainGain(copy) == 3.5f,
                "a duplicated device copies its effective graph-owned sidechain settings");
            target.Devices.SetAudioEffectSidechainGain(effect, -6); target.Devices.SetAudioEffectSidechainTapPre(effect, false);
            yield return (target.TryGetRoutingSidechain(-1, -1, 1, effect, out value)
                && value.GainDb == -6 && !value.TapPre && value.Source == source.Id,
                "legacy gain/tap controls update the authoritative sidechain instead of a hidden device copy");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
            var source = e.Tracks.AddAudio();
            var flux = e.Tracks.AddInstrument(InstrumentKind.FluxSynth);
            var buffer = new float[512];
            float Peak()
            {
                float peak = 0;
                for (int n = 0; n < 16; ++n) { e.RenderOffline(buffer, 256, 48000); peak = Math.Max(peak, buffer.Max(Math.Abs)); }
                return peak;
            }
            e.Midi.NoteOn(flux, 60, 0.8f); float before = Peak(); e.History.Clear();
            int result = flux.SetRoutingSidechain(-1, -1, 0, -1, new(source.Id, -1, false, 0, 1));
            float after = Peak(); bool undo = e.History.Undo(); float restored = Peak();
            yield return (result == 0 && undo && before > 0.005f && after > 0.005f && restored > 0.005f,
                $"editing and undoing a listening instrument's sidechain preserves its sounding voice ({before:F3}/{after:F3}/{restored:F3})");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var source = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int part = source.Rack.AddChain(0);
            var target = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int outer = target.Rack.AddChain(4);
            int nested = InstrumentRack.NestedRackAddress(outer);
            var nestedRack = target.Rack.NestedRack(outer);
            int pad = nestedRack.AddChain(0);
            int effect = nestedRack.AddAudioEffect(pad, 1);
            ulong identity = target.GetRoutingObjectId(nested, pad, 1, effect);
            var route = new SidechainSettings(source.Id, part, true, -4, 0.75f);
            e.History.Clear();
            yield return (target.SetRoutingSidechain(nested, pad, 1, effect, route) == 0
                && target.TryGetRoutingSidechain(nested, pad, 1, effect, out var value) && value == route
                && target.Devices.IsSidechainRouteInUse(source.Id, part),
                "nested Drum Rack detector accepts a part key and claims its prepared source slot");
            yield return (e.History.Undo() && !e.History.CanUndo && !target.Devices.IsSidechainRouteInUse(source.Id, part)
                && target.TryGetRoutingSidechain(nested, pad, 1, effect, out value) && value.Source == -1
                && target.GetRoutingObjectId(nested, pad, 1, effect) == identity && e.History.Redo(),
                "nested sidechain undo/redo preserves the actual child instance and releases/reclaims its route slot");
            int duplicate = nestedRack.DuplicateChain(pad);
            yield return (duplicate >= 0 && target.TryGetRoutingSidechain(nested, duplicate, 1, effect, out value)
                && value == route && e.History.Undo(),
                "duplicating a nested pad copies effective graph-owned keys before its children are published");
            source.Rack.RemoveChain(part);
            yield return (target.TryGetRoutingSidechain(nested, pad, 1, effect, out value) && value.Part == -2
                && e.History.Undo() && target.TryGetRoutingSidechain(nested, pad, 1, effect, out value) && value == route,
                "a graph-owned nested part key keeps stable identity through source-part deletion and undo");
        }
        using (var e = new Nota.Engine.Engine())
        {
            string path = Path.Combine(Path.GetTempPath(), "nota-nested-key-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                using (var writer = new Nota.Infrastructure.WavWriter(path, 48000, 2, WavBitDepth.Float32)) writer.WriteFrames(new float[96000], 48000);
                e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
                var source = e.Tracks.AddInstrument(); source.Devices.TrySetBuiltinInstrument(0); source.SetVolume(0);
                var target = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                int outer = target.Rack.AddChain(4);
                int nested = InstrumentRack.NestedRackAddress(outer);
                var nestedRack = target.Rack.NestedRack(outer);
                int pad = nestedRack.AddSamplerChain(path, 36, true);
                nestedRack.SetChainTriggerNote(pad, 36);
                int comp = nestedRack.AddAudioEffect(pad, 1);
                nestedRack.SetChainDeviceParameter(pad, comp, 0, -50);
                nestedRack.SetChainDeviceParameter(pad, comp, 1, 10);
                nestedRack.SetChainDeviceParameter(pad, comp, 2, 1);
                nestedRack.SetChainDeviceParameter(pad, comp, 3, 1);
                var route = new SidechainSettings(source.Id, -1, true, 0, 1);
                target.SetRoutingSidechain(nested, pad, 1, comp, route);
                var buffer = new float[512];
                float Reduction()
                {
                    for (int i = 0; i < 96; ++i) e.RenderOffline(buffer, 256, 48000);
                    return nestedRack.GetChainDeviceGainReduction(pad, comp);
                }
                e.Midi.NoteOn(target, 36, 1); float silent = Reduction();
                e.Midi.NoteOn(source, 60, 0.8f); float keyed = Reduction(); e.History.Clear();
                int result = target.SetRoutingSidechain(nested, pad, 1, comp, route with { GainDb = -120 });
                float trimmed = Reduction(); bool undo = e.History.Undo(); float restored = Reduction();
                yield return (silent < 0.1f && keyed > 3 && result == 0 && trimmed < 0.1f && undo && restored > 3,
                    $"nested Drum Rack detector processes actual pre-fader audio and undo restores its gain ({silent:F1}/{keyed:F1}/{trimmed:F1}/{restored:F1} dB)");
            }
            finally { File.Delete(path); }
        }
        using (var e = new Nota.Engine.Engine())
        {
            var target = e.Tracks.AddAudio();
            var sources = Enumerable.Range(0, 17).Select(_ => e.Tracks.AddAudio()).ToArray();
            int[] effects = Enumerable.Range(0, 17).Select(_ => target.Devices.AddAudioEffectIndex(1)).ToArray();
            for (int n = 0; n < 16; ++n) target.SetRoutingSidechain(-1, -1, 1, effects[n], new(sources[n].Id, -1, false, 0, 1));
            target.SetRoutingSidechain(-1, -1, 1, effects[16], new(sources[0].Id, -1, false, -2, 0.5f));
            e.History.Clear();
            var replacement = new SidechainSettings(sources[16].Id, -1, true, 6, 0.25f);
            yield return (target.Devices.SidechainRoutesFree == 0 && target.SetRoutingSidechain(-1, -1, 1, effects[0], replacement) == -2
                && target.TryGetRoutingSidechain(-1, -1, 1, effects[0], out var value)
                && value == new SidechainSettings(sources[0].Id, -1, false, 0, 1) && !e.History.CanUndo
                && sources.Take(16).All(s => target.Devices.IsSidechainRouteInUse(s.Id, -1)),
                "full-pool reconnect rejects the complete transaction and preserves every existing listener/settings/history");
            var master = e.Tracks.Master;
            int masterComp = master.Devices.AddAudioEffectIndex(1);
            var existingKey = new SidechainSettings(sources[0].Id, -1, true, 0, 1);
            e.History.Clear();
            yield return (master.SetRoutingSidechain(-1, -1, 1, masterComp, replacement) == -2 && !e.History.CanUndo
                && master.SetRoutingSidechain(-1, -1, 1, masterComp, existingKey) == 0 && master.Devices.SidechainRoutesFree == 0
                && e.History.Undo() && !e.History.CanUndo,
                "Master detectors share the same key capacity, reject a new key in a full pool and can reuse an existing tap");
            yield return (target.SetRoutingSidechain(-1, -1, 1, effects[1], replacement) == 0
                && !target.Devices.IsSidechainRouteInUse(sources[1].Id, -1) && target.Devices.IsSidechainRouteInUse(sources[16].Id, -1)
                && e.History.Undo() && target.Devices.IsSidechainRouteInUse(sources[1].Id, -1) && !target.Devices.IsSidechainRouteInUse(sources[16].Id, -1),
                "full-pool reconnect can reuse the old key's sole slot and undo restores its allocation");
        }
    }
}
