// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MIDI effects inside Instrument Rack chains (specs/040, US6, issue #329): a chain runs MIDI
// effects → instrument → audio effects, sample-accurate and on the same clock as a track's MIDI
// effects, and keeps them through save, copy and undo.
// Timing is checked by sound: a Sampler on a generated sine is deterministic, so an Arp in a
// rack chain must render the same samples as the same Arp on a plain Sampler track, across a
// loop seam.
// Runs with the other rack sections: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using System.Globalization;
using Nota.Application;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class RackChainMidiTests
{
    private const int Rate = 48000, Block = 512, Arp = 0, Chord = 1, Length = 3, Pentad = 14;

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: chain MIDI effects", ChainMidi);
    }

    private static string Sine()
    {
        string path = Path.Combine(Path.GetTempPath(), "nota-rack-chain-midi-sine.wav");
        WavWriter.WriteSine(path, 2.0, 220.0, Rate);
        return path;
    }

    private static readonly MidiNote[] Chord3 = [new(60, 0, 3.5, 0.8f), new(64, 0, 3.5, 0.8f), new(67, 0, 3.5, 0.8f)];

    // Render seconds of a track playing a held chord from beat 0, looping beats 0–2.
    private static float[] Play(Nota.Engine.Engine e, Track t, double seconds)
    {
        int clip = t.Clips.AddMidi(0, 4);
        t.Clips.SetNotes(clip, Chord3);
        e.Transport.SetLoop(true, 0, 2);
        e.Transport.Seek(0);
        e.Transport.Play();
        int frames = (int)(seconds * Rate);
        var all = new float[frames * 2];
        var buf = new float[Block * 2];
        for (int done = 0; done < frames; done += Block)
        {
            int n = Math.Min(Block, frames - done);
            e.RenderOffline(buf, n, Rate);
            Array.Copy(buf, 0, all, done * 2, n * 2);
        }
        e.Transport.Stop();
        return all;
    }

    private static string Held(Track t, int c)
    {
        var b = new int[32];
        int n = t.Rack.ReadChainInstrumentHeldNotes(c, b);
        return string.Join(",", b.Take(Math.Max(0, n)).OrderBy(x => x));
    }

    private static void Render(Nota.Engine.Engine e, int blocks)
    {
        var buf = new float[Block * 2];
        for (int i = 0; i < blocks; i++) e.RenderOffline(buf, Block, Rate);
    }

    private static IEnumerable<(bool, string)> ChainMidi()
    {
        string wav = Sine();

        // 1. Same Arp, same notes, same samples: on a track vs in a rack chain, over a loop seam.
        float[] track, rack;
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddSampler(wav, 60, false);
            t.Devices.AddMidiEffect(Arp);
            track = Play(e, t, 3.0);
        }
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            while (t.Rack.ChainCount > 0) t.Rack.RemoveChain(0);
            int c = t.Rack.AddSamplerChain(wav, 60, false);
            t.Rack.AddChainMidi(c, Arp);
            rack = Play(e, t, 3.0);
        }
        double diff = 0, peak = 0;
        for (int i = 0; i < Math.Min(track.Length, rack.Length); i++) { diff = Math.Max(diff, Math.Abs(track[i] - rack[i])); peak = Math.Max(peak, Math.Abs(track[i])); }
        yield return (peak > 0.01 && diff < 1e-4,
            string.Create(CultureInfo.InvariantCulture, $"an Arp in a rack chain plays the samples it plays on a track, across a loop seam (max diff {diff:E1}, peak {peak:F2})"));

        // The same through a MIDI Effect Rack chain: a key played again on the loop seam keeps
        // its route, so the Arp in the chain lets go of the old one.
        float[] viaMidiRack;
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddSampler(wav, 60, false);
            int mi = t.Devices.AddMidiEffect(6);
            t.Devices.MidiRackAt(mi).AddChainDevice(0, Arp);
            viaMidiRack = Play(e, t, 3.0);
        }
        double d2 = 0;
        for (int i = 0; i < Math.Min(track.Length, viaMidiRack.Length); i++) d2 = Math.Max(d2, Math.Abs(track[i] - viaMidiRack[i]));
        yield return (d2 < 1e-4, string.Create(CultureInfo.InvariantCulture, $"an Arp in a MIDI Effect Rack chain plays what it plays on the track, across the seam (max diff {d2:E1})"));

        // 2. A chain's MIDI effects shape only that chain; zones come first.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            while (t.Rack.ChainCount > 0) t.Rack.RemoveChain(0);
            int a = t.Rack.AddChain(Pentad), b = t.Rack.AddChain(Pentad);
            int ch = t.Rack.AddChainMidi(a, Chord);
            for (int p = 0; p < t.Rack.GetChainMidiParameterCount(a, ch); p++)
                if (t.Rack.GetChainMidiParameterName(a, ch, p) == "Strum") t.Rack.SetChainMidiParameter(a, ch, p, 0f);
            e.Midi.NoteOn(t, 60, 0.8f);
            Render(e, 4);
            string stacked = Held(t, a), plain = Held(t, b);
            e.Midi.NoteOff(t, 60);
            Render(e, 8);
            yield return (stacked.Split(',').Length > 1 && plain == "60", $"a chain's Chord stacks only that chain's notes ({stacked} | {plain})");

            t.Rack.SetChainZone(a, 0, 59, 0, 127);
            e.Midi.NoteOn(t, 72, 0.8f);
            Render(e, 4);
            string outside = Held(t, a);
            e.Midi.NoteOff(t, 72);
            Render(e, 8);
            yield return (outside == "" && Held(t, a) == "", "the chain's zone picks the notes before its MIDI effects run");

            // A macro drives a chain MIDI effect's parameter (deviceIndex −1000 − j).
            t.Rack.SetChainZone(a, 0, 127, 0, 127);
            int spread = -1;
            for (int p = 0; p < t.Rack.GetChainMidiParameterCount(a, ch); p++) if (t.Rack.GetChainMidiParameterName(a, ch, p) == "Spread") spread = p;
            float lo = t.Rack.GetChainMidiParameterMin(a, ch, spread), hi = t.Rack.GetChainMidiParameterMax(a, ch, spread);
            t.Rack.AddMacroMapping(0, a, RackMapping.MidiDeviceIndex(ch), spread, lo, hi);
            t.Rack.SetMacro(0, 1f);
            yield return (spread >= 0 && Math.Abs(t.Rack.GetChainMidiParameter(a, ch, spread) - hi) < 1e-3, "a macro drives a chain MIDI effect's parameter");

            // A held key survives an undoable edit: its note-off still reaches the chain.
            e.Midi.NoteOn(t, 62, 0.8f);
            Render(e, 4);
            t.Rack.SetMacroName(0, "Spread");
            t.Rack.AddChainMidi(b, Chord); // b becomes a MIDI chain too
            e.Midi.NoteOff(t, 62);
            Render(e, 16);
            yield return (Held(t, a) == "" && Held(t, b) == "", "no note hangs when the rack is edited while a key is held");

            // 3. The rack blob, duplication and undo keep the chain MIDI effects.
            byte[] blob = t.Devices.GetPluginState(-1);
            var t2 = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            t2.Devices.SetPluginState(-1, blob);
            yield return (t2.Rack.GetChainMidiCount(0) == 1 && t2.Rack.GetChainMidiKind(0, 0) == Chord && t2.Rack.GetChainMidiCount(1) == 1,
                "chain MIDI effects ride the rack blob (project and preset)");
            var dup = e.Tracks.Duplicate(t);
            yield return (dup is not null && dup.Rack.GetChainMidiCount(0) == 1, "duplicating the track keeps chain MIDI effects");
            int n = t.Rack.GetChainMidiCount(a);
            t.Rack.AddChainMidi(a, Arp);
            e.History.Undo();
            yield return (t.Rack.GetChainMidiCount(a) == n, "adding a chain MIDI effect is one undo step");
            int dc = t.Rack.DuplicateChain(a);
            yield return (dc >= 0 && t.Rack.GetChainMidiCount(dc) == 1, "duplicating a chain copies its MIDI effects");

            // 4. MCP.
            var tools = new Nota.Mcp.Tools.RackTools(e.Tracks, e.History, new SyncDispatch(), new NoRefresh());
            int added = tools.AddChainMidiFx(t.Id, b, 2).Result;
            var list = tools.ListChainMidiFx(t.Id, b).Result;
            yield return (added == 1 && list.Length == 2 && list[1].Kind == 2, "add_rack_chain_midi_fx / list_rack_chain_midi_fx");
        }

        // 5. A chain's MIDI effects decide when its notes end, and edits carry held notes along.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            while (t.Rack.ChainCount > 0) t.Rack.RemoveChain(0);
            int a = t.Rack.AddChain(Pentad), b = t.Rack.AddChain(Pentad);
            t.Rack.AddChainMidi(b, Length); // Sync 1/8: at 120 BPM a note lasts 0.25 s
            e.Midi.NoteOn(t, 60, 0.8f);
            Render(e, 2);
            e.Midi.NoteOff(t, 60); // released after ~20 ms
            Render(e, 3);
            string held = Held(t, b), plain = Held(t, a);
            Render(e, 40);
            yield return (held == "60" && plain == "" && Held(t, b) == "",
                $"a Length in a chain holds its note past the key and then ends it ({held} | plain chain {(plain == "" ? "released" : plain)})");

            // A key held into an Arp; the chain in front goes away, the Arp's chain moves up.
            t.Rack.RemoveChainMidi(b, 0);
            t.Rack.AddChainMidi(b, Arp);
            e.Midi.NoteOn(t, 64, 0.8f);
            Render(e, 8);
            t.Rack.RemoveChain(a); // the Arp's chain is chain 0 now
            e.Midi.NoteOff(t, 64);
            Render(e, 40);
            yield return (Held(t, 0) == "", "removing a chain while a key is held still ends its notes in the chains that moved");

            // Removing the last MIDI effect ends what it started.
            e.Midi.NoteOn(t, 67, 0.8f);
            Render(e, 8);
            t.Rack.RemoveChainMidi(0, 0);
            Render(e, 2);
            string afterRemove = Held(t, 0);
            e.Midi.NoteOff(t, 67);
            Render(e, 8);
            yield return (afterRemove == "" && Held(t, 0) == "", $"removing a chain's last MIDI effect ends the notes it was playing ({(afterRemove == "" ? "none" : afterRemove)})");

            // MIDI effects run in the first 16 chains only.
            while (t.Rack.ChainCount < 17) t.Rack.AddChain(Pentad);
            yield return (t.Rack.AddChainMidi(16, Arp) < 0 && t.Rack.AddChainMidi(15, Arp) >= 0, "MIDI effects go into the first 16 chains only");
            int count = t.Rack.ChainCount;
            yield return (t.Rack.DuplicateChain(0) < 0 && t.Rack.ChainCount == count && t.Rack.GetChainMidiCount(15) == 1,
                "duplicating a chain that would push MIDI effects past chain 16 is refused");
        }

        // 6. A Drum Rack keeps its pads' note handling: no MIDI effects in pads.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            yield return (t.Rack.ChainCount == 0 || t.Rack.AddChainMidi(0, Arp) < 0, "a Drum Rack pad takes no MIDI effects");
        }
    }
}
