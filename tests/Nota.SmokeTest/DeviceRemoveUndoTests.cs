// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Undo of a removed device (#109): undo puts the very device back where it was, with its
// parameter values and bypass, redo removes it again, and latency compensation follows both —
// a removed look-ahead device that comes back delays the other tracks again.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --device-undo`.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DeviceRemoveUndoTests
{
    private const int Eq8 = 0, Compressor = 1, Reverb = 2, Arp = 0;
    private const int Lookahead = 7;   // Compressor look-ahead, ms (reported as latency)

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Restore()) yield return r;
        foreach (var r in Latency()) yield return r;
        foreach (var r in BypassedLatency()) yield return r;
        foreach (var r in RackLatency()) yield return r;
        foreach (var r in EmptyInstrument()) yield return r;
    }

    private static string Chain(Nota.Engine.Engine e, int t)
    {
        var k = new int[e.Tracks.FindById(t)?.Devices.AudioEffectCount ?? 0];
        for (int i = 0; i < k.Length; i++) k[i] = e.Tracks.FindById(t)?.Devices.GetAudioEffectBuiltinKind(i) ?? -1;
        return string.Join(",", k);
    }

    private static IEnumerable<(bool, string)> Restore()
    {
        using var e = new Nota.Engine.Engine();
        int t = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(t)?.Devices.TrySetBuiltinInstrument(0);
        e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Eq8);
        int c = e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Compressor) ?? -1;
        e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(Reverb);
        e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(c, 0, -30f);   // threshold
        e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(c, 1, 8f);     // ratio
        e.Tracks.FindById(t)?.Devices.SetAudioEffectBypassed(c, true);
        int m = e.Tracks.FindById(t)?.Devices.AddMidiEffect(Arp) ?? -1;
        e.Tracks.FindById(t)?.Devices.SetMidiEffectParameter(m, 1, 3f);
        float arpParam = e.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 1) ?? 0;
        string before = Chain(e, t);

        e.Tracks.FindById(t)!.Devices.RemoveAudioEffectOrThrow(c);
        yield return (Chain(e, t) == "0,2", $"device undo: the Compressor is removed ({Chain(e, t)})");
        yield return (e.History.Undo() && Chain(e, t) == before, $"device undo: undo puts it back in place ({Chain(e, t)} vs {before})");
        yield return (Math.Abs((e.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(c, 0) ?? 0) + 30f) < 1e-3 && Math.Abs((e.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(c, 1) ?? 0) - 8f) < 1e-3 && (e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(c) ?? false),
            $"device undo: with its values and bypass (thr {e.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(c, 0) ?? 0:F1}, ratio {e.Tracks.FindById(t)?.Devices.GetAudioEffectParameter(c, 1) ?? 0:F1}, bypassed {e.Tracks.FindById(t)?.Devices.IsAudioEffectBypassed(c) ?? false})");
        yield return (e.History.Redo() && Chain(e, t) == "0,2", "device undo: redo removes it again");
        e.History.Undo();

        e.Tracks.FindById(t)?.Devices.RemoveMidiEffect(m);
        yield return ((e.Tracks.FindById(t)?.Devices.MidiEffectCount ?? 0) == 0 && e.History.Undo() && (e.Tracks.FindById(t)?.Devices.MidiEffectCount ?? 0) == 1
                      && Math.Abs((e.Tracks.FindById(t)?.Devices.GetMidiEffectParameter(m, 1) ?? 0) - arpParam) < 1e-3,
            "device undo: a removed MIDI effect comes back with its values");
    }

    // Latency compensation: track B is held back by track A's look-ahead. Removing the
    // Compressor drops that; undo (and redo) must recompute it, not keep the last value.
    private static IEnumerable<(bool, string)> Latency()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        int a = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(a)?.Devices.TrySetBuiltinInstrument(0);
        int c = e.Tracks.FindById(a)?.Devices.AddAudioEffectIndex(Compressor) ?? -1;
        e.Tracks.FindById(a)!.Devices.SetAudioEffectParameter(c, Lookahead, 10f);
        e.Tracks.FindById(a)?.SetMute(true);
        int b = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(b)?.Devices.TrySetBuiltinInstrument(0);
        int clip = e.Tracks.FindById(b)!.Clips.AddMidi(0.0, 4.0);
        e.Tracks.FindById(b)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(60, 0.0, 2.0, 1.0f) });
        int lat = e.Tracks.FindById(a)?.Devices.LatencySamples ?? 0;

        int Onset()
        {
            e.Transport.Stop();
            e.Transport.Seek(0.0);
            var buf = new float[256 * 2];
            e.RenderOffline(buf, 256, sampleRate: null);    // drain the stop / seek
            e.RenderOffline(buf, 256, sampleRate: null);
            e.Transport.Play();
            for (int done = 0; done < 48000; done += 256)
            {
                e.RenderOffline(buf, 256, sampleRate: null);
                for (int i = 0; i < 256; i++)
                    if (Math.Abs(buf[i * 2]) > 1e-4f) { e.Transport.Stop(); return done + i; }
            }
            e.Transport.Stop();
            return -1;
        }

        int with = Onset();
        var chain = e.Tracks.FindById(a)!.Devices;
        chain.SetAudioEffectBypassed(c, true);
        int bypassed = Onset();
        int bypassLatency = chain.LatencySamples;
        chain.SetAudioEffectBypassed(c, false);
        int enabled = Onset();
        yield return (bypassed >= 0 && bypassLatency == 0 && Math.Abs(with - bypassed - lat) <= 2 &&
                      chain.LatencySamples == lat && Math.Abs(enabled - with) <= 2,
            $"compressor bypass realigns the other track (onsets {with}, {bypassed}, {enabled}, bypass latency {bypassLatency})");
        e.Tracks.FindById(a)!.Devices.RemoveAudioEffectOrThrow(c);
        int without = Onset();
        e.History.Undo();
        int undone = Onset();
        e.History.Redo();
        int redone = Onset();
        yield return (lat > 0 && Math.Abs(with - without - lat) <= 2,
            $"device undo: the look-ahead delays the other track and removing it doesn't ({with} vs {without}, latency {lat})");
        yield return (Math.Abs(undone - with) <= 2, $"device undo: undo brings the compensation back ({undone} vs {with})");
        yield return (Math.Abs(redone - without) <= 2, $"device undo: redo drops it again ({redone} vs {without})");
    }

    private static IEnumerable<(bool, string)> BypassedLatency()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();
        int fx = track.Devices.AddAudioEffectIndex(Compressor);
        track.Devices.SetAudioEffectParameter(fx, Lookahead, 10f);
        int latency = track.Devices.LatencySamples;
        track.Devices.SetAudioEffectBypassed(fx, true);
        track.Devices.RemoveAudioEffectOrThrow(fx);
        yield return (latency > 0 && e.History.Undo() && track.Devices.IsAudioEffectBypassed(fx) &&
                      track.Devices.LatencySamples == 0, "undo restores a bypassed compressor without its delay");
        yield return (e.History.Redo() && track.Devices.AudioEffectCount == 0 && track.Devices.LatencySamples == 0,
            "redo removes the bypassed compressor without changing latency");
        if (!e.History.Undo()) { yield return (false, "restore compressor for copy"); yield break; }
        var copy = e.Tracks.Duplicate(track);
        yield return (copy != null && copy.Devices.IsAudioEffectBypassed(fx) && copy.Devices.LatencySamples == 0,
            "duplicating the track keeps its bypassed compressor out of compensation");

        string dir = Path.Combine(Path.GetTempPath(), $"nota-bypass-{Guid.NewGuid():N}.nota");
        try
        {
            var warnings = new List<string>();
            var doc = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), warnings);
            ProjectService.Save(doc, dir, e.Audio);
            using var reopened = new Nota.Engine.Engine();
            var loadWarnings = ProjectService.Apply(ProjectService.Load(dir), reopened.Project(), dir);
            var loaded = reopened.Tracks.At(0)!;
            yield return (warnings.Count == 0 && loadWarnings.Count == 0 && loaded.Devices.IsAudioEffectBypassed(fx) &&
                          loaded.Devices.LatencySamples == 0, "a reopened bypassed compressor adds no latency");
            loaded.Devices.SetAudioEffectBypassed(fx, false);
            yield return (loaded.Devices.LatencySamples == latency, "enabling the reopened compressor restores its delay");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static IEnumerable<(bool, string)> RackLatency()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack);
        var rack = track.Rack;
        int chain = rack.AddChain(0);
        int fx = rack.AddChainDevice(chain, Compressor);
        rack.SetChainDeviceParameter(chain, fx, Lookahead, 5f);
        int latency = track.Devices.LatencySamples;
        rack.SetChainDeviceBypassed(chain, fx, true);
        yield return (latency > 0 && track.Devices.LatencySamples == 0,
            "a bypassed chain effect adds no latency to its instrument rack");
        rack.SetChainDeviceBypassed(chain, fx, false);
        yield return (track.Devices.LatencySamples == latency, "enabling the chain effect restores its delay");
        track.Devices.SetAudioEffectBypassed(-1, true);
        yield return (track.Devices.LatencySamples == 0, "bypassing the whole instrument rack removes its delay");
        track.Devices.SetAudioEffectBypassed(-1, false);
        yield return (track.Devices.LatencySamples == latency, "enabling the instrument rack restores its delay");
    }

    // Empty instrument track (#451): add empty, load, clear, undo/redo, and save/load round-trip.
    private static IEnumerable<(bool, string)> EmptyInstrument()
    {
        using var e = new Nota.Engine.Engine();
        var tr = e.Tracks.AddEmptyInstrument();
        yield return (tr.TryGetSnapshot(out var snap) && snap.Kind == Nota.Engine.TrackKind.Instrument,
            "empty instrument: track is an instrument track");
        yield return (!tr.Devices.HasInstrument && tr.Devices.InstrumentKind == -2,
            $"empty instrument: starts with no instrument (kind {tr.Devices.InstrumentKind})");
        yield return (!tr.Devices.ClearInstrument(), "empty instrument: clearing an already empty slot returns false");

        tr.Devices.SetInstrument((int)Nota.Engine.InstrumentKind.VoltSynth);
        yield return (tr.Devices.HasInstrument && tr.Devices.InstrumentKind == (int)Nota.Engine.InstrumentKind.VoltSynth,
            "empty instrument: loading Volt works on an empty track");
        yield return (tr.Devices.ClearInstrument() && !tr.Devices.HasInstrument && tr.Devices.InstrumentKind == -2,
            "empty instrument: ClearInstrument leaves an empty instrument track");
        yield return (e.History.Undo() && tr.Devices.HasInstrument && tr.Devices.InstrumentKind == (int)Nota.Engine.InstrumentKind.VoltSynth,
            "empty instrument: undo restores the removed instrument");
        yield return (e.History.Redo() && !tr.Devices.HasInstrument && tr.Devices.InstrumentKind == -2,
            "empty instrument: redo clears it again");

        // Clearing drops the instrument's own lanes, keeping the track's and its effects' (#451 review).
        tr.Devices.SetInstrument((int)Nota.Engine.InstrumentKind.VoltSynth);
        tr.Devices.AddAudioEffectIndex(Eq8);
        int volLane = tr.Automation.Add(Nota.Engine.AutomationTarget.Volume);
        int fxLane = tr.Automation.Add(Nota.Engine.AutomationTarget.DeviceParameter, 0, 0);
        int instLane = tr.Automation.Add(Nota.Engine.AutomationTarget.PluginParameter, -1, 0);
        yield return (volLane == 0 && fxLane == 1 && instLane == 2 && tr.Automation.Count == 3,
            $"empty instrument: track, effect and instrument lanes exist (count {tr.Automation.Count})");
        yield return (tr.Devices.ClearInstrument() && tr.Automation.Count == 2
                      && tr.Automation.TryGetInfo(0, out var l0) && l0.Target == Nota.Engine.AutomationTarget.Volume
                      && tr.Automation.TryGetInfo(1, out var l1) && l1.Target == Nota.Engine.AutomationTarget.DeviceParameter && l1.DeviceIndex == 0,
            $"empty instrument: clearing drops the instrument's lane and keeps the track's and the effect's ({tr.Automation.Count})");
        yield return (e.History.Undo() && tr.Automation.Count == 3 && tr.Devices.HasInstrument,
            $"empty instrument: undo brings the instrument's lane back ({tr.Automation.Count})");
        yield return (e.History.Redo() && tr.Automation.Count == 2 && !tr.Devices.HasInstrument,
            $"empty instrument: redo drops it again ({tr.Automation.Count})");

        // MIDI effects group into a rack with no instrument loaded (#451 review).
        tr.Devices.AddMidiEffect(Arp);
        tr.Devices.AddMidiEffect(Arp);
        int rack = tr.Devices.GroupDevices(0, 2, false, -1, 0);
        yield return (rack == -1000 && tr.Devices.MidiEffectCount == 1 && !tr.Devices.HasInstrument,
            $"empty instrument: MIDI effects group into a rack on an empty track ({rack})");
        yield return (tr.Devices.UngroupRack(1, 0, out _) == 2 && tr.Devices.MidiEffectCount == 2,
            $"empty instrument: the MIDI rack ungroups back to its devices ({tr.Devices.MidiEffectCount})");

        // Save/load round-trip must preserve the empty instrument track with zero warnings.
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nota_empty_inst_" + Guid.NewGuid().ToString("N"));
        try
        {
            var saveWarn = new List<string>();
            var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), saveWarn);
            ProjectService.Save(doc, dir, e.Audio);
            yield return (saveWarn.Count == 0, $"empty instrument: save produces no warnings ({string.Join("; ", saveWarn)})");
            using var e2 = new Nota.Engine.Engine();
            var loadWarn = ProjectService.Apply(ProjectService.Load(dir), e2.Project(), dir);
            var loaded = e2.Tracks.At(0);
            yield return (loadWarn.Count == 0 && loaded is not null && loaded.TryGetSnapshot(out var s2)
                          && s2.Kind == Nota.Engine.TrackKind.Instrument && !loaded.Devices.HasInstrument && loaded.Devices.InstrumentKind == -2,
                $"empty instrument: load restores empty instrument track with no warnings ({string.Join("; ", loadWarn)})");
        }
        finally
        {
            try { if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true); } catch { }
        }
    }
}
