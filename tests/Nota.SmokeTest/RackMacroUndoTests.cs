// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Undo and rack macros (#1378). A value set by hand on something a macro drives (a pad's volume
// or decay, its instrument's envelope, a chain effect) stays when a step that didn't touch the
// rack is undone, redone or retried — a MIDI take, above all. A step that did change the rack
// still gives the shared chain devices the values the restored mappings ask for.
// Runs with the other rack sections: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RackMacroUndoTests
{
    private const double Sr = 48000.0;
    private const int Chunk = 512, Reverb = 2, Synth = 1, DrumRack = 4, Arp = 0, MidiRack = 6, EffectRackKind = 5;

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: undo keeps values set by hand (#1378)", Run);
    }

    private static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Take()) yield return r;
        foreach (var r in Retry()) yield return r;
        foreach (var r in OtherRacks()) yield return r;
        foreach (var r in RackEdits()) yield return r;
        foreach (var r in Kit()) yield return r;
    }

    private static void Roll(Nota.Engine.Engine e, int blocks)
    {
        var buf = new float[Chunk * 2];
        for (int i = 0; i < blocks; i++) e.RenderOffline(buf, Chunk, Sr);
    }

    // Records one note on the armed track; the take is left running when `stop` is false.
    private static void Record(Nota.Engine.Engine e, Track t, bool stop = true)
    {
        e.Transport.SetCountIn(0);
        t.SetArmed(true);
        Roll(e, 2);
        e.Recorder.Start();
        Roll(e, 20);
        e.Midi.NoteOn(36, 0.8f);
        Roll(e, 20);
        e.Midi.NoteOff(36);
        Roll(e, 20);
        e.Poll();
        if (!stop) return;
        e.Recorder.Stop();
        Roll(e, 4);
        e.Poll();
    }

    private static int Clips(Track t)
    {
        int n = 0;
        while (t.Clips.TryGetSnapshot(n, out _)) n++;
        return n;
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;

    // One pad with a synth and a reverb. Macros at half drive its volume, its decay, a synth
    // param and a reverb param; Tweak then sets all four by hand.
    private sealed class Pad(EffectRack rack, int chain)
    {
        private const int InstParam = 3, FxParam = 0;
        public EffectRack Rack => rack;
        public int Chain => chain;
        public int InstMapping { get; private set; }

        public static Pad Make(EffectRack rack)
        {
            var p = new Pad(rack, rack.AddChain(Synth));
            rack.SetChainTriggerNote(p.Chain, 36);
            rack.AddAudioEffect(p.Chain, Reverb);
            for (int m = 0; m < 4; m++) rack.SetMacro(m, 0.5f);
            rack.AddMacroMapping(0, p.Chain, RackMapping.PadControls, RackMapping.PadVolume, 0f, 2f);
            rack.AddMacroMapping(1, p.Chain, RackMapping.PadControls, RackMapping.PadDecay, 0f, 1f);
            p.InstMapping = rack.AddMacroMapping(2, p.Chain, -1, InstParam, 0f, 0.4f);
            rack.AddMacroMapping(3, p.Chain, 0, FxParam, 0f, 0.4f);
            return p;
        }

        public void Tweak()
        {
            rack.SetChainGain(chain, 0.37f);
            rack.SetChainDecay(chain, 0.41f);
            Inst = 0.77f;
            rack.SetChainDeviceParameter(chain, 0, FxParam, 0.63f);
        }

        public float Inst
        {
            get => rack.GetChainInstrumentParameter(chain, InstParam);
            set => rack.SetChainInstrumentParameter(chain, InstParam, value);
        }

        public float[] Read() => [rack.GetChainGain(chain), rack.GetChainDecay(chain), Inst, rack.GetChainDeviceParameter(chain, 0, FxParam)];
    }

    private static bool Same(float[] a, float[] b) => a.Zip(b).All(x => Near(x.First, x.Second));
    private static string Show(float[] v) => string.Join(" / ", v.Select(x => x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)));

    // The report: tweak a pad, record MIDI, Undo — the take goes, the pad stays.
    private static IEnumerable<(bool, string)> Take()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        var other = Pad.Make(e.Tracks.AddInstrument(InstrumentKind.DrumRack).Devices.EffectRackAt(-1));
        var pad = Pad.Make(t.Devices.EffectRackAt(-1));
        var driven = pad.Read();
        pad.Tweak();
        other.Tweak();
        var set = pad.Read();
        Record(e, t);
        bool recorded = Clips(t) == 1;
        e.History.Undo();
        yield return (!Same(driven, set) && recorded && Clips(t) == 0 && Same(pad.Read(), set),
            $"undoing a MIDI take keeps the pad's volume, decay, synth and effect values ({Show(set)} → {Show(pad.Read())})");
        yield return (Same(other.Read(), set), $"…and those of a Drum Rack on another track ({Show(other.Read())})");
        e.History.Redo();
        yield return (Clips(t) == 1 && Same(pad.Read(), set) && Same(other.Read(), set), $"redo keeps them too ({Show(pad.Read())})");
    }

    private static IEnumerable<(bool, string)> Retry()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        var pad = Pad.Make(t.Devices.EffectRackAt(-1));
        Record(e, t, stop: false);
        pad.Tweak();
        var set = pad.Read();
        var res = e.Recorder.RetryTake();
        yield return (res == TakeRetryResult.Arrangement && Same(pad.Read(), set), $"retrying a take keeps the pad's values ({res}, {Show(pad.Read())})");
        e.Recorder.Stop();
    }

    // The same for a nested Drum Rack, an Audio Effect Rack and a MIDI Effect Rack.
    private static IEnumerable<(bool, string)> OtherRacks()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var nested = Pad.Make(t.Rack.NestedRack(t.Rack.AddChain(DrumRack)));
        nested.Tweak();
        var set = nested.Read();

        var fx = t.Devices.EffectRackAt(t.Devices.AddAudioEffectIndex(EffectRackKind));
        int c = fx.AddChain();
        fx.AddAudioEffect(c, Reverb);
        fx.SetMacro(0, 0.5f);
        fx.AddMacroMapping(0, c, 0, 0, 0f, 0.4f);
        fx.SetChainDeviceParameter(c, 0, 0, 0.63f);
        float fxSet = fx.GetChainDeviceParameter(c, 0, 0);

        int mi = t.Devices.AddMidiEffect(MidiRack);
        var mr = t.Devices.MidiRackAt(mi);
        int slot = mr.AddChainDevice(0, Arp);
        mr.SetMacro(0, 0f);
        mr.AddMacroMapping(0, 0, RackMapping.MidiDeviceIndex(slot), 1, 0f, 1f);
        float driven = mr.GetChainDeviceParameter(0, slot, 1);
        mr.SetChainDeviceParameter(0, slot, 1, driven + 1f);
        float midiSet = mr.GetChainDeviceParameter(0, slot, 1);

        t.Clips.AddMidi(0, 4);
        e.History.Undo();
        yield return (Same(nested.Read(), set), $"a nested Drum Rack keeps its pad's values ({Show(nested.Read())})");
        yield return (Near(fx.GetChainDeviceParameter(c, 0, 0), fxSet), "an Audio Effect Rack keeps a chain effect's value");
        yield return (!Near(midiSet, driven) && Near(mr.GetChainDeviceParameter(0, slot, 1), midiSet),
            $"a MIDI Effect Rack keeps a chain MIDI effect's value ({driven} → {midiSet} → {mr.GetChainDeviceParameter(0, slot, 1)})");
    }

    // Steps that swap the rack: the shared synth follows a mapping that changed, and only that.
    private static IEnumerable<(bool, string)> RackEdits()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        var pad = Pad.Make(t.Devices.EffectRackAt(-1));
        float before = pad.Inst;
        pad.Rack.SetMappingRange(pad.InstMapping, 0f, 0.9f);
        float edited = pad.Inst;
        e.History.Undo();
        float undone = pad.Inst;
        e.History.Redo();
        yield return (Near(before, 0.2f) && Near(edited, 0.45f) && Near(undone, before) && Near(pad.Inst, edited),
            $"undo and redo of a mapping range move the synth param with it ({before:F2} → {edited:F2} → {undone:F2} → {pad.Inst:F2})");

        pad.Rack.SetChainName(pad.Chain, "Kick");
        pad.Rack.SetMacro(2, 1f);
        e.History.Undo();
        yield return (Near(pad.Rack.GetMacro(2), 0.5f) && Near(pad.Inst, 0.45f),
            $"undoing past a macro move puts the synth param back where the macro is ({pad.Inst:F2})");

        pad.Rack.SetChainName(pad.Chain, "Snare");
        pad.Inst = 0.77f;
        e.History.Undo();
        yield return (Near(pad.Inst, 0.77f), $"undoing a pad rename keeps a synth param set by hand ({pad.Inst:F2})");

        foreach (var r in GroupedEdits()) yield return r;
    }

    // One undo step that changes a range and then drops the mapping's chain, or the mapping
    // itself: the rack that comes back has to put its synth where its own macro is.
    private static IEnumerable<(bool, string)> GroupedEdits()
    {
        foreach (var (what, drop) in new (string, Action<Pad>)[]
        {
            ("deletes the chain", p => p.Rack.RemoveChain(p.Chain)),
            ("removes the mapping", p => p.Rack.RemoveMapping(p.InstMapping)),
        })
        {
            using var e = new Nota.Engine.Engine();
            var pad = Pad.Make(e.Tracks.AddInstrument(InstrumentKind.DrumRack).Devices.EffectRackAt(-1));
            float before = pad.Inst;
            e.History.BeginGroup();
            pad.Rack.SetMappingRange(pad.InstMapping, 0f, 0.9f);
            float edited = pad.Inst;
            drop(pad);
            e.History.EndGroup();
            e.History.Undo();
            yield return (Near(before, 0.2f) && Near(edited, 0.45f) && Near(pad.Inst, before),
                $"undoing a group that changes a range and {what} restores the synth param ({before:F2} → {edited:F2} → {pad.Inst:F2})");
        }
    }

    // A factory kit maps its own macros: a pad's Decay and Tune set by hand stay.
    private static IEnumerable<(bool, string)> Kit()
    {
        using var e = new Nota.Engine.Engine();
        int id = new DrumKitService().CreateTrack(e.Tracks, e.History, new SampleProvenance(e.Tracks), "kompakt", out _);
        var t = e.Tracks.FindById(id)!;
        var rack = t.Devices.EffectRackAt(-1);
        rack.SetChainDecay(0, 0.41f);
        rack.SetChainTune(0, 3);
        rack.SetChainGain(0, 0.37f);
        Record(e, t);
        bool recorded = Clips(t) == 1;
        e.History.Undo();
        yield return (recorded && Clips(t) == 0 && Near(rack.GetChainDecay(0), 0.41f) && rack.GetChainTune(0) == 3 && Near(rack.GetChainGain(0), 0.37f),
            $"a factory kit's pad keeps decay, tune and volume through undo of a take ({rack.GetChainDecay(0):F2}, {rack.GetChainTune(0)} st, {rack.GetChainGain(0):F2})");
    }
}
