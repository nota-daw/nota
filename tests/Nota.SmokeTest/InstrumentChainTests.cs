// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The instrument as a first-class device in the chain (specs/043).
// - set_builtin_instrument swaps a track's instrument for an empty Instrument Rack / Drum Rack
//   and back, clips and effects untouched, one undo step each.
// - The instrument on the shared device clipboard: copy / paste across tracks keeps every
//   param and its state (racks with their chains, pads and mappings), survives the source
//   track's removal, and refuses what can't take it.
// - transfer_device moves or copies an audio effect, a MIDI effect or the instrument to another
//   track in one undo step: a move takes the device's automation along, a copy takes none, the
//   instrument's move replaces the target's and removes the source track, a sidechain key on the
//   target itself is cleared.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --instrument-chain`.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class InstrumentChainTests
{
    private const int Volt = 6, Keys = 16, InstrumentRackKind = 3, DrumRackKind = 4, Reverb = 2, Eq8 = 0, Compressor = 1, Arp = 0;
    private const int ReverbMix = 12;
    private static readonly int[] InstrumentKinds = { 0, 2, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 };

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Replace()) yield return r;
        foreach (var r in Clipboard()) yield return r;
        foreach (var r in Transfer()) yield return r;
    }

    private static bool Same(float a, float b) => Math.Abs(a - b) <= 1e-4f * Math.Max(1f, Math.Abs(a));

    private static float Off(float cur) => Math.Abs(cur - 0.37f) < 1e-3f ? 0.71f : 0.37f;

    private static bool Exists(Nota.Engine.Engine e, int id) => e.Tracks.FindById(id) is not null;

    private static int Clips(Nota.Engine.Engine e, Track t)
    {
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && ti.Id == t.Id) return ti.ClipCount;
        return -1;
    }

    private static string Chain(Track t)
    {
        var k = new int[t.Devices.AudioEffectCount];
        for (int i = 0; i < k.Length; i++) k[i] = t.Devices.GetAudioEffectBuiltinKind(i);
        return string.Join(",", k);
    }

    private static float[] InstParams(Track t)
    {
        var p = new float[t.Devices.GetPluginParameterCount(-1)];
        for (int i = 0; i < p.Length; i++) p[i] = t.Devices.GetPluginParameter(-1, i);
        return p;
    }

    private static int FirstDiff(float[] a, float[] b)
    {
        if (a.Length != b.Length) return -2;
        for (int i = 0; i < a.Length; i++) if (!Same(a[i], b[i])) return i;
        return -1;
    }

    // "target:device:param:points" for every lane, in order.
    private static string Lanes(Track t)
    {
        var s = new List<string>();
        for (int i = 0; i < t.Automation.Count; i++)
        {
            t.Automation.TryGetInfo(i, out var l);
            s.Add($"{(int)l.Target}:{l.DeviceIndex}:{l.ParameterIndex}:{l.PointCount}");
        }
        return string.Join(" ", s);
    }

    private static IEnumerable<(bool, string)> Replace()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.TrySetBuiltinInstrument(Volt);
        t.Clips.AddMidi(0, 4);
        t.Devices.AddAudioEffectIndex(Eq8);
        int tracks = e.Tracks.Count;

        bool rack = t.Devices.TrySetBuiltinInstrument(InstrumentRackKind);
        yield return (rack && t.Devices.InstrumentKind == InstrumentRackKind && t.Rack.ChainCount == 0
                      && Clips(e, t) == 1 && Chain(t) == "0" && e.Tracks.Count == tracks,
            $"instrument chain: Volt → an empty Instrument Rack, clip and EQ kept (kind {t.Devices.InstrumentKind})");
        bool drum = t.Devices.TrySetBuiltinInstrument(DrumRackKind);
        yield return (drum && t.Devices.InstrumentKind == DrumRackKind && t.Rack.ChainCount == 0 && Clips(e, t) == 1,
            "instrument chain: → an empty Drum Rack");
        bool back = t.Devices.TrySetBuiltinInstrument(Volt);
        yield return (back && t.Devices.InstrumentKind == Volt && Chain(t) == "0", "instrument chain: → Volt again");
        yield return (e.History.Undo() && t.Devices.InstrumentKind == DrumRackKind && e.History.Undo() && t.Devices.InstrumentKind == InstrumentRackKind
                      && e.History.Undo() && t.Devices.InstrumentKind == Volt,
            "instrument chain: each swap is one undo step");

        var a = e.Tracks.AddAudio();
        yield return (!a.Devices.TrySetBuiltinInstrument(InstrumentRackKind) && !a.Devices.TrySetBuiltinInstrument(DrumRackKind),
            "instrument chain: an audio track takes no rack");

        // The instrument's id (review of #350): the same through edits — a rack's forks included —
        // and a move; another for a replacement; back by undo.
        var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        long rid = r.Devices.InstrumentId;
        r.Rack.AddChain(Volt);
        r.Rack.SetChainName(0, "Lead");
        bool sameAfterEdit = r.Devices.InstrumentId == rid && rid != 0;
        var v = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        long vid = v.Devices.InstrumentId;
        v.Devices.TrySetBuiltinInstrument(Volt);
        long replaced = v.Devices.InstrumentId;
        e.History.Undo();
        bool backByUndo = v.Devices.InstrumentId == vid && replaced != vid;
        var to = e.Tracks.AddInstrument();
        v.Devices.TransferDevice((int)DeviceFamily.Instrument, 0, to, -1, false, out _);
        bool followsMove = to.Devices.InstrumentId == vid;
        yield return (sameAfterEdit && backByUndo && followsMove,
            $"instrument chain: the instrument id holds through rack edits and a move, changes on replace, comes back by undo ({sameAfterEdit}, {backByUndo}, {followsMove})");
    }

    private static IEnumerable<(bool, string)> Clipboard()
    {
        using var e = new Nota.Engine.Engine();
        var bad = new List<string>();
        foreach (int kind in InstrumentKinds)
        {
            var a = e.Tracks.AddInstrument();
            var b = e.Tracks.AddInstrument();
            if (!a.Devices.TrySetBuiltinInstrument(kind)) { bad.Add($"kind {kind}: not set"); continue; }
            b.Devices.TrySetBuiltinInstrument(0);
            int pc = a.Devices.GetPluginParameterCount(-1);
            for (int i = 0; i < pc; i++) a.Devices.SetPluginParameter(-1, i, Off(a.Devices.GetPluginParameter(-1, i)));
            var want = InstParams(a);
            var wantState = a.Devices.GetPluginState(-1);
            string name = a.Devices.GetAudioEffectName(-1);
            if (!a.Devices.CopyInstrument() || e.Tracks.At(0)!.Devices.DeviceClipboardKind != 3) { bad.Add($"{name}: not copied"); continue; }
            e.Tracks.Remove(a);   // a cut: the clipboard keeps its own copy
            if (b.Devices.PasteInstrument() != 0) { bad.Add($"{name}: not pasted"); continue; }
            if (b.Devices.InstrumentKind != kind) bad.Add($"{name}: kind {b.Devices.InstrumentKind}");
            int diff = FirstDiff(want, InstParams(b));
            if (diff != -1) bad.Add($"{name} param {diff}");
            if (!wantState.AsSpan().SequenceEqual(b.Devices.GetPluginState(-1))) bad.Add($"{name} state");
            if (!(e.History.Undo() && b.Devices.InstrumentKind == 0)) bad.Add($"{name}: undo");
        }
        yield return (bad.Count == 0, $"instrument chain: every built-in instrument copies and pastes with its settings ({string.Join("; ", bad)})");

        // Racks copy themselves: chains, a pad's sample, macro mappings.
        var r = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int c0 = r.Rack.AddChain(Volt);
        r.Rack.AddChain(Keys);
        int m = r.Rack.AddMacroMapping(0, c0, -1, 0, 0f, 1f);
        var dst = e.Tracks.AddInstrument();
        r.Devices.CopyInstrument();
        int p = dst.Devices.PasteInstrument();
        yield return (m >= 0 && p == 0 && dst.Devices.InstrumentKind == InstrumentRackKind && dst.Rack.ChainCount == 2
                      && dst.Rack.MappingCount == r.Rack.MappingCount,
            $"instrument chain: an Instrument Rack pastes with its chains and mappings ({dst.Rack.ChainCount} chains, {dst.Rack.MappingCount} mappings)");

        var d = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        string wav = Wav();
        d.Rack.AddSamplerChain(wav, 36, false);
        var dst2 = e.Tracks.AddInstrument();
        d.Devices.CopyInstrument();
        yield return (dst2.Devices.PasteInstrument() == 0 && dst2.Devices.InstrumentKind == DrumRackKind && dst2.Rack.ChainCount == 1,
            "instrument chain: a Drum Rack pastes with its pad");
        File.Delete(wav);

        var audio = e.Tracks.AddAudio();
        yield return (audio.Devices.PasteInstrument() == -2 && Exists(e, audio.Id), "instrument chain: an audio track refuses a pasted instrument");
        int fx = audio.Devices.AddAudioEffectIndex(Eq8);
        audio.Devices.CopyAudioEffect(fx);
        yield return (audio.Devices.DeviceClipboardKind == 1 && dst.Devices.PasteInstrument() == -1,
            "instrument chain: copying an effect replaces the instrument on the clipboard");
        yield return (!audio.Devices.CopyInstrument(), "instrument chain: an audio track has no instrument to copy");
    }

    private static IEnumerable<(bool, string)> Transfer()
    {
        using var e = new Nota.Engine.Engine();

        // An audio effect with a lane, moved: the lane goes along, the source's lanes after it shift.
        var t1 = e.Tracks.AddAudio();
        var t2 = e.Tracks.AddAudio();
        int rv = t1.Devices.AddAudioEffectIndex(Reverb);
        int eq = t1.Devices.AddAudioEffectIndex(Eq8);
        t2.Devices.AddAudioEffectIndex(Compressor);
        int lr = t1.Automation.Add(Nota.Engine.AutomationTarget.DeviceParameter, rv, ReverbMix);
        t1.Automation.SetPoints(lr, new[] { new Nota.Engine.AutomationPoint(0, 0.2f), new Nota.Engine.AutomationPoint(4, 0.8f) });
        int le = t1.Automation.Add(Nota.Engine.AutomationTarget.DeviceParameter, eq, 0);
        t1.Automation.SetPoints(le, new[] { new Nota.Engine.AutomationPoint(0, 0.5f) });
        string lanes1 = Lanes(t1), lanes2 = Lanes(t2);
        int at = t1.Devices.TransferDevice((int)DeviceFamily.Audio, rv, t2, -1, false, out int rawF0);
        var f0 = (TransferFlags)rawF0;
        yield return (at == 1 && Chain(t1) == "0" && Chain(t2) == "1,2" && f0 == TransferFlags.None,
            $"instrument chain: a Reverb moves to the end of another track ({Chain(t1)} | {Chain(t2)})");
        yield return (Lanes(t1) == "2:0:0:1" && Lanes(t2) == $"2:1:{ReverbMix}:2",
            $"instrument chain: its lane goes along, the EQ's lane shifts ({Lanes(t1)} | {Lanes(t2)})");
        yield return (e.History.Undo() && Chain(t1) == "2,0" && Chain(t2) == "1" && Lanes(t1) == lanes1 && Lanes(t2) == lanes2,
            "instrument chain: one undo puts both tracks back");

        // A copy (⌥-drag): the source is untouched, no lane on the target.
        at = t1.Devices.TransferDevice((int)DeviceFamily.Audio, rv, t2, 0, true, out _);
        yield return (at == 0 && Chain(t1) == "2,0" && Chain(t2) == "2,1" && Lanes(t1) == lanes1 && Lanes(t2) == lanes2,
            $"instrument chain: a copy leaves the source and carries no lane ({Chain(t2)}, {Lanes(t2)})");
        yield return (t1.Devices.TransferDevice((int)DeviceFamily.Audio, 0, t1, -1, false, out _) == -1, "instrument chain: onto its own track → −1");
        yield return (t1.Devices.TransferDevice((int)DeviceFamily.Audio, 9, t2, -1, false, out _) == -1, "instrument chain: a bad index → −1");

        // A MIDI effect: between instrument tracks only.
        var i1 = e.Tracks.AddInstrument();
        var i2 = e.Tracks.AddInstrument();
        i1.Devices.TrySetBuiltinInstrument(Volt); i2.Devices.TrySetBuiltinInstrument(Keys);
        int arp = i1.Devices.AddMidiEffect(Arp);
        yield return (i1.Devices.TransferDevice((int)DeviceFamily.Midi, arp, t1, -1, false, out _) == -2 && i1.Devices.MidiEffectCount == 1,
            "instrument chain: a MIDI effect won't go to an audio track");
        yield return (i1.Devices.TransferDevice((int)DeviceFamily.Midi, arp, i2, -1, false, out _) == 0
                      && i1.Devices.MidiEffectCount == 0 && i2.Devices.MidiEffectCount == 1 && i2.Devices.GetMidiEffectKind(0) == Arp,
            "instrument chain: an Arp moves between instrument tracks");

        // The instrument: replaces the target's, takes its lane, removes the source track.
        int pc = i1.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < pc; i++) i1.Devices.SetPluginParameter(-1, i, Off(i1.Devices.GetPluginParameter(-1, i)));
        var want = InstParams(i1);
        i1.Clips.AddMidi(0, 4);
        i1.Automation.AddPluginLane(-1, i1.Devices.GetPluginParameterId(-1, 0));
        int tracks = e.Tracks.Count;
        int r = i1.Devices.TransferDevice((int)DeviceFamily.Instrument, 0, i2, -1, false, out int rawFi);
        var fi = (TransferFlags)rawFi;
        yield return (r == 0 && !Exists(e, i1.Id) && e.Tracks.Count == tracks - 1 && i2.Devices.InstrumentKind == Volt
                      && FirstDiff(want, InstParams(i2)) == -1 && fi.HasFlag(TransferFlags.SourceTrackRemoved),
            $"instrument chain: Volt moves onto the Keys track and its own track goes (kind {i2.Devices.InstrumentKind}, flags {fi})");
        bool laneMoved = false;
        for (int i = 0; i < i2.Automation.Count; i++)
        {
            i2.Automation.TryGetInfo(i, out var l);
            laneMoved |= l.Target == Nota.Engine.AutomationTarget.PluginParameter && l.DeviceIndex < 0;
        }
        yield return (laneMoved, $"instrument chain: the instrument's lane moves with it ({Lanes(i2)})");
        yield return (e.History.Undo() && Exists(e, i1.Id) && Clips(e, i1) == 1 && i1.Devices.InstrumentKind == Volt && i2.Devices.InstrumentKind == Keys
                      && e.Tracks.Count == tracks,
            "instrument chain: one undo brings back both tracks and the clip");
        yield return (i1.Devices.TransferDevice((int)DeviceFamily.Instrument, 0, t1, -1, false, out _) == -2 && Exists(e, i1.Id)
                      && i1.Devices.InstrumentKind == Volt,
            "instrument chain: an instrument won't go to an audio track");
        r = i1.Devices.TransferDevice((int)DeviceFamily.Instrument, 0, i2, -1, true, out int rawFc);
        var fc = (TransferFlags)rawFc;
        yield return (r == 0 && Exists(e, i1.Id) && i1.Devices.InstrumentKind == Volt && i2.Devices.InstrumentKind == Volt
                      && !fc.HasFlag(TransferFlags.SourceTrackRemoved),
            "instrument chain: an instrument copy leaves the source track");

        // CV links into the MIDI-effect chain follow it (review of #350): with two MIDI effects,
        // moving the first drops the link to it and the second's link shifts to index 0.
        var m1 = e.Tracks.AddInstrument();
        var m2 = e.Tracks.AddInstrument();
        m1.Devices.TrySetBuiltinInstrument(Volt); m2.Devices.TrySetBuiltinInstrument(Volt);
        m1.Devices.AddMidiEffect(Arp); m1.Devices.AddMidiEffect(1);
        int lfo = m1.Modulation.AddId((ModulatorKind)0);
        m1.Modulation.AddCvLinkToTarget(lfo, 2, -1, 0, 0);
        m1.Modulation.AddCvLinkToTarget(lfo, 2, -1, 1, 0);
        m1.Devices.TransferDevice((int)DeviceFamily.Midi, 0, m2, -1, false, out int rawFm);
        var fm = (TransferFlags)rawFm;
        bool oneLeft = m1.Modulation.CvLinkCount == 1 && m1.Modulation.GetCvLinkDevice(0) == 0 && m1.Modulation.GetCvLinkTargetKind(0) == 2;
        yield return (oneLeft && fm.HasFlag(TransferFlags.LinksDropped),
            $"instrument chain: a moved MIDI effect's CV link is dropped and the next one's shifts (links {m1.Modulation.CvLinkCount}, device {(m1.Modulation.CvLinkCount > 0 ? m1.Modulation.GetCvLinkDevice(0) : -9)}, flags {fm})");

        // One lane per instrument parameter (review of #350): moving an instrument onto a track
        // that automates the same parameter replaces that lane instead of adding a second one.
        var a1 = e.Tracks.AddInstrument();
        var a2 = e.Tracks.AddInstrument();
        a1.Devices.TrySetBuiltinInstrument(Volt); a2.Devices.TrySetBuiltinInstrument(Volt);
        string pid = a1.Devices.GetPluginParameterId(-1, 0);
        int la = a1.Automation.AddPluginLane(-1, pid);
        a1.Automation.SetPoints(la, new[] { new Nota.Engine.AutomationPoint(0, 0.1f), new Nota.Engine.AutomationPoint(2, 0.9f), new Nota.Engine.AutomationPoint(4, 0.5f) });
        int lb = a2.Automation.AddPluginLane(-1, pid);
        a2.Automation.SetPoints(lb, new[] { new Nota.Engine.AutomationPoint(0, 0.3f) });
        int lanesBefore = a2.Automation.Count;
        a1.Devices.TransferDevice((int)DeviceFamily.Instrument, 0, a2, -1, false, out _);
        a2.Automation.TryGetInfo(lb, out var lbInfo);
        yield return (a2.Automation.Count == lanesBefore && lbInfo.PointCount == 3,
            $"instrument chain: a moved instrument's lane takes the place of the target's lane for the same parameter ({a2.Automation.Count} lanes, {lbInfo.PointCount} points)");

        // A sidechain key on the target itself is cleared.
        var k = e.Tracks.AddAudio();
        int comp = t2.Devices.AddAudioEffectIndex(Compressor);
        t2.Devices.SetAudioEffectSidechainSource(comp, k.Id);
        int moved = t2.Devices.TransferDevice((int)DeviceFamily.Audio, comp, k, -1, false, out int rawFs);
        var fs = (TransferFlags)rawFs;
        yield return (moved >= 0 && k.Devices.GetAudioEffectSidechainSource(moved) == -1 && fs.HasFlag(TransferFlags.SidechainCleared),
            $"instrument chain: a Compressor keyed from the target loses its key there (flags {fs})");
    }

    private static string Wav()
    {
        const int rate = 44100;
        var path = Path.Combine(Path.GetTempPath(), $"nota-043-{Guid.NewGuid():N}.wav");
        var x = new float[rate / 4 * 2];
        for (int i = 0; i < x.Length / 2; i++) x[2 * i] = x[2 * i + 1] = 0.5f * (float)Math.Sin(2 * Math.PI * 60 * i / rate);
        using (var w = new Nota.Infrastructure.WavWriter(path, rate, 2, WavBitDepth.Float32)) w.WriteFrames(x, x.Length / 2);
        return path;
    }
}
