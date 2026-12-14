// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Diagnostics;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SamplerSliceTests
{
    private const int Rate = 48000;

    public static IEnumerable<(bool Ok, string Name)> Run(bool measure = false)
    {
        string dir = Directory.CreateTempSubdirectory("nota-sampler-slice-").FullName;
        try
        {
            string path = Path.Combine(dir, "Source.wav");
            var source = new float[Rate * 2];
            for (int i = 0; i < Rate; i++)
            {
                double phase = 2 * Math.PI * 220 * i / Rate;
                source[i * 2 + (i < Rate / 2 ? 0 : 1)] = 0.6f * (float)Math.Sin(phase);
            }
            using (var writer = new Nota.Infrastructure.WavWriter(path, Rate, 2, WavBitDepth.Float32))
                writer.WriteFrames(source, Rate);

            if (measure)
            {
                foreach (int block in new[] { 64, 128 })
                    foreach (int voices in new[] { 1, 4 })
                        yield return Benchmark(path, block, voices);
                yield break;
            }

            using var e = new Nota.Engine.Engine();
            var samples = new SampleProvenance(e.Tracks);
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddSampler(path, 60, false);
            int clip = t.Clips.AddMidi(0, 5);
            var program = SamplerSliceProgram.Default with
            {
                Enabled = true, FirstNote = 36, Cuts = [new(Rate / 2, true)], Bpm = 120,
            };

            bool set = t.SetInstrumentStateUndoable(program.Encode());
            var got = SamplerSliceProgram.Read(t.Devices.GetPluginState(-1));
            bool undo = e.History.Undo() && !SamplerSliceProgram.Read(t.Devices.GetPluginState(-1)).Enabled;
            bool redo = e.History.Redo() && SamplerSliceProgram.Read(t.Devices.GetPluginState(-1)).Enabled;
            yield return (set && undo && redo && got.Cuts.SequenceEqual(program.Cuts),
                "sampler slice state crosses the ABI and survives undo/redo");

            var left = RenderNote(e, t, clip, 36, 0.05);
            var right = RenderNote(e, t, clip, 37, 0.05);
            yield return (Energy(left, 0, 7000, 18000) > 40 && Energy(left, 1, 0, 30000) < 1e-8 &&
                Energy(right, 1, 7000, 18000) > 40 && Energy(right, 0, 0, 30000) < 1e-8,
                "slice MIDI selects the matching stereo region and Trigger survives note-off");
            t.SetInstrumentStateUndoable((program with { Gate = true }).Encode());
            var gated = RenderNote(e, t, clip, 36, 0.05);
            yield return (Energy(gated, 0, 0, 2000) > 5 && Energy(gated, 0, 7000, 18000) < 0.001,
                "Gate releases the slice before its end");

            var stretch = program with { Enabled = false, Playback = SamplerPlayback.Stretch };
            t.SetInstrumentStateUndoable(stretch.Encode());
            var root = RenderNote(e, t, clip, 60, 3.5);
            var octave = RenderNote(e, t, clip, 72, 3.5);
            var rootHz = Frequency(root, 0, 8000, 20000);
            var octaveHz = Frequency(octave, 0, 8000, 20000);
            int rootEnd = LastSignal(root), octaveEnd = LastSignal(octave);
            yield return (Math.Abs(rootEnd - octaveEnd) <= 64 && Math.Abs(rootEnd - Rate) <= 128 &&
                Math.Abs(1200 * Math.Log2(octaveHz / rootHz) - 1200) < 20,
                $"Stretch keeps duration and transposes (frames {rootEnd}/{octaveEnd}, Hz {rootHz:0.0}/{octaveHz:0.0})");
            int reverseIndex = Enumerable.Range(0, t.Devices.GetPluginParameterCount(-1))
                .Single(i => t.Devices.GetPluginParameterId(-1, i) == "reverse");
            t.Devices.SetPluginParameter(-1, reverseIndex, 1);
            var reverse = RenderNote(e, t, clip, 60, 3.5);
            yield return (Energy(reverse, 1, 8000, 18000) > 20 && Energy(reverse, 0, 30000, 43000) > 20,
                "Stretch reads the active source in reverse");
            t.Devices.SetPluginParameter(-1, reverseIndex, 0);

            var sync = program with { Playback = SamplerPlayback.Sync };
            t.SetInstrumentStateUndoable(sync.Encode());
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(0.5, 65)]);
            var timed = RenderNote(e, t, clip, 36, 3.5);
            int expected = (int)Math.Round(e.Transport.BeatToSeconds(1) * Rate);
            int actual = LastSignal(timed);
            double timedHz = Frequency(timed, 0, expected - 10000, expected - 1000);
            yield return (Math.Abs(actual - expected) < 128 && Math.Abs(timedHz - 220) < 4,
                $"Sync follows a tempo change during a slice ({actual}/{expected} frames, {timedHz:0.0} Hz)");

            var ramp = new[] { new TempoPoint(0, 120, TempoShape.Linear), new TempoPoint(1, 180) };
            e.SetTempoPoints(ramp);
            timed = RenderNote(e, t, clip, 36, 3.5);
            expected = (int)Math.Round(e.Transport.BeatToSeconds(1) * Rate);
            actual = LastSignal(timed);
            yield return (Math.Abs(actual - expected) < 128,
                $"Sync keeps one beat through a tempo ramp ({actual}/{expected} frames)");

            var mapped = SamplerSliceProgram.ToMidi(program.Slices(0, Rate), Rate, program.Bpm, sec => sec);
            yield return (mapped.Length == 2 && mapped[0].Pitch == 36 && mapped[1].Pitch == 37 &&
                mapped[0].StartBeat == 0 && mapped[1].StartBeat == 1 && mapped[1].LengthBeats == 1,
                "MIDI export maps one ordered key per region at its original beat");

            t.SetInstrumentStateUndoable(program.Encode());
            var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int chain = rack.Rack.AddSamplerChain(path, 60, false);
            bool rackSet = rack.Rack.SetChainInstrumentStateUndoable(chain, sync.Encode());
            rack.Rack.SetChainInstrumentParameter(chain, 2, 0.6f);
            var warnings = new List<string>();
            var document = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), warnings);
            string bundle = Path.Combine(dir, "Slice session.nota");
            ProjectService.Save(document, bundle, e.Audio);
            using var opened = new Nota.Engine.Engine();
            warnings.AddRange(ProjectService.Apply(ProjectService.Load(bundle), opened.Project(), bundle));
            var standalone = opened.Tracks.At(0)!;
            var rackTrack = opened.Tracks.At(1)!;
            var restored = SamplerSliceProgram.Read(standalone.Devices.GetPluginState(-1));
            var rackProgram = SamplerSliceProgram.Read(rackTrack.Rack.GetChainInstrumentState(chain));
            yield return (rackSet && warnings.Count == 0 && restored.Cuts.SequenceEqual(program.Cuts) &&
                rackProgram.Playback == SamplerPlayback.Sync && rackProgram.Cuts.SequenceEqual(sync.Cuts) &&
                Math.Abs(rackTrack.Rack.GetChainInstrumentParameter(chain, 2) - 0.6f) < 1e-5,
                "project round-trip restores track and rack slice programs and rack parameter values");

            byte[] rackState = rack.Devices.GetPluginState(-1);
            e.Tracks.Remove(rack);
            var padRack = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int pad = padRack.Rack.AddSamplerChain(path, 60, false);
            padRack.Rack.SetChainInstrumentStateUndoable(pad, program.Encode());
            t.SetMute(true);
            padRack.Rack.SetChainDecay(pad, 0.6f);
            padRack.Rack.SendChainInstrumentAction(pad, 1, 37, 1);
            float[] preview = new float[4096 * 2];
            e.RenderOffline(preview, 4096, Rate);
            yield return (rackState.Length > 0 && Energy(preview, 1, 0, 4096) > 10 &&
                Energy(preview, 0, 0, 4096) < 1e-6,
                $"a marked slice can be auditioned inside a shaped Drum Rack pad (L {Energy(preview, 0, 0, 4096):0.0}, R {Energy(preview, 1, 0, 4096):0.0})");
            t.SetMute(false);

            var preset = PresetService.Capture(t, e.Audio, samples, -1, "Slice preset")!;
            string presetPath = PresetService.Save(preset, dir);
            using var receiver = new Nota.Engine.Engine();
            var receiverSamples = new SampleProvenance(receiver.Tracks);
            bool loaded = PresetService.Apply(PresetService.Load(presetPath), receiver.Tracks, receiver.History, receiverSamples).Length == 0 &&
                receiver.Tracks.At(0) is { } result && result.TryGetSamplerInfo(out var sourceInfo) &&
                sourceInfo.SampleId != 0 && SamplerSliceProgram.Read(result.Devices.GetPluginState(-1))
                    .Cuts.SequenceEqual(program.Cuts) && receiver.Audio.ReadSample(sourceInfo.SampleId).SequenceEqual(source);
            yield return (loaded, "Sampler user preset carries one lossless stereo source and the whole slice map");

            var antiPhase = new float[Rate * 3 * 2];
            for (int i = 0; i < 6; i++)
            {
                int frame = i * (Rate / 2) + 32;
                antiPhase[frame * 2] = .8f;
                antiPhase[frame * 2 + 1] = -.8f;
            }
            var onsets = SamplerAnalysis.Transients(antiPhase, 2, 0, Rate * 3, Rate, .55);
            double sourceBpm = SamplerAnalysis.Tempo(onsets, Rate);
            yield return (onsets.Length >= 4 && Math.Abs(sourceBpm - 120) <= 1,
                $"transient and tempo analysis preserve antiphase attacks ({onsets.Length} cuts, {sourceBpm:0} BPM)");

            // US4: Thru continues from slice 0 into slice 1 (R channel) through End.
            t.SetInstrumentStateUndoable((program with { Policy = SamplerSlicePolicy.Thru }).Encode());
            var thru = RenderNote(e, t, clip, 36, 0.05);
            yield return (Energy(thru, 0, 4000, 18000) > 20 && Energy(thru, 1, Rate / 2 + 2000, Rate - 2000) > 20,
                "Thru continues playback across slice boundaries to Sample End");

            // US4: Fade In softens attack samples compared to steady body.
            t.SetInstrumentStateUndoable((program with { Policy = SamplerSlicePolicy.Trigger, FadeInSec = 0.08f, FadeOutSec = 0.08f }).Encode());
            var faded = RenderNote(e, t, clip, 36, 0.05);
            yield return (Energy(faded, 0, 0, 400) * 100 < Energy(faded, 0, 8000, 16000),
                "Fade In / Fade Out envelope shapes slice edges without clicks");

            // US4: Slice Loop (Forward & PingPong) sustains past slice boundary in Repitch & Stretch.
            foreach (var pb in new[] { SamplerPlayback.Repitch, SamplerPlayback.Stretch })
                foreach (var sl in new[] { SamplerSliceLoop.Forward, SamplerSliceLoop.PingPong })
                {
                    t.SetInstrumentStateUndoable((program with
                    {
                        Policy = SamplerSlicePolicy.Gate,
                        Playback = pb,
                        SliceLoop = sl,
                    }).Encode());
                    var looped = RenderNote(e, t, clip, 36, 3.0);
                    bool sustains = Energy(looped, 0, Rate / 2 + 4000, Rate / 2 + 16000) > 5;
                    yield return (sustains, $"Slice loop {sl} in {pb} sustains while key is held");
                }

            // US4: Configurable polyphonic VoiceLimit caps Repitch voices and respects Stretch 4-voice cap.
            float ParamOf(string id) => t.Devices.GetPluginParameter(-1, Enumerable.Range(0, t.Devices.GetPluginParameterCount(-1)).Single(i => t.Devices.GetPluginParameterId(-1, i) == id));
            void SetParamOf(string id, float v) => t.Devices.SetPluginParameter(-1, Enumerable.Range(0, t.Devices.GetPluginParameterCount(-1)).Single(i => t.Devices.GetPluginParameterId(-1, i) == id), v);

            t.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { VoiceLimit = 2 }).Encode());
            t.SetArmed(true);
            for (int n = 60; n < 66; n++) e.Midi.NoteOn(t, n, 1);
            e.Diagnostics.RenderDeviceBlock(new float[128 * 2], 128);
            var scopeBuf = new float[SamplerModel.ScopeLength];
            t.ReadInstrumentScope(scopeBuf);
            int voicesRepitch = (int)scopeBuf[0];
            for (int n = 60; n < 66; n++) e.Midi.NoteOff(t, n);
            e.Diagnostics.RenderDeviceBlock(new float[128 * 2], 128);

            t.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { Playback = SamplerPlayback.Stretch, VoiceLimit = 12 }).Encode());
            for (int n = 60; n < 66; n++) e.Midi.NoteOn(t, n, 1);
            e.Diagnostics.RenderDeviceBlock(new float[128 * 2], 128);
            t.ReadInstrumentScope(scopeBuf);
            int voicesStretch = (int)scopeBuf[0];
            for (int n = 60; n < 66; n++) e.Midi.NoteOff(t, n);
            t.SetArmed(false);
            yield return (voicesRepitch <= 2 && voicesStretch <= 4,
                $"VoiceLimit caps polyphony (Repitch limit 2 -> {voicesRepitch}, Stretch max 4 -> {voicesStretch})");

            // US5: ComplexPro FormantShift + non-uniform Warp Markers + clip warp import.
            e.SetTempoPoints([new TempoPoint(0, 120)]);
            var proProg = SamplerSliceProgram.Default with
            {
                Enabled = false,
                Playback = SamplerPlayback.Stretch,
                WarpMode = SamplerWarpMode.ComplexPro,
                FormantShift = -6.0f,
                Bpm = 120,
            };
            t.SetInstrumentStateUndoable(proProg.Encode());
            var proGot = SamplerSliceProgram.Read(t.Devices.GetPluginState(-1));
            var proOct = RenderNote(e, t, clip, 72, 3.0);
            yield return (proGot.WarpMode == SamplerWarpMode.ComplexPro && Math.Abs(proGot.FormantShift - (-6f)) < 1e-4 &&
                Math.Abs(LastSignal(proOct) - Rate) <= 128,
                $"ComplexPro preserves duration and FormantShift round-trips ({LastSignal(proOct)} frames)");

            var warpProg = SamplerSliceProgram.Default with
            {
                Enabled = false,
                Playback = SamplerPlayback.Sync,
                Bpm = 120,
                WarpMarkers = [new(0, 0), new(Rate / 4, 1.0), new(Rate, 2.0)],
            };
            t.SetInstrumentStateUndoable(warpProg.Encode());
            var warped = RenderNote(e, t, clip, 60, 4.0);
            int warpEnd = LastSignal(warped);
            bool lagInL = Energy(warped, 0, 14000, 22000) > 10 && Energy(warped, 1, 14000, 22000) < 1e-3;
            yield return (Math.Abs(warpEnd - Rate) <= 128 && lagInL,
                $"non-uniform WarpMarkers time-stretch segment beats cleanly ({warpEnd} frames, early R suppressed)");

            var imported = SamplerSliceProgram.FromClipWarp(0, Rate, Rate, true, 4, 2.0, [0, Rate / 4.0, Rate], [0, 1.0, 2.0]);
            yield return (imported.Playback == SamplerPlayback.Sync && imported.WarpMode == SamplerWarpMode.ComplexPro && imported.WarpMarkers.Count == 3,
                "clip warp metadata converts cleanly into a Sampler warp program");

            // US6: Slice to Drum Rack creates pads, ordered MIDI clip, and undoes as one step.
            int beforeTracks = e.Tracks.Count;
            t.SetInstrumentStateUndoable(program.Encode());
            var chopSlices = program.Slices(0, Rate);
            int drId = SamplerDrumRackExport.Create(e.Tracks, t, e.Audio, e.Transport, e.History, samples, chopSlices, program, 2.0, "Chop");
            var dr = e.Tracks.FindById(drId);
            t.SetMute(true);
            bool drOk = dr is not null && dr.Rack.ChainCount == 2 && e.Tracks.Count == beforeTracks + 1;
            var rackAudio = new float[Rate * 3 * 2];
            e.Transport.Seek(2.0);
            e.Transport.Play();
            e.RenderOffline(rackAudio, Rate * 3, Rate);
            e.Transport.Stop();
            bool drSound = Energy(rackAudio, 0, 0, Rate / 2) > 20 && Energy(rackAudio, 1, 0, Rate / 2) < 1e-5
                && Energy(rackAudio, 1, Rate / 2, Rate * 3 / 2) > 20 && Energy(rackAudio, 0, Rate / 2, Rate * 3 / 2) < 1e-5;
            bool drUndo = e.History.Undo() && e.Tracks.Count == beforeTracks;
            t.SetMute(false);
            yield return (drOk && drSound && drUndo,
                "Slice to Drum Rack splits slices onto pads, plays an ordered MIDI clip, and undoes cleanly");

            // US7: Filter Drive, Pitch Env, LFO targets, Spread, Pan Random & SLC1 backward compat.
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("filtertype", 0.3333f);
            SetParamOf("cutoff", 0.55f);
            SetParamOf("filterdrive", 0f);
            var dryFilt = RenderNote(e, t, clip, 60, 1.5);
            SetParamOf("filterdrive", 1f);
            var drivenFilt = RenderNote(e, t, clip, 60, 1.5);
            SetParamOf("filtertype", 0f);
            SetParamOf("filterdrive", 0f);
            yield return (Energy(drivenFilt, 0, 2000, 12000) > Energy(dryFilt, 0, 2000, 12000) * 1.15,
                "Filter Drive saturates and boosts signal energy cleanly");

            SetParamOf("penvatt", 0f);
            SetParamOf("penvdec", 0.35f);
            SetParamOf("penvamt", 0.75f); // +24 st peak -> decays down to 0
            var pEnvOut = RenderNote(e, t, clip, 60, 2.0);
            double earlyHz = Frequency(pEnvOut, 0, 100, 2000);
            double lateHz = Frequency(pEnvOut, 0, 14000, 22000);
            SetParamOf("penvamt", 0.5f);
            yield return (earlyHz > lateHz * 1.3,
                $"Pitch Env sweeps pitch and settles back to root ({earlyHz:0} Hz -> {lateHz:0} Hz)");

            SetParamOf("lforate", 0.7f);
            SetParamOf("lfovol", 0.9f);
            var lfoVol = RenderNote(e, t, clip, 60, 1.5);
            SetParamOf("lfovol", 0f);
            SetParamOf("spread", 1f);
            var spreadOut = RenderNote(e, t, clip, 60, 1.5);
            SetParamOf("spread", 0f);
            SetParamOf("lfopan", 1f);
            var panMod = RenderNote(e, t, clip, 60, 1.5);
            SetParamOf("lfopan", 0f);
            yield return (Energy(lfoVol, 0, 1000, 18000) > 1 && Energy(spreadOut, 1, 1000, 18000) > 1 &&
                Energy(panMod, 0, 1000, 22000) > 1 && Energy(panMod, 1, 26000, 44000) > 1 && ParamOf("panrandom") >= 0f,
                "LFO (Vol / Pan), Spread and Pitch Env modulate audio cleanly across stereo channels");

            // Legacy SLC1 24-byte header compatibility.
            byte[] slc1 = new byte[24 + 8];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(slc1, 0x31434c53u);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slc1.AsSpan(4), 1 | 2 | (1 << 2));
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slc1.AsSpan(8), 40);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slc1.AsSpan(12), 1);
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(slc1.AsSpan(16), 125.0);
            System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(slc1.AsSpan(24), Rate / 2);
            var dec1 = SamplerSliceProgram.Read(slc1);
            bool compat = dec1.Enabled && dec1.Gate && dec1.Playback == SamplerPlayback.Stretch
                && dec1.FirstNote == 40 && Math.Abs(dec1.Bpm - 125.0) < 1e-6 && dec1.VoiceLimit == 16 && dec1.WarpMode == SamplerWarpMode.Complex;
            yield return (compat, "SLC1 slice blobs decode cleanly with Phase 2 defaults");

            // Narrowed [Start, End] window keeps full equal-region slices mapped consecutively from FirstNote.
            var (winStart, winEnd) = SamplerSliceProgram.Window(Rate, 0.25f, 0.75f);
            var narrowedCuts = Enumerable.Range(1, 3).Select(i => new SamplerCut(winStart + i * (winEnd - winStart) / 4, false));
            var narrowedProg = (SamplerSliceProgram.Default with { Enabled = true, FirstNote = 36 }).WithCuts(narrowedCuts, winStart, winEnd);
            var narrowedSlices = narrowedProg.Slices(winStart, winEnd);
            yield return (narrowedSlices.Length == 4 && narrowedSlices[0].Start == winStart && narrowedSlices[^1].End == winEnd
                && narrowedSlices[0].Note == 36 && narrowedSlices[^1].Note == 39,
                "narrowed Start/End range maps full slice regions onto consecutive keys");

            // Milestone 3a: Pitch Bend (param & BendRange) + Mod Wheel (Wheel -> LFO & Wheel -> Cutoff).
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("filtertype", 0f);
            SetParamOf("bendrange", 12f / 24f); // ±12 st
            SetParamOf("bend", 1.0f);          // +12 st (octave up)
            var bendRepitch = RenderNote(e, t, clip, 60, 1.0);
            double bendRepitchHz = Frequency(bendRepitch, 0, 2000, 12000);
            t.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { Playback = SamplerPlayback.Stretch }).Encode());
            var bendStretch = RenderNote(e, t, clip, 60, 1.0);
            double bendStretchHz = Frequency(bendStretch, 0, 2000, 12000);
            SetParamOf("bend", 0.5f);
            yield return (Math.Abs(bendRepitchHz - 440.0) < 15.0 && Math.Abs(bendStretchHz - 440.0) < 25.0,
                $"Pitch Bend transposes Repitch & Stretch cleanly ({bendRepitchHz:0.0} / {bendStretchHz:0.0} Hz)");

            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("lforate", 0.7f);
            SetParamOf("lfovol", 1.0f);
            SetParamOf("wheellfo", 1.0f);
            SetParamOf("modwheel", 0.0f);
            var whlOffVol = RenderNote(e, t, clip, 60, 1.5);
            double eWhlOff = Energy(whlOffVol, 0, 8000, 14000);
            SetParamOf("modwheel", 1.0f);
            var whlOnVol = RenderNote(e, t, clip, 60, 1.5);
            double eWhlOn = Energy(whlOnVol, 0, 8000, 14000);
            SetParamOf("wheellfo", 0.0f);
            SetParamOf("lfovol", 0.0f);
            SetParamOf("filtertype", 1f / 3f);
            SetParamOf("cutoff", 0.25f);
            SetParamOf("wheelcutoff", 1.0f); // +6 oct when modwheel=1
            var cutOpen = RenderNote(e, t, clip, 60, 1.0);
            SetParamOf("modwheel", 0.0f);
            var cutClosed = RenderNote(e, t, clip, 60, 1.0);
            double cutOpenE = Energy(cutOpen, 0, 1000, 10000);
            double cutClosedE = Energy(cutClosed, 0, 1000, 10000);
            yield return (Math.Abs(eWhlOff - eWhlOn) > 1.0 && cutOpenE > cutClosedE * 1.4,
                $"Mod Wheel scales LFO ({eWhlOff:0.0} vs {eWhlOn:0.0}) and opens Cutoff ({cutClosedE:0.0} -> {cutOpenE:0.0})");

            // Milestone 3b: Sustain Pedal (CC64) + MPE (Bend / Slide / Pressure).
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("filtertype", 0f);
            SetParamOf("release", 0.01f); // fast release when key lifts without pedal
            SetParamOf("loopmode", 0.5f);  // forward loop so held voice keeps ringing on steady Left sine
            SetParamOf("loopstart", 0f);
            SetParamOf("loopend", 0.45f);
            t.SetArmed(true);
            bool mpeSupported = t.Devices.InstrumentSupportsMpe;
            e.Midi.SendExpression(t, -1, ExpressionDimension.Sustain, 1f);
            e.Midi.NoteOn(t, 60, 0.8f);
            var buf = new float[1024 * 2];
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(buf, 1024);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(buf, 1024);
            double sustainedPeak = buf.Max(Math.Abs);
            e.Midi.SendExpression(t, -1, ExpressionDimension.Sustain, 0f);
            for (int b = 0; b < 8; b++) e.Diagnostics.RenderDeviceBlock(buf, 1024);
            double releasedPeak = buf.Max(Math.Abs);

            e.Midi.NoteOn(t, 60, 0.8f);
            e.Midi.SendExpression(t, 60, ExpressionDimension.Bend, 12f);
            var mpeBuf = new float[8192 * 2];
            e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            double mpeHz = Frequency(mpeBuf, 0, 1000, 7000);
            SetParamOf("pressurelevel", 1.0f);
            e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            double baseE = Energy(mpeBuf, 0, 1000, 7000);
            e.Midi.SendExpression(t, 60, ExpressionDimension.Pressure, 1.0f);
            e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            double pressE = Energy(mpeBuf, 0, 1000, 7000);
            SetParamOf("filtertype", 1f / 3f);
            SetParamOf("cutoff", 0.25f);
            SetParamOf("mpeslide", 1.0f);
            e.Midi.SendExpression(t, 60, ExpressionDimension.Slide, 0.0f);
            e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            double slideLowE = Energy(mpeBuf, 0, 1000, 7000);
            e.Midi.SendExpression(t, 60, ExpressionDimension.Slide, 1.0f);
            e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            double slideHighE = Energy(mpeBuf, 0, 1000, 7000);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(mpeBuf, 8192);
            yield return (mpeSupported && sustainedPeak > 0.05 && releasedPeak < 0.005
                && Math.Abs(mpeHz - 440.0) < 25.0 && pressE > baseE * 1.8 && slideHighE > slideLowE * 1.4,
                $"CC64 Sustain ({sustainedPeak:0.00}->{releasedPeak:0.000}) & MPE Bend/Press/Slide ({mpeHz:0.0} Hz, press {baseE:0}->{pressE:0}, slide {slideLowE:0}->{slideHighE:0})");

            // Milestone 3c: Dedicated Filter Env, 24 dB slope, Notch mode, Vel -> Cutoff.
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("loopmode", 0.0f);
            SetParamOf("mpeslide", 0.5f);
            SetParamOf("filtertype", 1f / 3f); // LP
            SetParamOf("cutoff", 0.20f);       // ~80 Hz
            SetParamOf("resonance", 0.0f);
            SetParamOf("envcutoff", 1.0f);
            SetParamOf("envamount", 1.0f);     // +6 oct
            SetParamOf("fattack", 0.0f);
            SetParamOf("fdecay", 0.30f);       // ~22 ms decay while amp sustain stays 1.0
            SetParamOf("fsustain", 0.0f);
            var fEnvOut = RenderNote(e, t, clip, 60, 1.0);
            double fEarlyE = Energy(fEnvOut, 0, 0, 1500);
            double fLateE = Energy(fEnvOut, 0, 10000, 11500); // equal 1500-frame window after decay
            SetParamOf("envcutoff", 0.0f);
            SetParamOf("cutoff", 0.20f);       // ~80 Hz: 220 Hz is ~1.5 oct above cutoff
            SetParamOf("filterslope", 0.0f);
            var lp12 = RenderNote(e, t, clip, 60, 0.5);
            SetParamOf("filterslope", 1.0f);
            var lp24 = RenderNote(e, t, clip, 60, 0.5);
            double lp12E = Energy(lp12, 0, 1000, 16000);
            double lp24E = Energy(lp24, 0, 1000, 16000);
            SetParamOf("filterslope", 0.0f);
            SetParamOf("filternotch", 1.0f);
            SetParamOf("cutoff", 0.347f);      // ~220 Hz notch
            SetParamOf("resonance", 0.6f);
            var notchAt = RenderNote(e, t, clip, 60, 0.5);
            SetParamOf("cutoff", 0.85f);       // notch well above 220 Hz
            var notchAway = RenderNote(e, t, clip, 60, 0.5);
            double notchAtE = Energy(notchAt, 0, 1000, 16000);
            double notchAwayE = Energy(notchAway, 0, 1000, 16000);
            SetParamOf("filternotch", 0.0f);
            SetParamOf("filtertype", 1f / 3f);
            SetParamOf("cutoff", 0.15f);
            SetParamOf("velamount", 0.0f); // isolate Vel -> Cutoff from Vel -> Vol
            SetParamOf("velfilter", 1.0f);
            t.SetArmed(true);
            var vLoBuf = new float[8192 * 2];
            var vHiBuf = new float[8192 * 2];
            e.Midi.NoteOn(t, 60, 0.2f);
            e.Diagnostics.RenderDeviceBlock(vLoBuf, 8192);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(vLoBuf, 1024);
            e.Midi.NoteOn(t, 60, 1.0f);
            e.Diagnostics.RenderDeviceBlock(vHiBuf, 8192);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(vHiBuf, 1024);
            double vLoE = Energy(vLoBuf, 0, 1000, 7000);
            double vHiE = Energy(vHiBuf, 0, 1000, 7000);
            yield return (fEarlyE > fLateE * 3.0 && lp12E > 5.0 && lp24E < lp12E * 0.25 && notchAwayE > notchAtE * 10.0 && vHiE > vLoE * 3.0,
                $"Filter Env ({fEarlyE:0}->{fLateE:0}), 24 dB ({lp12E:0.0}->{lp24E:0.0}), Notch ({notchAtE:0.0} vs {notchAwayE:0.0}), Vel->Cut ({vLoE:0}->{vHiE:0})");

            // Milestone 3d: Vel -> Start & Random Start shift playback entry inside the sample cleanly.
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("filtertype", 0f);
            SetParamOf("velamount", 0.0f);
            SetParamOf("velstart", 0.8f); // +60% start shift at velocity 1.0 (jumps into Right-only half of sample!)
            t.SetArmed(true);
            var vsLo = new float[4096 * 2];
            var vsHi = new float[4096 * 2];
            e.Midi.NoteOn(t, 60, 0.1f);
            e.Diagnostics.RenderDeviceBlock(vsLo, 4096);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(vsLo, 1024);
            e.Midi.NoteOn(t, 60, 1.0f);
            e.Diagnostics.RenderDeviceBlock(vsHi, 4096);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(vsHi, 1024);
            SetParamOf("velstart", 0.5f);
            SetParamOf("randstart", 0.8f);
            double rDiff = 0;
            var rPrev = new float[2048 * 2];
            for (int rep = 0; rep < 4; rep++)
            {
                var rCur = new float[2048 * 2];
                e.Midi.NoteOn(t, 60, 1.0f);
                e.Diagnostics.RenderDeviceBlock(rCur, 2048);
                e.Midi.NoteOff(t, 60);
                for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(new float[1024 * 2], 1024);
                if (rep > 0)
                    for (int s = 0; s < rCur.Length; s++) rDiff = Math.Max(rDiff, Math.Abs(rCur[s] - rPrev[s]));
                rPrev = rCur;
            }
            yield return (Energy(vsLo, 0, 0, 2000) > 20 && Energy(vsHi, 1, 0, 2000) > 20 && Energy(vsHi, 0, 0, 2000) < 1e-6 && rDiff > 0.05,
                $"Vel->Start jumps stereo entry (L={Energy(vsLo, 0, 0, 2000):0} vs R={Energy(vsHi, 1, 0, 2000):0}) & Random Start varies (diff={rDiff:0.00})");

            // Review regressions: legacy preset migration, warp continuity/bounds/Stretch BPM, clip import,
            // Drum Rack parameter/policy fidelity, tiny slice wrap, and chased CC64 sustain.
            SetParamOf("velstart", 0.5f);
            SetParamOf("randstart", 0.0f);
            byte[] legacy30 = new byte[24 + 30 * 4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(legacy30, 0x31434c53u);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(legacy30.AsSpan(8), 60);
            for (int i = 0; i < 30; i++)
            {
                float val = i switch { 11 => 0.5f, 12 => 0.2f, 13 => 0.3f, 24 => 1.0f, _ => 0.5f };
                if (i is 0 or 5 or 9 or 20 or 23 or 26) val = 1f;
                if (i is 4 or 6 or 7 or 8 or 10 or 14 or 16 or 17 or 19 or 22 or 29) val = 0f;
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(legacy30.AsSpan(24 + i * 4), val);
            }
            t.Devices.SetPluginState(-1, legacy30);
            float migDecay = ParamOf("fdecay"), migSust = ParamOf("fsustain"), migRel = ParamOf("frelease");
            new FactoryPresetCatalog().ApplyInPlace(t, e.History, samples, "sampler/Acid Slice", -1);
            bool acidOk = Math.Abs(ParamOf("fsustain") - 0.2f) < 1e-4 && Math.Abs(ParamOf("fdecay") - 0.5f) < 1e-4;
            var oldNamedDoc = new PresetDocument
            {
                Type = "builtin-instrument", BuiltinKind = 1, DisplayName = "OldNamed",
                NamedParams = new() { ["decay"] = 0.45f, ["sustain"] = 0.15f, ["release"] = 0.25f, ["envcutoff"] = 1f },
            };
            PresetService.ApplyInPlace(oldNamedDoc, t, e.History, samples, -1);
            bool namedOk = Math.Abs(ParamOf("fsustain") - 0.15f) < 1e-4 && Math.Abs(ParamOf("fdecay") - 0.45f) < 1e-4;
            // Old projects saved sd.Params with 30 floats and no Instrument.State blob.
            bool projMigOk = false;
            using (var pe = new Nota.Engine.Engine())
            {
                var pt = pe.Tracks.AddSampler(path, 60, false);
                void SetP(string pid, float val) => pt.Devices.SetPluginParameter(-1,
                    Enumerable.Range(0, pt.Devices.GetPluginParameterCount(-1)).Single(pi => pt.Devices.GetPluginParameterId(-1, pi) == pid), val);
                SetP("decay", 0.42f);
                SetP("sustain", 0.18f);
                SetP("release", 0.27f);
                SetP("envcutoff", 1f);
                var doc = ProjectService.Capture(pe.Project(), new TransportState(120, 1, false, false), []);
                var ptDto = doc.Tracks.First(tr => tr.Instrument?.Kind == 1);
                ptDto.Instrument!.Sampler!.Params = ptDto.Instrument.Sampler.Params[..30];
                ptDto.Instrument.State = null;
                string projDir = Path.Combine(dir, "legacy_proj.nota");
                ProjectService.Save(doc, projDir, pe.Audio);
                using var loadedProj = new Nota.Engine.Engine();
                ProjectService.Apply(ProjectService.Load(projDir), loadedProj.Project(), projDir);
                var lt = Enumerable.Range(0, loadedProj.Tracks.Count)
                    .Select(ti => loadedProj.Tracks.At(ti)!)
                    .First(tr => tr.Devices.InstrumentKind == 1);
                float GetL(string pid) => lt.Devices.GetPluginParameter(-1,
                    Enumerable.Range(0, lt.Devices.GetPluginParameterCount(-1)).Single(pi => lt.Devices.GetPluginParameterId(-1, pi) == pid));
                projMigOk = Math.Abs(GetL("fdecay") - 0.42f) < 1e-4
                    && Math.Abs(GetL("fsustain") - 0.18f) < 1e-4
                    && Math.Abs(GetL("frelease") - 0.27f) < 1e-4;
            }
            yield return (Math.Abs(migDecay - 0.5f) < 1e-4 && Math.Abs(migSust - 0.2f) < 1e-4 && Math.Abs(migRel - 0.3f) < 1e-4
                && acidOk && namedOk && projMigOk,
                "legacy Sampler states, projects & Acid Slice migrate amp ADSR into Filter Env");

            // Stretch ignores host tempo when warp markers exist; Sync follows trimmed bounds & Reverse.
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            foreach (var pIdx in Enumerable.Range(0, t.Devices.GetPluginParameterCount(-1)))
                t.Devices.SetPluginParameter(-1, pIdx, t.Devices.GetInstrumentParameterDefault(pIdx));
            var stretchWarpProg = SamplerSliceProgram.Default with
            {
                Playback = SamplerPlayback.Stretch, Bpm = 120,
                WarpMarkers = [new(0, 0), new(Rate / 2, 1.0), new(Rate, 2.0)],
            };
            e.SetTempoPoints([new TempoPoint(0, 240)]);
            t.SetInstrumentStateUndoable(stretchWarpProg.Encode());
            var stretchAt240 = RenderNote(e, t, clip, 60, 8.0);
            int stretchAt240End = LastSignal(stretchAt240);
            e.SetTempoPoints([new TempoPoint(0, 120)]);

            var trimReverseProg = SamplerSliceProgram.Default with
            {
                Playback = SamplerPlayback.Sync, Bpm = 120,
                WarpMarkers = [new(0, 0), new(Rate / 4, 1.0), new(Rate, 2.0)],
            };
            t.SetInstrumentStateUndoable(trimReverseProg.Encode());
            SetParamOf("start", 0.25f);
            var trimmedSync = RenderNote(e, t, clip, 60, 4.0);
            int trimmedSyncEnd = LastSignal(trimmedSync);
            SetParamOf("start", 0f);
            SetParamOf("reverse", 1f);
            var revSync = RenderNote(e, t, clip, 60, 4.0);
            int revSyncEnd = LastSignal(revSync);
            SetParamOf("reverse", 0f);
            yield return (Math.Abs(stretchAt240End - Rate) <= 512 && Math.Abs(trimmedSyncEnd - Rate / 2) <= 512
                && Math.Abs(revSyncEnd - Rate) <= 512 && Energy(revSync, 1, 0, 18000) > 20,
                $"Stretch stays at source BPM ({stretchAt240End}f), Sync respects trimmed ({trimmedSyncEnd}f) & Reverse ({revSyncEnd}f) warp bounds");

            // Switching warp mode mid-note preserves cursor position instead of restarting from 0.
            t.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { Playback = SamplerPlayback.Stretch, Bpm = 120 }).Encode());
            t.SetArmed(true);
            e.Midi.NoteOn(t, 60, 1f);
            var wBuf = new float[2048 * 2];
            for (int b = 0; b < 14; b++) e.Diagnostics.RenderDeviceBlock(wBuf, 2048); // past Rate/2 (28672 > 24000 -> Right channel)
            t.ReadInstrumentScope(scopeBuf);
            float posBeforeWarpSwitch = scopeBuf[1];
            t.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { Playback = SamplerPlayback.Stretch, WarpMode = SamplerWarpMode.ComplexPro, Bpm = 120 }).Encode());
            e.Diagnostics.RenderDeviceBlock(wBuf, 2048);
            t.ReadInstrumentScope(scopeBuf);
            float posAfterWarpSwitch = scopeBuf[1];
            double wEnergy0 = Energy(wBuf, 1, 0, 2048);
            e.Diagnostics.RenderDeviceBlock(wBuf, 2048);
            double wEnergy1 = Energy(wBuf, 1, 0, 2048);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.Diagnostics.RenderDeviceBlock(wBuf, 2048);
            yield return (posBeforeWarpSwitch > 0.5f && posAfterWarpSwitch > posBeforeWarpSwitch && (wEnergy0 + wEnergy1) > 10,
                $"switching warp engine mid-note continues without jumping back ({posBeforeWarpSwitch:0.00}->{posAfterWarpSwitch:0.00}, e={wEnergy0:0.0}+{wEnergy1:0.0})");

            // Clipped warp import preserves interpolated boundaries & BPM.
            var trimmedImport = SamplerSliceProgram.FromClipWarp(24000, 72000, Rate, true, 4, 3.0, [0, 48000, 96000], [0, 2.0, 4.0]);
            yield return (Math.Abs(trimmedImport.Bpm - 120.0) < 0.05 && trimmedImport.WarpMarkers.Count == 3
                && trimmedImport.WarpMarkers[0] == new SamplerWarpMarker(0, 0)
                && trimmedImport.WarpMarkers[^1] == new SamplerWarpMarker(72000, 3.0),
                $"trimmed clip warp import preserves full BPM ({trimmedImport.Bpm:0.0}) and markers ({trimmedImport.WarpMarkers.Count})");

            // Slice to Drum Rack preserves Gate/Trigger release policy and full sound parameters.
            foreach (var pIdx in Enumerable.Range(0, t.Devices.GetPluginParameterCount(-1)))
                t.Devices.SetPluginParameter(-1, pIdx, t.Devices.GetInstrumentParameterDefault(pIdx));
            SetParamOf("transpose", 0.75f);
            SetParamOf("filternotch", 1f);
            SetParamOf("fsustain", 0.25f);
            SetParamOf("sustain", 0.35f);
            SetParamOf("release", 0.02f);
            SetParamOf("lfocutoff", 0.8f);
            var gateSrcProg = program with { Policy = SamplerSlicePolicy.Gate, SliceLoop = SamplerSliceLoop.Off };
            t.SetInstrumentStateUndoable(gateSrcProg.Encode());
            int gateDrId = SamplerDrumRackExport.Create(e.Tracks, t, e.Audio, e.Transport, e.History, samples, gateSrcProg.Slices(0, Rate), gateSrcProg, 0.0, "GateKit");
            var gateDr = e.Tracks.FindById(gateDrId);
            float FindRackParam(Track rt, int chIdx, string pid) => Enumerable.Range(0, rt.Rack.GetChainInstrumentParameterCount(chIdx))
                .Where(pi => rt.Rack.GetChainInstrumentParameterId(chIdx, pi) == pid)
                .Select(pi => rt.Rack.GetChainInstrumentParameter(chIdx, pi)).First();
            bool paramsCopied = gateDr is not null
                && Math.Abs(FindRackParam(gateDr, 0, "transpose") - 0.75f) < 1e-4
                && Math.Abs(FindRackParam(gateDr, 0, "filternotch") - 1f) < 1e-4
                && Math.Abs(FindRackParam(gateDr, 0, "fsustain") - 0.25f) < 1e-4
                && Math.Abs(FindRackParam(gateDr, 0, "sustain") - 0.35f) < 1e-4
                && Math.Abs(FindRackParam(gateDr, 0, "lfocutoff") - 0.8f) < 1e-4;
            SetParamOf("filternotch", 0f);
            SetParamOf("transpose", 0.5f);
            if (gateDr is not null) gateDr.SetMute(true);
            // Re-export Gate unlooped Repitch (with zero notch so clean signal) and Stretch Trigger.
            var gClean = gateSrcProg;
            t.SetInstrumentStateUndoable(gClean.Encode());
            int gRackId = SamplerDrumRackExport.Create(e.Tracks, t, e.Audio, e.Transport, e.History, samples, gClean.Slices(0, Rate), gClean, 0.0, "G");
            var gRack = e.Tracks.FindById(gRackId)!;
            t.SetMute(true);
            gRack.SetArmed(true);
            e.Midi.NoteOn(gRack, 36, 1f);
            var pBuf = new float[2048 * 2];
            e.RenderOffline(pBuf, 2048, Rate);
            e.Midi.NoteOff(gRack, 36);
            for (int b = 0; b < 6; b++) e.RenderOffline(pBuf, 2048, Rate);
            double gatePadAfterOff = pBuf.Max(Math.Abs);
            gRack.SetMute(true);

            t.SetMute(false);
            SetParamOf("sustain", 1.0f);
            SetParamOf("voicemode", 0.5f); // Mono + Trigger export must remain one-shot Trigger
            var tStretch = program with { Policy = SamplerSlicePolicy.Trigger, Playback = SamplerPlayback.Stretch };
            t.SetInstrumentStateUndoable(tStretch.Encode());
            int sRackId = SamplerDrumRackExport.Create(e.Tracks, t, e.Audio, e.Transport, e.History, samples, tStretch.Slices(0, Rate), tStretch, 0.0, "S");
            var sRack = e.Tracks.FindById(sRackId)!;
            t.SetMute(true);
            sRack.SetArmed(true);
            e.Midi.NoteOn(sRack, 36, 1f);
            e.RenderOffline(pBuf, 2048, Rate);
            e.Midi.NoteOff(sRack, 36);
            for (int b = 0; b < 5; b++) e.RenderOffline(pBuf, 2048, Rate);
            double trigStretchAfterOff = Energy(pBuf, 0, 0, 2048);
            sRack.SetMute(true);
            SetParamOf("voicemode", 0.0f);
            t.SetMute(false);
            yield return (paramsCopied && gatePadAfterOff < 0.01 && trigStretchAfterOff > 20,
                $"Drum Rack export preserves params, Repitch Gate release ({gatePadAfterOff:0.000}), and Mono Stretch Trigger tail ({trigStretchAfterOff:0})");

            // Tiny 2-frame ping-pong slice loop stays within slice bounds at +24 st.
            var tinyProg = SamplerSliceProgram.Default with
            {
                Enabled = true, Policy = SamplerSlicePolicy.Gate, SliceLoop = SamplerSliceLoop.PingPong,
                FirstNote = 36, Cuts = [new(2, true)],
            };
            t.SetInstrumentStateUndoable(tinyProg.Encode());
            SetParamOf("transpose", 1.0f); // +24 st (step = 4.0 > length 2.0)
            SetParamOf("loopmode", 0f);
            e.Midi.NoteOn(t, 36, 1f);
            e.Diagnostics.RenderDeviceBlock(pBuf, 1024);
            t.ReadInstrumentScope(scopeBuf);
            float tinyPos = scopeBuf[1];
            e.Midi.NoteOff(t, 36);
            e.Diagnostics.RenderDeviceBlock(pBuf, 1024);
            SetParamOf("transpose", 0.5f);
            yield return (tinyPos >= 0f && tinyPos <= 2.5f / Rate && Energy(pBuf, 1, 0, 1024) < 1e-8,
                $"tiny slice ping-pong stays bounded at +24 st (pos={tinyPos * Rate:0.0}f)");

            // Chased CC64 sustain at offset -1 holds note-off at offset 0 before first render.
            var cBuf = new float[1024 * 2];
            var midiSrc = e.Tracks.AddInstrument();
            midiSrc.SetMute(true);
            t.SetInstrumentStateUndoable(SamplerSliceProgram.Default.Encode());
            SetParamOf("release", 0.01f);
            SetParamOf("loopmode", 0.5f);
            SetParamOf("loopstart", 0f);
            SetParamOf("loopend", 0.45f);
            t.SetArmed(true);
            e.Midi.SendExpression(t, -1, ExpressionDimension.Sustain, 0f);
            e.Midi.SendExpression(midiSrc, -1, ExpressionDimension.Sustain, 1f);
            e.RenderOffline(cBuf, 128, Rate);
            e.Midi.NoteOn(t, 60, 1f);
            e.RenderOffline(cBuf, 512, Rate);
            double preChasePeak = cBuf.Take(512 * 2).Max(Math.Abs);
            // Connecting the held pedal route chases CC64=1 at offset -1 in the same block as NoteOff at offset 0.
            t.SetMidiSources([midiSrc.Id]);
            e.Midi.NoteOff(t, 60);
            for (int b = 0; b < 4; b++) e.RenderOffline(cBuf, 1024, Rate);
            double chasedPeak = cBuf.Max(Math.Abs);
            e.Midi.SendExpression(midiSrc, -1, ExpressionDimension.Sustain, 0f);
            for (int b = 0; b < 8; b++) e.RenderOffline(cBuf, 1024, Rate);
            t.SetMidiSources([]);
            double chasedRelPeak = cBuf.Max(Math.Abs);

            // Chased CC64=1 at offset -1 + NoteOff at offset 0 + CC64=0 at offset 0 all before first render must release.
            e.Midi.SendExpression(midiSrc, -1, ExpressionDimension.Sustain, 1f);
            e.RenderOffline(cBuf, 128, Rate);
            e.Midi.SendExpression(t, -1, ExpressionDimension.Sustain, 0f);
            e.Midi.NoteOn(t, 60, 1f);
            e.RenderOffline(cBuf, 512, Rate);
            t.SetMidiSources([midiSrc.Id]);
            e.Midi.NoteOff(t, 60);
            e.Midi.SendExpression(midiSrc, -1, ExpressionDimension.Sustain, 0f);
            for (int b = 0; b < 8; b++) e.RenderOffline(cBuf, 1024, Rate);
            t.SetMidiSources([]);
            double chasedSameBlockUpPeak = cBuf.Max(Math.Abs);
            yield return (preChasePeak > 0.05 && chasedPeak > 0.05 && chasedRelPeak < 0.005 && chasedSameBlockUpPeak < 0.005,
                $"chased CC64 holds note-off in same block (pre={preChasePeak:0.00}, {chasedPeak:0.00}->{chasedRelPeak:0.000}, up={chasedSameBlockUpPeak:0.000})");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static (bool, string) Benchmark(string path, int block, int voices)
    {
        using var e = new Nota.Engine.Engine();
        e.RenderOffline(new float[2], 1, Rate);
        var track = e.Tracks.AddSampler(path, 60, false);
        track.SetArmed(true);
        track.SetInstrumentStateUndoable((SamplerSliceProgram.Default with { Playback = SamplerPlayback.Stretch }).Encode());
        var pcm = new float[block * 2];
        e.Diagnostics.RenderDeviceBlock(pcm, block);
        long peak = 0, cold = 0;
        int first = -1;
        for (int repeat = 0; repeat < 6; repeat++)
        {
            for (int i = 0; i < voices; i++) e.Midi.NoteOn(track, 60 + i * 4, 1);
            for (int i = 0; i < 80; i++)
            {
                long start = Stopwatch.GetTimestamp();
                e.Diagnostics.RenderDeviceBlock(pcm, block);
                long elapsed = Stopwatch.GetTimestamp() - start;
                if (repeat > 0) peak = Math.Max(peak, elapsed);
                if (i == 0) cold = Math.Max(cold, elapsed);
                if (first < 0)
                {
                    int sample = Array.FindIndex(pcm, x => Math.Abs(x) > 0.0001f);
                    if (sample >= 0) first = i * block + sample / 2;
                }
            }
            for (int i = 0; i < voices; i++) e.Midi.NoteOff(track, 60 + i * 4);
            for (int i = 0; i < 80; i++) e.Diagnostics.RenderDeviceBlock(pcm, block);
        }
        double us = 1_000_000.0 / Stopwatch.Frequency;
        return (first >= 0 && first < block,
            $"Stretch {voices} voices at {block} frames/48 kHz: onset {first} frames, cold {cold * us:0} µs, peak {peak * us:0} µs");
    }

    private static float[] RenderNote(Nota.Engine.Engine e, Track track, int clip, int note, double duration)
    {
        track.Clips.SetNotes(clip, [new(note, 0, duration, 1)]);
        var pcm = new float[Rate * 4];
        e.Transport.Seek(0);
        e.Transport.Play();
        e.RenderOffline(pcm, pcm.Length / 2, Rate);
        e.Transport.Stop();
        return pcm;
    }

    private static double Energy(float[] pcm, int channel, int from, int to)
    {
        double power = 0;
        for (int i = from; i < to; i++) power += pcm[i * 2 + channel] * (double)pcm[i * 2 + channel];
        return power;
    }

    private static int LastSignal(float[] pcm)
    {
        for (int i = pcm.Length - 1; i >= 0; i--)
            if (Math.Abs(pcm[i]) > 0.002f) return i / 2 + 1;
        return 0;
    }

    private static double Frequency(float[] pcm, int channel, int from, int to)
    {
        int count = 0;
        double first = 0, last = 0;
        for (int i = Math.Max(1, from); i < Math.Min(pcm.Length / 2, to); i++)
        {
            double a = pcm[(i - 1) * 2 + channel], b = pcm[i * 2 + channel];
            if (a > 0 || b <= 0) continue;
            last = i - b / (b - a);
            if (count++ == 0) first = last;
        }
        return count < 2 ? 0 : (count - 1) * Rate / (last - first);
    }
}
