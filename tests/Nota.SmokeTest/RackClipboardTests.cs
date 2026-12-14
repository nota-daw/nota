// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Moving, copying and pasting devices in rack chains (specs/042). A rack chain device moves
// within its section and onto another chain of the same rack, keeping its macro mappings. It
// copies, pastes and duplicates through the engine's one device clipboard, the track chain's
// too, so a device crosses between the track chain and any rack chain with its settings.
// Every edit is one undo step, and what a section can't take is refused with a reason code.
// Runs with the other rack sections: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RackClipboardTests
{
    private const int Eq3 = 16, Compressor = 1, Reverb = 2, Delay = 3, Arp = 0, Chord = 1, Pentad = 14;
    private const int MidiRack = 6;

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: chain device clipboard", Run);
        yield return ("racks: review fixes (#348)", Review);
    }

    // PR #348 review: a rack's in-place edits undo after a checkpoint, and undo puts back what a
    // nested Drum Rack's macros drive.
    private static IEnumerable<(bool, string)> Review()
    {
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument();
            int mi = t.Devices.AddMidiEffect(MidiRack);
            var mr = t.Devices.MidiRackAt(mi);
            e.History.Clear();
            int tr0 = mr.GetChainTranspose(0);
            t.Devices.EffectRackAt(-1000 - mi).Checkpoint();
            mr.SetChainTranspose(0, tr0 + 7);
            bool set = mr.GetChainTranspose(0) == tr0 + 7;
            e.History.Undo();
            yield return (set && mr.GetChainTranspose(0) == tr0, "a MIDI Effect Rack value edit after a checkpoint is one undo step");

            var it = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            e.History.Clear();
            float v0 = it.Rack.Volume;
            it.Rack.Checkpoint();
            it.Rack.Volume = v0 * 0.5f;
            e.History.Undo();
            yield return (Math.Abs(it.Rack.Volume - v0) < 1e-5, "an Instrument Rack's volume after a checkpoint undoes");
        }

        // A nested Drum Rack: a mapping range edit, then Undo, puts the pad's decay back.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int c = t.Rack.AddChain(4);
            var nr = t.Rack.NestedRack(c);
            int pad = nr.AddChain(1);
            int map = nr.AddMacroMapping(0, pad, RackMapping.PadControls, RackMapping.PadDecay, 0.2f, 0.4f);
            nr.SetMacro(0, 1f);
            float before = nr.GetChainDecay(pad);
            e.History.Clear();
            nr.SetMappingRange(map, 0.2f, 0.9f);
            nr.SetMacro(0, 1f);
            float edited = nr.GetChainDecay(pad);
            e.History.Undo();
            float after = nr.GetChainDecay(pad);
            yield return (Math.Abs(before - 0.4f) < 1e-3 && Math.Abs(edited - 0.9f) < 1e-3 && Math.Abs(after - before) < 1e-3,
                $"undo of a nested mapping edit puts the pad back ({before:F2} → {edited:F2} → {after:F2})");
            var topRack = t.Devices.EffectRackAt(-1);
            yield return (topRack.GetChainId(c) != 0 && topRack.GetChainId(c) != topRack.GetChainId(t.Rack.AddChain(14)),
                "each chain has its own id");
        }

        // A chain keeps its id through an edit inside its nested Drum Rack (which forks it) and
        // when the chain in front of it goes.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var topRack = t.Devices.EffectRackAt(-1);
            t.Rack.AddChain(14);
            int c = t.Rack.AddChain(4);   // chain 1
            long id = topRack.GetChainId(c);
            t.Rack.NestedRack(c).AddChain(1);
            bool keptOnEdit = topRack.GetChainId(c) == id;
            t.Rack.RemoveChain(0);       // the Drum Rack moves up to chain 0
            int now = Enumerable.Range(0, t.Rack.ChainCount).Where(i => topRack.GetChainId(i) == id).DefaultIfEmpty(-1).First();
            yield return (c == 1 && keptOnEdit && now == 0 && t.Rack.GetChainInstrumentKind(now) == 4,
                $"a chain keeps its id through nested edits and moves (edit {keptOnEdit}, now chain {now})");
            t.Rack.SetChainInstrument(now, 6);   // the Drum Rack swapped for Volt
            yield return (topRack.GetChainId(now) != id, "swapping a chain's instrument changes its id (an old window lets go)");
        }

        // An edit inside a nested Drum Rack doesn't re-prepare its playing pad effects: a reverb
        // tail rings on through it.
        using (var e = new Nota.Engine.Engine())
        {
            string wav = Path.Combine(Path.GetTempPath(), "nota-rack-review-hit.wav");
            WavWriter.WriteSine(wav, 0.08, 220.0, 48000);
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int c = t.Rack.AddChain(4);
            var nr = t.Rack.NestedRack(c);
            int pad = nr.AddSamplerChain(wav, 36, false);
            nr.SetChainTriggerNote(pad, 36);
            nr.AddAudioEffect(pad, Reverb);
            var buf = new float[512 * 2];
            double Rms() { e.RenderOffline(buf, 512, 48000); double q = 0; foreach (var x in buf) q += x * x; return Math.Sqrt(q / buf.Length); }
            e.Midi.NoteOn(t, 36, 1f);
            for (int i = 0; i < 6; i++) Rms();
            e.Midi.NoteOff(t, 36);
            for (int i = 0; i < 6; i++) Rms();   // the sample is over: only the tail is left
            double before = Rms();
            nr.AddChain(1);          // a nested edit: the Drum Rack forks
            double after = Rms();
            yield return (before > 1e-4 && after > before * 0.3, $"a reverb tail rings on through a nested edit ({before:E1} → {after:E1})");
        }

        // A factory Grain preset applied to a chain loads its source sample into the chain's Grain.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int c = t.Rack.AddChain(10);
            var factory = new FactoryPresetCatalog();
            var grain = factory.All().FirstOrDefault(p => p.IsInstrument && p.BuiltinKind == 10 && p.DisplayName != "Init");
            var samples = new SampleProvenance(e.Tracks);
            var instrument = t.Rack.GetChainInstrumentTarget(c)!.Instrument!;
            string warn = grain.Id is null ? "no Grain preset" : factory.ApplyRackInstrumentInPlace(instrument, e.History, samples, grain.Id);
            yield return (warn == "" && t.Rack.GetChainInstrumentTarget(c)!.Instrument!.TryGetGrainInfo(out var info) && info.SampleId != 0,
                $"a Grain preset in a chain loads its sample ({(warn == "" ? "loaded" : warn)})");
        }
    }

    // A device's params as one comparable line.
    private static string Params(EffectRack er, int c, int d)
    {
        int n = er.GetChainDeviceParameterCount(c, d);
        return string.Join(";", Enumerable.Range(0, n).Select(p => er.GetChainDeviceParameter(c, d, p).ToString("F4")));
    }

    private static string TrackParams(Track t, int d)
        => string.Join(";", Enumerable.Range(0, t.Devices.GetAudioEffectParameterCount(d)).Select(p => t.Devices.GetAudioEffectParameter(d, p).ToString("F4")));

    private static string Names(EffectRack er, int c)
        => string.Join(",", Enumerable.Range(0, er.GetChainDeviceCount(c)).Select(d => er.GetChainDeviceName(c, d).Replace("Nota ", "")));

    // Nudge every param of a chain device off its default so a copy is recognisable.
    private static void Tweak(EffectRack er, int c, int d)
    {
        for (int p = 0; p < er.GetChainDeviceParameterCount(c, d); p++)
        {
            float lo = er.GetChainDeviceParameterMin(c, d, p), hi = er.GetChainDeviceParameterMax(c, d, p);
            er.SetChainDeviceParameter(c, d, p, lo + (hi - lo) * 0.37f);
        }
    }

    private static IEnumerable<(bool, string)> Run()
    {
        // ---- US1: move within a chain and to another chain, mappings follow ----
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddAudio();
            int di = t.Devices.AddAudioEffectIndex(5);
            var er = t.Devices.EffectRackAt(di);
            while (er.ChainCount > 0) er.RemoveChain(0);
            int a = er.AddChain(-1), b = er.AddChain(-1);
            er.AddAudioEffect(a, Eq3);
            int comp = er.AddAudioEffect(a, Compressor);
            er.AddAudioEffect(a, Reverb);
            int thr = Enumerable.Range(0, er.GetChainDeviceParameterCount(a, comp)).First(p => er.GetChainDeviceParameterName(a, comp, p).StartsWith("Thresh"));
            float lo = er.GetChainDeviceParameterMin(a, comp, thr), hi = er.GetChainDeviceParameterMax(a, comp, thr);
            er.AddMacroMapping(0, a, comp, thr, lo, hi);
            e.History.Clear();

            er.MoveChainDevice(a, 2, 0);
            string moved = Names(er, a);
            e.History.Undo();
            yield return (moved == "Reverb,EQ-3,Compressor" && Names(er, a) == "EQ-3,Compressor,Reverb",
                $"a chain device moves within its chain, one undo step ({moved})");

            er.MoveChainDevice(a, 1, 2);   // Compressor last
            er.SetMacro(0, 1f);
            yield return (Math.Abs(er.GetChainDeviceParameter(a, 2, thr) - hi) < 1e-3, "a macro still drives a moved device");

            string before = Params(er, a, 2);
            int to = er.MoveChainDeviceToChain(a, 2, b);
            er.SetMacro(0, 0f);
            bool there = to == 0 && Names(er, b) == "Compressor" && Names(er, a) == "EQ-3,Reverb";
            bool driven = Math.Abs(er.GetChainDeviceParameter(b, 0, thr) - lo) < 1e-3;
            yield return (there && driven, $"a device moves to another chain with its mapping ({Names(er, a)} | {Names(er, b)}, driven {driven})");
            e.History.Undo();
            yield return (Names(er, a) == "EQ-3,Reverb,Compressor" && Names(er, b) == "",
                "moving to another chain is one undo step");
            yield return (er.MoveChainDeviceToChain(a, 0, a) == -1, "a device can't move to its own chain");
        }

        // MIDI effects between Instrument Rack chains; MIDI effects stay in the first 16 chains.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var er = t.Devices.EffectRackAt(-1);
            int a = t.Rack.AddChain(Pentad), b = t.Rack.AddChain(Pentad);
            t.Rack.AddChainMidi(a, Arp);
            t.Rack.AddChainMidi(a, Chord);
            int j = er.MoveChainMidiToChain(a, 0, b);
            yield return (j == 0 && t.Rack.GetChainMidiCount(a) == 1 && t.Rack.GetChainMidiKind(b, 0) == Arp,
                "a chain MIDI effect moves to another chain");
            while (t.Rack.ChainCount < 17) t.Rack.AddChain(Pentad);
            yield return (er.MoveChainMidiToChain(a, 0, 16) == -5, "a MIDI effect can't move past chain 16 (−5)");
        }

        // ---- US2: copy, paste, duplicate and refusals inside racks ----
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddAudio();
            int di = t.Devices.AddAudioEffectIndex(5);
            var er = t.Devices.EffectRackAt(di);
            while (er.ChainCount > 0) er.RemoveChain(0);
            int a = er.AddChain(-1), b = er.AddChain(-1);
            int rv = er.AddAudioEffect(a, Reverb);
            Tweak(er, a, rv);
            int bd = er.AddAudioEffect(b, Eq3);
            er.AddMacroMapping(1, b, bd, 0, 0f, 1f);
            e.History.Clear();

            bool copied = er.CopyChainDevice(a, rv);
            int p1 = er.PasteChainDevice(b, -1);
            yield return (copied && p1 == 1 && Params(er, b, 1) == Params(er, a, rv) && t.Devices.DeviceClipboardKind == 1,
                "a chain device copies into another chain with its settings");
            int maps = er.MappingCount;
            e.History.Undo();
            yield return (er.GetChainDeviceCount(b) == 1 && maps == 1, "a paste is one undo step and brings no mappings");

            int p0 = er.PasteChainDevice(b, 0);
            er.SetMacro(1, 1f);
            bool shifted = p0 == 0 && Names(er, b) == "Reverb,EQ-3" && er.TryGetMapping(0, out var mm) && mm.Chain == b && mm.Device == 1;
            yield return (shifted, "pasting in front shifts the chain's mappings with their devices");

            int dup = er.DuplicateChainDevice(b, 0);
            yield return (dup == 1 && Names(er, b) == "Reverb,Reverb,EQ-3" && Params(er, b, 1) == Params(er, b, 0) && t.Devices.DeviceClipboardKind == 1,
                "duplicate puts a copy right after the device and leaves the clipboard");
            e.History.Undo();
            yield return (Names(er, b) == "Reverb,EQ-3", "duplicate is one undo step");

            // Refusals: the other family, a rack in a rack.
            var it = e.Tracks.AddInstrument();
            it.Devices.AddMidiEffect(Arp);
            it.Devices.CopyMidiEffect(0);
            yield return (er.PasteChainDevice(a, -1) == -2 && er.PasteChainMidi(a, -1) == -2,
                "a MIDI effect doesn't paste into an Audio Effect Rack (−2)");
            t.Devices.CopyAudioEffect(di);
            yield return (er.PasteChainDevice(a, -1) == -3, "a rack doesn't paste into a rack chain (−3)");
        }

        // A MIDI Effect Rack: its Arp copies between its chains.
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument();
            int mi = t.Devices.AddMidiEffect(MidiRack);
            var mr = t.Devices.MidiRackAt(mi);
            mr.AddChain();
            int arp = mr.AddChainDevice(0, Arp);
            mr.SetChainDeviceParameter(0, arp, 0, mr.GetChainDeviceParameterMax(0, arp, 0));
            var er = t.Devices.EffectRackAt(-1000 - mi);
            er.CopyChainMidi(0, arp);
            int p = er.PasteChainMidi(1, -1);
            bool same = p == 0 && Enumerable.Range(0, mr.GetChainDeviceParameterCount(0, arp))
                .All(q => Math.Abs(mr.GetChainDeviceParameter(0, arp, q) - mr.GetChainDeviceParameter(1, 0, q)) < 1e-5);
            yield return (same, "an Arp copies between MIDI Effect Rack chains with its settings");
            t.Devices.CopyAudioEffect(-1);   // nothing there: the clipboard keeps the Arp
            t.Devices.AddAudioEffect(Delay);
            t.Devices.CopyAudioEffect(0);
            yield return (er.PasteChainDevice(0, -1) == -2, "an audio effect doesn't paste into a MIDI Effect Rack (−2)");
        }

        // ---- US3: across the track chain and rack chains ----
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var er = t.Devices.EffectRackAt(-1);
            int c = t.Rack.AddChain(Pentad);
            int d = t.Devices.AddAudioEffectIndex(Delay);
            for (int p = 0; p < t.Devices.GetAudioEffectParameterCount(d); p++)
                t.Devices.SetAudioEffectParameter(d, p, t.Devices.GetAudioEffectParameterMin(d, p) + (t.Devices.GetAudioEffectParameterMax(d, p) - t.Devices.GetAudioEffectParameterMin(d, p)) * 0.41f);
            t.Devices.CopyAudioEffect(d);
            int r = er.PasteChainDevice(c, -1);
            yield return (r == 0 && Params(er, c, 0) == TrackParams(t, d), "a track-chain effect pastes into a rack chain with its settings");

            int eq = t.Rack.AddChainDevice(c, Eq3);
            Tweak(er, c, eq);
            er.CopyChainDevice(c, eq);
            int back = t.Devices.PasteAudioEffect(-1);
            yield return (back == 1 && TrackParams(t, back) == Params(er, c, eq), "a rack chain effect pastes onto the track chain with its settings");

            int arp = t.Devices.AddMidiEffect(Arp);
            t.Devices.SetMidiEffectParameter(arp, 0, t.Devices.GetMidiEffectParameterMax(arp, 0));
            t.Devices.CopyMidiEffect(arp);
            int rm = er.PasteChainMidi(c, -1);
            yield return (rm == 0 && Math.Abs(t.Rack.GetChainMidiParameter(c, 0, 0) - t.Devices.GetMidiEffectParameter(arp, 0)) < 1e-5,
                "a track MIDI effect pastes into an Instrument Rack chain");

            // A keyed compressor loses its key in a chain; the source keeps it.
            var src = e.Tracks.AddAudio();
            int k = t.Devices.AddAudioEffectIndex(Compressor);
            t.Devices.SetAudioEffectSidechainSource(k, src.Id);
            t.Devices.CopyAudioEffect(k);
            bool keyed = t.Devices.DeviceClipboardHasSidechain;
            int kc = er.PasteChainDevice(c, -1);
            yield return (keyed && kc >= 0 && t.Devices.GetAudioEffectSidechainSource(k) == src.Id, "a keyed effect pastes into a chain without its key; the source keeps it");

            // Duplicate on the track chain: one undo step each.
            e.History.Clear();
            int n = t.Devices.AudioEffectCount, m = t.Devices.MidiEffectCount;
            int dd = t.Devices.DuplicateAudioEffect(d);
            int dm = t.Devices.DuplicateMidiEffect(arp);
            bool dupOk = dd == d + 1 && dm == arp + 1 && t.Devices.AudioEffectCount == n + 1 && t.Devices.MidiEffectCount == m + 1;
            e.History.Undo(); e.History.Undo();
            yield return (dupOk && t.Devices.AudioEffectCount == n && t.Devices.MidiEffectCount == m, "duplicate on the track chain, one undo step each");
        }
    }
}
