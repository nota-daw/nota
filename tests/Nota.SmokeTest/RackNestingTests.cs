// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Mosaic and the Drum Rack as Instrument Rack chain instruments (specs/041). A Mosaic
// chain loads a program, plays inside its chain's zone, follows a macro, keeps its program
// through the rack blob and undoes a program edit in one step. A Drum Rack nests one level:
// it goes in an Instrument Rack chain and nowhere else, is edited through its nested address
// (NOTA_RACK_NESTED_BASE − chain) and through its bound target as the Drum Rack card
// sees it, plays its pads for the notes its chain lets through, undoes, and survives the
// blob and a chain copy. Sound is checked on generated sines (deterministic).
// Runs with the other rack sections: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using Nota.Application;
using Nota.Application.Mosaic;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RackNestingTests
{
    private const int Rate = 48000, Block = 512, Sampler = 1, DrumRack = 4, InstrumentRackKind = 3, Mosaic = 17;

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: Mosaic chain", MosaicChain);
        yield return ("racks: nested Drum Rack", NestedDrumRack);
    }

    private static string Sine(string name, double hz)
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-rack-nesting-{Environment.ProcessId}-{name}.wav");
        WavWriter.WriteSine(path, 1.0, hz, Rate);
        return path;
    }

    private static double Rms(Nota.Engine.Engine e, int blocks = 12)
    {
        var buf = new float[Block * 2];
        double s = 0;
        for (int b = 0; b < blocks; b++)
        {
            e.RenderOffline(buf, Block, Rate);
            foreach (float v in buf) s += v * (double)v;
        }
        return Math.Sqrt(s / (blocks * Block * 2));
    }

    // Plays a note for a moment and lets everything ring out; returns the level while it sounds.
    private static double Hit(Nota.Engine.Engine e, Track t, int note)
    {
        e.Midi.NoteOn(t, note, 0.9f);
        double r = Rms(e);
        e.Midi.NoteOff(t, note);
        Rms(e, 200);
        return r;
    }

    private static bool WaitReady(Nota.Engine.Engine e, Track t, int di, int c)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        EffectRack? nested = di == -1 ? null : t.Rack.NestedRack(InstrumentRack.NestedRackBase - di);
        while (sw.ElapsedMilliseconds < 5000)
        {
            MosaicStatusInfo s;
            bool ok = nested is not null
                ? nested.TryGetChainMosaicStatus(c, out s)
                : t.Rack.GetChainInstrumentTarget(c)!.Instrument!.TryGetMosaicStatus(out s);
            if (ok && s.State == 2) { Rms(e, 1); return true; }
            Thread.Sleep(5);
        }
        return false;
    }

    private static int ParamIndex(Track t, int c, string id)
    {
        int n = t.Rack.GetChainInstrumentParameterCount(c);
        for (int i = 0; i < n; i++) if (t.Rack.GetChainInstrumentParameterId(c, i) == id) return i;
        return -1;
    }

    private static IEnumerable<(bool, string)> MosaicChain()
    {
        string tone = Sine("c4", 261.63);
        var prog = new MosaicProgram { Name = "Rack Piano", SourceKind = "files" };
        prog.Files.Add(tone);
        prog.Zones.Add(new MosaicZone { File = 0, Root = 60, KeyLo = 0, KeyHi = 127 });
        string text = prog.Serialize();

        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t.Rack.AddChain(6); // a Nota Volt chain first (a new rack starts empty)
        t.Rack.SetChainMute(0, true);   // the default Volt chain stays quiet
        int c = t.Rack.AddChain(Mosaic);
        yield return (c == 1 && t.Rack.GetChainInstrumentKind(c) == Mosaic && t.Rack.GetChainInstrumentName(c) == "Nota Mosaic",
            $"an Instrument Rack chain takes Nota Mosaic (chain {c}, kind {t.Rack.GetChainInstrumentKind(c)})");
        yield return (t.Rack.SetChainInstrument(0, Mosaic) && t.Rack.GetChainInstrumentKind(0) == Mosaic && e.History.Undo()
                      && t.Rack.GetChainInstrumentKind(0) == 6, "a chain's instrument turns into Mosaic and back by undo");

        t.Rack.SetChainZone(c, 48, 71, 0, 127);
        var inst = t.Rack.GetChainInstrumentTarget(c)!.Instrument!;
        yield return (inst.SetMosaicProgram(text, undoable: false) && WaitReady(e, t, -1, c),
            "the chain's Mosaic loads a program");
        yield return (inst.GetMosaicProgram() == text, "the chain's program reads back");
        long zid = inst.GetMosaicZoneSampleId(0);
        yield return (zid > 0 && e.Audio.TryGetSampleInfo(zid, out var si) && si.Frames > 0,
            "a chain Mosaic's zone sample is found by id (the editor's waveform)");

        double inZone = Hit(e, t, 60), outZone = Hit(e, t, 84);
        yield return (inZone > 0.01 && outZone < 1e-5, $"the Mosaic chain plays inside its zone only (in {inZone:F4}, out {outZone:F6})");

        int vol = ParamIndex(t, c, "volume");
        t.Rack.AddMacroMapping(2, c, -1, vol, 0f, 1f);
        t.Rack.SetMacro(2, 0.25f);
        yield return (vol >= 0 && Math.Abs(t.Rack.GetChainInstrumentParameter(c, vol) - 0.25f) < 1e-3,
            "a rack macro drives the chain Mosaic's volume");

        // The blob carries the program; a fresh rack reloads its samples from the paths.
        var blob = t.Devices.GetPluginState(-1);
        var t2 = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t2.Devices.SetPluginState(-1, blob);
        var inst2 = t2.Rack.GetChainInstrumentTarget(c)!.Instrument!;
        yield return (t2.Rack.GetChainInstrumentKind(c) == Mosaic && inst2.GetMosaicProgram() == text && WaitReady(e, t2, -1, c),
            "a Mosaic chain survives the rack blob (program and samples)");
        yield return (Math.Abs(t2.Rack.GetChainInstrumentParameter(c, vol) - 0.25f) < 1e-3, "a Mosaic chain keeps its params through the blob");

        // An undoable program edit is one undo step.
        var p2 = MosaicProgram.Parse(text);
        p2.Name = "Rack Piano 2";
        string text2 = p2.Serialize();
        bool set = inst.SetMosaicProgram(text2, undoable: true);
        var edited = t.Rack.GetChainInstrumentTarget(c)?.Instrument;
        bool now = edited?.GetMosaicProgram() == text2;
        bool undone = set && e.History.Undo();
        var restored = t.Rack.GetChainInstrumentTarget(c)?.Instrument;
        yield return (set && now && undone && restored?.GetMosaicProgram() == text,
            "a chain Mosaic program edit undoes in one step");
        yield return (WaitReady(e, t, -1, c) && Hit(e, t, 60) > 0.01, "the undone Mosaic still plays");

        // The editor's view of the chain: the Mosaic card's calls reach the chain.
        var rack = t.Devices.EffectRackAt(-1);
        yield return (restored is not null && restored.Target.BuiltinKind == Mosaic && restored.GetMosaicProgram() == text
                      && restored.TryGetMosaicStatus(out var ps) && ps.State == 2
                      && restored.GetMosaicZoneSampleId(0) == rack.GetChainMosaicZoneSampleId(c, 0),
            "the chain view gives the Mosaic editor the chain's program and status");

        var d = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        int pad = d.Rack.AddChain(Mosaic);
        yield return (pad >= 0 && d.Rack.GetChainInstrumentKind(pad) == Mosaic, "a Drum Rack pad takes Nota Mosaic");
        try { File.Delete(tone); } catch { }
    }

    private static IEnumerable<(bool, string)> NestedDrumRack()
    {
        string kick = Sine("kick", 110), snare = Sine("snare", 330);
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t.Rack.AddChain(6); // a Nota Volt chain first (a new rack starts empty)
        t.Rack.SetChainMute(0, true);
        int c = t.Rack.AddChain(DrumRack);
        var nested = t.Rack.NestedRack(c);
        yield return (c == 1 && t.Rack.GetChainInstrumentKind(c) == DrumRack && nested.ChainCount == 0,
            "an Instrument Rack chain takes a Drum Rack, empty");

        // One level only.
        var d = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        yield return (d.Rack.AddChain(DrumRack) < 0 && t.Rack.AddChain(InstrumentRackKind) < 0 && nested.AddChain(DrumRack) < 0,
            "racks nest one level: no Drum Rack on a pad, no Instrument Rack in a chain, nothing deeper");
        yield return (!t.Rack.SetChainInstrument(0, InstrumentRackKind) && t.Rack.NestedRack(0).ChainCount == 0,
            "a chain can't become an Instrument Rack, and a chain without a rack has no nested address");

        int p0 = nested.AddSamplerChain(kick, 36, false);
        nested.SetChainTriggerNote(p0, 36);
        int p1 = nested.AddSamplerChain(snare, 38, false);
        nested.SetChainTriggerNote(p1, 38);
        yield return (p0 == 0 && p1 == 1 && nested.ChainCount == 2 && t.Rack.ChainCount == 2,
            "pads go into the nested Drum Rack, not the outer rack");

        t.Rack.SetChainZone(c, 36, 47, 0, 127);
        double pad = Hit(e, t, 36), empty = Hit(e, t, 40), outside = Hit(e, t, 60);
        yield return (pad > 0.01 && empty < 1e-5 && outside < 1e-5,
            $"a nested pad plays inside its chain's zone (pad {pad:F4}, empty note {empty:F6}, outside {outside:F6})");

        nested.SetChainChoke(p0, 2);
        nested.SetChainTune(p0, -3);
        nested.SetChainDecay(p0, 0.4f);
        nested.SetChainName(p0, "Kick");
        yield return (nested.GetChainChoke(p0) == 2 && nested.GetChainTune(p0) == -3
                      && Math.Abs(nested.GetChainDecay(p0) - 0.4f) < 1e-4 && nested.GetChainName(p0) == "Kick",
            "nested pad shaping and names read back");

        // Undo: a nested structural edit is one step and leaves the outer rack alone.
        int p2 = nested.AddChain(Sampler);
        yield return (p2 == 2 && e.History.Undo() && nested.ChainCount == 2 && t.Rack.ChainCount == 2 && t.Rack.GetChainInstrumentKind(c) == DrumRack,
            "adding a nested pad undoes in one step");
        yield return (Hit(e, t, 36) > 0.01, "the nested kit still plays after the undo");

        // Outer macro → the nested rack's macro 2 (its chain instrument param 1) → pad decay.
        int nm = nested.AddMacroMapping(1, p0, RackMapping.PadControls, RackMapping.PadDecay, 0f, 1f);
        int om = t.Rack.AddMacroMapping(0, c, -1, 1, 0f, 1f);
        t.Rack.SetMacro(0, 0.3f);
        yield return (nm >= 0 && om >= 0 && Math.Abs(nested.GetMacro(1) - 0.3f) < 1e-3 && Math.Abs(nested.GetChainDecay(p0) - 0.3f) < 1e-3,
            "an outer macro drives a nested macro, which drives a pad");

        // The blob carries the nested kit, samples included.
        var blob = t.Devices.GetPluginState(-1);
        var t2 = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t2.Devices.SetPluginState(-1, blob);
        var nested2 = t2.Rack.NestedRack(c);
        bool shape = nested2.ChainCount == 2 && nested2.GetChainTriggerNote(1) == 38 && nested2.GetChainChoke(0) == 2
                     && nested2.GetChainName(0) == "Kick" && nested2.MappingCount == 1 && t2.Rack.MappingCount == 1;
        SampleInfo inf = default;
        bool audio = nested2.TryGetChainSamplerInfo(0, out var si) && si.SampleId > 0 && e.Audio.TryGetSampleInfo(si.SampleId, out inf) && inf.Frames > 0;
        yield return (shape && audio, $"a nested Drum Rack survives the blob (shape {shape}, audio {audio})");

        // Copying the chain copies the kit.
        int c2 = t.Rack.DuplicateChain(c);
        yield return (c2 == c + 1 && t.Rack.GetChainInstrumentKind(c2) == DrumRack && t.Rack.NestedRack(c2).ChainCount == 2,
            "duplicating a Drum Rack chain copies its kit");

        var rack = t.Rack.GetNestedDrumRack(c)!;
        var drum = t.Rack.GetChainInstrumentTarget(c)!;
        rack.SetChainTune(p1, 5);
        bool correctChild = rack.ChainCount == 2 && nested.GetChainTune(p1) == 5 && t.Rack.ChainCount == 3
                            && drum.BuiltinKind == DrumRack && rack.GetChainTriggerNote(p1) == 38;
        bool macros = drum.TryGetParameter(1, out float value) && Math.Abs(value - rack.GetMacro(1)) < 1e-6 && drum.ParameterCount == 8;
        yield return (correctChild && macros, "a bound Drum Rack routes pad controls and macro reads to the selected chain");
        yield return (rack.TryGetMapping(0, out var mm) && mm.Chain == p0 && mm.Device == RackMapping.PadControls,
            "a bound Drum Rack reads its own mapping");

        // The two racks have identical pad addresses. Only the chosen rack should move.
        var sibling = t.Rack.GetNestedDrumRack(c2)!;
        float previous = sibling.GetChainDecay(p0);
        rack.SetMacro(1, 0.7f);
        yield return (Math.Abs(rack.GetChainDecay(p0) - 0.7f) < 1e-3 && sibling.GetChainDecay(p0) == previous,
            "a nested macro leaves the duplicated kit alone");

        // Deletion shifts the snare into the old kick slot. Resolve again before editing.
        sibling.RemoveChain(p0);
        int replacement = sibling.AddChain(Sampler);
        sibling.SetChainTriggerNote(replacement, 36);
        int kickIndex = Nota.Presentation.PadLookup.Find(36, sibling.ChainCount, sibling.GetChainTriggerNote);
        if (kickIndex >= 0) sibling.SetChainTune(kickIndex, 7);
        yield return (replacement == 1 && kickIndex == replacement && sibling.GetChainTune(replacement) == 7
                      && sibling.GetChainTriggerNote(0) == 38 && sibling.GetChainTune(0) != 7 && rack.GetChainTune(p0) == -3,
            "a rebuilt pad edit follows the note and leaves the shifted pad and sibling untouched");

        // A chain that changes its instrument leaves no nested rack behind its address.
        var replaced = t.Rack.GetNestedDrumRack(c2)!;
        t.Rack.SetChainInstrument(c2, Sampler);
        yield return (!replaced.IsAvailable && replaced.AddChain(Sampler) < 0 && rack.ChainCount == 2,
            "an old Drum Rack target rejects edits after replacing that chain instrument");
        yield return (t.Rack.NestedRack(c2).ChainCount == 0 && t.Rack.NestedRack(c2).AddChain(Sampler) < 0,
            "a nested address with no Drum Rack behind it does nothing");
        try { File.Delete(kick); File.Delete(snare); } catch { }
    }
}
