// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Thread-safe SilenceGate across built-in synths, idle-clock continuity
// (Twin/Keys/Mosaic/Rhythm), RackInstrument/DrumRack/RackDevice recursive idle propagation,
// Group/Return ActiveBusMask skipping, and PluginSleepMode C ABI (#1050).

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SilenceGateAndBusMaskTests
{
    private const int Block = 512, Rate = 48000;
    private const int EqKind = 0, ReverbKind = 2, DelayKind = 3, RackDeviceKind = 5;

    private static float[] RenderBlocks(Nota.Engine.Engine e, int blocks)
    {
        var all = new float[blocks * Block * 2];
        var buf = new float[Block * 2];
        for (int b = 0; b < blocks; b++)
        {
            e.RenderOffline(buf, Block, Rate);
            buf.CopyTo(all, b * Block * 2);
        }
        return all;
    }

    private static double PeakSlice(float[] pcm, int startBlock, int countBlocks)
    {
        int start = startBlock * Block * 2;
        int end = Math.Min(pcm.Length, (startBlock + countBlocks) * Block * 2);
        double peak = 0.0;
        for (int i = start; i < end; i++)
            peak = Math.Max(peak, Math.Abs(pcm[i]));
        return peak;
    }

    private static Nota.Engine.Engine BuildAllBuiltInSynthsSession(int threads, PluginSleepMode mode, bool includeClockSynths)
    {
        var e = new Nota.Engine.Engine();
        e.Diagnostics.RenderThreads = threads;
        e.RenderOffline(new float[Block * 2], Block, Rate);
        e.Transport.SetBpm(120);

        Track[] tracks =
        [
            e.Tracks.AddInstrument(),                          // 0: Synth
            e.Tracks.AddInstrument(InstrumentKind.BassSynth),
            e.Tracks.AddInstrument(InstrumentKind.VoltSynth),
            e.Tracks.AddInstrument(InstrumentKind.Monolith),
            e.Tracks.AddInstrument(InstrumentKind.OperatorSynth),
            e.Tracks.AddInstrument(InstrumentKind.WavetableSynth),
            e.Tracks.AddInstrument(InstrumentKind.FluxSynth),
            e.Tracks.AddInstrument(InstrumentKind.PendulumSynth),
            e.Tracks.AddInstrument(InstrumentKind.Pentad),
            e.Tracks.AddInstrument(InstrumentKind.Consort),
        ];

        for (int i = 0; i < tracks.Length; i++)
        {
            var t = tracks[i];
            t.SetVolume(0.25f);
            t.Devices.SetPluginSleepMode(-1, (int)mode);
            int clip1 = t.Clips.AddMidi(0.0, 0.5);
            t.Clips.SetNotes(clip1, [new MidiNote(48 + i, 0.0, 0.25, 0.8f)]);
            int clip2 = t.Clips.AddMidi(3.0, 0.5);
            t.Clips.SetNotes(clip2, [new MidiNote(60 + i, 0.0, 0.25, 0.8f)]);
        }

        if (includeClockSynths)
        {
            Track[] clockTracks =
            [
                e.Tracks.AddInstrument(InstrumentKind.Twin),
                e.Tracks.AddInstrument(InstrumentKind.Keys),
                e.Tracks.AddInstrument(InstrumentKind.RhythmMachine),
            ];
            foreach (var t in clockTracks)
            {
                t.SetVolume(0.25f);
                t.Devices.SetPluginSleepMode(-1, (int)mode);
                int clip1 = t.Clips.AddMidi(0.0, 0.5);
                t.Clips.SetNotes(clip1, [new MidiNote(48, 0.0, 0.25, 0.8f)]);
                int clip2 = t.Clips.AddMidi(3.0, 0.5);
                t.Clips.SetNotes(clip2, [new MidiNote(60, 0.0, 0.25, 0.8f)]);
            }
        }

        e.Transport.Seek(0);
        e.Transport.Play();
        return e;
    }

    private static (bool ok, string label) CheckSleepModeApiContract()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int eq = t.Devices.AddAudioEffectIndex(EqKind);

        if (t.Devices.GetPluginSleepMode(-1) != (int)PluginSleepMode.Auto)
            return (false, "default instrument sleep mode is Auto");
        if (t.Devices.GetPluginSleepMode(eq) != (int)PluginSleepMode.Auto)
            return (false, "default device sleep mode is Auto");

        t.Devices.SetPluginSleepMode(-1, (int)PluginSleepMode.Never);
        t.Devices.SetPluginSleepMode(eq, (int)PluginSleepMode.Never);
        if (t.Devices.GetPluginSleepMode(-1) != (int)PluginSleepMode.Never || t.Devices.GetPluginSleepMode(eq) != (int)PluginSleepMode.Never)
            return (false, "SetPluginSleepMode(Never) persists on instrument and device");

        t.Devices.SetPluginSleepMode(-1, (int)PluginSleepMode.Auto);
        t.Devices.SetPluginSleepMode(eq, (int)PluginSleepMode.Auto);
        if (t.Devices.GetPluginSleepMode(-1) != (int)PluginSleepMode.Auto || t.Devices.GetPluginSleepMode(eq) != (int)PluginSleepMode.Auto)
            return (false, "SetPluginSleepMode(Auto) restores default policy");

        bool rejectedDev = false, rejectedMode = false;
        try { t.Devices.SetPluginSleepMode(99, (int)PluginSleepMode.Never); } catch (EngineException) { rejectedDev = true; }
        try { t.Devices.SetPluginSleepMode(-1, 7); } catch (EngineException) { rejectedMode = true; }
        if (!rejectedDev || !rejectedMode)
            return (false, "SetPluginSleepMode rejects invalid device index and mode");

        if (t.Devices.GetPluginSleepMode(99) != (int)PluginSleepMode.Auto)
            return (false, "GetPluginSleepMode falls back cleanly to Auto for invalid addresses");

        return (true, "PluginSleepMode C ABI contract");
    }

    private static (bool ok, string label) CheckBuiltInSynthsParityAndWake()
    {
        // 120 BPM => 24000 samples/beat. 4 beats (~96000 samples) = ~188 blocks of 512 frames:
        // covers beat 0 note -> tail release -> >=250ms quiet sleep -> beat 3 wake note.
        const int blocks = 190;
        using var serialAuto = BuildAllBuiltInSynthsSession(0, PluginSleepMode.Auto, includeClockSynths: true);
        using var parallelAuto = BuildAllBuiltInSynthsSession(4, PluginSleepMode.Auto, includeClockSynths: true);
        using var serialNever = BuildAllBuiltInSynthsSession(0, PluginSleepMode.Never, includeClockSynths: true);

        float[] a0 = RenderBlocks(serialAuto, blocks);
        float[] a4 = RenderBlocks(parallelAuto, blocks);
        float[] n0 = RenderBlocks(serialNever, blocks);

        if (!a0.All(float.IsFinite) || !n0.All(float.IsFinite))
            return (false, "13 built-in synths remain finite across sleep and wake");
        if (PeakSlice(a0, 0, 20) <= 0.005 || PeakSlice(a0, 140, 40) <= 0.005)
            return (false, $"synths sound on both attack (peak={PeakSlice(a0, 0, 20):0.000}) and post-sleep wake (peak={PeakSlice(a0, 140, 40):0.000})");
        if (!a0.SequenceEqual(a4))
            return (false, "built-in synths match bit-identically between 0 and 4 helper threads across sleep and wake");
        // Before any sleep kicks in (while the beat-0 note is still held), Auto and Never match bit-identically.
        int preSleepSamples = 11 * Block * 2;
        if (!a0.AsSpan(0, preSleepSamples).SequenceEqual(n0.AsSpan(0, preSleepSamples)))
            return (false, "SilenceGate Auto matches Never bit-identically before entering sleep across all 13 built-in synths");

        // Verify per-synth wake + 0-vs-4 MT parity individually across auto-sleeping synths.
        (string Name, Func<Nota.Engine.Engine, Track> Add)[] gatedSynths =
        [
            ("Synth", e => e.Tracks.AddInstrument()),
            ("BassSynth", e => e.Tracks.AddInstrument(InstrumentKind.BassSynth)),
            ("VoltSynth", e => e.Tracks.AddInstrument(InstrumentKind.VoltSynth)),
            ("Monolith", e => e.Tracks.AddInstrument(InstrumentKind.Monolith)),
            ("OperatorSynth", e => e.Tracks.AddInstrument(InstrumentKind.OperatorSynth)),
            ("WavetableSynth", e => e.Tracks.AddInstrument(InstrumentKind.WavetableSynth)),
            ("FluxSynth", e => e.Tracks.AddInstrument(InstrumentKind.FluxSynth)),
            ("PendulumSynth", e => e.Tracks.AddInstrument(InstrumentKind.PendulumSynth)),
            ("Pentad", e => e.Tracks.AddInstrument(InstrumentKind.Pentad)),
            ("Consort", e => e.Tracks.AddInstrument(InstrumentKind.Consort)),
        ];
        foreach (var (name, addSynth) in gatedSynths)
        {
            static Nota.Engine.Engine MakeOne(Func<Nota.Engine.Engine, Track> add, int threads)
            {
                var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[Block * 2], Block, Rate);
                e.Transport.SetBpm(120);
                var t = add(e);
                int c1 = t.Clips.AddMidi(0.0, 0.5);
                t.Clips.SetNotes(c1, [new MidiNote(57, 0.0, 0.25, 0.85f)]);
                int c2 = t.Clips.AddMidi(3.0, 0.5);
                t.Clips.SetNotes(c2, [new MidiNote(69, 0.0, 0.25, 0.85f)]);
                e.Transport.Seek(0);
                e.Transport.Play();
                return e;
            }
            using var s0 = MakeOne(addSynth, 0);
            using var s4 = MakeOne(addSynth, 4);
            float[] o0 = RenderBlocks(s0, blocks);
            float[] o4 = RenderBlocks(s4, blocks);
            if (!o0.All(float.IsFinite) || PeakSlice(o0, 0, 20) <= 0.005 || PeakSlice(o0, 140, 40) <= 0.005)
                return (false, $"{name} sounds on attack and wakes cleanly after quiet gap");
            if (!o0.SequenceEqual(o4))
                return (false, $"{name} matches bit-identically between 0 and 4 helper threads across sleep/wake");
        }

        // Verify per-synth clean wake on parameter change after settling deep into sleep.
        using var paramWake = new Nota.Engine.Engine();
        var ops = paramWake.Tracks.AddInstrument(InstrumentKind.OperatorSynth);
        RenderBlocks(paramWake, 48); // > 0.5 s idle -> sleeping
        ops.Devices.SetPluginParameter(-1, 3, 0.7f);
        int clip = ops.Clips.AddMidi(0.0, 1.0);
        ops.Clips.SetNotes(clip, [new MidiNote(60, 0.0, 0.5, 0.9f)]);
        paramWake.Transport.Seek(0);
        paramWake.Transport.Play();
        float[] woken = RenderBlocks(paramWake, 8);
        if (PeakSlice(woken, 0, 8) <= 0.005 || !woken.All(float.IsFinite))
            return (false, "OperatorSynth wakes immediately on param tweak + note after sleep");

        return (true, "built-in synths sleep, wake, Auto/Never, and multi-thread parity");
    }

    private static (bool ok, string label) CheckLateNoteAfterSleep(string name, Func<Nota.Engine.Engine, Track> add)
    {
        const int frames = 64, samplesPerBeat = Rate / 2;
        const int startBeat = 4, noteOffset = frames - 6, pitch = 46;
        const double noteLength = 0.25;
        var buffer = new float[frames * 2];
        using var engine = new Nota.Engine.Engine();
        engine.Diagnostics.RenderThreads = 0;
        var track = add(engine);
        engine.Transport.SetBpm(120);
        int clip = track.Clips.AddMidi(startBeat, 1);
        track.Clips.SetNotes(clip, [new MidiNote(pitch, (double)noteOffset / samplesPerBeat, noteLength, 0.38f)]);
        engine.RenderOffline(buffer, frames, Rate);
        engine.Transport.Seek(0);
        engine.Transport.Play();

        // Beat 4 starts on a buffer boundary. The sleeping synth must account for the
        // 58 silent frames before note-on so the next buffer does not look like a seek.
        const int noteBlock = startBeat * samplesPerBeat / frames;
        const int offBlock = noteBlock + (noteOffset + (int)(noteLength * samplesPerBeat)) / frames;
        float peak = 0;
        for (int block = 0; block <= offBlock; block++)
        {
            engine.RenderOffline(buffer, frames, Rate);
            if (block < noteBlock || block >= offBlock) continue;
            if (track.ActiveVoiceCount != 1)
                return (false, $"{name} lost the sustained note {block - noteBlock} blocks after note-on");
            if (block > noteBlock)
                foreach (float sample in buffer)
                    peak = Math.Max(peak, Math.Abs(sample));
        }

        var held = new int[1];
        return (peak > 0.005f && track.ReadHeldNotes(held) == 0,
            $"{name} sustains a late-block note after auto-sleep through its scheduled note-off (#1176)");
    }

    private static (bool ok, string label) CheckRackAndArpSleep()
    {
        Nota.Engine.Engine MakeRackSession(int threads, PluginSleepMode mode)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.Transport.SetBpm(120);

            var instRack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            instRack.Rack.AddChain(14); // Pentad
            instRack.Rack.AddChainDevice(0, ReverbKind);
            instRack.Devices.SetPluginSleepMode(-1, (int)mode);
            int c1 = instRack.Clips.AddMidi(0.0, 0.5);
            instRack.Clips.SetNotes(c1, [new MidiNote(52, 0.0, 0.25, 0.85f)]);
            int c2 = instRack.Clips.AddMidi(3.0, 0.5);
            instRack.Clips.SetNotes(c2, [new MidiNote(64, 0.0, 0.25, 0.85f)]);

            var drumRack = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int padChain = drumRack.Rack.AddChain(7); // BassSynth pad
            drumRack.Rack.SetChainTriggerNote(padChain, 36); // C1 trigger note
            drumRack.Devices.SetPluginSleepMode(-1, (int)mode);
            int d1 = drumRack.Clips.AddMidi(0.0, 0.5);
            drumRack.Clips.SetNotes(d1, [new MidiNote(36, 0.0, 0.2, 0.9f)]);
            int d2 = drumRack.Clips.AddMidi(3.0, 0.5);
            drumRack.Clips.SetNotes(d2, [new MidiNote(36, 0.0, 0.2, 0.9f)]);

            int fxRack = instRack.Devices.AddAudioEffectIndex(RackDeviceKind);
            var er = instRack.Devices.EffectRackAt(fxRack);
            int ch = er.AddChain(-1);
            er.AddAudioEffect(ch, DelayKind);
            instRack.Devices.SetPluginSleepMode(fxRack, (int)mode);

            // Track with an Arpeggiator holding a long chord must stay awake cleanly through steps.
            var arpTrack = e.Tracks.AddInstrument();
            arpTrack.Devices.AddMidiEffect(0); // Arpeggiator
            arpTrack.Devices.SetPluginSleepMode(-1, (int)mode);
            int a1 = arpTrack.Clips.AddMidi(0.0, 3.0);
            arpTrack.Clips.SetNotes(a1, [new MidiNote(60, 0.0, 2.5, 0.7f)]);

            e.Transport.Seek(0);
            e.Transport.Play();
            return e;
        }

        const int blocks = 190;
        using var e0 = MakeRackSession(0, PluginSleepMode.Auto);
        using var e4 = MakeRackSession(4, PluginSleepMode.Auto);
        using var n0 = MakeRackSession(0, PluginSleepMode.Never);

        float[] r0 = RenderBlocks(e0, blocks);
        float[] r4 = RenderBlocks(e4, blocks);
        float[] rn = RenderBlocks(n0, blocks);

        if (!r0.All(float.IsFinite) || PeakSlice(r0, 0, 20) <= 0.005 || PeakSlice(r0, 140, 40) <= 0.005)
            return (false, "RackInstrument, DrumRack, RackDevice, and Arpeggiator sound on attack and wake");
        if (!r0.SequenceEqual(r4))
            return (false, "RackInstrument / DrumRack / RackDevice sleep matches across 0 vs 4 helper threads");
        if (!r0.SequenceEqual(rn))
            return (false, "RackInstrument / DrumRack / RackDevice Auto matches Never sleep mode bit-identically");

        return (true, "RackInstrument, DrumRack, RackDevice, and Arpeggiator sleep & wake parity");
    }

    private static (bool ok, string label) CheckGroupAndReturnBusMask()
    {
        static (Nota.Engine.Engine e, int idleGroup, int retIdle) MakeBusSession(int threads)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.Transport.SetBpm(120);

            var parentGroup = e.Tracks.AddGroup();
            var childGroup = e.Tracks.AddGroup();
            var idleGroup = e.Tracks.AddGroup();
            e.Tracks.SetGroup(childGroup, parentGroup);
            childGroup.Devices.AddAudioEffect(EqKind);
            parentGroup.Devices.AddAudioEffect(ReverbKind);
            idleGroup.Devices.AddAudioEffect(EqKind);

            var retActive = e.Tracks.AddReturn();
            var retIdle = e.Tracks.AddReturn();
            retActive.Devices.AddAudioEffect(ReverbKind);
            retIdle.Devices.AddAudioEffect(DelayKind);

            var activeInst = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
            e.Tracks.SetGroup(activeInst, childGroup);
            activeInst.SetSend(0, 0.25f);
            int c1 = activeInst.Clips.AddMidi(0.0, 0.5);
            activeInst.Clips.SetNotes(c1, [new MidiNote(45, 0.0, 0.3, 0.85f)]);
            int c2 = activeInst.Clips.AddMidi(3.0, 0.5);
            activeInst.Clips.SetNotes(c2, [new MidiNote(57, 0.0, 0.3, 0.85f)]);

            // A completely silent track sitting inside idleGroup: must never activate idleGroup or retIdle.
            var quietInst = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            e.Tracks.SetGroup(quietInst, idleGroup);

            e.Transport.Seek(0);
            e.Transport.Play();
            return (e, idleGroup.Id, retIdle.Id);
        }

        const int blocks = 190;
        var (b0, idleGroup, retIdle) = MakeBusSession(0);
        var (b4, _, _) = MakeBusSession(4);
        using var _b0 = b0;
        using var _b4 = b4;

        float[] p0 = RenderBlocks(b0, blocks);
        float[] p4 = RenderBlocks(b4, blocks);
        if (!p0.All(float.IsFinite) || PeakSlice(p0, 0, 20) <= 0.005 || PeakSlice(p0, 140, 40) <= 0.005)
            return (false, "nested Group + Return submix buses render attack and post-sleep wake");
        if (!p0.SequenceEqual(p4))
            return (false, "ActiveBusMask Group/Return skipping matches bit-identically with helper threads");

        var meters = new TrackMeter[b0.Tracks.Count];
        int filled = b0.Mixer.ReadTrackMeters(meters);
        if (filled != b0.Tracks.Count)
            return (false, "ReadTrackMeters covers all tracks after Group/Return skip");
        var idleGroupMeter = Array.Find(meters[..filled], m => m.TrackId == idleGroup).Meter;
        var idleReturnMeter = Array.Find(meters[..filled], m => m.TrackId == retIdle).Meter;
        if (idleGroupMeter.PeakLeft != 0f || idleGroupMeter.PeakRight != 0f ||
            idleReturnMeter.PeakLeft != 0f || idleReturnMeter.PeakRight != 0f)
            return (false, $"idle Group/Return meters zeroed while skipped (g={idleGroupMeter.PeakLeft}, r={idleReturnMeter.PeakLeft})");

        return (true, "ActiveBusMask nested Group & Return bus skipping parity");
    }

    public static IEnumerable<(bool ok, string label)> Run()
    {
        yield return CheckSleepModeApiContract();
        yield return CheckBuiltInSynthsParityAndWake();
        yield return CheckLateNoteAfterSleep("Consort", e => e.Tracks.AddInstrument(InstrumentKind.Consort));
        yield return CheckLateNoteAfterSleep("Pentad", e => e.Tracks.AddInstrument(InstrumentKind.Pentad));
        yield return CheckRackAndArpSleep();
        yield return CheckGroupAndReturnBusMask();
    }
}
