// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class ColorTests
{
    private const int Kind = 27, ParamCount = 32, LegacySoundParams = 24, RetiredMode = 24;
    private const int Mix = 7, Gate = 22, GateThreshold = 23, MuteLow = 25, MuteHigh = 26, View = 27, FftSize = 28;
    private const int Pre = 29, Post = 30, PreEnabled = 31;

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();
        int di = track.Devices.AddAudioEffectIndex(Kind);
        yield return (di >= 0 && track.Devices.GetAudioEffectName(di) == "Nota Color" && track.Devices.GetAudioEffectParameterCount(di) == ParamCount &&
            track.Devices.LatencySamples == 1024 && track.Devices.GetAudioEffectParameterDefault(di, FftSize) == .5f &&
            track.Devices.GetAudioEffectParameterName(di, FftSize) == "FFT size" &&
            track.Devices.GetAudioEffectParameter(di, Pre) == .5f && track.Devices.GetAudioEffectParameter(di, Post) == .5f &&
            track.Devices.GetAudioEffectParameter(di, PreEnabled) == 0,
            "Nota Color defaults to a 1024-sample FFT with neutral Pre and Post");
        yield return (track.Devices.GetAudioEffectParameter(di, 21) == 0 && track.Devices.GetAudioEffectParameter(di, 22) == 0 &&
            Math.Abs(track.Devices.GetAudioEffectParameter(di, 23) - .25f) < 1e-6, "Nota Color Morph and Gate default off with -60 dBFS threshold");
        yield return (DeviceView.IsSnapshotExcludedParam(track.Devices, di, View) &&
            DeviceView.IsSnapshotExcludedParam(track.Devices, di, FftSize) &&
            !DeviceView.IsSnapshotExcludedParam(track.Devices, di, Gate) &&
            !DeviceView.IsSnapshotExcludedParam(track.Devices, di, PreEnabled),
            "Nota Color A/B includes sound switches but keeps View and FFT size");
        foreach (int param in new[] { FftSize, Gate, PreEnabled })
        {
            float before = track.Devices.GetAudioEffectParameter(di, param);
            MixEdit.Step(e.Mixer, () => track.Devices.SetAudioEffectParameter(di, param, 1),
                MixGestureTarget.DeviceParameter(track.Id, di, param));
            bool changed = track.Devices.GetAudioEffectParameter(di, param) == 1;
            e.History.Undo();
            bool undone = track.Devices.GetAudioEffectParameter(di, param) == before;
            e.History.Redo();
            bool redone = track.Devices.GetAudioEffectParameter(di, param) == 1;
            e.History.Undo();
            yield return (changed && undone && redone, $"Nota Color {track.Devices.GetAudioEffectParameterName(di, param)} supports undo and redo");
        }
        yield return (track.Devices.GetAudioEffectParameterName(di, MuteLow) == "Mute low" && track.Devices.GetAudioEffectParameterName(di, MuteHigh) == "Mute high" &&
            track.Devices.GetAudioEffectParameter(di, MuteLow) == 0 && track.Devices.GetAudioEffectParameter(di, MuteHigh) == 0 &&
            DeviceView.Index(track.Devices, di) == View && DeviceView.Size(track.Devices, di) == CardSize.L,
            "Nota Color defaults to L with both sidebands audible");
        float[] expected = Enumerable.Range(0, ParamCount).Select(p => (float)((p * 7 % 19) / 18.0)).ToArray();
        expected[RetiredMode] = 0;
        expected[MuteLow] = expected[MuteHigh] = expected[View] = 1;
        expected[FftSize] = 1;
        expected[Gate] = 1;
        expected[PreEnabled] = 1;
        for (int p = 0; p < expected.Length; p++) track.Devices.SetAudioEffectParameter(di, p, expected[p]);
        var clone = e.Tracks.Duplicate(track)!;
        bool Same(Track t, int d, int count) =>
            Enumerable.Range(0, count).All(p => Math.Abs(t.Devices.GetAudioEffectParameter(d, p) - expected[p]) < 1e-6);

        yield return (Same(clone, di, ParamCount) && DeviceView.Size(clone.Devices, di) == CardSize.S, "Nota Color clone retains every active parameter");
        string dir = Path.Combine(Path.GetTempPath(), "nota-color-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), new List<string>()), dir, e.Audio);
            using var restored = new Nota.Engine.Engine();
            restored.Tracks.AddAudio();
            restored.Transport.Play();
            restored.RenderOffline(new float[512], 256, 48000);
            bool wasPlaying = restored.Transport.IsPlaying;
            var warnings = ProjectService.Apply(ProjectService.Load(dir), restored.Project(), dir);
            bool same = restored.Tracks.TryGetSnapshot(0, out var info) && restored.Tracks.FindById(info.Id) is { } rTrack &&
                rTrack.Devices.GetAudioEffectBuiltinKind(0) == Kind &&
                Same(rTrack, 0, ParamCount) && DeviceView.Size(rTrack.Devices, 0) == CardSize.S &&
                rTrack.Devices.LatencySamples > 4096;
            yield return (wasPlaying && warnings.Count == 0 && same,
                "Nota Color project round-trip restores FFT and Gate even when replacing a playing project");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        foreach (int count in new[] { 21, 24, 25, 28, 29 })
        {
            if (count == 25)
            {
                int lane = track.Automation.Add(AutomationTarget.DeviceParameter, di, RetiredMode);
                track.Automation.SetPoints(lane, [new AutomationPoint(0, 1f)]);
            }
            var legacy = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), new List<string>());
            foreach (var sourceTrack in legacy.Tracks)
                foreach (var dev in sourceTrack.Devices.Where(d => d.BuiltinKind == Kind))
                    dev.Params = count == 25 ? [.. dev.Params.Take(LegacySoundParams), 1f] : dev.Params.Take(count).ToArray();
            using var old = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(legacy, old.Project(), dir);
            Track? otr = old.Tracks.TryGetSnapshot(0, out var tr) ? old.Tracks.FindById(tr.Id) : null;
            bool ok = otr is not null && Same(otr, 0, Math.Min(count, LegacySoundParams)) &&
                string.IsNullOrEmpty(otr.Devices.GetAudioEffectParameterName(0, RetiredMode)) &&
                otr.Devices.LatencySamples == (count == 29 ? 4096 : count > Gate ? 2048 : 1024) &&
                otr.Devices.GetAudioEffectParameter(0, FftSize) == (count == 29 ? 1 : .5f) &&
                otr.Devices.GetAudioEffectParameter(0, Pre) == .5f && otr.Devices.GetAudioEffectParameter(0, Post) == .5f &&
                otr.Devices.GetAudioEffectParameter(0, PreEnabled) == 0;
            if (ok && otr is not null) ok = count >= 28 ? Same(otr, 0, count) :
                otr.Devices.GetAudioEffectParameter(0, MuteLow) == 0 && otr.Devices.GetAudioEffectParameter(0, MuteHigh) == 0 &&
                DeviceView.Size(otr.Devices, 0) == CardSize.L;
            if (count == 21 && ok && otr is not null)
                ok = otr.Devices.GetAudioEffectParameter(0, 21) == 0 && otr.Devices.GetAudioEffectParameter(0, 22) == 0 &&
                    Math.Abs(otr.Devices.GetAudioEffectParameter(0, 23) - .25f) < 1e-6;
            yield return (ok && warnings.Count == 0, $"Nota Color loads legacy {count}-parameter state in HQ");
            if (count == 25)
                yield return (ok && otr is not null && otr.Automation.Count == 1 &&
                    otr.Automation.TryGetInfo(0, out var laneInfo) && laneInfo is { ParameterIndex: RetiredMode, PointCount: 1 } &&
                    otr.Devices.GetAudioEffectParameter(0, RetiredMode) == 0,
                    "Nota Color preserves legacy Mode automation data at an inactive parameter index");
        }

        var saved = PresetService.Capture(track, e.Audio, new Nota.Application.Samples.SampleProvenance(e.Tracks), di, "Muted bands");
        yield return (saved?.NamedParams is { } captured && captured.GetValueOrDefault("Mute low") == 1 &&
            captured.GetValueOrDefault("Mute high") == 1 && !captured.ContainsKey("View") && !captured.ContainsKey("") &&
            captured.GetValueOrDefault("Gate") == 1 &&
            captured.GetValueOrDefault("Pre enabled") == 1 &&
            captured.GetValueOrDefault("Pre") == expected[Pre] && captured.GetValueOrDefault("Post") == expected[Post] &&
            captured.ContainsKey("Gate threshold") && !captured.ContainsKey("FFT size"),
            "Nota Color presets capture Gate, sidebands and Pre/Post settings");
        DeviceView.SetSize(track.Devices, di, CardSize.L);
        track.Devices.SetAudioEffectParameter(di, MuteLow, 0);
        track.Devices.SetAudioEffectParameter(di, MuteHigh, 0);
        track.Devices.SetAudioEffectParameter(di, FftSize, 0);
        track.Devices.SetAudioEffectParameter(di, Gate, 0);
        track.Devices.SetAudioEffectParameter(di, PreEnabled, 0);
        track.Devices.SetAudioEffectParameter(di, Pre, .5f);
        track.Devices.SetAudioEffectParameter(di, Post, .5f);
        e.Transport.Play();
        e.RenderOffline(new float[512], 256, 48000);
        bool presetWhilePlaying = saved is not null && PresetService.ApplyInPlace(saved, track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), di).Length == 0 &&
            e.Transport.IsPlaying && track.Devices.GetAudioEffectParameter(di, Gate) == 1 && track.Devices.GetAudioEffectParameter(di, PreEnabled) == 1 &&
            track.Devices.GetAudioEffectParameter(di, MuteLow) == 1 && track.Devices.GetAudioEffectParameter(di, Pre) == expected[Pre] &&
            track.Devices.GetAudioEffectParameter(di, Post) == expected[Post] && track.Devices.LatencySamples == 3072;
        yield return (presetWhilePlaying, "Nota Color loads preset switches and updates latency during playback");
        e.Transport.Stop();
        e.RenderOffline(new float[512], 256, 48000);
        yield return (saved is not null && PresetService.ApplyInPlace(saved, track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), di).Length == 0 &&
            track.Devices.GetAudioEffectParameter(di, MuteLow) == 1 && track.Devices.GetAudioEffectParameter(di, MuteHigh) == 1 &&
            track.Devices.GetAudioEffectParameter(di, Gate) == 1 && track.Devices.GetAudioEffectParameter(di, PreEnabled) == 1 &&
            track.Devices.LatencySamples > 1024 &&
            DeviceView.Size(track.Devices, di) == CardSize.L && track.Devices.GetAudioEffectParameter(di, FftSize) == 0,
            "Nota Color reapplies saved mutes and retains the current card and FFT sizes");
        DeviceView.SetSize(track.Devices, di, CardSize.S);
        var catalog = new FactoryPresetCatalog();
        var presets = catalog.All().Where(p => p.Id.StartsWith("color/", StringComparison.Ordinal)).ToArray();
        yield return (presets.Length == 6 && presets.All(p => catalog.ApplyInPlace(track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), p.Id, di).Length == 0) &&
            DeviceView.Size(track.Devices, di) == CardSize.S, "Nota Color applies all six factory presets in S");
        foreach (int count in new[] { 21, 24, 25 })
        {
            track.Devices.SetAudioEffectParameter(di, MuteLow, 1);
            track.Devices.SetAudioEffectParameter(di, MuteHigh, 1);
            track.Devices.SetAudioEffectParameter(di, Pre, 1);
            track.Devices.SetAudioEffectParameter(di, Post, 1);
            track.Devices.SetAudioEffectParameter(di, PreEnabled, 1);
            float[] values = count == 25 ? [.. expected.Take(LegacySoundParams), 1f] : expected.Take(count).ToArray();
            var positional = new PresetDocument { Type = "builtin-effect", BuiltinKind = Kind, Params = values };
            yield return (PresetService.ApplyInPlace(positional, track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), di).Length == 0 &&
                Same(track, di, Math.Min(count, LegacySoundParams)) &&
                track.Devices.GetAudioEffectParameter(di, MuteLow) == 0 && track.Devices.GetAudioEffectParameter(di, MuteHigh) == 0 &&
                track.Devices.GetAudioEffectParameter(di, Pre) == .5f && track.Devices.GetAudioEffectParameter(di, Post) == .5f &&
                track.Devices.GetAudioEffectParameter(di, PreEnabled) == 0 &&
                DeviceView.Size(track.Devices, di) == CardSize.S,
                $"Nota Color applies a legacy {count}-slot preset and restores both sidebands");
        }
        var named = new PresetDocument { Type = "builtin-effect", BuiltinKind = Kind,
            NamedParams = new() { ["Mode"] = 1f, ["Morph"] = .4f, ["FFT size"] = 1f } };
        yield return (PresetService.ApplyInPlace(named, track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), di).Length == 0 &&
            Math.Abs(track.Devices.GetAudioEffectParameter(di, 21) - .4f) < 1e-6 && track.Devices.GetAudioEffectParameter(di, RetiredMode) == 0 &&
            track.Devices.GetAudioEffectParameter(di, FftSize) == 0, "Nota Color applies only sound parameters from a preset");

        foreach (var result in RenderHq()) yield return result;
        yield return RenderBassSpectrum();
        foreach (var result in RenderFftConfigurations()) yield return result;
        foreach (var result in RenderLiveLatencyChanges()) yield return result;
        foreach (var result in RenderSpectralGate()) yield return result;
        foreach (var result in RenderFineTuning()) yield return result;
        yield return RenderNeutralPreSpectrum();
        foreach (var result in RenderMasterAfterSilence()) yield return result;
        foreach (var result in RenderMidiSource()) yield return result;
    }

    private static IEnumerable<(bool, string)> RenderMidiSource()
    {
        const int rate = 48000, frames = 256;
        const double hz = 277.1826309768721;
        string wav = Path.Combine(Path.GetTempPath(), "nota-color-midi-" + Guid.NewGuid().ToString("N") + ".wav");
        string bundle = Path.ChangeExtension(wav, ".nota");
        try
        {
            WavWriter.WriteStereo(wav, 2, rate, i =>
            {
                double sample = .12 * Math.Sin(Math.Tau * hz * i / rate);
                return (sample, sample);
            });
            (Track Track, int Device, int Child, Track Source) Setup(Nota.Engine.Engine engine, bool rack)
            {
                var track = engine.Tracks.AddAudio(); var source = engine.Tracks.AddInstrument();
                source.Devices.SetInstrument(0);
                source.SetMute(true);
                track.Clips.AddAudio(wav, 0);
                int clip = source.Clips.AddMidi(0, 2);
                source.Clips.SetNotes(clip,
                    [new MidiNote(60, 0, .25, .8f), new MidiNote(72, 0, .125, .8f),
                        new MidiNote(62, .25, .25, .8f), new MidiNote(74, .25, .25, .8f)]);
                int device = track.Devices.AddAudioEffectIndex(rack ? 5 : Kind);
                int child = rack ? track.Devices.EffectRackAt(device).AddAudioEffect(0, Kind) : -1;
                if (rack) track.Devices.EffectRackAt(device).SetChainDeviceParameter(0, child, 3, 0);
                else track.Devices.SetAudioEffectParameter(device, 3, 0);
                return (track, device, child, source);
            }

            foreach (bool rack in new[] { false, true })
            {
                using var engine = new Nota.Engine.Engine();
                var (track, device, child, source) = Setup(engine, rack);
                string host = rack ? "inside an Audio Effect Rack" : "on a track";
                var block = new float[frames * 2];
                var scope = new float[1027];
                int Mask() => (rack
                    ? track.Devices.EffectRackAt(device).ReadChainDeviceScope(0, child, scope, scope.Length)
                    : track.Devices.ReadAudioEffectScope(device, scope, scope.Length)) == scope.Length ? (int)scope[^1] : -1;
                int Route(int from) => rack
                    ? track.Devices.SetRackChainSidechainKey(device, 0, child, new NestedSidechainInfo(from, false, 0f, 1f), SidechainKey.WholeTrack)
                    : track.Devices.SetAudioEffectSidechainKey(device, from, SidechainKey.WholeTrack);
                void Render() => engine.RenderOffline(block, frames, rate);
                void Advance(double beat)
                {
                    for (int i = 0; i < 256 && engine.Transport.PositionBeats < beat; i++) Render();
                }

                bool routed = Route(source.Id) == 0;
                var doc = ProjectService.Capture(engine.Project(), new TransportState(120, 1, false, false), []);
                ProjectService.Save(doc, bundle, engine.Audio);
                using var loaded = new Nota.Engine.Engine();
                var warnings = ProjectService.Apply(ProjectService.Load(bundle), loaded.Project(), bundle);
                bool routeRestored = loaded.Tracks.TryGetSnapshot(0, out var targetInfo) &&
                    loaded.Tracks.TryGetSnapshot(1, out var sourceInfo) &&
                    loaded.Tracks.FindById(targetInfo.Id) is { } lt &&
                    (rack ? lt.Devices.GetRackChainSidechain(device, 0, child)?.SourceTrack
                        : lt.Devices.GetAudioEffectSidechainSource(device)) == sourceInfo.Id;
                yield return (routed && routeRestored && warnings.Count == 0,
                    $"Nota Color saves and restores its MIDI key {host} (route {routeRestored}, warnings {warnings.Count})");

                engine.Midi.NoteOn(source, 67, .8f);
                Render();
                bool idleKey = !engine.Transport.IsPlaying && Mask() == 1 << 7;
                engine.Midi.NoteOff(source, 67);
                Render();
                yield return (idleKey && Mask() == 0, $"Nota Color displays live notes with the transport stopped {host}");

                engine.Transport.Play();
                Advance(.18);
                bool overlap = Mask() == 1;
                Advance(.32);
                bool next = Mask() == 4;
                Advance(.57);
                yield return (overlap && next && Mask() == 0, $"Nota Color follows two Arrangement chords and releases their overlapping octaves {host}");

                engine.Transport.Seek(.31);
                Render();
                bool chased = Mask() == 4;
                engine.Transport.Stop();
                Render();
                bool stopped = Mask() == 0;
                engine.Transport.SetLoop(true, 0, .5);
                engine.Transport.Seek(.4);
                engine.Transport.Play();
                for (int i = 0; i < 13; i++) Render();
                yield return (chased && stopped && engine.Transport.PositionBeats < .15 && Mask() == 1,
                    $"Nota Color clears MIDI on Stop and chases at a seek and loop wrap {host}");

                engine.Transport.SetLoop(false, 0, 1);
                engine.Transport.Seek(.7);
                source.SetArmed(true);
                engine.Midi.NoteOn(65, .8f);
                Render();
                bool live = Mask() == 1 << 5;
                engine.Midi.NoteOff(65);
                Render();
                yield return (live && Mask() == 0, $"Nota Color responds to live Note On and Note Off {host}");

                var other = engine.Tracks.AddInstrument();
                other.Devices.SetInstrument(0);
                other.SetMute(true);
                other.Devices.AddMidiEffect(0); // Nota Arp
                engine.Midi.NoteOn(other, 60, .8f);
                engine.Midi.NoteOn(other, 64, .8f);
                Render();
                bool changed = Route(other.Id) == 0;
                bool arpeggiated = false;
                for (int i = 0; i < 20; i++)
                {
                    Render();
                    arpeggiated |= Mask() is 1 or 16;
                }
                bool removed = engine.Tracks.Remove(other);
                Render();
                yield return (changed && arpeggiated && removed && Mask() == 0,
                    $"Nota Color reads the post-Arp stream and clears a removed MIDI source {host}");
            }

            float[] Capture(bool callback, bool midi, bool gate, bool pre)
            {
                using var engine = new Nota.Engine.Engine();
                var (track, device, _, source) = Setup(engine, false);
                track.Devices.SetAudioEffectParameter(device, Gate, gate ? 1 : 0);
                track.Devices.SetAudioEffectParameter(device, PreEnabled, pre ? 1 : 0);
                if (pre) track.Devices.SetAudioEffectParameter(device, Pre, .75f);
                if (gate) track.Devices.SetAudioEffectParameter(device, GateThreshold, 1);
                if (midi) track.Devices.SetAudioEffectSidechainKey(device, source.Id, SidechainKey.WholeTrack);
                else
                {
                    track.Devices.SetAudioEffectParameter(device, 1, 1);
                    for (int p = 9; p < 21; p++) track.Devices.SetAudioEffectParameter(device, p, 0);
                }
                var block = new float[2 * frames];
                var audio = new float[100 * block.Length];
                engine.RenderOffline(block, frames, rate);
                engine.Transport.Play();
                for (int i = 0; i < 100; i++)
                {
                    if (callback) engine.Diagnostics.RenderDeviceBlock(block, frames);
                    else engine.RenderOffline(block, frames, rate);
                    block.CopyTo(audio, i * block.Length);
                }
                return audio;
            }
            foreach (bool gate in new[] { false, true })
            foreach (bool pre in new[] { false, true })
            {
                var offline = Capture(false, true, gate, pre);
                var dry = Capture(false, false, gate, pre);
                int released = pre ? 19000 : 15000;
                yield return (offline.All(float.IsFinite) && offline.SequenceEqual(Capture(true, true, gate, pre)) &&
                    !offline.AsSpan(2 * 3000, 2 * 7000).SequenceEqual(dry.AsSpan(2 * 3000, 2 * 7000)) &&
                    offline.AsSpan(2 * released, 2 * 3000).SequenceEqual(dry.AsSpan(2 * released, 2 * 3000)),
                    $"Nota Color MIDI matches realtime and offline output and releases correction (Gate {gate}, Pre {pre})");
            }
        }
        finally
        {
            File.Delete(wav);
            if (Directory.Exists(bundle)) Directory.Delete(bundle, true);
        }
    }

    private static IEnumerable<(bool, string)> RenderMasterAfterSilence()
    {
        const int rate = 48000, frames = 256, window = 2048, blocks = rate / frames;
        string wav = Path.Combine(Path.GetTempPath(), "nota-color-idle-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            WavWriter.WriteStereo(wav, 1, rate, i =>
                i is >= 875 and < 3875 or >= 35219 and < 40319 ? (0, .12 * Math.Sin(Math.Tau * 440 * i / rate)) : (0, 0));
            float[] Render(bool withColor, bool gate = false)
            {
                using var engine = new Nota.Engine.Engine();
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                if (withColor)
                {
                    var master = engine.MasterTrack;
                    int device = master.Devices.AddAudioEffectIndex(Kind);
                    master.Devices.SetAudioEffectParameter(device, FftSize, 1);
                    master.Devices.SetAudioEffectParameter(device, Gate, gate ? 1 : 0);
                    master.Devices.SetAudioEffectParameter(device, Mix, 0);
                }
                var block = new float[2 * frames];
                var audio = new float[2 * frames * blocks];
                engine.RenderOffline(block, frames, rate);
                engine.Transport.Play();
                for (int i = 0; i < blocks; i++)
                {
                    engine.Diagnostics.RenderDeviceBlock(block, frames);
                    block.CopyTo(audio, i * block.Length);
                }
                return audio;
            }

            var dry = Render(false);
            foreach (bool gate in new[] { false, true })
            {
                int latency = gate ? 2 * window : window;
                var master = Render(true, gate);
                bool woke = master.AsSpan(2 * (35219 + latency), 2 * 4000).ToArray().Any(v => Math.Abs(v) > .03f);
                yield return (woke && master.Take(2 * latency).All(v => v == 0) &&
                    master.AsSpan(2 * latency).SequenceEqual(dry.AsSpan(0, dry.Length - 2 * latency)),
                    $"Nota Color on the master wakes after silence with exact delay (Gate {gate})");
            }
        }
        finally { File.Delete(wav); }
    }

    private static IEnumerable<(bool, string)> RenderFftConfigurations()
    {
        const int rate = 48000, frames = 256;
        string stem = Path.Combine(Path.GetTempPath(), "nota-color-fft-" + Guid.NewGuid().ToString("N"));
        string left = stem + ".wav", right = stem + "-inverted.wav";
        try
        {
            WavWriter.WriteStereo(left, 4, rate, i => i % 4093 == 900 ? (.35, .35) : (0, 0));
            WavWriter.WriteStereo(right, 4, rate, i => i % 4093 == 900 ? (-.35, -.35) : (0, 0));
            foreach (bool inRack in new[] { false, true })
            {
                using var engine = new Nota.Engine.Engine();
                var track = engine.Tracks.AddAudio(); var reference = engine.Tracks.AddAudio();
                track.Clips.AddAudio(left, 0);
                reference.Clips.AddAudio(right, 0);
                int device = track.Devices.AddAudioEffectIndex(inRack ? 5 : Kind);
                int child = inRack ? track.Devices.EffectRackAt(device).AddAudioEffect(0, Kind) : -1;
                if (inRack) track.Devices.EffectRackAt(device).PdcEnabled = true;
                string host = inRack ? "inside the effect rack" : "on the track";
                var block = new float[2 * frames];
                var scope = new float[1026];
                void Set(int p, float value)
                {
                    if (inRack) track.Devices.EffectRackAt(device).SetChainDeviceParameter(0, child, p, value);
                    else track.Devices.SetAudioEffectParameter(device, p, value);
                }
                float Get(int p) => inRack
                    ? track.Devices.EffectRackAt(device).GetChainDeviceParameter(0, child, p)
                    : track.Devices.GetAudioEffectParameter(device, p);
                void Configure(float fft, float gate, float pre)
                {
                    Set(FftSize, fft);
                    Set(Gate, gate);
                    Set(PreEnabled, pre);
                }
                bool Matches(float fft, float gate, float pre, int latency)
                {
                    int count = inRack ? track.Devices.EffectRackAt(device).ReadChainDeviceScope(0, child, scope, scope.Length)
                        : track.Devices.ReadAudioEffectScope(device, scope, scope.Length);
                    return Get(FftSize) == fft && Get(Gate) == gate && Get(PreEnabled) == pre &&
                        track.Devices.LatencySamples == latency && count == scope.Length && scope[1] == latency;
                }
                void Render() => engine.RenderOffline(block, frames, rate);
                void Stop() { engine.Transport.Stop(); Render(); }

                Set(Mix, 0);
                engine.Transport.Play();
                Configure(1, 1, 1);
                Render();
                yield return (engine.Transport.IsPlaying && Matches(1, 1, 1, 6144),
                    $"Nota Color accepts FFT, Gate and Pre enable after queued Play {host}");
                Stop();
                engine.Transport.SetCountIn(1);
                engine.Transport.Seek(0);
                engine.Transport.PlayWithCountIn();
                Render();
                Configure(0, 0, 0);
                Render();
                yield return (engine.Transport.CountInBeats > 0 && Matches(0, 0, 0, 512),
                    $"Nota Color changes FFT, Gate and Pre enable during count-in {host}");
                Stop();

                var instrument = engine.Tracks.AddInstrument();
                instrument.SetArmed(true);
                engine.Transport.SetCountIn(0);
                eStart:
                engine.Recorder.Start();
                Render();
                Configure(1, 1, 1);
                Render();
                yield return (engine.Recorder.IsRecording && Matches(1, 1, 1, 6144),
                    $"Nota Color changes FFT, Gate and Pre enable while recording {host}");
                engine.Recorder.Stop();
                Stop();
                if (false) goto eStart;

                if (!inRack)
                {
                    int lfo = track.Modulation.AddId(ModulatorKind.Lfo);
                    yield return (lfo >= 0 && track.Modulation.AddCvLink(lfo, device, FftSize) < 0 &&
                        track.Modulation.AddCvLink(lfo, device, Gate) < 0 &&
                        track.Modulation.AddCvLink(lfo, device, PreEnabled) < 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, FftSize) < 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, Gate) < 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, PreEnabled) < 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, GateThreshold) >= 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, Pre) >= 0 &&
                        track.Automation.Add(AutomationTarget.DeviceParameter, device, Post) >= 0,
                        "Nota Color FFT, Gate and Pre enable stay outside automation while threshold, Pre and Post support it");
                }
                else yield return (track.Devices.EffectRackAt(device).AddMacroMapping(0, 0, child, FftSize, 0, 1) < 0 &&
                    track.Devices.EffectRackAt(device).AddMacroMapping(0, 0, child, Gate, 0, 1) < 0 &&
                    track.Devices.EffectRackAt(device).AddMacroMapping(0, 0, child, PreEnabled, 0, 1) < 0,
                    "Nota Color FFT, Gate and Pre enable stay outside rack macro mappings");
                Set(Pre, .75f);
                engine.Transport.Seek(0);
                engine.Transport.Play();
                Render();
                foreach (var (choice, window) in new[] { (0f, 512), (1f, 2048), (.5f, 1024) })
                foreach (float gate in new[] { 0f, 1f })
                foreach (float pre in new[] { 0f, 1f })
                {
                    Configure(choice, gate, pre);
                    int expected = window * (gate == 1 ? 2 : 1) + (pre == 1 ? 2048 : 0);
                    for (int i = 0; i < 26; i++) Render(); // Fill the longest configuration (6144 samples).
                    float peak = 0;
                    double before = engine.Transport.PositionBeats;
                    for (int i = 0; i < 17; i++)
                    {
                        Render();
                        peak = Math.Max(peak, block.Max(x => Math.Abs(x)));
                    }
                    yield return (engine.Transport.IsPlaying && engine.Transport.PositionBeats > before &&
                        Matches(choice, gate, pre, expected) && peak < 1e-5f,
                        $"Nota Color FFT {window}, Gate {gate}, Pre {pre} reports {expected} samples and realigns dry while playing {host} (residual {peak:G3})");
                }
                reference.SetMute(true);
                float signal = 0;
                for (int i = 0; i < 20; i++)
                {
                    Render();
                    signal = Math.Max(signal, block.Max(v => Math.Abs(v)));
                }
                yield return (signal > .1f, $"Nota Color still passes the source after the live changes {host}");
            }
        }
        finally { File.Delete(left); File.Delete(right); }
    }

    private static IEnumerable<(bool, string)> RenderLiveLatencyChanges()
    {
        const int rate = 48000, frames = 256;
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddInstrument(); int color = track.Devices.AddAudioEffectIndex(Kind);
        var block = new float[2 * frames];
        track.Devices.SetAudioEffectParameter(color, Mix, 0);
        engine.Midi.NoteOn(track, 60, .8f);
        float Level()
        {
            float peak = 0;
            for (int i = 0; i < 28; i++)
            {
                engine.RenderOffline(block, frames, rate);
                if (i >= 24) peak = Math.Max(peak, block.Max(v => Math.Abs(v)));
            }
            return peak;
        }
        float before = Level();
        track.Devices.SetAudioEffectParameter(color, FftSize, 1);
        track.Devices.SetAudioEffectParameter(color, Gate, 1);
        track.Devices.SetAudioEffectParameter(color, PreEnabled, 1);
        float after = Level();
        yield return (!engine.Transport.IsPlaying && before > .01f && after > .01f && track.Devices.LatencySamples == 6144,
            $"Nota Color returns to a held note after reconfiguring with transport stopped ({before:G3}, {after:G3})");

        var rhythm = engine.Tracks.AddInstrument();
        rhythm.Devices.SetInstrument(12);
        int voiceColor = rhythm.Rhythm.AddVoiceDevice(0, Kind);
        engine.Transport.Play();
        engine.RenderOffline(block, frames, rate);
        rhythm.Rhythm.SetVoiceDeviceParameter(0, voiceColor, FftSize, 1);
        rhythm.Rhythm.SetVoiceDeviceParameter(0, voiceColor, Gate, 1);
        rhythm.Rhythm.SetVoiceDeviceParameter(0, voiceColor, PreEnabled, 1);
        var scope = new float[2];
        yield return (engine.Transport.IsPlaying && rhythm.Rhythm.ReadVoiceDeviceScope(0, voiceColor, scope, scope.Length) == 2 &&
            scope[1] == 6144, "Nota Color updates latency in a Rhythm voice during playback");
    }

    private static IEnumerable<(bool, string)> RenderSpectralGate()
    {
        const int rate = 48000, frames = 256;
        const double loud = 1875, quiet = 2812.5, sub = 46.875;
        const double inKey = 261.625565;
        string wav = Path.Combine(Path.GetTempPath(), "nota-color-gate-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            void Render(Nota.Engine.Engine engine, float[] samples)
            {
                var block = new float[frames * 2];
                for (int i = 0; i < samples.Length; i += frames)
                {
                    engine.RenderOffline(block, frames, rate);
                    for (int j = 0; j < frames; j++) samples[i + j] = block[2 * j];
                }
            }

            static double Level(float[] signal, double hz)
            {
                var sum = System.Numerics.Complex.Zero;
                const int start = frames * 64, end = frames * 96;
                for (int i = start; i < end; i++)
                    sum += signal[i] * System.Numerics.Complex.FromPolarCoordinates(1, Math.Tau * hz * i / rate);
                return 2 * sum.Magnitude / (end - start);
            }

            WavWriter.WriteStereo(wav, 1.5, rate, i =>
            {
                double phase = Math.Tau * i / rate;
                double sample = .25 * Math.Sin(loud * phase) + .012 * Math.Sin(quiet * phase) + .15 * Math.Sin(sub * phase);
                return (sample, -sample);
            });
            using (var engine = new Nota.Engine.Engine())
            {
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, 3, 0);
                track.Devices.SetAudioEffectParameter(device, Gate, 1);
                track.Devices.SetAudioEffectParameter(device, GateThreshold, 0);
                var before = new float[frames * 96];
                var after = new float[before.Length];
                engine.Transport.Play();
                Render(engine, before);
                track.Devices.SetAudioEffectParameter(device, GateThreshold, .625f); // −30 dBFS
                Render(engine, after);
                double loudRatio = Level(after, loud) / Level(before, loud);
                double quietRatio = Level(after, quiet) / Level(before, quiet);
                double subRatio = Level(after, sub) / Level(before, sub);
                yield return (engine.Transport.IsPlaying && loudRatio is > .8 and < 1.2 && quietRatio < .15 &&
                    subRatio is > .95 and < 1.05,
                    $"Nota Color Gate threshold works live by frequency and preserves the sideband ({loudRatio:F3}, {quietRatio:F3}, {subRatio:F3})");
            }

            WavWriter.WriteStereo(wav, 1.5, rate, i =>
            {
                double sample = i < rate / 2 ? .15 * Math.Sin(Math.Tau * inKey * i / rate) : 0;
                return (sample, sample);
            });
            double TailRms(bool gated)
            {
                using var engine = new Nota.Engine.Engine();
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, 3, .8f);
                track.Devices.SetAudioEffectParameter(device, 4, .9f);
                track.Devices.SetAudioEffectParameter(device, Gate, gated ? 1 : 0);
                track.Devices.SetAudioEffectParameter(device, GateThreshold, .5625f); // −35 dBFS
                int start = track.Devices.LatencySamples + 36_000;
                var samples = new float[frames * 248];
                engine.Transport.Play();
                Render(engine, samples);
                return Math.Sqrt(samples.AsSpan(start, 4800).ToArray().Average(v => (double)v * v));
            }
            double ungatedTail = TailRms(gated: false), gatedTail = TailRms(gated: true);
            yield return (ungatedTail > 1e-3 && gatedTail < .1 * ungatedTail,
                $"Nota Color Gate shortens the resonant tail of an in-key tone ({ungatedTail:G3} to {gatedTail:G3})");
        }
        finally { File.Delete(wav); }
    }

    private static IEnumerable<(bool, string)> RenderFineTuning()
    {
        const int rate = 48000, frames = 127;
        const double tone = 440, sub = 55, c5 = 523.2511306011972;
        double Ratio(double cents) => Math.Pow(2, cents / 1200);
        string wav = Path.Combine(Path.GetTempPath(), $"nota-color-fine-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(wav, 4, rate, i =>
            {
                double t = Math.Tau * i / rate;
                double value = .12 * Math.Sin(t * tone) + .04 * Math.Sin(t * sub);
                return (value, -value);
            });

            double Level(float[] audio, double frequency)
            {
                double real = 0, imaginary = 0;
                for (int i = 0; i < audio.Length / 2; i++)
                {
                    real += audio[2 * i] * Math.Cos(Math.Tau * frequency * i / rate);
                    imaginary += audio[2 * i] * Math.Sin(Math.Tau * frequency * i / rate);
                }
                return 4 * Math.Sqrt(real * real + imaginary * imaginary) / audio.Length;
            }

            float[] Read(Nota.Engine.Engine engine, int blocks)
            {
                var audio = new float[2 * frames * blocks];
                var block = new float[2 * frames];
                for (int b = 0; b < blocks; b++)
                {
                    engine.RenderOffline(block, frames, rate);
                    block.CopyTo(audio, b * block.Length);
                }
                return audio;
            }

            using (var engine = new Nota.Engine.Engine())
            {
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, 1, 1); // empty custom mask
                for (int p = 9; p < 21; p++) track.Devices.SetAudioEffectParameter(device, p, 0);
                track.Devices.SetAudioEffectParameter(device, 2, 0);
                track.Devices.SetAudioEffectParameter(device, PreEnabled, 1);
                track.Devices.SetAudioEffectParameter(device, Pre, .75f);
                int lane = track.Automation.Add(AutomationTarget.DeviceParameter, device, Pre);
                track.Automation.SetPoints(lane, [
                    new AutomationPoint(0, .75f), new AutomationPoint(1.1, .75f), new AutomationPoint(1.13, .5f),
                    new AutomationPoint(2.16, .5f), new AutomationPoint(2.2, .25f)]);
                engine.Transport.Play();
                Read(engine, 80);
                var up = Read(engine, 120);
                double raised = Level(up, tone * Ratio(50)), original = Level(up, tone);
                double low = Level(up, sub);
                double stereoError = Enumerable.Range(0, up.Length / 2).Max(i => Math.Abs(up[2 * i] + up[2 * i + 1]));
                int before = track.Devices.LatencySamples;
                var transition = Read(engine, 80);
                double jump = Enumerable.Range(1, transition.Length / 2 - 1)
                    .Max(i => Math.Abs(transition[2 * i] - transition[2 * (i - 1)]));
                var zero = Read(engine, 120);
                double neutral = Level(zero, tone), subRatio = low / Level(zero, sub);
                Read(engine, 80);
                double lowered = Level(Read(engine, 120), tone / Ratio(50));
                yield return (up.All(float.IsFinite) && raised > .8 * neutral && original < .1 * raised &&
                    subRatio is > .9 and < 1.1 && stereoError < 1e-5,
                    $"Nota Color Pre raises 440 Hz by 50 cents at zero Amount and preserves the stereo sub ({raised:G3}, original {original:G3}, sub ratio {subRatio:G3}, stereo {stereoError:G3})");
                yield return (lane >= 0 && before == track.Devices.LatencySamples && jump < .04 && neutral > .075 &&
                    lowered > .8 * neutral,
                    $"Nota Color automates Pre through zero at fixed latency (jump {jump:G3}, neutral {neutral:G3}, down {lowered:G3})");
            }

            double shiftedC = c5 * Ratio(25);
            double source = shiftedC * Ratio(100);
            WavWriter.WriteStereo(wav, 1.5, rate, i =>
            {
                double value = .12 * Math.Sin(Math.Tau * source * i / rate);
                return (value, value);
            });
            using (var engine = new Nota.Engine.Engine())
            {
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, Post, .625f);
                track.Devices.SetAudioEffectParameter(device, 3, 0);
                track.Devices.SetAudioEffectParameter(device, 1, 1);
                for (int p = 9; p < 21; p++) track.Devices.SetAudioEffectParameter(device, p, p == 9 ? 1 : 0);
                engine.Transport.Play();
                Read(engine, 160);
                var tuned = Read(engine, 230);
                double shifted = Level(tuned, source * 242 / 256), concert = Level(tuned, c5);
                yield return (shifted > .015 && concert < .2 * shifted && track.Devices.LatencySamples == 1024,
                    $"Nota Color Post corrects toward C plus 25 cents at its original latency ({shifted:G3}, concert {concert:G3})");
            }

            WavWriter.WriteStereo(wav, 1.5, rate, i =>
            {
                double t = Math.Tau * i / rate;
                double value = .03 * (Math.Sin(t * c5) + Math.Sin(t * shiftedC));
                return (value, value);
            });
            double ResonanceRatio(float post)
            {
                using var engine = new Nota.Engine.Engine();
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, Post, post);
                track.Devices.SetAudioEffectParameter(device, 3, 1);
                track.Devices.SetAudioEffectParameter(device, 4, .85f);
                track.Devices.SetAudioEffectParameter(device, 1, 1);
                for (int p = 9; p < 21; p++) track.Devices.SetAudioEffectParameter(device, p, p == 9 ? 1 : 0);
                engine.Transport.Play();
                Read(engine, 160);
                var resonated = Read(engine, 230);
                return Level(resonated, shiftedC) / Level(resonated, c5);
            }
            double atConcert = ResonanceRatio(.5f), atShifted = ResonanceRatio(.625f);
            yield return (atConcert < .8 && atShifted > 1.25,
                $"Nota Color Post moves the resonator from concert C to C plus 25 cents ({atConcert:F3} to {atShifted:F3})");
        }
        finally { File.Delete(wav); }
    }

    private static (bool, string) RenderNeutralPreSpectrum()
    {
        const int rate = 48000, frames = 256;
        string wav = Path.Combine(Path.GetTempPath(), $"nota-color-neutral-pre-{Guid.NewGuid():N}.wav");
        try
        {
            uint random = 1867;
            WavWriter.WriteStereo(wav, 1.5, rate, i =>
            {
                random = unchecked(random * 1664525 + 1013904223);
                double phase = Math.Tau * i / rate;
                double noise = (random / 4294967296.0 - .5) * .02;
                double sample = (.13 * Math.Sin(277.18 * phase) + .09 * Math.Sin(442.3 * phase) +
                    .23 * Math.Sin(58 * phase) + noise) * (.004 + .002 * Math.Sin(.2 * phase));
                return (sample, sample);
            });
            using var reference = new Nota.Engine.Engine();
            using var pre = new Nota.Engine.Engine();
            (Track Track, int Device) SetUp(Nota.Engine.Engine engine, bool enabled)
            {
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, 0);
                int device = track.Devices.AddAudioEffectIndex(Kind);
                track.Devices.SetAudioEffectParameter(device, PreEnabled, enabled ? 1 : 0);
                engine.Transport.Play();
                return (track, device);
            }

            var dry = SetUp(reference, false);
            var shifted = SetUp(pre, true);
            int delay = shifted.Track.Devices.LatencySamples - dry.Track.Devices.LatencySamples;
            float[] before = new float[2 * frames], after = new float[2 * frames];
            for (int i = 0; i < delay; i += frames) pre.RenderOffline(after, frames, rate);
            float[] beforeScope = new float[1026], afterScope = new float[1026];
            float audioError = 0, scopeError = 0, tunedPeak = 0;
            for (int i = 0; i < 225; i++)
            {
                reference.RenderOffline(before, frames, rate);
                pre.RenderOffline(after, frames, rate);
                if (i < 95) continue;
                dry.Track.Devices.ReadAudioEffectScope(dry.Device, beforeScope, beforeScope.Length);
                shifted.Track.Devices.ReadAudioEffectScope(shifted.Device, afterScope, afterScope.Length);
                for (int j = 0; j < before.Length; j++) audioError = Math.Max(audioError, Math.Abs(before[j] - after[j]));
                for (int j = 2; j < beforeScope.Length; j++) scopeError = Math.Max(scopeError, Math.Abs(beforeScope[j] - afterScope[j]));
                for (int j = 514; j < beforeScope.Length; j++) tunedPeak = Math.Max(tunedPeak, beforeScope[j]);
            }
            return (delay == 2048 && tunedPeak > .05f && audioError < 1e-6f && scopeError < 1e-4f,
                $"Nota Color neutral Pre preserves aligned audio and spectrum (audio {audioError:G3}, scope {scopeError:G3})");
        }
        finally { File.Delete(wav); }
    }

    private static IEnumerable<(bool, string)> RenderHq()
    {
        const int rate = 48000, blockSize = 512;
        const double source = 277.1826309768721, target = source * 242 / 256;
        string wav = Path.Combine(Path.GetTempPath(), "nota-color-hq-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            WavWriter.WriteStereo(wav, 1, rate, i =>
            {
                double sample = .1 * Math.Sin(Math.Tau * source * i / rate);
                return (sample, sample);
            });
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddAudio();
            track.Clips.AddAudio(wav, 0);
            int device = track.Devices.AddAudioEffectIndex(Kind);
            track.Devices.SetAudioEffectParameter(device, 3, 0);
            track.Devices.SetAudioEffectParameter(device, 1, 1);
            for (int p = 9; p < 21; p++) track.Devices.SetAudioEffectParameter(device, p, p == 9 ? 1 : 0);
            engine.Transport.Play();

            var block = new float[blockSize * 2];
            var targetSum = System.Numerics.Complex.Zero;
            var sourceSum = System.Numerics.Complex.Zero;
            bool finite = true;
            int count = 0;
            for (int b = 0; b < 90; b++)
            {
                engine.RenderOffline(block, blockSize, rate);
                finite &= block.All(float.IsFinite);
                if (b < 45) continue;
                for (int i = 0; i < blockSize; i++, count++)
                {
                    targetSum += block[2 * i] * System.Numerics.Complex.FromPolarCoordinates(1, Math.Tau * target * count / rate);
                    sourceSum += block[2 * i] * System.Numerics.Complex.FromPolarCoordinates(1, Math.Tau * source * count / rate);
                }
            }
            double tuned = 2 * targetSum.Magnitude / count, original = 2 * sourceSum.Magnitude / count;
            yield return (finite && tuned > .015 && original < .35 * tuned,
                $"Nota Color HQ shifts C sharp down through the C ABI (tuned {tuned:F4}, source {original:F4})");
            var spectrum = new float[1026];
            yield return (track.Devices.ReadAudioEffectScope(device, spectrum, spectrum.Length) == 1026 && spectrum[1] == 1024 &&
                spectrum.AsSpan(2, 512).ToArray().Any(v => v > .3f) && spectrum.AsSpan(514, 512).ToArray().Any(v => v > .3f),
                "Nota Color publishes live Dry and Tuned spectra through the C ABI");
        }
        finally { File.Delete(wav); }
    }

    private static (bool, string) RenderBassSpectrum()
    {
        const int rate = 48000, blockSize = 512, bins = 512;
        string wav = Path.Combine(Path.GetTempPath(), "nota-color-bass-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            WavWriter.WriteStereo(wav, 1, rate, i =>
            {
                double sample = .12 * (Math.Sin(Math.Tau * 55 * i / rate) + Math.Sin(Math.Tau * 82 * i / rate));
                return (sample, -sample);
            });
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddAudio();
            track.Clips.AddAudio(wav, 0);
            int device = track.Devices.AddAudioEffectIndex(Kind);
            engine.Transport.Play();
            var block = new float[2 * blockSize];
            for (int i = 0; i < 90; i++) engine.RenderOffline(block, blockSize, rate);

            var scope = new float[2 + 2 * bins];
            int count = track.Devices.ReadAudioEffectScope(device, scope, scope.Length);
            int Band(double hz) => (int)(bins * Math.Log(hz / 40) / Math.Log(500));
            float Peak(double low, double high) => Enumerable.Range(Band(low), Band(high) - Band(low) + 1)
                .Max(i => scope[2 + i]);
            return (count == scope.Length && scope[0] == rate && scope[1] == 1024 &&
                Math.Min(Peak(51, 59), Peak(78, 86)) > Peak(66, 70) + .15f,
                "Nota Color Dry telemetry resolves 55 Hz and 82 Hz with opposite stereo polarity");
        }
        finally { File.Delete(wav); }
    }
}
