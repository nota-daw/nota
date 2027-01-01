// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;
using PanLaw = Nota.Engine.PanLaw;

namespace Nota.SmokeTest;

internal static class ArrangementAutomationRenderTests
{
    private enum MixerTarget { Track, Group, Return, Send, ExplicitOutput, Master }
    private enum DeviceTarget { Track, ExplicitOutput, Master, EffectRack }
    private enum InstrumentTarget { Track, InstrumentRack, DrumRack }

    private static (Nota.Engine.Engine Engine, Track Source) MakeMixer(string clip, MixerTarget target, PanLaw law, bool loop)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Mixer.SetPanLaw(law);
        var source = e.Tracks.AddAudio();
        source.Clips.AddAudio(clip, 0);
        var track = source;
        switch (target)
        {
            case MixerTarget.Group:
                track = e.Tracks.AddGroup();
                e.Tracks.SetGroup(source, track);
                break;
            case MixerTarget.Return:
                track = e.Tracks.AddReturn();
                source.SetSend(e.Tracks.GetReturnIndex(track.Id), .75f);
                break;
            case MixerTarget.ExplicitOutput:
                source.RouteOutputTo(e.Tracks.AddAudio());
                break;
            case MixerTarget.Master:
                track = e.MasterTrack;
                break;
        }
        var gain = new[]
        {
            new AutomationPoint(0, .35f, .4f),
            new AutomationPoint(.37, .9f),
            new AutomationPoint(.37, .2f),
            new AutomationPoint(1.4, .75f),
        };
        if (target == MixerTarget.Send)   // the same curve on a send, before the pan below
            track.Automation.SetPoints(track.Automation.AddSend(e.Tracks.AddReturn()!.Id), gain);
        else if (target == MixerTarget.Master) e.Mixer.SetMasterVolumeAutomation(gain);
        else track.Automation.SetPoints(track.Automation.Add(AutomationTarget.Volume, -1, -1), gain);
        track.Automation.SetPoints(track.Automation.Add(AutomationTarget.Pan, -1, -1),
            [new AutomationPoint(0, -.7f, -.4f), new AutomationPoint(1.25, .6f)]);
        if (loop)
        {
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(1, 150)]);
            e.Transport.SetLoop(true, .2, 1.25);
            e.Transport.Seek(.33);
        }
        // Let the pan-law preference crossfade settle before recording either result.
        e.RenderOffline(new float[1024], 512, 48000);
        return (e, source);
    }

    private static IEnumerable<(bool Ok, string Label)> RunMixer()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-mixer-automation-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 2, 48000, _ => (.2, .08));
            foreach (var target in Enum.GetValues<MixerTarget>())
            foreach (var law in Enum.GetValues<PanLaw>())
            {
                var (live, _) = MakeMixer(path, target, law, loop: false);
                var (export, _) = MakeMixer(path, target, law, loop: false);
                using (live)
                using (export)
                {
                    live.Transport.Play();
                    export.Transport.Play();
                    double error = RelativeError(Render(live, 32000, 509, offline: false),
                        Render(export, 32000, 8192, offline: true));
                    yield return (error < 2e-6, $"{target} fader and pan match export with {law} ({error:E2})");
                }
            }

            var (normal, _) = MakeMixer(path, MixerTarget.Track, PanLaw.Stereo, loop: false);
            var (frozen, source) = MakeMixer(path, MixerTarget.Track, PanLaw.Stereo, loop: false);
            using (normal)
            using (frozen)
            {
                bool froze = new TrackFreezer().Freeze(frozen, source.Id, 4, restoreLoop: false, restoreMetronome: false);
                normal.Transport.Play();
                frozen.Transport.Play();
                double error = RelativeError(Render(normal, 32000, 509, offline: false),
                    Render(frozen, 32000, 251, offline: false));
                yield return (froze && error < 2e-6, $"Freeze preserves the live fader and pan curves ({error:E2})");
            }

            var (loopLive, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: true);
            var (loopExport, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: true);
            using (loopLive)
            using (loopExport)
            {
                loopLive.Transport.Play();
                loopExport.Transport.Play();
                int seam = (int)Math.Round((loopLive.Transport.BeatToSeconds(1.25) - loopLive.Transport.BeatToSeconds(.33)) * 48000);
                double error = RelativeError(Render(loopLive, 32000, 509, offline: false),
                    Render(loopExport, 32000, 8192, offline: true), seam);
                yield return (error < 2e-6, $"Master gain and pan follow tempo, seek and loop inside a render ({error:E2})");
            }

            var (masterStep, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: false);
            using (masterStep)
            {
                masterStep.MasterTrack.Automation.Remove(0);
                masterStep.Mixer.SetMasterPan(0f);
                masterStep.Transport.Play();
                float[] pcm = Render(masterStep, 16384, 8192, offline: true);
                const int step = 8880; // .37 beats at 120 BPM and 48 kHz
                float ratio = pcm[step * 2] / pcm[(step - 1) * 2];
                yield return (Math.Abs(ratio - .2f / .9f) < 1e-3f,
                    $"Master gain takes the outgoing value at the exact step sample ({ratio:F4})");
            }
        }
        finally { File.Delete(path); }
    }

    private static (Nota.Engine.Engine Engine, Track Track) MakeUtility(string path, DeviceTarget target)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var source = e.Tracks.AddAudio();
        source.Clips.AddAudio(path, 0);
        var track = target == DeviceTarget.Master ? e.MasterTrack : source;
        if (target == DeviceTarget.ExplicitOutput) source.RouteOutputTo(e.Tracks.AddAudio());
        int lane;
        if (target == DeviceTarget.EffectRack)
        {
            int rack = track.Devices.AddAudioEffectIndex(5);
            int utility = track.Devices.EffectRackAt(rack).AddAudioEffect(0, 4);
            lane = track.Automation.AddNested(AutomationTarget.DeviceParameter, rack, 0, utility, 0, null);
        }
        else
        {
            int utility = track.Devices.AddAudioEffectIndex(4);
            lane = track.Automation.Add(AutomationTarget.DeviceParameter, utility, 0);
        }
        track.Automation.SetPoints(lane,
        [
            new AutomationPoint(0, -18f, .4f),
            new AutomationPoint(.37, -2f),
            new AutomationPoint(.37, -12f, -.3f),
            new AutomationPoint(1.4, 0f),
        ]);
        e.RenderOffline(new float[1024], 512, 48000);
        return (e, source);
    }

    private static IEnumerable<(bool Ok, string Label)> RunUtility()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-utility-automation-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 2, 48000, i => (.2 * Math.Sin(.04 * i), .1 * Math.Sin(.06 * i)));
            foreach (var target in Enum.GetValues<DeviceTarget>())
            {
                var (live, _) = MakeUtility(path, target);
                var (offline, _) = MakeUtility(path, target);
                using (live)
                using (offline)
                {
                    live.Transport.Play();
                    offline.Transport.Play();
                    double error = RelativeError(Render(live, 32000, 509, offline: false),
                        Render(offline, 32000, 8192, offline: true));
                    yield return (error < 2e-6, $"Utility Gain on {target} matches export ({error:E2})");
                }
            }
            var (normal, _) = MakeUtility(path, DeviceTarget.EffectRack);
            var (frozen, source) = MakeUtility(path, DeviceTarget.EffectRack);
            using (normal)
            using (frozen)
            {
                bool froze = new TrackFreezer().Freeze(frozen, source.Id, 4, restoreLoop: false, restoreMetronome: false);
                normal.Transport.Play();
                frozen.Transport.Play();
                double error = RelativeError(Render(normal, 32000, 509, offline: false),
                    Render(frozen, 32000, 251, offline: false));
                yield return (froze && error < 2e-6, $"Utility Gain in an Effect Rack matches Freeze ({error:E2})");
            }

            var (reference, referenceTrack) = MakeUtility(path, DeviceTarget.Track);
            var (modulated, modulatedTrack) = MakeUtility(path, DeviceTarget.Track);
            using (reference)
            using (modulated)
            {
                referenceTrack.Automation.Remove(0);
                foreach (var (e, track) in new[] { (reference, referenceTrack), (modulated, modulatedTrack) })
                {
                    int sourceMod = track.Modulation.AddId(ModulatorKind.Lfo);
                    int link = track.Modulation.AddCvLink(sourceMod, 0, 0);
                    track.Modulation.SetCvLinkDepth(link, 0f);
                    track.Modulation.SetCvLinkBase(link, -6f);
                    e.Transport.Play();
                }
                double error = RelativeError(Render(reference, 16000, 509, offline: false),
                    Render(modulated, 16000, 8192, offline: true));
                yield return (error < 2e-6, $"Utility Gain preserves CV writes over the lane ({error:E2})");
            }

            var (macroOnly, macroTrack) = MakeUtility(path, DeviceTarget.EffectRack);
            var (shared, sharedTrack) = MakeUtility(path, DeviceTarget.EffectRack);
            using (macroOnly)
            using (shared)
            {
                macroTrack.Automation.Remove(0);
                foreach (var (e, track) in new[] { (macroOnly, macroTrack), (shared, sharedTrack) })
                {
                    track.Devices.EffectRackAt(0).AddMacroMapping(0, 0, 0, 0, -6f, -6f);
                    int macroLane = track.Automation.AddPluginLane(0, track.Devices.GetPluginParameterId(0, 0));
                    track.Automation.SetPoints(macroLane, [new AutomationPoint(0, .5f)]);
                    e.Transport.Play();
                }
                double error = RelativeError(Render(macroOnly, 16000, 509, offline: false),
                    Render(shared, 16000, 8192, offline: true));
                yield return (error < 2e-6, $"Utility Gain in an Effect Rack preserves macro writes over the lane ({error:E2})");
            }
        }
        finally { File.Delete(path); }
    }

    private static (Nota.Engine.Engine Engine, Track Track) MakeAurora(int rate, AutomationPoint[] points, bool tempoMap = false,
        int voices = 1, bool lateNote = false, InstrumentTarget target = InstrumentTarget.Track)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        if (tempoMap)
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(1, 150), new TempoPoint(2, 100)]);
        var track = target switch
        {
            InstrumentTarget.InstrumentRack => e.Tracks.AddInstrument(InstrumentKind.InstrumentRack),
            InstrumentTarget.DrumRack => e.Tracks.AddInstrument(InstrumentKind.DrumRack),
            _ => e.Tracks.AddInstrument(InstrumentKind.WavetableSynth),
        };
        var ir = track.Rack;
        int chain = target == InstrumentTarget.Track ? -1 : ir.AddChain(5);
        if (target == InstrumentTarget.DrumRack) ir.SetChainTriggerNote(chain, 69);
        int parameterCount = chain < 0 ? track.Devices.GetPluginParameterCount(-1) : ir.GetChainInstrumentParameterCount(chain);
        var parameters = Enumerable.Range(0, parameterCount)
            .ToDictionary(i => chain < 0 ? track.Devices.GetPluginParameterId(-1, i) : ir.GetChainInstrumentParameterId(chain, i));
        void Set(string id, float value)
        {
            if (chain < 0) track.Devices.SetPluginParameter(-1, parameters[id], value);
            else ir.SetChainInstrumentParameter(chain, parameters[id], value);
        }
        Set("bendrange", 1f);
        foreach (string id in new[] { "osc2on", "sublevel", "unison", "fxchoruson", "fxreverbon", "lfo1depth", "lfo2depth" })
            Set(id, 0f);
        int clip = track.Clips.AddMidi(0, 4);
        var notes = Enumerable.Range(0, voices).Select(i => new MidiNote(69 + i, 0, 4, 0.6f)).ToList();
        if (lateNote) notes.Add(new MidiNote(54, .377, .25, .6f));
        track.Clips.SetNotes(clip, notes.ToArray());
        int lane = chain < 0 ? track.Automation.AddPluginLane(-1, "bend")
            : track.Automation.AddNested(AutomationTarget.PluginParameter, -1, chain, -1, parameters["bend"], "bend");
        track.Automation.SetPoints(lane, points);
        e.RenderOffline(new float[128], 64, rate);
        return (e, track);
    }

    private static float[] Render(Nota.Engine.Engine e, int frames, int block, bool offline)
    {
        var audio = new float[frames * 2];
        var buffer = new float[block * 2];
        for (int offset = 0; offset < frames; offset += block)
        {
            int n = Math.Min(block, frames - offset);
            if (offline) e.RenderOffline(buffer, n, sampleRate: null);
            else e.Diagnostics.RenderDeviceBlock(buffer, n);
            Array.Copy(buffer, 0, audio, offset * 2, n * 2);
        }
        return audio;
    }

    private static double RelativeError(float[] expected, float[] actual, int? loopSeam = null)
    {
        double signal = 0, error = 0;
        for (int i = 0; i < expected.Length; i++)
        {
            // The final mix applies a callback-dependent declick at a wrap.
            if (loopSeam is int seam && Math.Abs(i / 2 - seam) <= 96) continue;
            double x = expected[i], delta = x - actual[i];
            signal += x * x;
            error += delta * delta;
        }
        return signal > 0 ? Math.Sqrt(error / signal) : double.PositiveInfinity;
    }

    private static IEnumerable<(bool Ok, string Label)> RunNativeEffects()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-native-fx-automation-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 2, 48000, i => (.22 * Math.Sin(.045 * i) + .12 * Math.Sin(.19 * i), .15 * Math.Cos(.035 * i) + .1 * Math.Sin(.23 * i)));
            foreach (var target in new[] { DeviceTarget.Track, DeviceTarget.Master, DeviceTarget.EffectRack })
            {
                static Nota.Engine.Engine MakeFilter(string clip, DeviceTarget tgt)
                {
                    var e = new Nota.Engine.Engine();
                    e.Transport.SetBpm(120);
                    var srcTrack = e.Tracks.AddAudio();
                    srcTrack.Clips.AddAudio(clip, 0);
                    var track = tgt == DeviceTarget.Master ? e.MasterTrack : srcTrack;
                    int lane;
                    if (tgt == DeviceTarget.EffectRack)
                    {
                        int rack = track.Devices.AddAudioEffectIndex(5);
                        int filter = track.Devices.EffectRackAt(rack).AddAudioEffect(0, 7); // AutoFilter
                        lane = track.Automation.AddNested(AutomationTarget.DeviceParameter, rack, 0, filter, 0, null);
                    }
                    else
                    {
                        int filter = track.Devices.AddAudioEffectIndex(7); // AutoFilter
                        lane = track.Automation.Add(AutomationTarget.DeviceParameter, filter, 0);
                    }
                    track.Automation.SetPoints(lane,
                    [
                        new AutomationPoint(0, .15f, .4f),
                        new AutomationPoint(.37, .85f),
                        new AutomationPoint(.37, .25f, -.3f),
                        new AutomationPoint(1.25, .9f),
                    ]);
                    e.RenderOffline(new float[1024], 512, 48000);
                    return e;
                }
                using var live = MakeFilter(path, target);
                using var export = MakeFilter(path, target);
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"AutoFilter Freq on {target} matches export ({error:E2})");
            }

            static Nota.Engine.Engine MakeUtilityDual(string clip)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var srcTrack = e.Tracks.AddAudio();
                srcTrack.Clips.AddAudio(clip, 0);
                int util = srcTrack.Devices.AddAudioEffectIndex(4);
                int gainLane = srcTrack.Automation.Add(AutomationTarget.DeviceParameter, util, 0);
                int balLane = srcTrack.Automation.Add(AutomationTarget.DeviceParameter, util, 1);
                srcTrack.Automation.SetPoints(gainLane, [new AutomationPoint(0, -14f), new AutomationPoint(1.1, 0f)]);
                srcTrack.Automation.SetPoints(balLane,
                [
                    new AutomationPoint(0, -.8f, .3f),
                    new AutomationPoint(.37, .7f),
                    new AutomationPoint(.37, -.5f),
                    new AutomationPoint(1.2, .9f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeUtilityDual(path))
            using (var export = MakeUtilityDual(path))
            {
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Utility Gain and Balance together match export ({error:E2})");
            }

            static Nota.Engine.Engine MakeAutoPan(string clip)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                track.Clips.AddAudio(clip, 0);
                int pan = track.Devices.AddAudioEffectIndex(9); // AutoPan
                track.Devices.SetAudioEffectParameter(pan, 4, 1f);  // Sync on
                int amtLane = track.Automation.Add(AutomationTarget.DeviceParameter, pan, 0);
                track.Automation.SetPoints(amtLane,
                [
                    new AutomationPoint(0, .1f, .4f),
                    new AutomationPoint(.41, .95f),
                    new AutomationPoint(1.2, .3f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeAutoPan(path))
            using (var export = MakeAutoPan(path))
            {
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"AutoPan synced Amount matches export ({error:E2})");
            }

            static Nota.Engine.Engine MakeEq(string clip, bool naturalPhase)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                track.Clips.AddAudio(clip, 0);
                int eq = track.Devices.AddAudioEffectIndex(0); // Eq
                track.Devices.SetAudioEffectParameter(eq, 10, 1f);    // Band 3 On
                track.Devices.SetAudioEffectParameter(eq, 11, 2f);    // Bell
                track.Devices.SetAudioEffectParameter(eq, 12, 800f);  // Freq
                if (naturalPhase) track.Devices.SetAudioEffectParameter(eq, 64, 1f); // Natural phase
                int gainLane = track.Automation.Add(AutomationTarget.DeviceParameter, eq, 13);
                track.Automation.SetPoints(gainLane,
                [
                    new AutomationPoint(0, -12f, .4f),
                    new AutomationPoint(.37, 12f),
                    new AutomationPoint(.37, -6f),
                    new AutomationPoint(1.2, 9f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            foreach (bool naturalPhase in new[] { false, true })
            {
                using var live = MakeEq(path, naturalPhase);
                using var export = MakeEq(path, naturalPhase);
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                string mode = naturalPhase ? "Natural Phase" : "Zero Latency";
                yield return (error < 2e-5, $"Eq Band 3 Gain automation ({mode}) matches export ({error:E2})");
            }

            static Nota.Engine.Engine MakeDynamicEq(string clip, out int trackId)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                trackId = track.Id;
                track.Clips.AddAudio(clip, 0);
                int dyn = track.Devices.AddAudioEffectIndex(13); // DynamicEq
                track.Devices.SetAudioEffectParameter(dyn, 0, 1f);     // Band 1 On
                track.Devices.SetAudioEffectParameter(dyn, 1, 2f);     // Bell
                track.Devices.SetAudioEffectParameter(dyn, 4, 1.2f);   // Q
                track.Devices.SetAudioEffectParameter(dyn, 5, 1f);     // Mode = DynAbove
                track.Devices.SetAudioEffectParameter(dyn, 6, -32f);   // Threshold
                track.Devices.SetAudioEffectParameter(dyn, 7, -12f);   // Range
                track.Devices.SetAudioEffectParameter(dyn, 83, 1f);    // Dynamics master On
                int freqLane = track.Automation.Add(AutomationTarget.DeviceParameter, dyn, 2);
                track.Automation.SetPoints(freqLane,
                [
                    new AutomationPoint(0, 220f, .4f),
                    new AutomationPoint(.37, 2400f),
                    new AutomationPoint(.37, 500f),
                    new AutomationPoint(1.2, 3200f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeDynamicEq(path, out _))
            using (var export = MakeDynamicEq(path, out _))
            using (var freeze = MakeDynamicEq(path, out int dynTrack))
            {
                live.Transport.Play();
                export.Transport.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"DynamicEq dynamic band automation matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze, dynTrack, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Transport.Play();
                double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
                yield return (froze && frozen < 2e-5, $"DynamicEq dynamic band automation matches Freeze ({frozen:E2})");
            }
        }
        finally { File.Delete(path); }
    }

    private static IEnumerable<(bool Ok, string Label)> RunNativeInstruments()
    {
        static Nota.Engine.Engine MakeVolt(out int trackId)
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            trackId = t.Id;
            int clip = t.Clips.AddMidi(0, 4);
            t.Clips.SetNotes(clip, [new MidiNote(57, 0, 3.5, .8f)]);
            int cutoffLane = t.Automation.AddPluginLane(-1, "fil1freq");
            t.Automation.SetPoints(cutoffLane,
            [
                new AutomationPoint(0, .15f, .4f),
                new AutomationPoint(.37, .85f),
                new AutomationPoint(.37, .2f),
                new AutomationPoint(1.2, .9f),
            ]);
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeVolt(out _))
        using (var export = MakeVolt(out _))
        using (var freeze = MakeVolt(out int track))
        {
            live.Transport.Play();
            export.Transport.Play();
            float[] reference = Render(live, 32000, 509, offline: false);
            double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Volt Filter 1 Freq automation matches export ({error:E2})");
            bool froze = new TrackFreezer().Freeze(freeze, track, 4, restoreLoop: false, restoreMetronome: false);
            freeze.Transport.Play();
            double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
            yield return (froze && frozen < 2e-5, $"Volt Filter 1 Freq automation matches Freeze ({frozen:E2})");
        }

        var (auroraLive, auroraTrackLive) = MakeAurora(48000, [new AutomationPoint(0, .5f), new AutomationPoint(1, 1f)]);
        var (auroraExport, auroraTrackExport) = MakeAurora(48000, [new AutomationPoint(0, .5f), new AutomationPoint(1, 1f)]);
        using (auroraLive)
        using (auroraExport)
        {
            foreach (var (e, t) in new[] { (auroraLive, auroraTrackLive), (auroraExport, auroraTrackExport) })
            {
                int filLane = t.Automation.AddPluginLane(-1, "fil1freq");
                t.Automation.SetPoints(filLane, [new AutomationPoint(0, .2f), new AutomationPoint(1, .9f)]);
                e.Transport.Play();
            }
            double error = RelativeError(Render(auroraLive, 32000, 509, offline: false),
                Render(auroraExport, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Aurora Filter alongside Pitch Bend matches export ({error:E2})");
        }

        static Nota.Engine.Engine MakeRhythm()
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument(InstrumentKind.RhythmMachine);
            t.Clips.AddMidi(0, 4);
            int bankSwitch = t.Automation.AddPluginLane(-1, "bank_switch");
            t.Automation.SetPoints(bankSwitch, [new AutomationPoint(0, 0f), new AutomationPoint(.5, 1f)]);
            int vol = t.Automation.AddPluginLane(-1, "volume");
            t.Automation.SetPoints(vol,
            [
                new AutomationPoint(0, .3f),
                new AutomationPoint(.37, .9f),
                new AutomationPoint(.37, .4f),
                new AutomationPoint(1.2, 1f),
            ]);
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeRhythm())
        using (var export = MakeRhythm())
        {
            live.Transport.Play();
            export.Transport.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Rhythm Volume and exact-time bank switch match export ({error:E2})");
        }
    }

    private static IEnumerable<(bool Ok, string Label)> RunRackMacros()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-rack-macro-automation-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 2, 48000, i => (.2 * Math.Sin(.04 * i), .15 * Math.Cos(.05 * i)));
            static Nota.Engine.Engine MakeEffectRackMacro(string clip, out int srcTrack)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                srcTrack = track.Id;
                track.Clips.AddAudio(clip, 0);
                int rack = track.Devices.AddAudioEffectIndex(5);
                var er = track.Devices.EffectRackAt(rack);
                er.AddAudioEffect(0, 4); // Utility
                er.AddMacroMapping(0, 0, 0, 0, -24f, 0f);
                int lane = track.Automation.AddPluginLane(rack, track.Devices.GetPluginParameterId(rack, 0));
                track.Automation.SetPoints(lane,
                [
                    new AutomationPoint(0, .2f, .4f),
                    new AutomationPoint(.37, .9f),
                    new AutomationPoint(.37, .3f),
                    new AutomationPoint(1.2, 1f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeEffectRackMacro(path, out _))
            using (var export = MakeEffectRackMacro(path, out _))
            using (var freeze = MakeEffectRackMacro(path, out int track))
            {
                live.Transport.Play();
                export.Transport.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Effect Rack macro automation matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze, track, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Transport.Play();
                double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
                yield return (froze && frozen < 2e-5, $"Effect Rack macro automation matches Freeze ({frozen:E2})");
            }

            static Nota.Engine.Engine MakeInstrumentRackMacro()
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                var ir = t.Rack;
                ir.AddChain(6); // Volt
                int cutoff = Enumerable.Range(0, ir.GetChainInstrumentParameterCount(0))
                    .First(i => ir.GetChainInstrumentParameterId(0, i) == "fil1freq");
                ir.AddMacroMapping(0, 0, -1, cutoff, .1f, .95f);
                int clip = t.Clips.AddMidi(0, 4);
                t.Clips.SetNotes(clip, [new MidiNote(60, 0, 3.5, .8f)]);
                int lane = t.Automation.AddPluginLane(-1, t.Devices.GetPluginParameterId(-1, 0));
                t.Automation.SetPoints(lane, [new AutomationPoint(0, .1f, .3f), new AutomationPoint(1.2, .9f)]);
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeInstrumentRackMacro())
            using (var export = MakeInstrumentRackMacro())
            {
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Instrument Rack macro automation matches export ({error:E2})");
            }

            static Nota.Engine.Engine MakeDrumRackMacro()
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
                var ir = t.Rack;
                int chain = ir.AddChain(5); // Aurora
                ir.SetChainTriggerNote(chain, 60);
                ir.AddMacroMapping(0, chain, -2, 0, .2f, 1.4f); // kPadControls, PadVolume
                int clip = t.Clips.AddMidi(0, 4);
                t.Clips.SetNotes(clip, [new MidiNote(60, 0, 3.5, .8f)]);
                int lane = t.Automation.AddPluginLane(-1, t.Devices.GetPluginParameterId(-1, 0));
                t.Automation.SetPoints(lane, [new AutomationPoint(0, .2f), new AutomationPoint(.37, .9f), new AutomationPoint(1.2, .4f)]);
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeDrumRackMacro())
            using (var export = MakeDrumRackMacro())
            {
                live.Transport.Play();
                export.Transport.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Drum Rack macro automation matches export ({error:E2})");
            }

            static Nota.Engine.Engine MakeSidechainedEffectRack(string clip, bool keyActive)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                track.Clips.AddAudio(clip, 0);
                var keyTrack = e.Tracks.AddAudio();
                if (keyActive) keyTrack.Clips.AddAudio(clip, 0);
                int rack = track.Devices.AddAudioEffectIndex(5); // EffectRack
                var er = track.Devices.EffectRackAt(rack);
                int comp = er.AddAudioEffect(0, 1); // Compressor
                er.SetChainDeviceParameter(0, comp, 0, -42f); // Threshold
                er.SetChainDeviceParameter(0, comp, 1, 10f);  // Ratio
                er.SetChainDeviceParameter(0, comp, 2, 1f);   // Attack
                er.SetChainDeviceParameter(0, comp, 19, 1f);  // External key
                track.Devices.SetRackChainSidechain(rack, 0, comp, new NestedSidechainInfo(keyTrack.Id, false, 12f, 1f));
                er.AddMacroMapping(0, 0, comp, 0, -10f, -45f);
                int lane = track.Automation.AddPluginLane(rack, track.Devices.GetPluginParameterId(rack, 0));
                track.Automation.SetPoints(lane,
                [
                    new AutomationPoint(0, .3f, .4f),
                    new AutomationPoint(.37, .95f),
                    new AutomationPoint(1.2, .6f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeSidechainedEffectRack(path, keyActive: true))
            using (var export = MakeSidechainedEffectRack(path, keyActive: true))
            using (var dry = MakeSidechainedEffectRack(path, keyActive: false))
            {
                live.Transport.Play();
                export.Transport.Play();
                dry.Transport.Play();
                float[] livePcm = Render(live, 32000, 509, offline: false);
                float[] exportPcm = Render(export, 32000, 8192, offline: true);
                float[] dryPcm = Render(dry, 32000, 509, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double keyDelta = RelativeError(livePcm, dryPcm);
                yield return (error < 2e-5 && keyDelta > 0.05,
                    $"Effect Rack macro with sidechained Compressor keeps key and matches export (err={error:E2}, keyDelta={keyDelta:E2})");
            }

            const double padStepBeat = 4709.0 / 24000.0;
            static Nota.Engine.Engine MakeDrumTuneStep(bool stepUp)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
                var ir = t.Rack;
                int chain = ir.AddChain(5); // Aurora
                ir.SetChainTriggerNote(chain, 60);
                ir.AddMacroMapping(0, chain, -2, 2, 0f, 12f); // kPadControls, PadTune
                int clip = t.Clips.AddMidi(0, 4);
                t.Clips.SetNotes(clip,
                [
                    new MidiNote(60, 0, .1, .8f),
                    new MidiNote(60, padStepBeat, .8, .8f),
                ]);
                int lane = t.Automation.AddPluginLane(-1, t.Devices.GetPluginParameterId(-1, 0));
                t.Automation.SetPoints(lane, stepUp
                    ? [new AutomationPoint(0, 0f), new AutomationPoint(padStepBeat, 0f), new AutomationPoint(padStepBeat, 1f)]
                    : [new AutomationPoint(0, 0f)]);
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeDrumTuneStep(stepUp: true))
            using (var export = MakeDrumTuneStep(stepUp: true))
            using (var flat = MakeDrumTuneStep(stepUp: false))
            {
                live.Transport.Play();
                export.Transport.Play();
                flat.Transport.Play();
                float[] livePcm = Render(live, 24000, 509, offline: false);
                float[] exportPcm = Render(export, 24000, 8192, offline: true);
                float[] flatPcm = Render(flat, 24000, 509, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double tuneDelta = RelativeError(livePcm, flatPcm);
                yield return (error < 2e-5 && tuneDelta > 0.1,
                    $"Drum Rack PadTune macro step on exact hit sample 4709 matches export (err={error:E2}, tuneDelta={tuneDelta:E2})");
            }
        }
        finally { File.Delete(path); }
    }

    private static IEnumerable<(bool Ok, string Label)> RunMidiEffects()
    {
        const int stepFrame = 4709;
        const double stepBeat = stepFrame / 24000.0;
        static Nota.Engine.Engine MakeVelocityTrack(bool nestedRack, bool midiRackMacro)
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            int clip = t.Clips.AddMidi(0, 4);
            t.Clips.SetNotes(clip,
            [
                new MidiNote(60, 0, .15, .9f),
                new MidiNote(64, stepBeat, .4, .9f),
                new MidiNote(67, .6, .4, .9f),
            ]);
            int lane;
            if (nestedRack)
            {
                int rack = t.Devices.AddMidiEffect(6); // MidiRack
                var mr = t.Devices.MidiRackAt(rack);
                int vel = mr.AddChainDevice(0, 4); // MidiVelocity
                if (midiRackMacro)
                {
                    mr.AddMacroMapping(0, 0, -1000 - vel, 5, .2f, 1f);
                    lane = t.Automation.Add(AutomationTarget.MidiEffectParameter, rack, 0);
                }
                else
                {
                    lane = t.Automation.AddNested(AutomationTarget.MidiEffectParameter, -1000 - rack, 0, -1000 - vel, 5, null);
                }
            }
            else
            {
                int vel = t.Devices.AddMidiEffect(4); // MidiVelocity
                lane = t.Automation.Add(AutomationTarget.MidiEffectParameter, vel, 5); // Out High
            }
            t.Automation.SetPoints(lane,
            [
                new AutomationPoint(0, .2f),
                new AutomationPoint(stepBeat, .2f),
                new AutomationPoint(stepBeat, 1f),
            ]);
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        foreach (var (nested, macro, label) in new[]
        {
            (false, false, "MidiVelocity Out High"),
            (true, false, "MidiVelocity in MidiRack"),
            (true, true, "MidiRack macro to MidiVelocity"),
        })
        {
            using var live = MakeVelocityTrack(nested, macro);
            using var export = MakeVelocityTrack(nested, macro);
            live.Transport.Play();
            export.Transport.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"{label} automation matches export ({error:E2})");
        }

        static Nota.Engine.Engine MakeInstrumentRackMidiFx()
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var ir = t.Rack;
            ir.AddChain(6); // Volt
            int vel = ir.AddChainMidi(0, 4); // MidiVelocity
            int clip = t.Clips.AddMidi(0, 4);
            t.Clips.SetNotes(clip, [new MidiNote(60, 0, .15, .9f), new MidiNote(64, stepBeat, .4, .9f)]);
            int lane = t.Automation.AddNested(AutomationTarget.MidiEffectParameter, -1, 0, -1000 - vel, 5, null);
            t.Automation.SetPoints(lane,
            [
                new AutomationPoint(0, .2f),
                new AutomationPoint(stepBeat, .2f),
                new AutomationPoint(stepBeat, 1f),
            ]);
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeInstrumentRackMidiFx())
        using (var export = MakeInstrumentRackMidiFx())
        {
            live.Transport.Play();
            export.Transport.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"MidiVelocity in InstrumentRack chain matches export ({error:E2})");
        }

        static Nota.Engine.Engine MakeArp()
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            int arp = t.Devices.AddMidiEffect(0); // Arpeggiator
            int clip = t.Clips.AddMidi(0, 4);
            t.Clips.SetNotes(clip, [new MidiNote(60, 0, 3.5, .8f), new MidiNote(64, 0, 3.5, .8f)]);
            int gateLane = t.Automation.Add(AutomationTarget.MidiEffectParameter, arp, 3); // Gate
            t.Automation.SetPoints(gateLane, [new AutomationPoint(0, .2f, .3f), new AutomationPoint(1.2, 1.5f)]);
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeArp())
        using (var export = MakeArp())
        {
            live.Transport.Play();
            export.Transport.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Arpeggiator Gate automation matches export ({error:E2})");
        }
    }

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        foreach (var result in RunMixer()) yield return result;
        foreach (var result in RunUtility()) yield return result;
        foreach (var result in RunNativeEffects()) yield return result;
        foreach (var result in RunNativeInstruments()) yield return result;
        foreach (var result in RunRackMacros()) yield return result;
        foreach (var result in RunMidiEffects()) yield return result;
        foreach (var target in new[] { InstrumentTarget.InstrumentRack, InstrumentTarget.DrumRack })
        {
            var ramp = new[] { new AutomationPoint(0, .5f), new AutomationPoint(1, 1f) };
            var (live, _) = MakeAurora(48000, ramp, target: target);
            var (offline, _) = MakeAurora(48000, ramp, target: target);
            var (freeze, track) = MakeAurora(48000, ramp, target: target);
            using (live)
            using (offline)
            using (freeze)
            {
                live.Transport.Play();
                offline.Transport.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(offline, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Aurora Pitch Bend in {target} matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze, track.Id, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Transport.Play();
                double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
                yield return (froze && frozen < 2e-5, $"Aurora Pitch Bend in {target} matches Freeze ({frozen:E2})");
            }
        }
        foreach (int rate in new[] { 44100, 48000, 96000 })
        {
            var ramp = new[] { new AutomationPoint(0, .5f), new AutomationPoint(1, 1f) };
            var (live, _) = MakeAurora(rate, ramp);
            var (export, _) = MakeAurora(rate, ramp);
            var (freeze, track) = MakeAurora(rate, ramp);
            using (live)
            using (export)
            using (freeze)
            {
                int frames = rate * 2 / 3;
                live.Transport.Play();
                export.Transport.Play();
                float[] reference = Render(live, frames, 512, offline: false);
                double exported = RelativeError(reference, Render(export, frames, 8192, offline: true));
                bool froze = new TrackFreezer().Freeze(freeze, track.Id, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Transport.Play();
                double frozen = RelativeError(reference, Render(freeze, frames, 509, offline: false));
                yield return (exported < 2e-5, $"Aurora Pitch Bend automation at {rate} Hz matches export ({exported:E2})");
                yield return (froze && frozen < 2e-5, $"Aurora Pitch Bend automation at {rate} Hz matches Freeze ({frozen:E2})");
            }
        }

        var curved = new[]
        {
            new AutomationPoint(0, .55f, .4f),
            new AutomationPoint(.481, .85f),
            new AutomationPoint(.481, .2f, -.7f),
            new AutomationPoint(1.3, .7f),
        };
        // A seek into a curved lane, a same-beat step and a loop wrap with a mapped transport.
        // Enough voices to exercise Aurora's batched render as well as a non-aligned device buffer.
        var (small, _) = MakeAurora(48000, curved, tempoMap: true, voices: 12);
        var (large, _) = MakeAurora(48000, curved, tempoMap: true, voices: 12);
        using (small)
        using (large)
        {
            small.Diagnostics.RenderThreads = 0;
            large.Diagnostics.RenderThreads = 2;
            foreach (var e in new[] { small, large })
            {
                e.Transport.SetLoop(true, .25, 1.25);
                e.Transport.Seek(.33);
                e.Transport.Play();
            }
            int seam = (int)Math.Round((small.Transport.BeatToSeconds(1.25) - small.Transport.BeatToSeconds(.33)) * 48000);
            double error = RelativeError(Render(small, 30000, 509, offline: false),
                Render(large, 30000, 8192, offline: true), seam);
            yield return (error < 2e-5, $"Aurora curved bend and step agree across tempo, seek and loop ({error:E2})");
        }

        var (splitLive, _) = MakeAurora(48000, curved, lateNote: true);
        var (splitExport, _) = MakeAurora(48000, curved, lateNote: true);
        using (splitLive)
        using (splitExport)
        {
            splitLive.Transport.Play();
            splitExport.Transport.Play();
            double error = RelativeError(Render(splitLive, 30000, 509, offline: false),
                Render(splitExport, 30000, 8192, offline: true));
            yield return (error < 2e-5, $"Aurora bend stays on the song clock when MIDI splits a render ({error:E2})");
        }

        const int stepFrame = 4709;
        const double stepBeat = stepFrame / 24000.0;
        var (flat, _) = MakeAurora(48000, [new AutomationPoint(0, .5f)]);
        var (stepped, _) = MakeAurora(48000,
        [
            new AutomationPoint(0, .5f),
            new AutomationPoint(stepBeat, .5f),
            new AutomationPoint(stepBeat, 1f),
        ]);
        using (flat)
        using (stepped)
        {
            flat.Transport.Play();
            stepped.Transport.Play();
            float[] baseline = Render(flat, 8192, 8192, offline: true);
            float[] changed = Render(stepped, 8192, 8192, offline: true);
            int firstChanged = -1;
            for (int i = 0; i < changed.Length && firstChanged < 0; i++)
                if (Math.Abs(baseline[i] - changed[i]) > 1e-7f) firstChanged = i / 2;
            // The oscillator reads its current phase before advancing it with the new bend.
            yield return (firstChanged == stepFrame + 1,
                $"Aurora bend step advances oscillator phase at frame {stepFrame} (audio changes at {firstChanged})");
        }

        var (overridden, trackObj) = MakeAurora(48000, curved);
        var (neutral, _) = MakeAurora(48000, [new AutomationPoint(0, .5f)]);
        using (overridden)
        using (neutral)
        {
            trackObj.Automation.TryGetInfo(0, out var bendInfo);
            int bend = bendInfo.ParameterIndex;
            trackObj.Automation.BeginWrite(AutomationTarget.PluginParameter, -1, bend, "bend");
            trackObj.Devices.SetPluginParameter(-1, bend, .5f);
            trackObj.Automation.EndWrite(AutomationTarget.PluginParameter, -1, bend, "bend");
            overridden.Transport.Play();
            neutral.Transport.Play();
            double error = RelativeError(Render(neutral, 8192, 8192, offline: true),
                Render(overridden, 8192, 8192, offline: true));
            yield return (overridden.Automation.IsOverridden && error < 2e-5,
                $"Aurora render respects an overridden bend lane ({error:E2})");
        }

        var (maximum, _) = MakeAurora(48000, [new AutomationPoint(0, 1f)]);
        var (outOfRange, _) = MakeAurora(48000, [new AutomationPoint(0, 1.7f)]);
        using (maximum)
        using (outOfRange)
        {
            maximum.Transport.Play();
            outOfRange.Transport.Play();
            double error = RelativeError(Render(maximum, 8192, 8192, offline: true),
                Render(outOfRange, 8192, 8192, offline: true));
            yield return (error < 2e-5, $"Aurora bend automation uses the normalized parameter range ({error:E2})");
        }

        string rackKeyPath = Path.Combine(Path.GetTempPath(), $"nota-rack-key-{Guid.NewGuid():N}.wav");
        try
        {
            var audioWave = new float[48000 * 2];
            for (int f = 0; f < 48000; f++)
            {
                float s = (float)(0.7 * Math.Sin(2.0 * Math.PI * 196.0 * f / 48000.0));
                audioWave[f * 2] = s;
                audioWave[f * 2 + 1] = s;
            }
            using (var writer = new Nota.Infrastructure.WavWriter(rackKeyPath, 48000, 2, WavBitDepth.Float32))
                writer.WriteFrames(audioWave, 48000);

            Nota.Engine.Engine MakeMidiKeyedRack(int deviceKind, bool keyActive)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                track.Clips.AddAudio(rackKeyPath, 0);
                var keyTrack = e.Tracks.AddInstrument();
                keyTrack.Devices.SetInstrument(0);
                keyTrack.SetVolume(0f);
                if (keyActive)
                {
                    int keyClip = keyTrack.Clips.AddMidi(0, 4);
                    keyTrack.Clips.SetNotes(keyClip,
                    [
                        new MidiNote(67, 0.05, 0.4, 0.9f),
                        new MidiNote(74, 0.37, 0.4, 0.9f),
                        new MidiNote(62, 0.89, 0.6, 0.9f),
                    ]);
                }
                int rack = track.Devices.AddAudioEffectIndex(5); // EffectRack
                var er = track.Devices.EffectRackAt(rack);
                int dev = er.AddAudioEffect(0, deviceKind);
                int macroTargetDev = dev;
                int macroParam = 18;
                float macroMin = 0.2f;
                float macroMax = 1f;
                if (deviceKind == 10)
                {
                    // AutoShift in MIDI key mode (KeySource=1, Amount=1, Speed=0.95, Mix=1).
                    // Map Macro 0 -> AutoShift Mix [1..1] so the Rack still splits every block into
                    // piecewise slices (exercising MIDI key rebinding) without varying Mix values.
                    er.SetChainDeviceParameter(0, dev, 8, 1f);
                    er.SetChainDeviceParameter(0, dev, 2, 1f);
                    er.SetChainDeviceParameter(0, dev, 3, 0.95f);
                    er.SetChainDeviceParameter(0, dev, 5, 1f);
                    macroTargetDev = dev;
                    macroParam = 5;
                    macroMin = 1f;
                    macroMax = 1f;
                }
                else
                {
                    // Shutter with MIDI-retriggered pattern gating (PatTarget=0.5 Volume, PatDepth=1, PatRetrig=1).
                    er.SetChainDeviceParameter(0, dev, 16, 0.5f);
                    er.SetChainDeviceParameter(0, dev, 18, 1f);
                    er.SetChainDeviceParameter(0, dev, 24, 1f);
                    er.SetChainDeviceParameter(0, dev, 28, 0f);
                    er.SetChainDeviceParameter(0, dev, 29, 1f);
                }
                er.AddMacroMapping(0, 0, macroTargetDev, macroParam, macroMin, macroMax);
                track.SetRoutingSidechain(rack, 0, 1, dev, new SidechainSettings(keyTrack.Id, -1, false, 0, 1));
                int lane = track.Automation.AddPluginLane(rack, track.Devices.GetPluginParameterId(rack, 0));
                track.Automation.SetPoints(lane,
                [
                    new AutomationPoint(0, 0.15f, 0.4f),
                    new AutomationPoint(0.31, 0.92f),
                    new AutomationPoint(1.1, 0.4f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeMidiKeyedRack(10, keyActive: true))
            using (var export = MakeMidiKeyedRack(10, keyActive: true))
            using (var noKey = MakeMidiKeyedRack(10, keyActive: false))
            {
                live.Transport.Play();
                export.Transport.Play();
                noKey.Transport.Play();
                float[] livePcm = Render(live, 32000, 509, offline: false);
                float[] exportPcm = Render(export, 32000, 8192, offline: true);
                float[] noKeyPcm = Render(noKey, 32000, 509, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double keyDelta = RelativeError(livePcm, noKeyPcm);
                yield return (error < 2e-5 && keyDelta > 1e-3,
                    $"Effect Rack macro with MIDI-keyed AutoShift keeps MIDI key and matches export (err={error:E2}, keyDelta={keyDelta:E2})");
            }
            using (var live = MakeMidiKeyedRack(19, keyActive: true))
            using (var export = MakeMidiKeyedRack(19, keyActive: true))
            using (var noKey = MakeMidiKeyedRack(19, keyActive: false))
            {
                live.Transport.Play();
                export.Transport.Play();
                noKey.Transport.Play();
                float[] livePcm = Render(live, 32000, 509, offline: false);
                float[] exportPcm = Render(export, 32000, 8192, offline: true);
                float[] noKeyPcm = Render(noKey, 32000, 509, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double keyDelta = RelativeError(livePcm, noKeyPcm);
                yield return (error < 2e-5 && keyDelta > 1e-3,
                    $"Effect Rack macro with MIDI-keyed Shutter keeps MIDI key and matches export (err={error:E2}, keyDelta={keyDelta:E2})");
            }
        }
        finally
        {
            if (File.Exists(rackKeyPath)) File.Delete(rackKeyPath);
        }

        string fluxKeyPath = Path.Combine(Path.GetTempPath(), $"nota-flux-key-{Guid.NewGuid():N}.wav");
        try
        {
            var keyWave = new float[48000 * 2];
            for (int f = 256; f < 48000; f++)
            {
                float s = (float)(0.8 * Math.Sin(2.0 * Math.PI * 190.0 * f / 48000.0));
                keyWave[f * 2] = s;
                keyWave[f * 2 + 1] = s;
            }
            using (var writer = new Nota.Infrastructure.WavWriter(fluxKeyPath, 48000, 2, WavBitDepth.Float32))
                writer.WriteFrames(keyWave, 48000);

            static Nota.Engine.Engine MakeUnautomatedFluxRack(string clipPath, bool keyActive)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var keyTrack = e.Tracks.AddAudio();
                if (keyActive) keyTrack.Clips.AddAudio(clipPath, 0);
                var track = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                var ir = track.Rack;
                int chain = ir.AddChain(11); // FluxSynth
                ir.SetChainInstrumentParameter(chain, 2, 1f);    // Listen (React)
                ir.SetChainInstrumentParameter(chain, 3, 0f);    // Target: Filter
                ir.SetChainInstrumentParameter(chain, 7, 0.15f); // Filter base
                track.SetRoutingSidechain(-1, chain, 0, -1, new SidechainSettings(keyTrack.Id, -1, false, 0, 1));
                int clip = track.Clips.AddMidi(0, 4);
                var notes = new List<MidiNote>();
                for (int b = 0; b < 32; b++)
                    notes.Add(new MidiNote(48 + (b % 4) * 3, (b * 256.0) / 24000.0, 250.0 / 24000.0, 0.9f));
                track.Clips.SetNotes(clip, notes.ToArray());
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: true))
            using (var export = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: true))
            using (var silentKey = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: false))
            {
                live.Transport.Play();
                export.Transport.Play();
                silentKey.Transport.Play();
                // 1024-frame blocks split at the 256-sample MIDI note boundaries inside RackInstrument::renderAt,
                // whereas 256-frame callbacks start each piece at offset 0 of its block.
                float[] livePcm = Render(live, 8192, 1024, offline: false);
                float[] exportPcm = Render(export, 8192, 256, offline: true);
                float[] silentPcm = Render(silentKey, 8192, 1024, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double keyDelta = RelativeError(livePcm, silentPcm);
                yield return (error < 2e-5 && keyDelta > 1e-3,
                    $"Unautomated Instrument Rack FluxSynth advances sidechain across MIDI splits (err={error:E2}, keyDelta={keyDelta:E2})");
            }
        }
        finally
        {
            if (File.Exists(fluxKeyPath)) File.Delete(fluxKeyPath);
        }

        string utilRackWav = Path.Combine(Path.GetTempPath(), $"nota-util-rack-{Guid.NewGuid():N}.wav");
        try
        {
            var srcWave = new float[48000 * 2];
            for (int f = 0; f < 48000; f++)
            {
                float s = (float)(0.25 * Math.Sin(2.0 * Math.PI * 220.0 * f / 48000.0));
                srcWave[f * 2] = s;
                srcWave[f * 2 + 1] = s;
            }
            using (var writer = new Nota.Infrastructure.WavWriter(utilRackWav, 48000, 2, WavBitDepth.Float32))
                writer.WriteFrames(srcWave, 48000);

            static Nota.Engine.Engine MakeUtilityRack(string wavPath, bool withSidechainSibling)
            {
                var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);
                var track = e.Tracks.AddAudio();
                track.Clips.AddAudio(wavPath, 0);
                int rack = track.Devices.AddAudioEffectIndex(5); // EffectRack
                var er = track.Devices.EffectRackAt(rack);
                int util = er.AddAudioEffect(0, 4); // Nota Utility
                if (withSidechainSibling)
                {
                    // Any sidechain-capable child in the Rack enables key-sliced child processing.
                    int comp = er.AddAudioEffect(0, 1); // Nota Compressor
                    er.SetChainDeviceParameter(0, comp, 6, 0f); // Mix 0 %
                }
                int lane = track.Automation.AddNested(AutomationTarget.DeviceParameter, rack, 0, util, 0, null);
                track.Automation.SetPoints(lane,
                [
                    new AutomationPoint(0, -24f, 0.55f),
                    new AutomationPoint(0.25, 12f),
                    new AutomationPoint(1.0, -18f),
                ]);
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var withCompLive = MakeUtilityRack(utilRackWav, withSidechainSibling: true))
            using (var withCompExport = MakeUtilityRack(utilRackWav, withSidechainSibling: true))
            using (var utilOnly = MakeUtilityRack(utilRackWav, withSidechainSibling: false))
            {
                withCompLive.Transport.Play();
                withCompExport.Transport.Play();
                utilOnly.Transport.Play();
                float[] livePcm = Render(withCompLive, 16384, 509, offline: false);
                float[] exportPcm = Render(withCompExport, 16384, 4096, offline: true);
                float[] baselinePcm = Render(utilOnly, 16384, 509, offline: false);
                double parity = RelativeError(livePcm, exportPcm);
                double curveMatch = RelativeError(livePcm, baselinePcm);
                yield return (parity < 1e-6 && curveMatch < 1e-6,
                    $"Effect Rack Utility Gain keeps per-sample curve beside sidechain sibling (parity={parity:E2}, match={curveMatch:E2})");
            }
        }
        finally
        {
            if (File.Exists(utilRackWav)) File.Delete(utilRackWav);
        }
    }
}
