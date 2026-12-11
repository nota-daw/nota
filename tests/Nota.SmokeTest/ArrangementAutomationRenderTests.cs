// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ArrangementAutomationRenderTests
{
    private enum MixerTarget { Track, Group, Return, ExplicitOutput, Master }
    private enum DeviceTarget { Track, ExplicitOutput, Master, EffectRack }
    private enum InstrumentTarget { Track, InstrumentRack, DrumRack }

    private static (NotaEngine Engine, int Source) MakeMixer(string clip, MixerTarget target, PanLaw law, bool loop)
    {
        var e = new NotaEngine();
        e.SetBpm(120);
        e.SetPanLaw(law);
        int source = e.AddAudioTrack();
        e.AddAudioClip(source, clip, 0);
        int track = source;
        switch (target)
        {
            case MixerTarget.Group:
                track = e.AddGroupTrack();
                e.SetTrackGroup(source, track);
                break;
            case MixerTarget.Return:
                track = e.AddReturnTrack();
                e.SetTrackSend(source, e.TrackReturnIndex(track), .75f);
                break;
            case MixerTarget.ExplicitOutput:
                e.SetTrackMainOutput(source, e.AddAudioTrack());
                break;
            case MixerTarget.Master:
                track = e.MasterTrackId;
                break;
        }
        var gain = new[]
        {
            new AutomationPoint(0, .35f, .4f),
            new AutomationPoint(.37, .9f),
            new AutomationPoint(.37, .2f),
            new AutomationPoint(1.4, .75f),
        };
        if (target == MixerTarget.Master) e.SetMasterVolumeAutomation(gain);
        else e.SetAutomationPoints(track, e.AddAutomationLane(track, AutomationTarget.Volume, -1, -1), gain);
        e.SetAutomationPoints(track, e.AddAutomationLane(track, AutomationTarget.Pan, -1, -1),
            new[] { new AutomationPoint(0, -.7f, -.4f), new AutomationPoint(1.25, .6f) });
        if (loop)
        {
            e.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(1, 150) });
            e.SetLoop(true, .2, 1.25);
            e.Seek(.33);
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
                    live.Play();
                    export.Play();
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
                bool froze = new TrackFreezer().Freeze(frozen.RawEngine, source, 4, restoreLoop: false, restoreMetronome: false);
                normal.Play();
                frozen.Play();
                double error = RelativeError(Render(normal, 32000, 509, offline: false),
                    Render(frozen, 32000, 251, offline: false));
                yield return (froze && error < 2e-6, $"Freeze preserves the live fader and pan curves ({error:E2})");
            }

            var (loopLive, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: true);
            var (loopExport, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: true);
            using (loopLive)
            using (loopExport)
            {
                loopLive.Play();
                loopExport.Play();
                int seam = (int)Math.Round((loopLive.BeatToSeconds(1.25) - loopLive.BeatToSeconds(.33)) * 48000);
                double error = RelativeError(Render(loopLive, 32000, 509, offline: false),
                    Render(loopExport, 32000, 8192, offline: true), seam);
                yield return (error < 2e-6, $"Master gain and pan follow tempo, seek and loop inside a render ({error:E2})");
            }

            var (masterStep, _) = MakeMixer(path, MixerTarget.Master, PanLaw.Balance, loop: false);
            using (masterStep)
            {
                masterStep.RemoveAutomationLane(masterStep.MasterTrackId, 0);
                masterStep.SetMasterPan(0f);
                masterStep.Play();
                float[] pcm = Render(masterStep, 16384, 8192, offline: true);
                const int step = 8880; // .37 beats at 120 BPM and 48 kHz
                float ratio = pcm[step * 2] / pcm[(step - 1) * 2];
                yield return (Math.Abs(ratio - .2f / .9f) < 1e-3f,
                    $"Master gain takes the outgoing value at the exact step sample ({ratio:F4})");
            }
        }
        finally { File.Delete(path); }
    }

    private static (NotaEngine Engine, int Track) MakeUtility(string path, DeviceTarget target)
    {
        var e = new NotaEngine();
        e.SetBpm(120);
        int source = e.AddAudioTrack();
        e.AddAudioClip(source, path, 0);
        int track = target == DeviceTarget.Master ? e.MasterTrackId : source;
        if (target == DeviceTarget.ExplicitOutput) e.SetTrackMainOutput(source, e.AddAudioTrack());
        int lane;
        if (target == DeviceTarget.EffectRack)
        {
            int rack = e.AddBuiltinDevice(track, 5);
            int utility = e.RackDevAddChainDevice(track, rack, 0, 4);
            lane = e.AddNestedAutomationLane(track, AutomationTarget.DeviceParam, rack, 0, utility, 0, null);
        }
        else
        {
            int utility = e.AddBuiltinDevice(track, 4);
            lane = e.AddAutomationLane(track, AutomationTarget.DeviceParam, utility, 0);
        }
        e.SetAutomationPoints(track, lane, new[]
        {
            new AutomationPoint(0, -18f, .4f),
            new AutomationPoint(.37, -2f),
            new AutomationPoint(.37, -12f, -.3f),
            new AutomationPoint(1.4, 0f),
        });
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
                    live.Play();
                    offline.Play();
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
                bool froze = new TrackFreezer().Freeze(frozen.RawEngine, source, 4, restoreLoop: false, restoreMetronome: false);
                normal.Play();
                frozen.Play();
                double error = RelativeError(Render(normal, 32000, 509, offline: false),
                    Render(frozen, 32000, 251, offline: false));
                yield return (froze && error < 2e-6, $"Utility Gain in an Effect Rack matches Freeze ({error:E2})");
            }

            var (reference, referenceTrack) = MakeUtility(path, DeviceTarget.Track);
            var (modulated, modulatedTrack) = MakeUtility(path, DeviceTarget.Track);
            using (reference)
            using (modulated)
            {
                reference.RemoveAutomationLane(referenceTrack, 0);
                foreach (var (e, track) in new[] { (reference, referenceTrack), (modulated, modulatedTrack) })
                {
                    int sourceMod = e.ModulatorAdd(track, 0);
                    int link = e.CvLinkAdd(track, sourceMod, 0, 0);
                    e.SetCvLinkDepth(track, link, 0f);
                    e.SetCvLinkBase(track, link, -6f);
                    e.Play();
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
                macroOnly.RemoveAutomationLane(macroTrack, 0);
                foreach (var (e, track) in new[] { (macroOnly, macroTrack), (shared, sharedTrack) })
                {
                    e.RackDevAddMacroMapping(track, 0, 0, 0, 0, 0, -6f, -6f);
                    int macroLane = e.AddPluginAutomationLane(track, 0, e.PluginParamId(track, 0, 0));
                    e.SetAutomationPoints(track, macroLane, new[] { new AutomationPoint(0, .5f) });
                    e.Play();
                }
                double error = RelativeError(Render(macroOnly, 16000, 509, offline: false),
                    Render(shared, 16000, 8192, offline: true));
                yield return (error < 2e-6, $"Utility Gain in an Effect Rack preserves macro writes over the lane ({error:E2})");
            }
        }
        finally { File.Delete(path); }
    }

    private static (NotaEngine Engine, int Track) MakeAurora(int rate, AutomationPoint[] points, bool tempoMap = false,
        int voices = 1, bool lateNote = false, InstrumentTarget target = InstrumentTarget.Track)
    {
        var e = new NotaEngine();
        e.SetBpm(120);
        if (tempoMap)
            e.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(1, 150), new TempoPoint(2, 100) });
        int track = target switch
        {
            InstrumentTarget.InstrumentRack => e.AddInstrumentRackTrack(),
            InstrumentTarget.DrumRack => e.AddDrumRackTrack(),
            _ => e.AddWavetableSynthTrack(),
        };
        int chain = target == InstrumentTarget.Track ? -1 : e.RackAddChain(track, 5);
        if (target == InstrumentTarget.DrumRack) e.RackSetChainTriggerNote(track, chain, 69);
        int parameterCount = chain < 0 ? e.PluginParamCount(track, -1) : e.RackChainInstrumentParamCount(track, chain);
        var parameters = Enumerable.Range(0, parameterCount)
            .ToDictionary(i => chain < 0 ? e.PluginParamId(track, -1, i) : e.RackChainInstrumentParamId(track, chain, i));
        void Set(string id, float value)
        {
            if (chain < 0) e.PluginParamSet(track, -1, parameters[id], value);
            else e.RackChainInstrumentParamSet(track, chain, parameters[id], value);
        }
        Set("bendrange", 1f);
        foreach (string id in new[] { "osc2on", "sublevel", "unison", "fxchoruson", "fxreverbon", "lfo1depth", "lfo2depth" })
            Set(id, 0f);
        int clip = e.AddMidiClip(track, 0, 4);
        var notes = Enumerable.Range(0, voices).Select(i => new NotaNote(69 + i, 0, 4, 0.6f)).ToList();
        if (lateNote) notes.Add(new NotaNote(54, .377, .25, .6f));
        e.SetClipNotes(track, clip, notes.ToArray());
        int lane = chain < 0 ? e.AddPluginAutomationLane(track, -1, "bend")
            : e.AddNestedAutomationLane(track, AutomationTarget.PluginParam, -1, chain, -1, parameters["bend"], "bend");
        e.SetAutomationPoints(track, lane, points);
        e.RenderOffline(new float[128], 64, rate);
        return (e, track);
    }

    private static float[] Render(NotaEngine e, int frames, int block, bool offline)
    {
        var audio = new float[frames * 2];
        var buffer = new float[block * 2];
        for (int offset = 0; offset < frames; offset += block)
        {
            int n = Math.Min(block, frames - offset);
            if (offline) e.RenderOffline(buffer, n);
            else e.RenderDeviceBlock(buffer, n);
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
                static NotaEngine MakeFilter(string clip, DeviceTarget tgt, out int srcTrack)
                {
                    var e = new NotaEngine();
                    e.SetBpm(120);
                    srcTrack = e.AddAudioTrack();
                    e.AddAudioClip(srcTrack, clip, 0);
                    int track = tgt == DeviceTarget.Master ? e.MasterTrackId : srcTrack;
                    int lane;
                    if (tgt == DeviceTarget.EffectRack)
                    {
                        int rack = e.AddBuiltinDevice(track, 5);
                        int filter = e.RackDevAddChainDevice(track, rack, 0, 7); // AutoFilter
                        lane = e.AddNestedAutomationLane(track, AutomationTarget.DeviceParam, rack, 0, filter, 0, null);
                    }
                    else
                    {
                        int filter = e.AddBuiltinDevice(track, 7); // AutoFilter
                        lane = e.AddAutomationLane(track, AutomationTarget.DeviceParam, filter, 0);
                    }
                    e.SetAutomationPoints(track, lane, new[]
                    {
                        new AutomationPoint(0, .15f, .4f),
                        new AutomationPoint(.37, .85f),
                        new AutomationPoint(.37, .25f, -.3f),
                        new AutomationPoint(1.25, .9f),
                    });
                    e.RenderOffline(new float[1024], 512, 48000);
                    return e;
                }
                using var live = MakeFilter(path, target, out _);
                using var export = MakeFilter(path, target, out _);
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"AutoFilter Freq on {target} matches export ({error:E2})");
            }

            static NotaEngine MakeUtilityDual(string clip, out int srcTrack)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                srcTrack = e.AddAudioTrack();
                e.AddAudioClip(srcTrack, clip, 0);
                int util = e.AddBuiltinDevice(srcTrack, 4);
                int gainLane = e.AddAutomationLane(srcTrack, AutomationTarget.DeviceParam, util, 0);
                int balLane = e.AddAutomationLane(srcTrack, AutomationTarget.DeviceParam, util, 1);
                e.SetAutomationPoints(srcTrack, gainLane, new[] { new AutomationPoint(0, -14f), new AutomationPoint(1.1, 0f) });
                e.SetAutomationPoints(srcTrack, balLane, new[]
                {
                    new AutomationPoint(0, -.8f, .3f),
                    new AutomationPoint(.37, .7f),
                    new AutomationPoint(.37, -.5f),
                    new AutomationPoint(1.2, .9f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeUtilityDual(path, out _))
            using (var export = MakeUtilityDual(path, out _))
            {
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Utility Gain and Balance together match export ({error:E2})");
            }

            static NotaEngine MakeAutoPan(string clip)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                e.AddAudioClip(track, clip, 0);
                int pan = e.AddBuiltinDevice(track, 9); // AutoPan
                e.DeviceSetParam(track, pan, 4, 1f);  // Sync on
                int amtLane = e.AddAutomationLane(track, AutomationTarget.DeviceParam, pan, 0);
                e.SetAutomationPoints(track, amtLane, new[]
                {
                    new AutomationPoint(0, .1f, .4f),
                    new AutomationPoint(.41, .95f),
                    new AutomationPoint(1.2, .3f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeAutoPan(path))
            using (var export = MakeAutoPan(path))
            {
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"AutoPan synced Amount matches export ({error:E2})");
            }

            static NotaEngine MakeEq(string clip, bool naturalPhase)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                e.AddAudioClip(track, clip, 0);
                int eq = e.AddBuiltinDevice(track, 0); // Eq
                e.DeviceSetParam(track, eq, 10, 1f);    // Band 3 On
                e.DeviceSetParam(track, eq, 11, 2f);    // Bell
                e.DeviceSetParam(track, eq, 12, 800f);  // Freq
                if (naturalPhase) e.DeviceSetParam(track, eq, 64, 1f); // Natural phase
                int gainLane = e.AddAutomationLane(track, AutomationTarget.DeviceParam, eq, 13);
                e.SetAutomationPoints(track, gainLane, new[]
                {
                    new AutomationPoint(0, -12f, .4f),
                    new AutomationPoint(.37, 12f),
                    new AutomationPoint(.37, -6f),
                    new AutomationPoint(1.2, 9f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            foreach (bool naturalPhase in new[] { false, true })
            {
                using var live = MakeEq(path, naturalPhase);
                using var export = MakeEq(path, naturalPhase);
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                string mode = naturalPhase ? "Natural Phase" : "Zero Latency";
                yield return (error < 2e-5, $"Eq Band 3 Gain automation ({mode}) matches export ({error:E2})");
            }

            static NotaEngine MakeDynamicEq(string clip, out int trackId)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                trackId = track;
                e.AddAudioClip(track, clip, 0);
                int dyn = e.AddBuiltinDevice(track, 13); // DynamicEq
                e.DeviceSetParam(track, dyn, 0, 1f);     // Band 1 On
                e.DeviceSetParam(track, dyn, 1, 2f);     // Bell
                e.DeviceSetParam(track, dyn, 4, 1.2f);   // Q
                e.DeviceSetParam(track, dyn, 5, 1f);     // Mode = DynAbove
                e.DeviceSetParam(track, dyn, 6, -32f);   // Threshold
                e.DeviceSetParam(track, dyn, 7, -12f);   // Range
                e.DeviceSetParam(track, dyn, 83, 1f);    // Dynamics master On
                int freqLane = e.AddAutomationLane(track, AutomationTarget.DeviceParam, dyn, 2);
                e.SetAutomationPoints(track, freqLane, new[]
                {
                    new AutomationPoint(0, 220f, .4f),
                    new AutomationPoint(.37, 2400f),
                    new AutomationPoint(.37, 500f),
                    new AutomationPoint(1.2, 3200f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeDynamicEq(path, out _))
            using (var export = MakeDynamicEq(path, out _))
            using (var freeze = MakeDynamicEq(path, out int dynTrack))
            {
                live.Play();
                export.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"DynamicEq dynamic band automation matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze.RawEngine, dynTrack, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Play();
                double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
                yield return (froze && frozen < 2e-5, $"DynamicEq dynamic band automation matches Freeze ({frozen:E2})");
            }
        }
        finally { File.Delete(path); }
    }

    private static IEnumerable<(bool Ok, string Label)> RunNativeInstruments()
    {
        static NotaEngine MakeVolt(out int trackId)
        {
            var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddVoltSynthTrack();
            trackId = t;
            int clip = e.AddMidiClip(t, 0, 4);
            e.SetClipNotes(t, clip, new[] { new NotaNote(57, 0, 3.5, .8f) });
            int cutoffLane = e.AddPluginAutomationLane(t, -1, "fil1freq");
            e.SetAutomationPoints(t, cutoffLane, new[]
            {
                new AutomationPoint(0, .15f, .4f),
                new AutomationPoint(.37, .85f),
                new AutomationPoint(.37, .2f),
                new AutomationPoint(1.2, .9f),
            });
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeVolt(out _))
        using (var export = MakeVolt(out _))
        using (var freeze = MakeVolt(out int track))
        {
            live.Play();
            export.Play();
            float[] reference = Render(live, 32000, 509, offline: false);
            double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Volt Filter 1 Freq automation matches export ({error:E2})");
            bool froze = new TrackFreezer().Freeze(freeze.RawEngine, track, 4, restoreLoop: false, restoreMetronome: false);
            freeze.Play();
            double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
            yield return (froze && frozen < 2e-5, $"Volt Filter 1 Freq automation matches Freeze ({frozen:E2})");
        }

        var (auroraLive, auroraTrackLive) = MakeAurora(48000, new[] { new AutomationPoint(0, .5f), new AutomationPoint(1, 1f) });
        var (auroraExport, auroraTrackExport) = MakeAurora(48000, new[] { new AutomationPoint(0, .5f), new AutomationPoint(1, 1f) });
        using (auroraLive)
        using (auroraExport)
        {
            foreach (var (e, t) in new[] { (auroraLive, auroraTrackLive), (auroraExport, auroraTrackExport) })
            {
                int filLane = e.AddPluginAutomationLane(t, -1, "fil1freq");
                e.SetAutomationPoints(t, filLane, new[] { new AutomationPoint(0, .2f), new AutomationPoint(1, .9f) });
                e.Play();
            }
            double error = RelativeError(Render(auroraLive, 32000, 509, offline: false),
                Render(auroraExport, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"Aurora Filter alongside Pitch Bend matches export ({error:E2})");
        }

        static NotaEngine MakeRhythm()
        {
            var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddRhythmTrack();
            e.AddMidiClip(t, 0, 4);
            int bankSwitch = e.AddPluginAutomationLane(t, -1, "bank_switch");
            e.SetAutomationPoints(t, bankSwitch, new[] { new AutomationPoint(0, 0f), new AutomationPoint(.5, 1f) });
            int vol = e.AddPluginAutomationLane(t, -1, "volume");
            e.SetAutomationPoints(t, vol, new[]
            {
                new AutomationPoint(0, .3f),
                new AutomationPoint(.37, .9f),
                new AutomationPoint(.37, .4f),
                new AutomationPoint(1.2, 1f),
            });
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeRhythm())
        using (var export = MakeRhythm())
        {
            live.Play();
            export.Play();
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
            static NotaEngine MakeEffectRackMacro(string clip, out int srcTrack)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                srcTrack = e.AddAudioTrack();
                e.AddAudioClip(srcTrack, clip, 0);
                int rack = e.AddBuiltinDevice(srcTrack, 5);
                e.RackDevAddChainDevice(srcTrack, rack, 0, 4); // Utility
                e.RackDevAddMacroMapping(srcTrack, rack, 0, 0, 0, 0, -24f, 0f);
                int lane = e.AddPluginAutomationLane(srcTrack, rack, e.PluginParamId(srcTrack, rack, 0));
                e.SetAutomationPoints(srcTrack, lane, new[]
                {
                    new AutomationPoint(0, .2f, .4f),
                    new AutomationPoint(.37, .9f),
                    new AutomationPoint(.37, .3f),
                    new AutomationPoint(1.2, 1f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeEffectRackMacro(path, out _))
            using (var export = MakeEffectRackMacro(path, out _))
            using (var freeze = MakeEffectRackMacro(path, out int track))
            {
                live.Play();
                export.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Effect Rack macro automation matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze.RawEngine, track, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Play();
                double frozen = RelativeError(reference, Render(freeze, 32000, 251, offline: false));
                yield return (froze && frozen < 2e-5, $"Effect Rack macro automation matches Freeze ({frozen:E2})");
            }

            static NotaEngine MakeInstrumentRackMacro()
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int t = e.AddInstrumentRackTrack();
                e.RackAddChain(t, 6); // Volt
                int cutoff = Enumerable.Range(0, e.RackChainInstrumentParamCount(t, 0))
                    .First(i => e.RackChainInstrumentParamId(t, 0, i) == "fil1freq");
                e.RackAddMacroMapping(t, 0, 0, -1, cutoff, .1f, .95f);
                int clip = e.AddMidiClip(t, 0, 4);
                e.SetClipNotes(t, clip, new[] { new NotaNote(60, 0, 3.5, .8f) });
                int lane = e.AddPluginAutomationLane(t, -1, e.PluginParamId(t, -1, 0));
                e.SetAutomationPoints(t, lane, new[] { new AutomationPoint(0, .1f, .3f), new AutomationPoint(1.2, .9f) });
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeInstrumentRackMacro())
            using (var export = MakeInstrumentRackMacro())
            {
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Instrument Rack macro automation matches export ({error:E2})");
            }

            static NotaEngine MakeDrumRackMacro()
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int t = e.AddDrumRackTrack();
                int chain = e.RackAddChain(t, 5); // Aurora
                e.RackSetChainTriggerNote(t, chain, 60);
                e.RackAddMacroMapping(t, 0, chain, -2, 0, .2f, 1.4f); // kPadControls, PadVolume
                int clip = e.AddMidiClip(t, 0, 4);
                e.SetClipNotes(t, clip, new[] { new NotaNote(60, 0, 3.5, .8f) });
                int lane = e.AddPluginAutomationLane(t, -1, e.PluginParamId(t, -1, 0));
                e.SetAutomationPoints(t, lane, new[] { new AutomationPoint(0, .2f), new AutomationPoint(.37, .9f), new AutomationPoint(1.2, .4f) });
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeDrumRackMacro())
            using (var export = MakeDrumRackMacro())
            {
                live.Play();
                export.Play();
                double error = RelativeError(Render(live, 32000, 509, offline: false),
                    Render(export, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Drum Rack macro automation matches export ({error:E2})");
            }

            static NotaEngine MakeSidechainedEffectRack(string clip, bool keyActive)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                e.AddAudioClip(track, clip, 0);
                int keyTrack = e.AddAudioTrack();
                if (keyActive) e.AddAudioClip(keyTrack, clip, 0);
                int rack = e.AddBuiltinDevice(track, 5); // EffectRack
                int comp = e.RackDevAddChainDevice(track, rack, 0, 1); // Compressor
                e.RackDevChainDeviceParamSet(track, rack, 0, comp, 0, -42f); // Threshold
                e.RackDevChainDeviceParamSet(track, rack, 0, comp, 1, 10f);  // Ratio
                e.RackDevChainDeviceParamSet(track, rack, 0, comp, 2, 1f);   // Attack
                e.RackDevChainDeviceParamSet(track, rack, 0, comp, 19, 1f);  // External key
                e.RackChainSetSidechain(track, rack, 0, comp, new NestedSidechain(keyTrack, false, 12f, 1f));
                e.RackDevAddMacroMapping(track, rack, 0, 0, comp, 0, -10f, -45f);
                int lane = e.AddPluginAutomationLane(track, rack, e.PluginParamId(track, rack, 0));
                e.SetAutomationPoints(track, lane, new[]
                {
                    new AutomationPoint(0, .3f, .4f),
                    new AutomationPoint(.37, .95f),
                    new AutomationPoint(1.2, .6f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeSidechainedEffectRack(path, keyActive: true))
            using (var export = MakeSidechainedEffectRack(path, keyActive: true))
            using (var dry = MakeSidechainedEffectRack(path, keyActive: false))
            {
                live.Play();
                export.Play();
                dry.Play();
                float[] livePcm = Render(live, 32000, 509, offline: false);
                float[] exportPcm = Render(export, 32000, 8192, offline: true);
                float[] dryPcm = Render(dry, 32000, 509, offline: false);
                double error = RelativeError(livePcm, exportPcm);
                double keyDelta = RelativeError(livePcm, dryPcm);
                yield return (error < 2e-5 && keyDelta > 0.05,
                    $"Effect Rack macro with sidechained Compressor keeps key and matches export (err={error:E2}, keyDelta={keyDelta:E2})");
            }

            const double padStepBeat = 4709.0 / 24000.0;
            static NotaEngine MakeDrumTuneStep(bool stepUp)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int t = e.AddDrumRackTrack();
                int chain = e.RackAddChain(t, 5); // Aurora
                e.RackSetChainTriggerNote(t, chain, 60);
                e.RackAddMacroMapping(t, 0, chain, -2, 2, 0f, 12f); // kPadControls, PadTune
                int clip = e.AddMidiClip(t, 0, 4);
                e.SetClipNotes(t, clip, new[]
                {
                    new NotaNote(60, 0, .1, .8f),
                    new NotaNote(60, padStepBeat, .8, .8f),
                });
                int lane = e.AddPluginAutomationLane(t, -1, e.PluginParamId(t, -1, 0));
                e.SetAutomationPoints(t, lane, stepUp
                    ? new[] { new AutomationPoint(0, 0f), new AutomationPoint(padStepBeat, 0f), new AutomationPoint(padStepBeat, 1f) }
                    : new[] { new AutomationPoint(0, 0f) });
                e.RenderOffline(new float[128], 64, 48000);
                return e;
            }
            using (var live = MakeDrumTuneStep(stepUp: true))
            using (var export = MakeDrumTuneStep(stepUp: true))
            using (var flat = MakeDrumTuneStep(stepUp: false))
            {
                live.Play();
                export.Play();
                flat.Play();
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
        static NotaEngine MakeVelocityTrack(bool nestedRack, bool midiRackMacro)
        {
            var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddVoltSynthTrack();
            int clip = e.AddMidiClip(t, 0, 4);
            e.SetClipNotes(t, clip, new[]
            {
                new NotaNote(60, 0, .15, .9f),
                new NotaNote(64, stepBeat, .4, .9f),
                new NotaNote(67, .6, .4, .9f),
            });
            int lane;
            if (nestedRack)
            {
                int rack = e.AddMidiEffect(t, 6); // MidiRack
                int vel = e.MidiRackChainDeviceAdd(t, rack, 0, 4); // MidiVelocity
                if (midiRackMacro)
                {
                    e.MidiRackAddMacroMapping(t, rack, 0, 0, -1000 - vel, 5, .2f, 1f);
                    lane = e.AddAutomationLane(t, AutomationTarget.MidiDeviceParam, rack, 0);
                }
                else
                {
                    lane = e.AddNestedAutomationLane(t, AutomationTarget.MidiDeviceParam, -1000 - rack, 0, -1000 - vel, 5, null);
                }
            }
            else
            {
                int vel = e.AddMidiEffect(t, 4); // MidiVelocity
                lane = e.AddAutomationLane(t, AutomationTarget.MidiDeviceParam, vel, 5); // Out High
            }
            e.SetAutomationPoints(t, lane, new[]
            {
                new AutomationPoint(0, .2f),
                new AutomationPoint(stepBeat, .2f),
                new AutomationPoint(stepBeat, 1f),
            });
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
            live.Play();
            export.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"{label} automation matches export ({error:E2})");
        }

        static NotaEngine MakeInstrumentRackMidiFx()
        {
            var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddInstrumentRackTrack();
            e.RackAddChain(t, 6); // Volt
            int vel = e.RackChainMidiAdd(t, 0, 4); // MidiVelocity
            int clip = e.AddMidiClip(t, 0, 4);
            e.SetClipNotes(t, clip, new[] { new NotaNote(60, 0, .15, .9f), new NotaNote(64, stepBeat, .4, .9f) });
            int lane = e.AddNestedAutomationLane(t, AutomationTarget.MidiDeviceParam, -1, 0, -1000 - vel, 5, null);
            e.SetAutomationPoints(t, lane, new[]
            {
                new AutomationPoint(0, .2f),
                new AutomationPoint(stepBeat, .2f),
                new AutomationPoint(stepBeat, 1f),
            });
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeInstrumentRackMidiFx())
        using (var export = MakeInstrumentRackMidiFx())
        {
            live.Play();
            export.Play();
            double error = RelativeError(Render(live, 32000, 509, offline: false),
                Render(export, 32000, 8192, offline: true));
            yield return (error < 2e-5, $"MidiVelocity in InstrumentRack chain matches export ({error:E2})");
        }

        static NotaEngine MakeArp()
        {
            var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddVoltSynthTrack();
            int arp = e.AddMidiEffect(t, 0); // Arpeggiator
            int clip = e.AddMidiClip(t, 0, 4);
            e.SetClipNotes(t, clip, new[] { new NotaNote(60, 0, 3.5, .8f), new NotaNote(64, 0, 3.5, .8f) });
            int gateLane = e.AddAutomationLane(t, AutomationTarget.MidiDeviceParam, arp, 3); // Gate
            e.SetAutomationPoints(t, gateLane, new[] { new AutomationPoint(0, .2f, .3f), new AutomationPoint(1.2, 1.5f) });
            e.RenderOffline(new float[128], 64, 48000);
            return e;
        }
        using (var live = MakeArp())
        using (var export = MakeArp())
        {
            live.Play();
            export.Play();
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
                live.Play();
                offline.Play();
                float[] reference = Render(live, 32000, 509, offline: false);
                double error = RelativeError(reference, Render(offline, 32000, 8192, offline: true));
                yield return (error < 2e-5, $"Aurora Pitch Bend in {target} matches export ({error:E2})");
                bool froze = new TrackFreezer().Freeze(freeze.RawEngine, track, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Play();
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
                live.Play();
                export.Play();
                float[] reference = Render(live, frames, 512, offline: false);
                double exported = RelativeError(reference, Render(export, frames, 8192, offline: true));
                bool froze = new TrackFreezer().Freeze(freeze.RawEngine, track, 4, restoreLoop: false, restoreMetronome: false);
                freeze.Play();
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
            small.RenderThreads = 0;
            large.RenderThreads = 2;
            foreach (var e in new[] { small, large })
            {
                e.SetLoop(true, .25, 1.25);
                e.Seek(.33);
                e.Play();
            }
            int seam = (int)Math.Round((small.BeatToSeconds(1.25) - small.BeatToSeconds(.33)) * 48000);
            double error = RelativeError(Render(small, 30000, 509, offline: false),
                Render(large, 30000, 8192, offline: true), seam);
            yield return (error < 2e-5, $"Aurora curved bend and step agree across tempo, seek and loop ({error:E2})");
        }

        var (splitLive, _) = MakeAurora(48000, curved, lateNote: true);
        var (splitExport, _) = MakeAurora(48000, curved, lateNote: true);
        using (splitLive)
        using (splitExport)
        {
            splitLive.Play();
            splitExport.Play();
            double error = RelativeError(Render(splitLive, 30000, 509, offline: false),
                Render(splitExport, 30000, 8192, offline: true));
            yield return (error < 2e-5, $"Aurora bend stays on the song clock when MIDI splits a render ({error:E2})");
        }

        const int stepFrame = 4709;
        const double stepBeat = stepFrame / 24000.0;
        var (flat, _) = MakeAurora(48000, new[] { new AutomationPoint(0, .5f) });
        var (stepped, _) = MakeAurora(48000, new[]
        {
            new AutomationPoint(0, .5f),
            new AutomationPoint(stepBeat, .5f),
            new AutomationPoint(stepBeat, 1f),
        });
        using (flat)
        using (stepped)
        {
            flat.Play();
            stepped.Play();
            float[] baseline = Render(flat, 8192, 8192, offline: true);
            float[] changed = Render(stepped, 8192, 8192, offline: true);
            int firstChanged = -1;
            for (int i = 0; i < changed.Length && firstChanged < 0; i++)
                if (Math.Abs(baseline[i] - changed[i]) > 1e-7f) firstChanged = i / 2;
            // The oscillator reads its current phase before advancing it with the new bend.
            yield return (firstChanged == stepFrame + 1,
                $"Aurora bend step advances oscillator phase at frame {stepFrame} (audio changes at {firstChanged})");
        }

        var (overridden, trackId) = MakeAurora(48000, curved);
        var (neutral, _) = MakeAurora(48000, new[] { new AutomationPoint(0, .5f) });
        using (overridden)
        using (neutral)
        {
            int bend = overridden.AutomationLaneInfo(trackId, 0).ParamIndex;
            overridden.BeginAutomationWrite(trackId, AutomationTarget.PluginParam, -1, bend, "bend");
            overridden.PluginParamSet(trackId, -1, bend, .5f);
            overridden.EndAutomationWrite(trackId, AutomationTarget.PluginParam, -1, bend, "bend");
            overridden.Play();
            neutral.Play();
            double error = RelativeError(Render(neutral, 8192, 8192, offline: true),
                Render(overridden, 8192, 8192, offline: true));
            yield return (overridden.AutomationOverridden && error < 2e-5,
                $"Aurora render respects an overridden bend lane ({error:E2})");
        }

        var (maximum, _) = MakeAurora(48000, new[] { new AutomationPoint(0, 1f) });
        var (outOfRange, _) = MakeAurora(48000, new[] { new AutomationPoint(0, 1.7f) });
        using (maximum)
        using (outOfRange)
        {
            maximum.Play();
            outOfRange.Play();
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

            NotaEngine MakeMidiKeyedRack(int deviceKind, bool keyActive)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                e.AddAudioClip(track, rackKeyPath, 0);
                int keyTrack = e.AddInstrumentTrack();
                e.SetTrackBuiltinInstrument(keyTrack, 0);
                e.SetTrackVolume(keyTrack, 0f);
                if (keyActive)
                {
                    int keyClip = e.AddMidiClip(keyTrack, 0, 4);
                    e.SetClipNotes(keyTrack, keyClip, new[]
                    {
                        new NotaNote(67, 0.05, 0.4, 0.9f),
                        new NotaNote(74, 0.37, 0.4, 0.9f),
                        new NotaNote(62, 0.89, 0.6, 0.9f),
                    });
                }
                int rack = e.AddBuiltinDevice(track, 5); // EffectRack
                int dev = e.RackDevAddChainDevice(track, rack, 0, deviceKind);
                int macroTargetDev = dev;
                int macroParam = 18;
                float macroMin = 0.2f;
                float macroMax = 1f;
                if (deviceKind == 10)
                {
                    // AutoShift in MIDI key mode (KeySource=1, Amount=1, Speed=0.95, Mix=1).
                    // Map Macro 0 -> AutoShift Mix [1..1] so the Rack still splits every block into
                    // piecewise slices (exercising MIDI key rebinding) without varying Mix values.
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 8, 1f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 2, 1f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 3, 0.95f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 5, 1f);
                    macroTargetDev = dev;
                    macroParam = 5;
                    macroMin = 1f;
                    macroMax = 1f;
                }
                else
                {
                    // Shutter with MIDI-retriggered pattern gating (PatTarget=0.5 Volume, PatDepth=1, PatRetrig=1).
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 16, 0.5f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 18, 1f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 24, 1f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 28, 0f);
                    e.RackDevChainDeviceParamSet(track, rack, 0, dev, 29, 1f);
                }
                e.RackDevAddMacroMapping(track, rack, 0, 0, macroTargetDev, macroParam, macroMin, macroMax);
                e.SetRoutingSidechain(track, rack, 0, 1, dev, new RoutingSidechain(keyTrack, -1, false, 0, 1));
                int lane = e.AddPluginAutomationLane(track, rack, e.PluginParamId(track, rack, 0));
                e.SetAutomationPoints(track, lane, new[]
                {
                    new AutomationPoint(0, 0.15f, 0.4f),
                    new AutomationPoint(0.31, 0.92f),
                    new AutomationPoint(1.1, 0.4f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeMidiKeyedRack(10, keyActive: true))
            using (var export = MakeMidiKeyedRack(10, keyActive: true))
            using (var noKey = MakeMidiKeyedRack(10, keyActive: false))
            {
                live.Play();
                export.Play();
                noKey.Play();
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
                live.Play();
                export.Play();
                noKey.Play();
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

            static NotaEngine MakeUnautomatedFluxRack(string clipPath, bool keyActive)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int keyTrack = e.AddAudioTrack();
                if (keyActive) e.AddAudioClip(keyTrack, clipPath, 0);
                int track = e.AddInstrumentRackTrack();
                int chain = e.RackAddChain(track, 11); // FluxSynth
                e.RackChainInstrumentParamSet(track, chain, 2, 1f);    // Listen (React)
                e.RackChainInstrumentParamSet(track, chain, 3, 0f);    // Target: Filter
                e.RackChainInstrumentParamSet(track, chain, 7, 0.15f); // Filter base
                e.SetRoutingSidechain(track, -1, chain, 0, -1, new RoutingSidechain(keyTrack, -1, false, 0, 1));
                int clip = e.AddMidiClip(track, 0, 4);
                var notes = new List<NotaNote>();
                for (int b = 0; b < 32; b++)
                    notes.Add(new NotaNote(48 + (b % 4) * 3, (b * 256.0) / 24000.0, 250.0 / 24000.0, 0.9f));
                e.SetClipNotes(track, clip, notes.ToArray());
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var live = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: true))
            using (var export = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: true))
            using (var silentKey = MakeUnautomatedFluxRack(fluxKeyPath, keyActive: false))
            {
                live.Play();
                export.Play();
                silentKey.Play();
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

            static NotaEngine MakeUtilityRack(string wavPath, bool withSidechainSibling)
            {
                var e = new NotaEngine();
                e.SetBpm(120);
                int track = e.AddAudioTrack();
                e.AddAudioClip(track, wavPath, 0);
                int rack = e.AddBuiltinDevice(track, 5); // EffectRack
                int util = e.RackDevAddChainDevice(track, rack, 0, 4); // Nota Utility
                if (withSidechainSibling)
                {
                    // Any sidechain-capable child in the Rack enables key-sliced child processing.
                    int comp = e.RackDevAddChainDevice(track, rack, 0, 1); // Nota Compressor
                    e.RackDevChainDeviceParamSet(track, rack, 0, comp, 6, 0f); // Mix 0 %
                }
                int lane = e.AddNestedAutomationLane(track, AutomationTarget.DeviceParam, rack, 0, util, 0, null);
                e.SetAutomationPoints(track, lane, new[]
                {
                    new AutomationPoint(0, -24f, 0.55f),
                    new AutomationPoint(0.25, 12f),
                    new AutomationPoint(1.0, -18f),
                });
                e.RenderOffline(new float[1024], 512, 48000);
                return e;
            }
            using (var withCompLive = MakeUtilityRack(utilRackWav, withSidechainSibling: true))
            using (var withCompExport = MakeUtilityRack(utilRackWav, withSidechainSibling: true))
            using (var utilOnly = MakeUtilityRack(utilRackWav, withSidechainSibling: false))
            {
                withCompLive.Play();
                withCompExport.Play();
                utilOnly.Play();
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
