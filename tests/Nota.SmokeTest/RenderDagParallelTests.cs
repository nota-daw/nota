// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Parallel multi-group/sub-group + return DAG waves, intra-track multi-chain racks
// (Instrument Rack, Drum Rack, Effect Rack), deterministic polyphonic synth voice
// batching (Aurora/Wavetable, Twin, Consort), and sample-identical parity across
// 0 vs N worker threads (#1050).

using System.Runtime.InteropServices;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class RenderDagParallelTests
{
    private const int Rate = 48000;
    private const int EqKind = 0, CompKind = 1, ReverbKind = 2, DelayKind = 3, RackDeviceKind = 5, AmpKind = 6;
    private const int SynthKind = 0, VoltKind = 6;

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        yield return CheckGroupReturnSidechainDagParity();
        foreach (var item in CheckRackChainParallelParity()) yield return item;
        foreach (var item in CheckPolySynthVoiceBatchParity()) yield return item;
    }

    private static (float[] Pcm, double WorkerMs) RenderOfflineMeasured(Nota.Engine.Engine e, int frames, int blocks)
    {
        var all = new float[blocks * frames * 2];
        var buf = new float[frames * 2];
        double cpu0 = e.Diagnostics.RenderThreadsCpuSeconds;
        for (int b = 0; b < blocks; b++)
        {
            e.RenderOffline(buf, frames, Rate);
            buf.CopyTo(all, b * frames * 2);
        }
        double workerMs = (e.Diagnostics.RenderThreadsCpuSeconds - cpu0) * 1000.0;
        return (all, workerMs);
    }

    private static double PeakOf(float[] pcm)
    {
        double peak = 0.0;
        foreach (float x in pcm) peak = Math.Max(peak, Math.Abs(x));
        return peak;
    }

    private static void SetParamByName(Track track, int deviceIndex, string paramName, float normValue)
    {
        int n = track.Devices.GetPluginParameterCount(deviceIndex);
        for (int i = 0; i < n; i++)
        {
            if (track.Devices.GetPluginParameterName(deviceIndex, i).Contains(paramName, StringComparison.OrdinalIgnoreCase))
            {
                track.Devices.SetPluginParameter(deviceIndex, i, normValue);
                return;
            }
        }
        throw new InvalidOperationException($"Parameter '{paramName}' not found on track {track.Id} device {deviceIndex}");
    }

    // Nested groups (depth 1 & 2) + multiple return buses with intra-depth return-to-return sidechain + leaf sidechain.
    private static (bool Ok, string Label) CheckGroupReturnSidechainDagParity()
    {
        static (float[] Pcm, double WorkerMs) BuildAndRender(int threads)
        {
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[512 * 2], 512, Rate);
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);

            var outerGrp = e.Tracks.AddGroup()!;
            var innerA = e.Tracks.AddGroup()!;
            var innerB = e.Tracks.AddGroup()!;
            e.Tracks.SetGroup(innerA, outerGrp);
            e.Tracks.SetGroup(innerB, outerGrp);
            outerGrp.Devices.AddAudioEffectIndex(EqKind);
            innerA.Devices.AddAudioEffectIndex(CompKind);
            innerB.Devices.AddAudioEffectIndex(AmpKind);

            var ret0 = e.Tracks.AddReturn()!;
            var ret1 = e.Tracks.AddReturn()!;
            ret0.Devices.AddAudioEffectIndex(ReverbKind);
            int ret1Comp = ret1.Devices.AddAudioEffectIndex(CompKind);
            ret1.Devices.SetAudioEffectSidechainSource(ret1Comp, ret0.Id);

            Track[] leaves =
            [
                e.Tracks.AddInstrument(InstrumentKind.VoltSynth),
                e.Tracks.AddInstrument(InstrumentKind.WavetableSynth),
                e.Tracks.AddInstrument(InstrumentKind.VoltSynth),
                e.Tracks.AddInstrument(InstrumentKind.VoltSynth),
                e.Tracks.AddInstrument(InstrumentKind.VoltSynth),
                e.Tracks.AddInstrument(InstrumentKind.WavetableSynth)
            ];
            for (int i = 0; i < leaves.Length; i++)
            {
                var t = leaves[i];
                e.Tracks.SetGroup(t, (i % 2 == 0) ? innerA : innerB);
                t.SetVolume(0.25f);
                t.SetPan((i - 2.5f) * 0.2f);
                t.Devices.AddAudioEffectIndex(EqKind);
                int comp = t.Devices.AddAudioEffectIndex(CompKind);
                if (i >= 3) t.Devices.SetAudioEffectSidechainSource(comp, leaves[i - 3].Id);
                t.Devices.AddAudioEffectIndex(ReverbKind);
                t.SetSend(0, 0.20f);
                t.SetSend(1, 0.15f);
                int clip = t.Clips.AddMidi(0.0, 8.0);
                t.Clips.SetNotes(clip,
                [
                    new MidiNote(48 + i * 2, 0.0, 6.0, 0.8f),
                    new MidiNote(55 + i * 2, 0.0, 6.0, 0.7f),
                    new MidiNote(60 + i, 0.25, 6.0, 0.75f),
                    new MidiNote(64 + i, 0.5, 6.0, 0.75f)
                ]);
            }

            e.Transport.Seek(0.0);
            e.Transport.Play();
            return RenderOfflineMeasured(e, 512, 384);
        }

        var r0 = BuildAndRender(0);
        var r4 = BuildAndRender(4);
        bool ok = r0.Pcm.All(float.IsFinite) && PeakOf(r0.Pcm) > 0.01 && r0.Pcm.SequenceEqual(r4.Pcm) && r4.WorkerMs > 0.0;
        return (ok, $"group/return/sidechain DAG parity (0 vs 4 threads bit-identical, peak={PeakOf(r0.Pcm):0.000}, worker={r4.WorkerMs:0.0} ms)");
    }

    // Multi-chain racks (>= 2 active chains) fan out across audio workers and match serial output bit-for-bit.
    private static IEnumerable<(bool Ok, string Label)> CheckRackChainParallelParity()
    {
        // 1) Instrument Rack (6 Synth/Volt chains with inserts on one track).
        {
            static (float[] Pcm, double WorkerMs) RenderInstRack(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                for (int c = 0; c < 6; c++)
                {
                    int ci = r.Rack.AddChain((c % 2 == 0) ? VoltKind : SynthKind);
                    r.Rack.AddChainDevice(ci, EqKind);
                    r.Rack.AddChainDevice(ci, CompKind);
                    r.Rack.AddChainDevice(ci, ReverbKind);
                    r.Rack.SetChainPan(ci, (c - 2.5f) * 0.25f);
                }
                int clip = r.Clips.AddMidi(0.0, 4.0);
                r.Clips.SetNotes(clip,
                [
                    new MidiNote(48, 0.0, 2.0, 0.85f),
                    new MidiNote(55, 0.0, 2.0, 0.80f),
                    new MidiNote(60, 0.0, 2.0, 0.75f),
                    new MidiNote(64, 0.0, 2.0, 0.75f)
                ]);
                e.Transport.Seek(0.0);
                e.Transport.Play();
                // Windows charges CPU in coarse ticks per worker. Keep all four notes
                // sounding long enough to measure a tick even when six chains share the work.
                return RenderOfflineMeasured(e, 512, OperatingSystem.IsWindows() ? 160 : 48);
            }

            var s0 = RenderInstRack(0);
            var s4 = RenderInstRack(4);
            bool ok = s0.Pcm.All(float.IsFinite) && PeakOf(s0.Pcm) > 0.01 && s0.Pcm.SequenceEqual(s4.Pcm) && s4.WorkerMs > 0.0;
            yield return (ok, $"InstrumentRack 6-chain parallel parity (0 vs 4 threads bit-identical, peak={PeakOf(s0.Pcm):0.000}, worker={s4.WorkerMs:0.0} ms)");
        }

        // 2) Drum Rack (6 pads hit together with inserts).
        {
            static float[] RenderDrumRack(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var r = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
                var notes = new MidiNote[6];
                for (int c = 0; c < 6; c++)
                {
                    int ci = r.Rack.AddChain(VoltKind);
                    r.Rack.SetChainTriggerNote(ci, 36 + c);
                    r.Rack.AddChainDevice(ci, EqKind);
                    r.Rack.AddChainDevice(ci, CompKind);
                    notes[c] = new MidiNote(36 + c, 0.0, 1.5, 0.8f);
                }
                int clip = r.Clips.AddMidi(0.0, 4.0);
                r.Clips.SetNotes(clip, notes);
                e.Transport.Seek(0.0);
                e.Transport.Play();
                return RenderOfflineMeasured(e, 512, 32).Pcm;
            }

            var d0 = RenderDrumRack(0);
            var d4 = RenderDrumRack(4);
            bool ok = d0.All(float.IsFinite) && PeakOf(d0) > 0.01 && d0.SequenceEqual(d4);
            yield return (ok, $"DrumRack 6-pad parallel parity (0 vs 4 threads bit-identical, peak={PeakOf(d0):0.000})");
        }

        // 3) Audio Effect Rack (6 parallel chains with FX inserts).
        {
            static float[] RenderEffectRack(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
                int rk = t.Devices.AddAudioEffectIndex(RackDeviceKind);
                var rack = t.Devices.EffectRackAt(rk);
                for (int c = 0; c < 6; c++)
                {
                    int ci = rack.AddChain(-1);
                    rack.AddAudioEffect(ci, EqKind);
                    rack.AddAudioEffect(ci, CompKind);
                    rack.AddAudioEffect(ci, AmpKind);
                    rack.AddAudioEffect(ci, DelayKind);
                }
                int clip = t.Clips.AddMidi(0.0, 4.0);
                t.Clips.SetNotes(clip, [new MidiNote(52, 0.0, 2.0, 0.85f), new MidiNote(64, 0.0, 2.0, 0.8f)]);
                e.Transport.Seek(0.0);
                e.Transport.Play();
                return RenderOfflineMeasured(e, 512, 32).Pcm;
            }

            var e0 = RenderEffectRack(0);
            var e4 = RenderEffectRack(4);
            bool ok = e0.All(float.IsFinite) && PeakOf(e0) > 0.01 && e0.SequenceEqual(e4);
            yield return (ok, $"EffectRack 6-chain parallel parity (0 vs 4 threads bit-identical, peak={PeakOf(e0):0.000})");
        }
    }

    // Single-track heavy polyphony across Aurora (Wavetable), Twin, and Consort matches 0 vs 4 threads sample-for-sample.
    internal static IEnumerable<(bool Ok, string Label)> CheckPolySynthVoiceBatchParity()
    {
        static MidiNote[] ChordNotes(int count, int basePitch, double lengthBeats = 2.0)
        {
            var notes = new MidiNote[count];
            for (int i = 0; i < count; i++) notes[i] = new MidiNote(basePitch + i * 2, 0.0, lengthBeats, 0.7f);
            return notes;
        }

        // 1) Aurora / WavetableSynth (12 active voices)
        {
            static (float[] Pcm, double WorkerMs) RenderAurora(int threads)
            {
                const int frames = 512, blocks = 768, bpm = 120;
                // A short render can report zero worker CPU time on Windows. Sustain all
                // 12 voices beyond the measurement window so every block can batch them.
                double chordBeats = Math.Ceiling((double)frames * blocks / Rate * bpm / 60) + 1;
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[frames * 2], frames, Rate);
                e.Transport.SetBpm(bpm);
                var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
                int clip = t.Clips.AddMidi(0.0, chordBeats);
                t.Clips.SetNotes(clip, ChordNotes(12, 42, chordBeats));
                e.Transport.Seek(0.0);
                e.Transport.Play();
                return RenderOfflineMeasured(e, frames, blocks);
            }

            var w0 = RenderAurora(0);
            var w4 = RenderAurora(4);
            bool finite = w0.Pcm.All(float.IsFinite) && w4.Pcm.All(float.IsFinite);
            double peak = PeakOf(w0.Pcm);
            bool identical = MemoryMarshal.AsBytes(w0.Pcm.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(w4.Pcm.AsSpan()));
            bool ok = finite && peak > 0.01 && identical && w4.WorkerMs > 0.0;
            yield return (ok, $"Aurora (Wavetable) 12-voice parallel batch parity (finite={finite}, identical={identical}, peak={peak:0.000}, worker={w4.WorkerMs:G17} ms)");
        }

        // 2) Twin (10 active voices)
        {
            static float[] RenderTwin(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.Twin);
                int clip = t.Clips.AddMidi(0.0, 4.0);
                t.Clips.SetNotes(clip, ChordNotes(10, 44));
                e.Transport.Seek(0.0);
                e.Transport.Play();
                return RenderOfflineMeasured(e, 512, 32).Pcm;
            }

            var t0 = RenderTwin(0);
            var t4 = RenderTwin(4);
            bool ok = t0.All(float.IsFinite) && PeakOf(t0) > 0.01 && t0.SequenceEqual(t4);
            yield return (ok, $"Twin 10-voice parallel batch parity (0 vs 4 threads bit-identical, peak={PeakOf(t0):0.000})");
        }

        // 3) Consort in True-Poly mode (10 active voices)
        {
            static float[] RenderConsort(int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.Consort);
                SetParamByName(t, -1, "True-Poly", 1.0f);
                int clip = t.Clips.AddMidi(0.0, 4.0);
                t.Clips.SetNotes(clip, ChordNotes(10, 44));
                e.Transport.Seek(0.0);
                e.Transport.Play();
                return RenderOfflineMeasured(e, 512, 32).Pcm;
            }

            var c0 = RenderConsort(0);
            var c4 = RenderConsort(4);
            bool ok = c0.All(float.IsFinite) && PeakOf(c0) > 0.01 && c0.SequenceEqual(c4);
            yield return (ok, $"Consort True-Poly 10-voice parallel batch parity (0 vs 4 threads bit-identical, peak={PeakOf(c0):0.000})");
        }
    }
}
