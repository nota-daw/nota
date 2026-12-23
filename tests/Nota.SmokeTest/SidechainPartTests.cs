// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sidechain sub-sources (specs/050, #190): a Compressor on one track keys off a single Drum Rack
// pad (or Instrument Rack chain) on another, Pre or Post, and only that pad drives it. The key
// stays on its pad through edits, sleeps while the pad is deleted and wakes on undo, survives a
// save, and a muted "ghost" pad still drives it. Whole tracks and parts share a pool of 16 routes.
// The pads play generated sine bursts, so levels are deterministic. Also runnable alone:
// `--sidechain-parts`.

using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SidechainPartTests
{
    private const int CompKind = 1, Thresh = 0, Ratio = 1, Attack = 2, Release = 3;
    private static readonly int[] MidiOnlyKinds = [10, 27, 30]; // Auto Shift, Color, Shifter
    private const int KickNote = 36, HatNote = 42;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in KickPad()) yield return r;
        foreach (var r in StableKey()) yield return r;
        foreach (var r in InstrumentRackChain()) yield return r;
        foreach (var r in RhythmVoice()) yield return r;
        foreach (var r in RoutePool()) yield return r;
        foreach (var r in FluxReact()) yield return r;
        foreach (var r in EveryConsumer()) yield return r;
        foreach (var r in Mcp()) yield return r;
        foreach (var r in FrozenSource()) yield return r;
        foreach (var r in CopiesKeepTheKey()) yield return r;
        foreach (var r in SegmentedBlocks()) yield return r;
        foreach (var r in SessionClipKeys()) yield return r;
        foreach (var r in NoEviction()) yield return r;
        foreach (var r in FreshRhythm()) yield return r;
        foreach (var r in RhythmSampleEditKeepsKeys()) yield return r;
        foreach (var r in MissingPadIsSilent()) yield return r;
        foreach (var r in MidiWholeTrackOnly()) yield return r;
        foreach (var r in RackChildPart()) yield return r;
        foreach (var r in SaveReopen()) yield return r;
    }

    // A 0.25 s sine burst at half scale: a stand-in drum hit with a known level.
    private static string Wav(float hz)
    {
        const int rate = 44100;
        var path = Path.Combine(Path.GetTempPath(), $"nota-scpart-{Guid.NewGuid():N}.wav");
        var x = new float[rate / 4 * 2];
        for (int i = 0; i < x.Length / 2; i++) x[2 * i] = x[2 * i + 1] = 0.5f * (float)Math.Sin(2 * Math.PI * hz * i / rate);
        using (var w = new Nota.Infrastructure.WavWriter(path, rate, 2, WavBitDepth.Float32)) w.WriteFrames(x, x.Length / 2);
        return path;
    }

    // Drums: a Drum Rack with a hat pad (chain 0) and a kick pad (chain 1). Bass: an empty audio
    // track with a hard Compressor, so any reduction comes from the key alone.
    private sealed class Rig : IDisposable
    {
        public readonly Nota.Engine.Engine E = new();
        public readonly Track Drums, Bass;
        public readonly int Comp;
        public Rig()
        {
            E.Transport.SetBpm(120);
            Drums = E.Tracks.AddInstrument(InstrumentKind.DrumRack);
            Drums.Name = "Drums";
            int hat = Drums.Rack.AddSamplerChain(Wav(3000), HatNote, false);
            Drums.Rack.SetChainTriggerNote(hat, HatNote);
            Drums.Rack.SetChainName(hat, "Hat");
            int kick = Drums.Rack.AddSamplerChain(Wav(60), KickNote, false);
            Drums.Rack.SetChainTriggerNote(kick, KickNote);
            Drums.Rack.SetChainName(kick, "Kick");
            Drums.Clips.AddMidi(0.0, 4.0);
            Bass = E.Tracks.AddAudio();
            Comp = Bass.Devices.AddAudioEffectIndex(CompKind);
            Bass.Devices.SetAudioEffectParameter(Comp, Thresh, -40f);
            Bass.Devices.SetAudioEffectParameter(Comp, Ratio, 10f);
            Bass.Devices.SetAudioEffectParameter(Comp, Attack, 1f);
            Bass.Devices.SetAudioEffectParameter(Comp, Release, 50f);
        }
        public int Chain(string name)
        {
            for (int c = 0; c < Drums.Rack.ChainCount; c++)
                if (Drums.Rack.GetChainName(c) == name) return c;
            return -1;
        }
        // Only these pads play: four quarter-beat hits.
        public void Play(params int[] notes)
        {
            var ns = new List<MidiNote>();
            foreach (int n in notes)
                for (int b = 0; b < 4; b++) ns.Add(new MidiNote(n, b, 0.25, 1.0f));
            Drums.Clips.SetNotes(0, ns.ToArray());
        }
        // The deepest reduction over two seconds, read block by block, and the master's RMS.
        public (float gr, double rms) Run()
        {
            const int block = 512, blocks = 172;
            var buf = new float[block * 2];
            float gr = 0;
            double sum = 0;
            E.Transport.Seek(0);
            E.Transport.Play();
            for (int i = 0; i < blocks; i++)
            {
                E.RenderOffline(buf, block, sampleRate: null);
                gr = Math.Max(gr, Bass.Devices.GetAudioEffectGainReduction(Comp));
                foreach (var v in buf) sum += v * v;
            }
            E.Transport.Stop();
            return (gr, Math.Sqrt(sum / (blocks * block * 2)));
        }
        public void Dispose() => E.Dispose();
    }

    private static IEnumerable<(bool, string)> KickPad()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick"), hat = rig.Chain("Hat");
        yield return (rig.Bass.Devices.SidechainRouteCapacity == 16 && rig.Bass.Devices.SidechainRoutesFree == 16, "sc parts: a pool of 16 routes, all free");
        yield return (rig.Drums.Devices.PartCount == 2 && rig.Drums.Devices.GetPartName(kick) == "Kick" && rig.Drums.Devices.GetPartName(hat) == "Hat"
                      && rig.Bass.Devices.PartCount == 0, "sc parts: a Drum Rack lists its pads by name; an audio track has none");

        // Whole-track key, as before: the hat alone ducks the bass (and is loud enough to).
        rig.Bass.Devices.SetAudioEffectSidechainSource(rig.Comp, rig.Drums.Id);
        rig.Play(HatNote);
        var whole = rig.Run();
        yield return (whole.gr > 3 && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rig.Drums.Id, -1),
            $"sc parts: a whole-track key still ducks on the hat ({whole.gr:F1} dB)");

        // Key off the kick pad: the hat no longer ducks, the kick does — Post and Pre.
        foreach (bool pre in new[] { false, true })
        {
            string tap = pre ? "Pre" : "Post";
            rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, pre);
            yield return (rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick) == 0
                          && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rig.Drums.Id, kick),
                $"sc parts: key the Compressor off the kick pad ({tap})");
            rig.Play(HatNote);
            var h = rig.Run();
            rig.Play(KickNote);
            var k = rig.Run();
            yield return (h.gr < 0.1f && k.gr > 3, $"sc parts: {tap} — only the kick pad ducks (hat {h.gr:F2} dB, kick {k.gr:F1} dB)");
        }
        yield return (rig.Bass.Devices.IsSidechainRouteInUse(rig.Drums.Id, kick) && !rig.Bass.Devices.IsSidechainRouteInUse(rig.Drums.Id, -1) && rig.Bass.Devices.SidechainRoutesFree == 15,
            "sc parts: the kick pad holds one route, the whole track none");

        // Pre is before the pad's own level, Post after it.
        rig.Drums.Rack.SetChainGain(kick, 0f);
        rig.Play(KickNote);
        rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, true);
        var preSilent = rig.Run();
        rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, false);
        var postSilent = rig.Run();
        yield return (preSilent.gr > 3 && postSilent.gr < 0.1f,
            $"sc parts: a pad at zero gain still keys Pre ({preSilent.gr:F1} dB), not Post ({postSilent.gr:F2} dB)");
        rig.Drums.Rack.SetChainGain(kick, 1f);

        // Ghost kick: muted (or solo-gated) it leaves the mix but still drives the key.
        var loud = rig.Run();
        rig.Drums.Rack.SetChainMute(kick, true);
        var ghost = rig.Run();
        yield return (ghost.gr > 3 && ghost.rms < loud.rms * 0.05,
            $"sc parts: a muted kick pad keeps ducking ({ghost.gr:F1} dB) but is not heard (rms {ghost.rms:E1} vs {loud.rms:E1})");
        rig.Drums.Rack.SetChainMute(kick, false);
        rig.Drums.Rack.SetChainSolo(hat, true);
        var gated = rig.Run();
        yield return (gated.gr > 3 && gated.rms < loud.rms * 0.05, $"sc parts: a solo-gated kick pad keeps ducking ({gated.gr:F1} dB)");
        rig.Drums.Rack.SetChainSolo(hat, false);

        // The whole-track setter clears the part.
        rig.Bass.Devices.SetAudioEffectSidechainSource(rig.Comp, rig.Drums.Id);
        yield return (rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rig.Drums.Id, -1), "sc parts: a whole-track key clears the part");
        yield return (rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, 5) == -1 && rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, 9999, -1) == -1,
            "sc parts: no such part or track is refused");
    }

    private static IEnumerable<(bool, string)> StableKey()
    {
        using var rig = new Rig();
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, rig.Chain("Kick"));
        rig.Play(KickNote);

        // Other pads come and go: the key follows the kick.
        rig.Drums.Rack.RemoveChain(rig.Chain("Hat"));
        yield return (rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)?.Part == 0 && rig.Run().gr > 3,
            "sc parts: deleting the pad before it moves the key with the kick");
        int dup = rig.Drums.Rack.DuplicateChain(0);
        int added = rig.Drums.Rack.AddSamplerChain(Wav(500), 50, false);
        yield return (dup == 1 && added == 2 && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)?.Part == 0,
            "sc parts: a duplicated and an added pad leave the key on the original kick");
        rig.Drums.Rack.RemoveChain(2);
        rig.Drums.Rack.RemoveChain(1);
        rig.Drums.Rack.SetChainName(0, "Kick 909");
        yield return (rig.Drums.Devices.GetPartName(rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)!.Value.Part) == "Kick 909",
            "sc parts: a renamed pad keeps its key, under its new name");

        // The kick goes: the key sleeps (no reduction); undo brings both back.
        rig.Drums.Rack.RemoveChain(0);
        var gone = rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp);
        yield return (gone == new SidechainKey(rig.Drums.Id, SidechainKey.Missing) && rig.Bass.Devices.SidechainRoutesFree == 16,
            "sc parts: deleting the keyed pad leaves the key without a part or a route");
        yield return (rig.E.History.Undo() && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rig.Drums.Id, 0) && rig.Run().gr > 3,
            "sc parts: undo brings the pad back and its key ducks again");

        // The Drum Rack gives way to a synth: no pads, so the key sleeps the same way.
        yield return (rig.Drums.Devices.TrySetBuiltinInstrument(0) && rig.Drums.Devices.PartCount == 0
                      && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)?.Part == SidechainKey.Missing,
            "sc parts: replacing the Drum Rack leaves the key without a part");
    }

    private static IEnumerable<(bool, string)> InstrumentRackChain()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int lo = rack.Rack.AddSamplerChain(Wav(80), 48, false);
        int hi = rack.Rack.AddSamplerChain(Wav(2000), 72, false);
        rack.Rack.SetChainZone(lo, 0, 59, 0, 127);
        rack.Rack.SetChainZone(hi, 60, 127, 0, 127);
        rack.Rack.SetChainName(lo, "Sub");
        rack.Clips.AddMidi(0.0, 4.0);
        var bass = e.Tracks.AddAudio();
        int comp = bass.Devices.AddAudioEffectIndex(CompKind);
        bass.Devices.SetAudioEffectParameter(comp, Thresh, -40f);
        bass.Devices.SetAudioEffectParameter(comp, Ratio, 10f);
        bass.Devices.SetAudioEffectParameter(comp, Attack, 1f);
        float Gr(int note)
        {
            rack.Clips.SetNotes(0, [new MidiNote(note, 0, 0.5, 1f), new MidiNote(note, 2, 0.5, 1f)]);
            var buf = new float[512 * 2];
            float g = 0;
            e.Transport.Seek(0); e.Transport.Play();
            for (int i = 0; i < 172; i++) { e.RenderOffline(buf, 512, sampleRate: null); g = Math.Max(g, bass.Devices.GetAudioEffectGainReduction(comp)); }
            e.Transport.Stop();
            return g;
        }
        yield return (rack.Devices.PartCount == 2 && rack.Devices.GetPartName(lo) == "Sub",
            "sc parts: an Instrument Rack lists its chains (named, or by instrument)");
        yield return (bass.Devices.SetAudioEffectSidechainKey(comp, rack.Id, lo) == 0, "sc parts: key a Compressor off an Instrument Rack chain");
        float high = Gr(72), low = Gr(48);
        yield return (high < 0.1f && low > 3, $"sc parts: only the keyed chain ducks (other {high:F2} dB, keyed {low:F1} dB)");
        rack.Rack.SetChainMute(lo, true);
        yield return (Gr(48) > 3, "sc parts: a muted keyed chain still ducks");
    }

    // Nota Rhythm: voice 1 (Kick, note 36) and voice 5 (Closed Hat, note 42) from a clip, the
    // default pattern cleared. A Utility on the kick voice turned all the way down mutes Post only.
    private static IEnumerable<(bool, string)> RhythmVoice()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var rh = e.Tracks.AddInstrument(InstrumentKind.RhythmMachine);
        rh.SendInstrumentAction(4, 0, 0);   // A_ClearBank: no default pattern
        rh.Clips.AddMidi(0.0, 4.0);
        var bass = e.Tracks.AddAudio();
        int comp = bass.Devices.AddAudioEffectIndex(CompKind);
        bass.Devices.SetAudioEffectParameter(comp, Thresh, -40f);
        bass.Devices.SetAudioEffectParameter(comp, Ratio, 10f);
        bass.Devices.SetAudioEffectParameter(comp, Attack, 1f);
        float Gr(int note)
        {
            var ns = new List<MidiNote>();
            for (int b = 0; b < 4; b++) ns.Add(new MidiNote(note, b, 0.25, 1f));
            rh.Clips.SetNotes(0, ns.ToArray());
            var buf = new float[512 * 2];
            float g = 0;
            e.Transport.Seek(0); e.Transport.Play();
            for (int i = 0; i < 172; i++) { e.RenderOffline(buf, 512, sampleRate: null); g = Math.Max(g, bass.Devices.GetAudioEffectGainReduction(comp)); }
            e.Transport.Stop();
            return g;
        }
        yield return (rh.Devices.PartCount == 8 && rh.Devices.GetPartName(0) == "1 Kick" && rh.Devices.GetPartName(4) == "5 Closed Hat",
            "sc parts: Nota Rhythm lists its eight voices");
        yield return (bass.Devices.SetAudioEffectSidechainKey(comp, rh.Id, 0) == 0, "sc parts: key a Compressor off Rhythm's kick voice");
        float hat = Gr(HatNote), kick = Gr(KickNote);
        yield return (hat < 0.1f && kick > 3, $"sc parts: only the kick voice ducks (hat {hat:F2} dB, kick {kick:F1} dB)");

        int u = rh.Rhythm.AddVoiceDevice(0, 4);   // Utility on the kick voice
        int gain = -1;
        for (int p = 0; p < rh.Rhythm.GetVoiceDeviceParameterCount(0, u); p++)
            if (rh.Rhythm.GetVoiceDeviceParameterName(0, u, p) == "Gain") gain = p;
        if (gain >= 0) rh.Rhythm.SetVoiceDeviceParameter(0, u, gain, rh.Rhythm.GetVoiceDeviceParameterMin(0, u, gain));
        float post = Gr(KickNote);
        bass.Devices.SetAudioEffectSidechainTapPre(comp, true);
        float pre = Gr(KickNote);
        yield return (u >= 0 && gain >= 0 && post < pre - 10 && pre > 3,
            $"sc parts: a voice FX turned down weakens Post ({post:F1} dB), not Pre ({pre:F1} dB)");
    }

    // Nota Flux's React keyed off the kick pad: its envelope follower moves on kicks only.
    private static IEnumerable<(bool, string)> FluxReact()
    {
        using var rig = new Rig();
        var e = rig.E;
        var flux = e.Tracks.AddInstrument(InstrumentKind.FluxSynth);
        int kick = rig.Chain("Kick");
        yield return (flux.Devices.SetInstrumentSidechainKey(rig.Drums.Id, kick) == 0
                      && flux.Devices.GetInstrumentSidechainKey() == new SidechainKey(rig.Drums.Id, kick) && flux.Devices.GetInstrumentSidechainSource() == rig.Drums.Id,
            "sc parts: key Flux's React off the kick pad");
        float Env(int note)
        {
            rig.Play(note);
            var buf = new float[512 * 2];
            var sc = new float[9];
            float env = 0;
            e.Transport.Seek(0); e.Transport.Play();
            for (int i = 0; i < 172; i++)
            {
                e.RenderOffline(buf, 512, sampleRate: null);
                if (flux.ReadInstrumentScope(sc) >= 1) env = Math.Max(env, sc[0]);
            }
            e.Transport.Stop();
            return env;
        }
        float hat = Env(HatNote), kickEnv = Env(KickNote);
        yield return (hat < 1e-4f && kickEnv > 0.001f, $"sc parts: React follows only the kick pad (hat {hat:E1}, kick {kickEnv:F3})");
        flux.Devices.SetInstrumentSidechainSource(rig.Drums.Id);
        yield return (flux.Devices.GetInstrumentSidechainKey() == new SidechainKey(rig.Drums.Id, -1), "sc parts: a whole-track React source clears the part");
    }

    // Every built-in that takes an audio key can take a pad. MIDI keys are checked separately.
    private static IEnumerable<(bool, string)> EveryConsumer()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick");
        var kinds = new List<int>();
        var host = e.Tracks.AddAudio();
        for (int kind = 0; kind < 40; kind++)
        {
            int d = host.Devices.AddAudioEffectIndex(kind);
            if (d < 0) continue;
            if (!host.Devices.DoesAudioEffectAcceptSidechain(d) || MidiOnlyKinds.Contains(kind))
            {
                host.Devices.RemoveAudioEffect(d);
                continue;
            }
            if (host.Devices.SetAudioEffectSidechainKey(d, rig.Drums.Id, kick) == 0 && host.Devices.GetAudioEffectSidechainKey(d) == new SidechainKey(rig.Drums.Id, kick))
                kinds.Add(kind);
            else
                yield return (false, $"sc parts: built-in kind {kind} takes a pad key");
        }
        yield return (kinds.Count >= 7 && host.Devices.SidechainRoutesFree == 15,
            $"sc parts: every keyed built-in takes the kick pad, sharing one route (kinds {string.Join(", ", kinds)})");
    }

    // MCP: list the pads, key a device off one, read it back by name.
    private static IEnumerable<(bool, string)> Mcp()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick");
        var tools = new Nota.Mcp.Tools.DeviceTools(e.Tracks, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
        var list = tools.ListSidechainSources().Result;
        var drums = list.Sources.FirstOrDefault(x => x.TrackId == rig.Drums.Id);
        yield return (list.RouteCapacity == 16 && drums is { Parts.Length: 2 } && drums.Parts[kick].Name == "Kick",
            "sc parts: list_sidechain_sources lists the Drum Rack's pads");
        tools.SetDeviceSidechain(rig.Bass.Id, rig.Comp, rig.Drums.Id, tapPre: true, sourcePart: kick).Wait();
        var got = tools.GetDeviceSidechain(rig.Bass.Id, rig.Comp).Result;
        yield return (got.SourceTrackId == rig.Drums.Id && got.SourcePart == kick && got.SourceName == "Drums · Kick" && got.TapPre,
            $"sc parts: set_device_sidechain keys a pad; get_device_sidechain reads \"{got.SourceName}\"");
        bool threw = false;
        try { tools.SetDeviceSidechain(rig.Bass.Id, rig.Comp, rig.Drums.Id, sourcePart: 7).Wait(); }
        catch (Exception x) when (x is ArgumentException or AggregateException) { threw = true; }
        yield return (threw && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)?.Part == kick, "sc parts: a part that doesn't exist is an error and keeps the key");
        tools.SetDeviceSidechain(rig.Bass.Id, rig.Comp, rig.Drums.Id).Wait();
        yield return (rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rig.Drums.Id, -1), "sc parts: set_device_sidechain without a part keys the whole track");
    }

    // A frozen Drum Rack plays its freeze buffer, not its pads: a pad key goes quiet while the
    // whole-track key keeps working; unfreezing brings the pad key back.
    private static IEnumerable<(bool, string)> FrozenSource()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick");
        rig.Play(KickNote);
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick);
        float live = rig.Run().gr;
        e.Transport.SetMetronome(false);
        e.Transport.Stop();
        long total = rig.Drums.BeginFreeze(4.0);
        e.Transport.Seek(0); e.Transport.Play();
        var chunk = new float[4096 * 2];
        for (long rem = total; rem > 0;) { int m = (int)Math.Min(4096, rem); e.RenderOffline(chunk, m, sampleRate: null); rem -= m; }
        e.Transport.Stop();
        rig.Drums.EndFreeze();
        float frozenPart = rig.Run().gr;
        rig.Bass.Devices.SetAudioEffectSidechainSource(rig.Comp, rig.Drums.Id);
        float frozenWhole = rig.Run().gr;
        yield return (total > 0 && rig.Drums.IsFrozen && live > 3 && frozenPart < 0.1f && frozenWhole > 3,
            $"sc parts: a frozen track's pad key is silent ({frozenPart:F2} dB), its whole-track key still ducks ({frozenWhole:F1} dB)");
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick);
        rig.Drums.Unfreeze();
        float back = rig.Run().gr;
        yield return (!rig.Drums.IsFrozen && back > 3, $"sc parts: unfrozen, the pad key ducks again ({back:F1} dB)");
    }

    // A keyed device copied and pasted, or its whole track duplicated, keeps the pad key.
    private static IEnumerable<(bool, string)> CopiesKeepTheKey()
    {
        using var rig = new Rig();
        var e = rig.E;
        var key = new SidechainKey(rig.Drums.Id, rig.Chain("Kick"));
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, key.SourceTrackId, key.Part);
        bool copied = rig.Bass.Devices.CopyAudioEffect(rig.Comp);
        int pasted = rig.Bass.Devices.PasteAudioEffect(-1);
        yield return (copied && pasted > rig.Comp && rig.Bass.Devices.GetAudioEffectSidechainKey(pasted) == key,
            "sc parts: a copied and pasted Compressor keeps its pad key");
        var dup = e.Tracks.Duplicate(rig.Bass)!;
        yield return (dup.Devices.GetAudioEffectSidechainKey(rig.Comp) == key, "sc parts: a duplicated track's Compressor keeps its pad key");
        yield return (rig.Bass.Devices.IsSidechainRouteInUse(key.SourceTrackId, key.Part) && rig.Bass.Devices.SidechainRoutesFree == 15,
            "sc parts: all those keys share the pad's one route");
    }

    // Hits off the block grid split a block's render at each note: every piece must land at its
    // own place in the key. With one pad, no pad effects and unity levels, the pad's Post equals
    // the track's pre-FX tap, so Listen must print the same key either way.
    private static IEnumerable<(bool, string)> SegmentedBlocks()
    {
        using var rig = new Rig();
        var e = rig.E;
        const int ScListen = 15;
        int kick = rig.Chain("Kick");
        rig.Drums.Rack.Volume = 1f;
        rig.Drums.Clips.SetNotes(0, [new MidiNote(KickNote, 0.13, 0.25, 1f), new MidiNote(KickNote, 1.37, 0.25, 1f), new MidiNote(KickNote, 2.71, 0.25, 1f)]);
        rig.Bass.Devices.SetAudioEffectParameter(rig.Comp, ScListen, 1f);
        float[] Listen()
        {
            var all = new List<float>();
            var buf = new float[512 * 2];
            e.Transport.Seek(0); e.Transport.Play();
            for (int i = 0; i < 172; i++) { e.RenderOffline(buf, 512, sampleRate: null); all.AddRange(buf); }
            e.Transport.Stop();
            return all.ToArray();
        }
        rig.Bass.Devices.SetAudioEffectSidechainSource(rig.Comp, rig.Drums.Id);
        rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, true);
        var whole = Listen();
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick);
        rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, false);
        var pad = Listen();
        double diff = 0, energy = 0;
        for (int i = 0; i < whole.Length; i++) { diff = Math.Max(diff, Math.Abs(whole[i] - pad[i])); energy += whole[i] * whole[i]; }
        yield return (energy > 1 && diff < 1e-4, $"sc parts: a pad key split at off-grid hits matches the track's own key (max diff {diff:E1})");
    }

    // A Session clip plays the same pads: a pad key hears them. The keyed track plays an empty
    // clip in the same scene, so it runs in Session too.
    private static IEnumerable<(bool, string)> SessionClipKeys()
    {
        using var rig = new Rig();
        var e = rig.E;
        var bass = e.Tracks.AddInstrument();
        int comp = bass.Devices.AddAudioEffectIndex(CompKind);
        bass.Devices.SetAudioEffectParameter(comp, Thresh, -40f);
        bass.Devices.SetAudioEffectParameter(comp, Ratio, 10f);
        bass.Devices.SetAudioEffectParameter(comp, Attack, 1f);
        bass.Devices.SetAudioEffectSidechainKey(comp, rig.Drums.Id, rig.Chain("Kick"));
        e.Session.AddMidiClip(bass, 0, 4.0);
        e.Session.AddMidiClip(rig.Drums, 0, 4.0);
        var ns = new List<MidiNote>();
        for (int b = 0; b < 4; b++) ns.Add(new MidiNote(KickNote, b, 0.25, 1f));
        e.Session.SetNotes(rig.Drums, 0, ns.ToArray());
        e.Session.SetLaunchQuantization(0.0);
        e.Transport.Stop();
        e.Transport.Seek(0);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 64, sampleRate: null);
        e.Session.LaunchScene(0);
        e.Transport.Seek(0);
        float gr = 0;
        for (int i = 0; i < 172; i++) { e.RenderOffline(buf, 512, sampleRate: null); gr = Math.Max(gr, bass.Devices.GetAudioEffectGainReduction(comp)); }
        e.Session.StopSlot(rig.Drums);
        e.Session.StopSlot(bass);
        e.Transport.Stop();
        yield return (gr > 3, $"sc parts: a Session clip on the Drum Rack drives the pad key ({gr:F1} dB)");
    }

    // With the pool full, keying an earlier device to a new source must not push out a later
    // device's route; it is refused instead.
    private static IEnumerable<(bool, string)> NoEviction()
    {
        using var e = new Nota.Engine.Engine();
        var host = e.Tracks.AddAudio();
        int first = host.Devices.AddAudioEffectIndex(CompKind);   // earliest in the chain, no key yet
        var srcs = new List<Track>();
        bool filled = true;
        for (int i = 0; i < 16; i++)
        {
            int d = host.Devices.AddAudioEffectIndex(CompKind);
            var s = e.Tracks.AddAudio();
            srcs.Add(s);
            filled &= host.Devices.SetAudioEffectSidechainKey(d, s.Id, -1) == 0;
        }
        var extra = e.Tracks.AddAudio();
        int r = host.Devices.SetAudioEffectSidechainKey(first, extra.Id, -1);
        bool intact = srcs.TrueForAll(x => host.Devices.IsSidechainRouteInUse(x.Id, -1));
        yield return (filled && r == -2 && intact && host.Devices.GetAudioEffectSidechainKey(first)?.SourceTrackId is null or -1,
            "sc parts: a new key on an earlier device can't push out a later device's route");
        r = host.Devices.SetAudioEffectSidechainKey(first, srcs[0].Id, -1);
        yield return (r == 0 && srcs.TrueForAll(x => host.Devices.IsSidechainRouteInUse(x.Id, -1)), "sc parts: …and it can still share a route in use");
    }

    // A fresh Nota Rhythm in place of the keyed one is a different instrument: the key goes
    // missing instead of following the new voice 1.
    private static IEnumerable<(bool, string)> FreshRhythm()
    {
        using var rig = new Rig();
        var e = rig.E;
        var rh = e.Tracks.AddInstrument(InstrumentKind.RhythmMachine);
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rh.Id, 0);
        bool before = rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rh.Id, 0);
        bool swapped = rh.Devices.TrySetBuiltinInstrument(12);
        yield return (before && swapped && rh.Devices.PartCount == 8 && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp)?.Part == SidechainKey.Missing,
            "sc parts: a fresh Rhythm doesn't inherit the old voice key");
    }

    // Loading a sample into a Rhythm voice is an edit, not a new instrument: keys stay put.
    private static IEnumerable<(bool, string)> RhythmSampleEditKeepsKeys()
    {
        using var rig = new Rig();
        var e = rig.E;
        var rh = e.Tracks.AddInstrument(InstrumentKind.RhythmMachine);
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rh.Id, 0);
        bool loaded = rh.Rhythm.SetVoiceSample(1, Wav(200));
        yield return (loaded && rig.Bass.Devices.GetAudioEffectSidechainKey(rig.Comp) == new SidechainKey(rh.Id, 0) && rig.Bass.Devices.IsSidechainRouteInUse(rh.Id, 0),
            "sc parts: loading a sample into another Rhythm voice keeps the voice key");
    }

    // The keyed pad deleted: the compressor hears a silent key, not its own input.
    private static IEnumerable<(bool, string)> MissingPadIsSilent()
    {
        using var rig = new Rig();
        var e = rig.E;
        var synth = e.Tracks.AddInstrument();
        synth.Clips.AddMidi(0.0, 4.0);
        synth.Clips.SetNotes(0, [new MidiNote(48, 0.0, 4.0, 1f)]);
        int comp = synth.Devices.AddAudioEffectIndex(CompKind);
        synth.Devices.SetAudioEffectParameter(comp, Thresh, -40f);
        synth.Devices.SetAudioEffectParameter(comp, Ratio, 10f);
        // The deepest reduction after half a second — the release of the previous run is over.
        float Gr()
        {
            var buf = new float[512 * 2];
            float g = 0;
            e.Transport.Seek(0); e.Transport.Play();
            for (int i = 0; i < 172; i++) { e.RenderOffline(buf, 512, sampleRate: null); if (i >= 43) g = Math.Max(g, synth.Devices.GetAudioEffectGainReduction(comp)); }
            e.Transport.Stop();
            return g;
        }
        rig.Play(HatNote);   // the kick pad stays quiet throughout
        float own = Gr();
        synth.Devices.SetAudioEffectSidechainKey(comp, rig.Drums.Id, rig.Chain("Kick"));
        float keyed = Gr();
        rig.Drums.Rack.RemoveChain(rig.Chain("Kick"));
        float missing = Gr();
        yield return (own > 3 && keyed < 0.1f && missing < 0.1f,
            $"sc parts: with its pad deleted the key stays silent (own input {own:F1} dB, keyed {keyed:F2}, pad gone {missing:F2})");
    }

    // MIDI keys are whole-track note streams.
    private static IEnumerable<(bool, string)> MidiWholeTrackOnly()
    {
        using var rig = new Rig();
        foreach (int kind in MidiOnlyKinds)
        {
            int d = rig.Bass.Devices.AddAudioEffectIndex(kind);
            yield return (d >= 0 && rig.Bass.Devices.DoesAudioEffectAcceptSidechain(d) &&
                rig.Bass.Devices.SetAudioEffectSidechainKey(d, rig.Drums.Id, rig.Chain("Kick")) == -1 &&
                rig.Bass.Devices.SetAudioEffectSidechainKey(d, rig.Drums.Id, SidechainKey.WholeTrack) == 0,
                $"sc parts: {rig.Bass.Devices.GetAudioEffectName(d)} refuses a pad and takes the whole MIDI track");
        }
    }

    // A keyed Compressor grouped into a rack keeps its pad (the rack-child part calls), and so
    // does a reopened project.
    private static IEnumerable<(bool, string)> RackChildPart()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick"), hat = rig.Chain("Hat");
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick);
        rig.Bass.Devices.GroupDevices(0, 0, false, rig.Comp, 1);
        int rack = 0;
        yield return (rig.Bass.Devices.GetRackChainSidechainPart(rack, 0, 0, -1) == kick, "sc parts: a keyed device grouped into a rack keeps its pad");
        yield return (rig.Bass.Devices.SetRackChainSidechainPart(rack, 0, 0, hat) == 0 && rig.Bass.Devices.GetRackChainSidechainPart(rack, 0, 0, -1) == hat
                      && rig.Bass.Devices.SetRackChainSidechainPart(rack, 0, 0, 9) == -1,
            "sc parts: a rack child's pad can be set and read; no such pad is refused");
        // With the pool full, a rack child's new source is refused when its old route is still
        // needed (another device shares the hat), and pushes nobody out.
        var host = e.Tracks.AddAudio();
        int sharer = host.Devices.AddAudioEffectIndex(CompKind);
        host.Devices.SetAudioEffectSidechainKey(sharer, rig.Drums.Id, hat);
        var srcs = new List<Track>();
        for (int i = 0; i < 15; i++)
        {
            int d = host.Devices.AddAudioEffectIndex(CompKind);
            var s = e.Tracks.AddAudio();
            srcs.Add(s);
            host.Devices.SetAudioEffectSidechainKey(d, s.Id, -1);
        }
        var extra = e.Tracks.AddAudio();
        float gainBefore = rig.Bass.Devices.GetRackChainSidechain(rack, 0, 0)?.GainDb ?? float.NaN;
        int rc = rig.Bass.Devices.SetRackChainSidechain(rack, 0, 0, new NestedSidechainInfo(extra.Id, true, 12f, 0.5f));
        yield return (rig.Bass.Devices.SidechainRoutesFree == 0 && rc == -2 && rig.Bass.Devices.GetRackChainSidechainPart(rack, 0, 0, -1) == hat
                      && rig.Bass.Devices.IsSidechainRouteInUse(rig.Drums.Id, hat) && srcs.TrueForAll(x => rig.Bass.Devices.IsSidechainRouteInUse(x.Id, -1)),
            "sc parts: with the pool full a rack child's new source is refused and keeps its pad");
        yield return (rig.Bass.Devices.GetRackChainSidechain(rack, 0, 0) is { } kept && kept.GainDb == gainBefore && !kept.TapPre && kept.Mix == 1f,
            "sc parts: a refused rack-child edit leaves its tap, gain and mix alone");

        // Saved with the pool full: the rack child's pad shares a route already in use, so it
        // reopens (the loader asks for source and part together, not the whole track first).
        string full = Path.Combine(Path.GetTempPath(), "nota-scpart-full-" + Guid.NewGuid().ToString("N"));
        try
        {
            var warn = new List<string>();
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), warn), full, e.Audio);
            using var e3 = new Nota.Engine.Engine();
            var w3 = ProjectService.Apply(ProjectService.Load(full), e3.Project(), full);
            Track? bass3 = null;   // the track whose first device is the keyed rack
            for (int i = 0; i < e3.Tracks.Count && bass3 is null; i++)
                if (e3.Tracks.TryGetSnapshot(i, out var ti) && e3.Tracks.FindById(ti.Id) is { } tr && tr.Devices.GetRackChainSidechain(0, 0, 0) is { SourceTrack: >= 0 }) bass3 = tr;
            yield return (w3.Count == 0 && bass3 is not null && bass3.Devices.GetRackChainSidechainPart(0, 0, 0, -1) == hat && bass3.Devices.SidechainRoutesFree == 0,
                $"sc parts: with the pool full a rack child's saved pad still reopens ({string.Join("; ", w3)})");
        }
        finally
        {
            try { if (Directory.Exists(full)) Directory.Delete(full, recursive: true); } catch (IOException) { }
        }
        e.Tracks.Remove(host);
        string dir = Path.Combine(Path.GetTempPath(), "nota-scpart-rack-" + Guid.NewGuid().ToString("N"));
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), new List<string>()), dir, e.Audio);
            using var e2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), e2.Project(), dir);
            Track? drums = null, bass = null;
            for (int i = 0; i < e2.Tracks.Count; i++)
                if (e2.Tracks.TryGetSnapshot(i, out var ti) && e2.Tracks.FindById(ti.Id) is { } tr)
                {
                    if (tr.Devices.PartCount == 2) drums = tr;
                    else if (tr.Devices.AudioEffectCount == 1) bass = tr;
                }
            var sc = bass is not null ? bass.Devices.GetRackChainSidechain(0, 0, 0) : null;
            yield return (drums is not null && bass is not null && sc is { } k && k.SourceTrack == drums.Id && bass.Devices.GetRackChainSidechainPart(0, 0, 0, -1) == hat,
                "sc parts: a reopened rack child is keyed to the same pad");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static IEnumerable<(bool, string)> RoutePool()
    {
        using var e = new Nota.Engine.Engine();
        var host = e.Tracks.AddAudio();
        var comps = new List<int>();
        var srcs = new List<Track>();
        for (int i = 0; i < 17; i++)
        {
            comps.Add(host.Devices.AddAudioEffectIndex(CompKind));
            srcs.Add(e.Tracks.AddAudio());
        }
        bool first16 = true;
        for (int i = 0; i < 16; i++) first16 &= host.Devices.SetAudioEffectSidechainKey(comps[i], srcs[i].Id, -1) == 0;
        yield return (first16 && host.Devices.SidechainRoutesFree == 0, "sc parts: 16 distinct sources fill the pool");
        yield return (host.Devices.SetAudioEffectSidechainKey(comps[16], srcs[16].Id, -1) == -2 && (host.Devices.GetAudioEffectSidechainKey(comps[16])?.SourceTrackId ?? -1) == -1,
            "sc parts: a 17th source is refused and leaves the key as it was");
        yield return (host.Devices.SetAudioEffectSidechainKey(comps[16], srcs[0].Id, -1) == 0 && host.Devices.IsSidechainRouteInUse(srcs[0].Id, -1),
            "sc parts: a further key on a source in use shares its route");
        yield return (host.Devices.SetAudioEffectSidechainKey(comps[1], srcs[16].Id, -1) == 0 && host.Devices.GetAudioEffectSidechainKey(comps[1])?.SourceTrackId == srcs[16].Id,
            "sc parts: with the pool full, a key can move to a new source when it was the old one's only listener");
    }

    private static IEnumerable<(bool, string)> SaveReopen()
    {
        using var rig = new Rig();
        var e = rig.E;
        int kick = rig.Chain("Kick");
        rig.Bass.Devices.SetAudioEffectSidechainKey(rig.Comp, rig.Drums.Id, kick);
        rig.Bass.Devices.SetAudioEffectSidechainTapPre(rig.Comp, true);
        int comp2 = rig.Bass.Devices.AddAudioEffectIndex(CompKind);
        rig.Bass.Devices.SetAudioEffectSidechainSource(comp2, rig.Drums.Id);
        string dir = Path.Combine(Path.GetTempPath(), "nota-scpart-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, e.Audio);
            using var e2 = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(dir), e2.Project(), dir);
            Track? drums = null, bass = null;
            for (int i = 0; i < e2.Tracks.Count; i++)
                if (e2.Tracks.TryGetSnapshot(i, out var ti) && e2.Tracks.FindById(ti.Id) is { } tr)
                {
                    if (tr.Rack.ChainCount == 2) drums = tr;
                    else if (tr.Devices.AudioEffectCount == 2) bass = tr;
                }
            yield return (drums is not null && bass is not null && warnings.Count == 0, "sc parts: the project reopens");
            yield return (bass!.Devices.GetAudioEffectSidechainKey(0) == new SidechainKey(drums!.Id, kick) && bass.Devices.GetAudioEffectSidechainTapPre(0)
                          && drums.Devices.GetPartName(kick) == "Kick",
                "sc parts: a reopened key is on the same pad, with its tap");
            yield return (bass.Devices.GetAudioEffectSidechainKey(1) == new SidechainKey(drums.Id, -1), "sc parts: a whole-track key reopens whole");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }

        // A v27 project has no parts: it migrates on and every key stays on its whole track.
        var old = ProjectMigrations.Migrate(new JsonObject { ["formatVersion"] = 27 });
        yield return (old["formatVersion"]?.GetValue<int>() == ProjectService.CurrentFormatVersion
                      && new DeviceDto().SidechainPart == -1 && new InstrumentDto().SidechainPart == -1 && new NestedSidechainDto().Part == -1,
            "sc parts: a v27 project migrates and its keys stay whole-track");
    }
}
