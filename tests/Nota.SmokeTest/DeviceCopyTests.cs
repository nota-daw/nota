// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Device copy / duplicate audit (#238) and undo of rack edits (#236).
// - Copy/paste of every built-in audio effect, the Audio Effect Rack and every MIDI effect
//   keeps all of its settings (every param, the state blob, bypass, sidechain mix, the Arp's
//   CC modulation), survives a cut of the source, and is one undo step.
// - Duplicate track keeps every built-in instrument's params + state.
// - Drum Rack / Instrument Rack edits (a sample dropped on a pad, pad note + name, chains,
//   chain devices, zones) are undoable, and a pad drop grouped as one gesture is one step.
// - ⌘G wraps a device in an Audio Effect Rack and ⌘⇧G takes it out again (#257), keeping the
//   device's settings and the chain order, one undo step each; its key and an Arp's CC target
//   follow it in and out (specs/044).
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --device-copy`.

using Nota.Application;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class DeviceCopyTests
{
    private const int AudioEffectRack = 5, LastBuiltinEffect = 26, LastMidiEffect = 5, Arp = 0;
    private static readonly int[] InstrumentKinds = { 0, 2, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 };

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in AudioEffects()) yield return r;
        foreach (var r in EffectRack()) yield return r;
        foreach (var r in MidiEffects()) yield return r;
        foreach (var r in DuplicateInstruments()) yield return r;
        foreach (var r in DrumRackUndo()) yield return r;
        foreach (var r in InstrumentRackUndo()) yield return r;
        foreach (var r in WrapInRack()) yield return r;
        foreach (var r in CopiesKeepLinks()) yield return r;
    }

    // What points at or out of a copy follows it: a duplicate shifts the Arp CC targets behind
    // it, and a duplicated rack chain keeps its children's keys, Arp targets and built-in state.
    private static IEnumerable<(bool, string)> CopiesKeepLinks()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.TrySetBuiltinInstrument(6);   // Volt
        int arp = t.Devices.AddMidiEffect(Arp);
        int a = t.Devices.AddAudioEffectIndex(0);
        int b = t.Devices.AddAudioEffectIndex(3);
        t.Devices.SetMidiEffectCcDestination(arp, b, 1);
        int dup = t.Devices.DuplicateAudioEffect(a);
        yield return (dup == a + 1 && t.Devices.GetMidiEffectCcDestinationDevice(arp) == b + 1,
            $"copies keep links: duplicating an effect before an Arp's target moves the target with it ({t.Devices.GetMidiEffectCcDestinationDevice(arp)})");
        int arp2 = t.Devices.DuplicateMidiEffect(arp);
        yield return (arp2 == arp + 1 && t.Devices.GetMidiEffectCcDestinationDevice(arp) == b + 1 && t.Devices.GetMidiEffectCcDestinationDevice(arp2) == b + 1,
            "copies keep links: a duplicated Arp drives the same effect");
        e.History.Undo();
        yield return (e.History.Undo() && t.Devices.GetMidiEffectCcDestinationDevice(arp) == b, "copies keep links: undo puts the target back");

        // An Arp inside an Instrument Rack chain driving a device of the same chain: the copied
        // chain's Arp drives the copied device.
        t.Devices.GroupDevices(0, 1, true, 0, 2);   // Arp, Volt, EQ-8, Delay in one chain
        var d0 = t.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        int c1 = t.Rack.DuplicateChain(0);
        var d1 = t.Devices.GetRackChainMidiCcDestination(-1, c1, 0);
        yield return (d0 is { Chain: 0, Slot: 1, Parameter: 1 } && c1 == 1 && d1 is { Chain: 1, Slot: 1, Parameter: 1 }
                      && t.Devices.GetRackChainMidiCcDestination(-1, 0, 0) == d0,
            $"copies keep links: a duplicated chain's Arp drives its own chain's device ({d0} → {d1})");

        // A keyed Compressor and a labelled EQ-8 in an Audio Effect Rack chain.
        var src = e.Tracks.AddAudio();
        var at = e.Tracks.AddAudio();
        int eq = at.Devices.AddAudioEffectIndex(0);
        at.Devices.SetEqBandText(eq, 2, "Mud", "200 Hz build-up");
        int r = at.Devices.WrapInRack(eq);
        var rack = at.Devices.EffectRackAt(r);
        rack.AddAudioEffect(0, 1);
        at.Devices.SetRackChainSidechain(r, 0, 1, new NestedSidechainInfo(src.Id, false, 3f, 0.5f));
        int rc = rack.DuplicateChain(0);
        yield return (rc == 1 && at.Devices.GetRackChainSidechain(r, 1, 1) is { SourceTrack: var k, GainDb: 3f, Mix: 0.5f } && k == src.Id,
            $"copies keep links: a duplicated chain's Compressor keeps its key ({at.Devices.GetRackChainSidechain(r, 1, 1)})");
        rack.RemoveChain(0);
        int n = at.Devices.UnwrapRack(r);
        yield return (n == 2 && at.Devices.GetEqBandText(0, 2, 0) == "Mud" && at.Devices.GetEqBandText(0, 2, 1) == "200 Hz build-up",
            $"copies keep links: an EQ-8 in a duplicated chain keeps its band labels (\"{at.Devices.GetEqBandText(0, 2, 0)}\")");
    }

    private static string Chain(Track t)
    {
        var k = new int[t.Devices.AudioEffectCount];
        for (int i = 0; i < k.Length; i++) k[i] = t.Devices.GetAudioEffectBuiltinKind(i);
        return string.Join(",", k);
    }

    private static IEnumerable<(bool, string)> WrapInRack()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        t.Devices.AddAudioEffectIndex(0);
        int c = t.Devices.AddAudioEffectIndex(1);
        t.Devices.AddAudioEffectIndex(2);
        t.Devices.SetAudioEffectParameter(c, 0, -30f);
        int r = t.Devices.WrapInRack(c);
        var rack = t.Devices.EffectRackAt(r);
        yield return (r == c && Chain(t) == "0,5,2" && rack.ChainCount == 1 && rack.GetChainDeviceCount(0) == 1
                      && rack.GetChainDeviceBuiltinKind(0, 0) == 1 && Same(rack.GetChainDeviceParameter(0, 0, 0), -30f),
            $"wrap in rack: ⌘G puts the Compressor in a rack in its place, with its settings ({Chain(t)})");
        yield return (e.History.Undo() && Chain(t) == "0,1,2" && Same(t.Devices.GetAudioEffectParameter(c, 0), -30f), "wrap in rack: undo takes it out again");
        e.History.Redo();
        rack.AddAudioEffect(0, 3);   // a Delay after it in the chain
        int n = t.Devices.UnwrapRack(r);
        yield return (n == 2 && Chain(t) == "0,1,3,2" && Same(t.Devices.GetAudioEffectParameter(c, 0), -30f),
            $"wrap in rack: ⌘⇧G puts the chain's devices back in order ({Chain(t)})");
        yield return (e.History.Undo() && Chain(t) == "0,5,2", "wrap in rack: undo brings the rack back");

        // A keyed device goes in with its key (specs/044: rack chains feed their children's keys).
        var src = e.Tracks.AddAudio();
        int keyed = t.Devices.AddAudioEffectIndex(1);
        t.Devices.SetAudioEffectSidechainSource(keyed, src.Id);
        int kr = t.Devices.WrapInRack(keyed);
        yield return (kr == keyed && Chain(t) == "0,5,2,5" && t.Devices.GetRackChainSidechain(kr, 0, 0) is { SourceTrack: var ks } && ks == src.Id,
            $"wrap in rack: a keyed device goes in with its key ({Chain(t)})");
        // A rack with two chains isn't unwrapped (which chain would win?).
        rack.AddChain(-1);
        yield return (t.Devices.UnwrapRack(r) < 0 && Chain(t) == "0,5,2,5", $"wrap in rack: a rack with two chains isn't unwrapped ({Chain(t)})");

        // A device an Arp's CC lane drives goes in, and the Arp follows it into the chain.
        var it = e.Tracks.AddInstrument();
        it.Devices.TrySetBuiltinInstrument(0);
        int arp = it.Devices.AddMidiEffect(Arp);
        it.Devices.AddAudioEffectIndex(0);
        int target = it.Devices.AddAudioEffectIndex(1);
        it.Devices.SetMidiEffectCcDestination(arp, target, 0);
        yield return (it.Devices.WrapInRack(target) == target && Chain(it) == "0,5" && it.Devices.GetMidiEffectCcDestinationDevice(arp) == target
                      && it.Devices.GetMidiEffectCcDestinationPath(arp) == (0, 0),
            $"wrap in rack: a device an Arp's CC targets goes in, the Arp's target with it ({Chain(it)})");
        // Unwrapping a rack whose devices shift the Arp's target moves the target along.
        int after = it.Devices.AddAudioEffectIndex(3);
        it.Devices.EffectRackAt(target).AddAudioEffect(0, 3);
        it.Devices.SetMidiEffectCcDestination(arp, after, 0);
        yield return (it.Devices.UnwrapRack(target) == 2 && Chain(it) == "0,1,3,3" && it.Devices.GetMidiEffectCcDestinationDevice(arp) == after + 1,
            $"wrap in rack: an unwrap shifts the Arp's target with its device ({Chain(it)}, target {it.Devices.GetMidiEffectCcDestinationDevice(arp)})");

        foreach (var x in WrapKeepsTail()) yield return x;
    }

    // Wrapping moves the device in as it is: it isn't prepared again, which reset a Reverb's tail
    // (and reallocated its delay lines under a playing graph).
    private static IEnumerable<(bool, string)> WrapKeepsTail()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.TrySetBuiltinInstrument(0);
        int rv = t.Devices.AddAudioEffectIndex(2);
        t.Devices.SetAudioEffectParameter(rv, 12, 1f);   // Dry/Wet
        t.Devices.SetAudioEffectParameter(rv, 19, 1f);   // Wet Only
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        int clip = t.Clips.AddMidi(0.0, 4.0);
        t.Clips.SetNotes(clip, new[] { new MidiNote(60, 0.0, 0.25, 1.0f) });
        var buf = new float[512 * 2];
        static float Rms(float[] b) { double a = 0; foreach (var v in b) a += v * v; return (float)Math.Sqrt(a / b.Length); }
        e.Transport.Seek(0); e.Transport.Play();
        for (int i = 0; i < 30; i++) e.RenderOffline(buf, 512, 44100);
        t.Devices.SetAudioEffectParameter(rv, 11, 1f);   // Freeze: the tail holds while the synth has released
        for (int i = 0; i < 30; i++) e.RenderOffline(buf, 512, 44100);
        float before = Rms(buf);
        t.Devices.WrapInRack(rv);
        e.RenderOffline(buf, 512, 44100);
        float after = Rms(buf);
        e.Transport.Stop();
        yield return (before > 1e-4f && after > before * 0.5f, $"wrap in rack: a ringing Reverb keeps its tail (rms {before:F4} → {after:F4})");
    }

    // A value well inside the param's range and away from its default.
    private static float Off(float min, float max, float cur)
    {
        float v = min + 0.37f * (max - min);
        return Math.Abs(v - cur) < 1e-4f * Math.Max(1f, Math.Abs(max - min)) ? min + 0.71f * (max - min) : v;
    }

    private static bool Same(float a, float b) => Math.Abs(a - b) <= 1e-4f * Math.Max(1f, Math.Abs(a));

    private static float[] Params(Track t, int d)
    {
        var p = new float[t.Devices.GetAudioEffectParameterCount(d)];
        for (int i = 0; i < p.Length; i++) p[i] = t.Devices.GetAudioEffectParameter(d, i);
        return p;
    }

    private static int FirstDiff(float[] a, float[] b)
    {
        if (a.Length != b.Length) return -2;
        for (int i = 0; i < a.Length; i++) if (!Same(a[i], b[i])) return i;
        return -1;
    }

    private static IEnumerable<(bool, string)> AudioEffects()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddAudio(); var b = e.Tracks.AddAudio();
        var bad = new List<string>();
        bool cutOk = true, undoOk = true;
        for (int kind = 0; kind <= LastBuiltinEffect; kind++)
        {
            if (kind == AudioEffectRack) continue;
            int d = a.Devices.AddAudioEffectIndex(kind);
            if (d < 0) { bad.Add($"kind {kind}: not added"); continue; }
            for (int i = 0; i < a.Devices.GetAudioEffectParameterCount(d); i++)
                a.Devices.SetAudioEffectParameter(d, i, Off(a.Devices.GetAudioEffectParameterMin(d, i), a.Devices.GetAudioEffectParameterMax(d, i), a.Devices.GetAudioEffectParameter(d, i)));
            a.Devices.SetAudioEffectBypassed(d, true);
            a.Devices.SetAudioEffectSidechainMix(d, 0.25f);
            var want = Params(a, d);
            var wantState = a.Devices.GetAudioEffectState(d);

            a.Devices.CopyAudioEffect(d);
            a.Devices.RemoveAudioEffect(d);   // a cut: the clipboard holds its own copy
            int n = b.Devices.AudioEffectCount;
            int p = b.Devices.PasteAudioEffect(-1);
            if (p != n) { bad.Add($"kind {kind}: paste index {p}"); cutOk = false; continue; }
            int diff = FirstDiff(want, Params(b, p));
            if (diff != -1) bad.Add($"{b.Devices.GetAudioEffectName(p)} param {diff}");
            if (!wantState.AsSpan().SequenceEqual(b.Devices.GetAudioEffectState(p))) bad.Add($"{b.Devices.GetAudioEffectName(p)} state");
            if (!b.Devices.IsAudioEffectBypassed(p) || !Same(b.Devices.GetAudioEffectSidechainMix(p), 0.25f)) bad.Add($"{b.Devices.GetAudioEffectName(p)} bypass/sidechain");
            if (!(e.History.Undo() && b.Devices.AudioEffectCount == n && e.History.Redo() && b.Devices.AudioEffectCount == n + 1)) undoOk = false;
        }
        yield return (bad.Count == 0, $"device copy: every built-in audio effect pastes with all its settings ({string.Join("; ", bad)})");
        yield return (cutOk, "device copy: a cut device still pastes");
        yield return (undoOk, "device copy: a paste is one undo step");

        // Paste after the selected device: inserted at that index, the rest shift up.
        var t = e.Tracks.AddAudio();
        t.Devices.AddAudioEffectIndex(0); t.Devices.AddAudioEffectIndex(2);
        int c = t.Devices.AddAudioEffectIndex(1);
        t.Devices.SetAudioEffectParameter(c, 0, -30f);
        t.Devices.CopyAudioEffect(c);
        int at = t.Devices.PasteAudioEffect(1);
        yield return (at == 1 && t.Devices.GetAudioEffectBuiltinKind(1) == 1 && t.Devices.GetAudioEffectBuiltinKind(2) == 2
                      && Same(t.Devices.GetAudioEffectParameter(1, 0), -30f),
            "device copy: a paste at an index lands there with its values");

        // Modular's ⌘D: a full clone right after the device, one undo step, clipboard untouched.
        var u = e.Tracks.AddAudio();
        u.Devices.AddAudioEffectIndex(0);
        int f = u.Devices.AddAudioEffectIndex(7);
        u.Devices.AddAudioEffectIndex(2);
        for (int i = 0; i < u.Devices.GetAudioEffectParameterCount(f); i++)
            u.Devices.SetAudioEffectParameter(f, i, Off(u.Devices.GetAudioEffectParameterMin(f, i), u.Devices.GetAudioEffectParameterMax(f, i), u.Devices.GetAudioEffectParameter(f, i)));
        var fp = Params(u, f);
        int dup = u.Devices.DuplicateAudioEffect(f);
        yield return (dup == f + 1 && Chain(u) == "0,7,7,2" && FirstDiff(fp, Params(u, dup)) == -1 && u.Devices.DeviceClipboardKind == 1,
            $"device copy: duplicate puts a full clone right after the device ({Chain(u)})");
        yield return (e.History.Undo() && Chain(u) == "0,7,2", "device copy: a duplicate is one undo step");
    }

    private static IEnumerable<(bool, string)> EffectRack()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddAudio(); var b = e.Tracks.AddAudio();
        int r = a.Devices.AddAudioEffectIndex(AudioEffectRack);
        var ar = a.Devices.EffectRackAt(r);
        int ch = ar.AddChain(-1);
        int cd = ar.AddAudioEffect(ch, 1);
        ar.SetChainDeviceParameter(ch, cd, 0, -24f);
        var want = a.Devices.GetAudioEffectState(r);
        a.Devices.CopyAudioEffect(r);
        int p = b.Devices.PasteAudioEffect(-1);
        var br = b.Devices.EffectRackAt(p);
        yield return (p == 0 && br.ChainCount == ar.ChainCount
                      && Same(br.GetChainDeviceParameter(ch, cd, 0), -24f)
                      && want.AsSpan().SequenceEqual(b.Devices.GetAudioEffectState(p)),
            "device copy: an Audio Effect Rack pastes with its chains and their devices");
    }

    private static IEnumerable<(bool, string)> MidiEffects()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument();
        a.Devices.TrySetBuiltinInstrument(0); b.Devices.TrySetBuiltinInstrument(0);
        var bad = new List<string>();
        for (int kind = 0; kind <= LastMidiEffect; kind++)
        {
            int m = a.Devices.AddMidiEffect(kind);
            int pc = a.Devices.GetMidiEffectParameterCount(m);
            for (int i = 0; i < pc; i++)
                a.Devices.SetMidiEffectParameter(m, i, Off(a.Devices.GetMidiEffectParameterMin(m, i), a.Devices.GetMidiEffectParameterMax(m, i), a.Devices.GetMidiEffectParameter(m, i)));
            if (kind == Arp) { a.Devices.SetMidiEffectCcDestination(m, -1, 3); a.Devices.SetMidiEffectCcDepth(m, 0.6f); }
            a.Devices.SetMidiEffectBypassed(m, true);
            var want = new float[pc];
            for (int i = 0; i < pc; i++) want[i] = a.Devices.GetMidiEffectParameter(m, i);
            a.Devices.CopyMidiEffect(m);
            int p = b.Devices.PasteMidiEffect(-1);
            if (p < 0) { bad.Add($"kind {kind}: not pasted"); continue; }
            for (int i = 0; i < pc; i++)
                if (!Same(want[i], b.Devices.GetMidiEffectParameter(p, i))) { bad.Add($"{b.Devices.GetMidiEffectName(p)} param {i}"); break; }
            if (!b.Devices.IsMidiEffectBypassed(p)) bad.Add($"{b.Devices.GetMidiEffectName(p)} bypass");
            if (kind == Arp && (b.Devices.GetMidiEffectCcDestinationParameter(p) != 3 || !Same(b.Devices.GetMidiEffectCcDepth(p), 0.6f))) bad.Add("Arp CC modulation");
        }
        yield return (bad.Count == 0, $"device copy: every MIDI effect pastes with all its settings ({string.Join("; ", bad)})");
        var audio = e.Tracks.AddAudio();
        yield return (audio.Devices.PasteMidiEffect(-1) < 0, "device copy: a MIDI effect doesn't paste onto an audio track");
        int arp = 0;
        float rate = a.Devices.GetMidiEffectParameter(arp, 1);
        int md = a.Devices.DuplicateMidiEffect(arp);
        yield return (md == 1 && a.Devices.GetMidiEffectKind(1) == Arp && Same(a.Devices.GetMidiEffectParameter(1, 1), rate)
                      && a.Devices.GetMidiEffectCcDestinationParameter(1) == 3 && a.Devices.IsMidiEffectBypassed(1),
            "device copy: duplicating a MIDI effect keeps its settings and CC modulation");
    }

    private static IEnumerable<(bool, string)> DuplicateInstruments()
    {
        using var e = new Nota.Engine.Engine();
        var bad = new List<string>();
        foreach (int kind in InstrumentKinds)
        {
            var t = e.Tracks.AddInstrument();
            if (!t.Devices.TrySetBuiltinInstrument(kind)) { bad.Add($"kind {kind}: not set"); continue; }
            int pc = t.Devices.GetPluginParameterCount(-1);
            for (int i = 0; i < pc; i++)
                t.Devices.SetPluginParameter(-1, i, Off(0f, 1f, t.Devices.GetPluginParameter(-1, i)));
            var want = new float[pc];
            for (int i = 0; i < pc; i++) want[i] = t.Devices.GetPluginParameter(-1, i);
            var wantState = t.Devices.GetPluginState(-1);
            var d = e.Tracks.Duplicate(t);
            string name = t.Devices.GetAudioEffectName(-1);
            if (d is null || d.Devices.GetPluginParameterCount(-1) != pc) { bad.Add($"{name}: not duplicated"); continue; }
            for (int i = 0; i < pc; i++)
                if (!Same(want[i], d.Devices.GetPluginParameter(-1, i))) { bad.Add($"{name} param {i}"); break; }
            if (!wantState.AsSpan().SequenceEqual(d.Devices.GetPluginState(-1))) bad.Add($"{name} state");
        }
        yield return (bad.Count == 0, $"device copy: duplicate track keeps every instrument's settings ({string.Join("; ", bad)})");
    }

    private static string Wav(float hz)
    {
        const int rate = 44100;
        var path = Path.Combine(Path.GetTempPath(), $"nota-pad-{Guid.NewGuid():N}.wav");
        var x = new float[rate / 4 * 2];
        for (int i = 0; i < x.Length / 2; i++) x[2 * i] = x[2 * i + 1] = 0.5f * (float)Math.Sin(2 * Math.PI * hz * i / rate);
        using (var w = new Nota.Infrastructure.WavWriter(path, rate, 2, WavBitDepth.Float32)) w.WriteFrames(x, x.Length / 2);
        return path;
    }

    private static IEnumerable<(bool, string)> DrumRackUndo()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        e.History.Clear();
        string kick = Wav(60), snare = Wav(200);

        // An empty pad: the drop (add + note + name, one gesture) undoes in one step.
        e.History.BeginGroup();
        int p = t.Rack.AddSamplerChain(kick, 36, false);
        t.Rack.SetChainTriggerNote(p, 36);
        t.Rack.SetChainName(p, "Kick");
        e.History.EndGroup();
        yield return (t.Rack.ChainCount == 1 && t.Rack.GetChainName(0) == "Kick", "rack undo: a sample dropped on an empty pad");
        yield return (e.History.Undo() && t.Rack.ChainCount == 0, "rack undo: one undo empties the pad again");
        yield return (e.History.Redo() && t.Rack.ChainCount == 1 && t.Rack.GetChainTriggerNote(0) == 36 && t.Rack.GetChainName(0) == "Kick",
            "rack undo: redo brings the sample back on its note with its name");

        // A replaced pad gets its previous sample back with its level, name and devices.
        t.Rack.SetChainGain(0, 0.5f);
        t.Rack.AddChainDevice(0, 1);
        t.Rack.TryGetChainSamplerInfo(0, out var before);
        e.History.BeginGroup();
        t.Rack.RemoveChain(0);
        int q = t.Rack.AddSamplerChain(snare, 36, false);
        t.Rack.SetChainTriggerNote(q, 36);
        t.Rack.SetChainName(q, "Snare");
        e.History.EndGroup();
        yield return (t.Rack.GetChainName(0) == "Snare" && t.Rack.GetChainDeviceCount(0) == 0, "rack undo: a sample dropped on a full pad replaces it");
        e.History.Undo();
        t.Rack.TryGetChainSamplerInfo(0, out var back);
        yield return (t.Rack.ChainCount == 1 && t.Rack.GetChainName(0) == "Kick" && Same(t.Rack.GetChainGain(0), 0.5f)
                      && t.Rack.GetChainDeviceCount(0) == 1 && back.SampleId == before.SampleId,
            "rack undo: undo puts the previous sample back with its level, name and devices");

        // Single edits are their own steps: rename, note, a chain device.
        t.Rack.SetChainName(0, "Kick 2");
        yield return (e.History.Undo() && t.Rack.GetChainName(0) == "Kick", "rack undo: a pad rename");
        t.Rack.SetChainTriggerNote(0, 38);
        yield return (e.History.Undo() && t.Rack.GetChainTriggerNote(0) == 36, "rack undo: a pad note change");
        t.Rack.RemoveChainDevice(0, 0);
        yield return (e.History.Undo() && t.Rack.GetChainDeviceCount(0) == 1, "rack undo: a removed pad device");

        // A no-op edit (the same name) doesn't add an undo step.
        int depth = 0;
        t.Rack.SetChainName(0, "Kick");
        while (e.History.Undo()) depth++;
        yield return (t.Rack.ChainCount == 0 && depth > 0, "rack undo: undo walks the whole pad history back");

        // It still plays after edits and undo/redo (the forked rack renders).
        while (e.History.Redo()) { }
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        int clip = t.Clips.AddMidi(0.0, 1.0);
        t.Clips.SetNotes(clip, new[] { new MidiNote(36, 0.0, 0.5, 1.0f) });
        var buf = new float[512 * 2];
        float peak = 0f;
        e.Transport.Seek(0); e.Transport.Play();
        for (int i = 0; i < 20; i++) { e.RenderOffline(buf, 512, 44100); foreach (var s in buf) peak = Math.Max(peak, Math.Abs(s)); }
        e.Transport.Stop();
        yield return (peak > 0.05f, $"rack undo: the pad plays after undo/redo (peak {peak:F2})");
        File.Delete(kick); File.Delete(snare);
    }

    private static IEnumerable<(bool, string)> InstrumentRackUndo()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t.Rack.AddChain(6); // a Nota Volt chain first (a new rack starts empty)
        e.History.Clear();
        int c = t.Rack.AddChain(0);
        yield return (t.Rack.ChainCount == 2 && e.History.Undo() && t.Rack.ChainCount == 1, "rack undo: an added Instrument Rack chain");
        t.Rack.SetChainZone(0, 36, 60, 0, 127);
        t.Rack.GetChainZone(0, out int lo, out int hi, out _, out _);
        bool set = lo == 36 && hi == 60;
        yield return (set && e.History.Undo() && Zone(t) == (0, 127), "rack undo: a key-zone edit");
        t.Rack.SetChainInstrument(0, 2);
        yield return (t.Rack.GetChainInstrumentKind(0) == 2 && e.History.Undo() && t.Rack.GetChainInstrumentKind(0) != 2, "rack undo: a chain instrument swap");
        _ = c;
    }

    private static (int, int) Zone(Track t)
    {
        t.Rack.GetChainZone(0, out int lo, out int hi, out _, out _);
        return (lo, hi);
    }
}
