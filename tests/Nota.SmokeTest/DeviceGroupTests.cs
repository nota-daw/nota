// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Group devices into a rack and back (specs/044, #328).
// - group_devices folds a contiguous run into an Audio Effect, MIDI Effect or Instrument Rack in
//   place, the instances themselves (the output is the same sample for sample), one undo step;
//   ungroup_rack is the reverse; every refusal leaves the chain alone.
// - Automation lanes, CV links, an Arp's CC target and sidechain keys follow the devices into
//   the rack chain (nested addresses) and back, keep acting, follow edits inside the rack, and
//   survive save / reload.
// - Several devices on the clipboard paste in one undo step, the instrument replacing the
//   target's, what a track can't take skipped.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --device-group`.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class DeviceGroupTests
{
    private const int Eq8 = 0, Compressor = 1, Reverb = 2, Delay = 3, Utility = 4, AudioRack = 5;
    private const int Volt = 6, Arp = 0, Chord = 1, Scale = 2, MidiRackKind = 6;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in AudioGroup()) yield return r;
        foreach (var r in Refusals()) yield return r;
        foreach (var r in LinksFollow()) yield return r;
        foreach (var r in InstrumentGroup()) yield return r;
        foreach (var r in MidiGroup()) yield return r;
        foreach (var r in Clipboard()) yield return r;
        foreach (var r in ChainNames()) yield return r;
        foreach (var r in ArpInMidiRack()) yield return r;
        foreach (var r in RackChainPaste()) yield return r;
        foreach (var r in RackRenders()) yield return r;
        foreach (var r in MasterKey()) yield return r;
        foreach (var r in UndoBeforeFirstTarget()) yield return r;
    }

    // A fresh engine: undoing to a snapshot from before any CC target existed drops the target
    // (the snapshot's routes are empty, not rebuilt from the Arp's later setting).
    private static IEnumerable<(bool, string)> UndoBeforeFirstTarget()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        int arp = t.Devices.AddMidiEffect(Arp);
        t.Devices.AddAudioEffectIndex(Eq8);
        int dl = t.Devices.AddAudioEffectIndex(Delay);
        t.Devices.SetMidiEffectCcDestination(arp, dl, 1);   // the first CC target in this engine (no undo step)
        e.History.Undo();                               // the Delay's insertion
        yield return (t.Devices.AudioEffectCount == 1 && t.Devices.GetMidiEffectCcDestinationDevice(arp) < 0,
            $"undo before the first CC target: the removed Delay isn't targeted ({t.Devices.AudioEffectCount} devices, target {t.Devices.GetMidiEffectCcDestinationDevice(arp)})");
    }

    // A keyed Compressor grouped on the master keeps its key through save / reload.
    private static IEnumerable<(bool, string)> MasterKey()
    {
        using var e = new Nota.Engine.Engine();
        var src = e.Tracks.AddAudio();
        var m = e.MasterTrack;
        int cp = m.Devices.AddAudioEffectIndex(Compressor);
        m.Devices.SetAudioEffectSidechainSource(cp, src.Id);
        m.Devices.WrapInRack(cp);
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-group-master-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>()), dir, e.Audio);
            using var x = new Nota.Engine.Engine();
            var w = ProjectService.Apply(ProjectService.Load(dir), x.Project(), dir);
            int xs = -1;
            for (int i = 0; i < x.Tracks.Count; i++) if (x.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind != TrackKind.Instrument) xs = ti.Id;
            yield return (w.Count == 0 && x.MasterTrack.Devices.GetRackChainSidechain(cp, 0, 0) is { SourceTrack: var k } && k == xs && xs > 0,
                $"master: a keyed Compressor grouped on the master keeps its key through save / reload ({string.Join("; ", w)})");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // FR-015: the new rack's chain is named after its first device (an Instrument Rack's after
    // its instrument: an empty name shows the instrument's).
    private static IEnumerable<(bool, string)> ChainNames()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        t.Devices.AddMidiEffect(Chord);
        t.Devices.AddMidiEffect(Scale);
        t.Devices.AddAudioEffectIndex(Compressor);
        t.Devices.AddAudioEffectIndex(Delay);
        t.Devices.GroupDevices(-1, 0, false, 0, 2);
        t.Devices.GroupDevices(0, 2, false, -1, 0);
        var er = t.Devices.EffectRackAt(0);
        var mr = t.Devices.MidiRackAt(0);
        yield return (er.GetChainName(0) == er.GetChainDeviceName(0, 0) && er.GetChainName(0).Length > 0,
            $"chain name: an Audio Effect Rack's chain takes its first device's name ({er.GetChainName(0)})");
        yield return (mr.GetChainName(0) == mr.GetChainDeviceName(0, 0) && mr.GetChainName(0).Length > 0,
            $"chain name: a MIDI Effect Rack's chain takes its first device's name ({mr.GetChainName(0)})");
    }

    // An Arp whose CC lane drives an effect, grouped into a MIDI Effect Rack: it keeps its target
    // (read through the rack chain's CC calls), and save / reload brings it back (NestedCcRoutes).
    private static IEnumerable<(bool, string)> ArpInMidiRack()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        int arp = t.Devices.AddMidiEffect(Arp);
        t.Devices.AddAudioEffectIndex(Eq8);
        int dl = t.Devices.AddAudioEffectIndex(Delay);
        t.Devices.SetMidiEffectCcDestination(arp, dl, 1);
        t.Devices.SetMidiEffectCcDepth(arp, 0.5f);
        int r = t.Devices.GroupDevices(0, 1, false, -1, 0);
        var d = t.Devices.GetRackChainMidiCcDestination(-1000, 0, 0);
        yield return (r == -1000 && d is { Device: 1, Chain: -1, Parameter: 1 } && Math.Abs(d.Value.Depth - 0.5f) < 1e-4f,
            $"arp in a rack: the grouped Arp keeps its CC target ({d})");
        // Set through the chain call: the Delay goes into an Audio Effect Rack, the Arp follows it.
        t.Devices.GroupDevices(-1, 0, false, 1, 1);
        d = t.Devices.GetRackChainMidiCcDestination(-1000, 0, 0);
        yield return (d is { Device: 1, Chain: 0, Slot: 0, Parameter: 1 },
            $"arp in a rack: grouping its target too makes the target nested ({d})");
        // Undo / redo of grouping the target put the Arp's target back and forth (shadows, no clone).
        e.History.Undo();
        var u = t.Devices.GetRackChainMidiCcDestination(-1000, 0, 0);
        e.History.Redo();
        var re = t.Devices.GetRackChainMidiCcDestination(-1000, 0, 0);
        yield return (u is { Device: 1, Chain: -1 } && re is { Device: 1, Chain: 0, Slot: 0 },
            $"arp in a rack: undo / redo of grouping its target restore the target ({u} / {re})");
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-group-arp-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>()), dir, e.Audio);
            using var x = new Nota.Engine.Engine();
            var w = ProjectService.Apply(ProjectService.Load(dir), x.Project(), dir);
            Track? xt = null;
            for (int i = 0; i < x.Tracks.Count; i++) if (x.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Instrument) xt = x.Tracks.FindById(ti.Id);
            var xd = xt!.Devices.GetRackChainMidiCcDestination(-1000, 0, 0);
            yield return (w.Count == 0 && xd is { Device: 1, Chain: 0, Slot: 0, Parameter: 1 } && Math.Abs(xd.Value.Depth - 0.5f) < 1e-4f,
                $"arp in a rack: save / reload brings the CC target back ({xd}; {string.Join("; ", w)})");
            yield return (xt.Devices.SetRackChainMidiCcDestination(-1000, 0, 0, new NestedCcDestination(0, -1, -1, 2, 1f))
                          && xt.Devices.GetRackChainMidiCcDestination(-1000, 0, 0) is { Device: 0, Chain: -1, Parameter: 2 },
                "arp in a rack: the chain call sets a track-level target");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // An Arp going into an Instrument Rack whose target stays outside: the target shifts once.
        using var ie = new Nota.Engine.Engine();
        var it = ie.Tracks.AddInstrument();
        it.Devices.SetInstrument(Volt);
        int ia = it.Devices.AddMidiEffect(Arp);
        it.Devices.AddAudioEffectIndex(Eq8);
        int idl = it.Devices.AddAudioEffectIndex(Delay);
        it.Devices.SetMidiEffectCcDestination(ia, idl, 1);
        it.Devices.GroupDevices(0, 1, true, 0, 1);   // Arp, Volt, EQ-8 in; the Delay stays at index 0
        yield return (it.Rack.GetChainMidiCount(0) == 1 && it.Devices.GetRackChainMidiCcDestination(-1, 0, 0) is { Device: 0, Chain: -1, Parameter: 1 },
            $"arp in a rack: a target left outside an Instrument Rack group shifts once ({it.Devices.GetRackChainMidiCcDestination(-1, 0, 0)})");
        // With no MIDI effects left on the track the grouped Arp's CC route still runs: its CC
        // value (0 before any note) drives the Delay param to its minimum while playing.
        float mn = it.Devices.GetAudioEffectParameterMin(0, 1), mx = it.Devices.GetAudioEffectParameterMax(0, 1);
        it.Devices.SetAudioEffectParameter(0, 1, mx);
        var pb = new float[512 * 2];
        ie.Transport.Seek(0); ie.Transport.Play();
        for (int k = 0; k < 4; k++) ie.RenderOffline(pb, 512, 44100);
        ie.Transport.Stop();
        yield return (it.Devices.MidiEffectCount == 0 && Math.Abs(it.Devices.GetAudioEffectParameter(0, 1) - mn) < 1e-4f * Math.Max(1f, mx - mn),
            $"arp in a rack: the grouped Arp still drives its target with no MIDI effects on the track ({it.Devices.GetAudioEffectParameter(0, 1):F3}, min {mn:F3})");

        // Arp and target in one Instrument Rack chain: a move inside the chain takes the target
        // along, removing the target drops it.
        using var je = new Nota.Engine.Engine();
        var jt = je.Tracks.AddInstrument();
        jt.Devices.SetInstrument(Volt);
        int ja = jt.Devices.AddMidiEffect(Arp);
        jt.Devices.AddAudioEffectIndex(Eq8);
        int jd = jt.Devices.AddAudioEffectIndex(Delay);
        jt.Devices.SetMidiEffectCcDestination(ja, jd, 1);
        jt.Devices.GroupDevices(0, 1, true, 0, 2);
        var j0 = jt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        var jer = jt.Devices.EffectRackAt(-1);
        jer.MoveChainDevice(0, 1, 0);   // the Delay before the EQ-8
        var j1 = jt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        jer.RemoveChainDevice(0, 0);    // the Delay goes
        var j2 = jt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        je.History.Undo();
        var j3 = jt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        yield return (j0 is { Chain: 0, Slot: 1 } && j1 is { Chain: 0, Slot: 0 } && j2 is { Chain: -1 } && j2.Value.Device < 0
                      && j3 is { Chain: 0, Slot: 0 },
            $"arp in a rack: edits inside the rack keep the Arp's target ({j0} → {j1} → {j2}, undo {j3})");

        // Two effects pasted before the target in one undo step: undo puts the target back
        // exactly (the routes of the step's snapshot, not the last remap's).
        using var pe = new Nota.Engine.Engine();
        var pt = pe.Tracks.AddInstrument();
        pt.Devices.SetInstrument(Volt);
        int pa = pt.Devices.AddMidiEffect(Arp);
        int pd = pt.Devices.AddAudioEffectIndex(Delay);
        pt.Devices.SetMidiEffectCcDestination(pa, pd, 1);
        pt.Devices.GroupDevices(0, 1, true, 0, 1);         // Arp, Volt, Delay in one chain
        var other = pe.Tracks.AddAudio();
        other.Devices.AddAudioEffectIndex(Eq8);
        other.Devices.AddAudioEffectIndex(Utility);
        other.Devices.CopyDevices([], false, [0, 1]);
        pt.Devices.EffectRackAt(-1).PasteChainDevices(0, -1, 0, out _, out _, out _);
        var p1 = pt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        pe.History.Undo();
        var p2 = pt.Devices.GetRackChainMidiCcDestination(-1, 0, 0);
        yield return (p1 is { Chain: 0, Slot: 2 } && p2 is { Chain: 0, Slot: 0 },
            $"arp in a rack: undo of a paste of two effects before the target restores it ({p1} → undo {p2})");

        // An Arp on a rack's own control loses it with Ungroup; undo brings it back, redo drops it
        // again (a restored snapshot without the route clears the Arp's target).
        using var ue = new Nota.Engine.Engine();
        var ut = ue.Tracks.AddInstrument();
        ut.Devices.SetInstrument(Volt);
        int ua = ut.Devices.AddMidiEffect(Arp);
        ut.Devices.AddAudioEffectIndex(Eq8);
        ut.Devices.WrapInRack(0);
        ut.Devices.SetMidiEffectCcDestination(ua, 0, 0);   // the rack itself
        ut.Devices.UngroupRack((int)DeviceFamily.Audio, 0, out _);
        int afterUngroup = ut.Devices.GetMidiEffectCcDestinationDevice(ua);
        ue.History.Undo();
        int afterUndo = ut.Devices.GetMidiEffectCcDestinationDevice(ua);
        ue.History.Redo();
        int afterRedo = ut.Devices.GetMidiEffectCcDestinationDevice(ua);
        yield return (afterUngroup < 0 && afterUndo == 0 && afterRedo < 0,
            $"arp in a rack: a target dropped by ungroup stays dropped after undo + redo ({afterUngroup} / {afterUndo} / {afterRedo})");
    }

    // Several devices pasted into a rack chain: what the chain takes, in order, one undo step.
    private static IEnumerable<(bool, string)> RackChainPaste()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        t.Devices.AddMidiEffect(Chord);
        t.Devices.AddAudioEffectIndex(Eq8);
        t.Devices.AddAudioEffectIndex(Delay);
        var a = e.Tracks.AddAudio();
        a.Devices.AddAudioEffectIndex(Utility);
        a.Devices.WrapInRack(0);   // an Audio Effect Rack holding the Utility
        t.Devices.CopyDevices([0], true, [0, 1]);
        var er = a.Devices.EffectRackAt(0);
        int n = er.PasteChainDevices(0, -1, 0, out int skipped, out int fm, out int ff);
        string kinds = string.Join(",", Enumerable.Range(0, er.GetChainDeviceCount(0)).Select(i => er.GetChainDeviceBuiltinKind(0, i)));
        yield return (n == 2 && skipped == 2 && ff == 0 && fm == -1 && kinds == $"{Eq8},{Delay},{Utility}",
            $"rack chain paste: the effects land in order, the MIDI effect and the instrument are skipped ({n}, {skipped}, {kinds})");
        e.History.Undo();
        yield return (er.GetChainDeviceCount(0) == 1, "rack chain paste: one undo takes the whole paste back");
    }

    // SC-003 for the MIDI Effect Rack and the Instrument Rack: a deterministic Sampler track
    // renders the same samples grouped and ungrouped.
    private static IEnumerable<(bool, string)> RackRenders()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_group_sine.wav");
        WavWriter.WriteSine(wav, seconds: 2.0, freq: 220, sampleRate: 44100);
        foreach (var (name, group) in new (string, Func<Track, int>)[]
                 {
                     ("MIDI Effect Rack", t => t.Devices.GroupDevices(0, 2, false, -1, 0)),
                     ("Instrument Rack", t => t.Devices.GroupDevices(0, 2, true, 0, 1)),
                 })
        {
            using var a = new Nota.Engine.Engine();
            using var b = new Nota.Engine.Engine();
            var ta = Build(a);
            _ = Build(b);
            var ba = new float[512 * 2];
            var bb = new float[512 * 2];
            a.Transport.Seek(0); a.Transport.Play(); b.Transport.Seek(0); b.Transport.Play();
            for (int i = 0; i < 8; i++) { a.RenderOffline(ba, 512, 44100); b.RenderOffline(bb, 512, 44100); }
            int r = group(ta);
            double worst = 0;
            float level = 0;
            for (int i = 0; i < 60; i++)
            {
                a.RenderOffline(ba, 512, 44100);
                b.RenderOffline(bb, 512, 44100);
                float ra = Rms(ba), rb = Rms(bb);
                level = Math.Max(level, rb);
                if (rb > 1e-4f) worst = Math.Max(worst, Math.Abs(20 * Math.Log10(Math.Max(ra, 1e-9f) / rb)));
            }
            a.Transport.Stop(); b.Transport.Stop();
            yield return (r != -2 && level > 1e-3f && worst <= 0.1,
                $"{name}: a grouped Sampler track sounds the same (worst block {worst:F3} dB, level {level:F3})");
        }

        Track Build(Nota.Engine.Engine x)
        {
            x.Transport.SetBpm(120); x.Transport.SetMetronome(false);
            var t = x.Tracks.AddSampler(wav, 60, false);
            t.Devices.AddMidiEffect(Chord);
            t.Devices.AddMidiEffect(Scale);
            t.Devices.AddAudioEffectIndex(Eq8);
            int clip = t.Clips.AddMidi(0.0, 8.0);
            t.Clips.SetNotes(clip, [new MidiNote(60, 0.0, 6.0, 0.9f), new MidiNote(64, 0.0, 6.0, 0.7f)]);
            return t;
        }
    }

    private static bool Same(float a, float b) => Math.Abs(a - b) <= 1e-4f * Math.Max(1f, Math.Abs(a));

    private static string Chain(Track t)
    {
        var k = new int[t.Devices.AudioEffectCount];
        for (int i = 0; i < k.Length; i++) k[i] = t.Devices.GetAudioEffectBuiltinKind(i);
        return string.Join(",", k);
    }

    private static string RackChain(Track t, int rack)
    {
        var er = t.Devices.EffectRackAt(rack);
        var k = new int[er.GetChainDeviceCount(0)];
        for (int i = 0; i < k.Length; i++) k[i] = er.GetChainDeviceBuiltinKind(0, i);
        return string.Join(",", k);
    }

    private static string Midi(Track t)
    {
        var k = new int[t.Devices.MidiEffectCount];
        for (int i = 0; i < k.Length; i++) k[i] = t.Devices.GetMidiEffectKind(i);
        return string.Join(",", k);
    }

    private static float Rms(float[] b)
    {
        double a = 0;
        foreach (var v in b) a += v * v;
        return (float)Math.Sqrt(a / b.Length);
    }

    // An audio track playing a steady two-tone through EQ-8, Compressor, Utility and Delay:
    // deterministic, so two engines render the same samples.
    private static Track SteadyChain(Nota.Engine.Engine e)
    {
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        var t = e.Tracks.AddAudio();
        const int frames = 44100 * 4;
        var pcm = new float[frames * 2];
        for (int i = 0; i < frames; i++)
            pcm[2 * i] = pcm[2 * i + 1] = 0.3f * MathF.Sin(2 * MathF.PI * 220 * i / 44100f) + 0.2f * MathF.Sin(2 * MathF.PI * 1330 * i / 44100f);
        t.PasteAudioFrames(pcm, frames, 0.0, "tone");
        t.Devices.AddAudioEffectIndex(Eq8);
        int c = t.Devices.AddAudioEffectIndex(Compressor);
        t.Devices.SetAudioEffectParameter(c, 0, -24f);
        t.Devices.AddAudioEffectIndex(Utility);
        int d = t.Devices.AddAudioEffectIndex(Delay);
        t.Devices.SetAudioEffectParameter(d, 1, t.Devices.GetAudioEffectParameterMin(d, 1) + 0.4f * (t.Devices.GetAudioEffectParameterMax(d, 1) - t.Devices.GetAudioEffectParameterMin(d, 1)));
        return t;
    }

    private static IEnumerable<(bool, string)> AudioGroup()
    {
        using var a = new Nota.Engine.Engine();
        using var b = new Nota.Engine.Engine();
        var ta = SteadyChain(a);
        _ = SteadyChain(b);
        var ba = new float[512 * 2];
        var bb = new float[512 * 2];
        a.Transport.Seek(0); a.Transport.Play(); b.Transport.Seek(0); b.Transport.Play();
        for (int i = 0; i < 20; i++) { a.RenderOffline(ba, 512, 44100); b.RenderOffline(bb, 512, 44100); }
        int r = ta.Devices.GroupDevices(-1, 0, false, 1, 3);
        yield return (r == 1 && Chain(ta) == $"{Eq8},{AudioRack}" && RackChain(ta, 1) == $"{Compressor},{Utility},{Delay}"
                      && Same(ta.Devices.EffectRackAt(1).GetChainDeviceParameter(0, 0, 0), -24f),
            $"group: Compressor..Delay become one Audio Effect Rack in place, in order, with their settings ({Chain(ta)} / {RackChain(ta, 1)})");
        double worst = 0;
        float maxDiff = 0;
        for (int i = 0; i < 40; i++)
        {
            a.RenderOffline(ba, 512, 44100);
            b.RenderOffline(bb, 512, 44100);
            float ra = Rms(ba), rb = Rms(bb);
            if (rb > 1e-5f) worst = Math.Max(worst, Math.Abs(20 * Math.Log10(ra / rb)));
            for (int s = 0; s < ba.Length; s++) maxDiff = Math.Max(maxDiff, Math.Abs(ba[s] - bb[s]));
        }
        a.Transport.Stop(); b.Transport.Stop();
        yield return (worst <= 0.1 && Rms(bb) > 1e-3f, $"group: the track sounds the same after grouping (worst block {worst:F3} dB, max sample diff {maxDiff:E1})");

        yield return (a.History.Undo() && Chain(ta) == $"{Eq8},{Compressor},{Utility},{Delay}" && Same(ta.Devices.GetAudioEffectParameter(1, 0), -24f),
            "group: one undo restores the four devices");
        a.History.Redo();
        int n = ta.Devices.UngroupRack((int)DeviceFamily.Audio, 1, out int dropped);
        yield return (n == 3 && Chain(ta) == $"{Eq8},{Compressor},{Utility},{Delay}" && dropped == (int)UngroupDropped.None,
            $"ungroup: the chain's devices come back in place ({Chain(ta)}, {dropped})");
        yield return (a.History.Undo() && Chain(ta) == $"{Eq8},{AudioRack}", "ungroup: one undo brings the rack back");
        yield return (ta.Devices.WrapInRack(0) == 0 && Chain(ta) == $"{AudioRack},{AudioRack}", "wrap: ⌘G on one device is a one-device group");
    }

    private static IEnumerable<(bool, string)> Refusals()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        t.Devices.AddMidiEffect(Arp);
        t.Devices.AddAudioEffectIndex(Eq8);
        t.Devices.AddAudioEffectIndex(Reverb);
        string before = Chain(t);
        yield return (t.Devices.GroupDevices(0, 1, false, 0, 1) == (int)GroupRefusal.NotContiguous && Chain(t) == before && Midi(t) == $"{Arp}",
            "refused: MIDI and audio effects without the instrument");
        yield return (t.Devices.GroupDevices(-1, 0, true, 1, 1) == (int)GroupRefusal.NotContiguous, "refused: an audio run that doesn't start at the instrument");
        yield return (t.Devices.GroupDevices(-1, 0, false, 1, 5) == (int)GroupRefusal.BadRun, "refused: a run past the end");
        t.Devices.GroupDevices(-1, 0, false, 1, 1);   // Reverb into a rack
        yield return (t.Devices.GroupDevices(-1, 0, false, 0, 2) == (int)GroupRefusal.RackInRun && Chain(t) == $"{Eq8},{AudioRack}",
            "refused: a rack inside the run");
        t.Devices.EffectRackAt(1).AddChain(-1);
        yield return (t.Devices.UngroupRack((int)DeviceFamily.Audio, 1, out _) == (int)UngroupRefusal.SeveralChains, "refused: ungroup of a rack with two chains");
        yield return (t.Devices.UngroupRack((int)DeviceFamily.Audio, 0, out _) == (int)UngroupRefusal.NotARack, "refused: ungroup of a device that isn't a rack");
        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        yield return (rack.Devices.GroupDevices(-1, 0, true, -1, 0) == (int)GroupRefusal.InstrumentCantNest, "refused: an Instrument Rack into an Instrument Rack");
        var drums = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        yield return (drums.Devices.UngroupRack((int)DeviceFamily.Instrument, 0, out _) == (int)UngroupRefusal.DrumRack, "refused: ungroup of a Drum Rack");
        var audio = e.Tracks.AddAudio();
        yield return (audio.Devices.GroupDevices(-1, 0, true, -1, 0) == (int)GroupRefusal.NotInstrumentTrack, "refused: the instrument of an audio track");
    }

    // Lanes, CV links, an Arp's CC target and a sidechain key on grouped devices follow them.
    private static IEnumerable<(bool, string)> LinksFollow()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        var src = e.Tracks.AddAudio();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        int arp = t.Devices.AddMidiEffect(Arp);
        t.Devices.AddAudioEffectIndex(Eq8);                       // 0
        int dl = t.Devices.AddAudioEffectIndex(Delay);            // 1
        int rv = t.Devices.AddAudioEffectIndex(Reverb);           // 2
        int cp = t.Devices.AddAudioEffectIndex(Compressor);       // 3
        t.Devices.AddAudioEffectIndex(Utility);                   // 4 (after the run)
        const int lanePar = 1;
        float lo = t.Devices.GetAudioEffectParameterMin(dl, lanePar), hi = t.Devices.GetAudioEffectParameterMax(dl, lanePar);
        float v = lo + 0.73f * (hi - lo);
        int lane = t.Automation.Add(AutomationTarget.DeviceParameter, dl, lanePar);
        t.Automation.SetPoints(lane, [new AutomationPoint(0, v), new AutomationPoint(16, v)]);
        int utilLane = t.Automation.Add(AutomationTarget.DeviceParameter, 4, 0);
        t.Automation.SetPoints(utilLane, [new AutomationPoint(0, t.Devices.GetAudioEffectParameterMin(4, 0))]);
        int mod = t.Modulation.AddId(ModulatorKind.Lfo);
        int link = t.Modulation.AddCvLinkToTarget(mod, 0, t.Id, rv, 0);
        t.Devices.SetMidiEffectCcDestination(arp, dl, 0);
        t.Devices.SetAudioEffectSidechainSource(cp, src.Id);

        int r = t.Devices.GroupDevices(-1, 0, false, 1, 3);
        t.Automation.TryGetInfo(lane, out var li);
        t.Automation.TryGetPath(lane, out int lChain, out int lSlot);
        yield return (r == 1 && li.DeviceIndex == 1 && (lChain, lSlot) == (0, 0),
            $"links: the Delay's lane points into the rack (device {li.DeviceIndex}, path {(lChain, lSlot)})");
        t.Automation.TryGetInfo(utilLane, out var uli);
        t.Automation.TryGetPath(utilLane, out int uChain, out int uSlot);
        yield return (uli.DeviceIndex == 2 && (uChain, uSlot) == (-1, -1),
            $"links: the Utility's lane after the run shifts with it (device {uli.DeviceIndex})");
        var cvp = t.Modulation.GetCvLinkPath(link);
        yield return (t.Modulation.GetCvLinkDevice(link) == 1 && cvp.TargetChain == 0 && cvp.TargetSlot == 1,
            $"links: the LFO's CV link targets the Reverb in the rack ({t.Modulation.GetCvLinkDevice(link)}, {cvp})");
        var rack = t.Devices.EffectRackAt(1);
        float rlo = rack.GetChainDeviceParameterMin(0, 1, 0), rhi = rack.GetChainDeviceParameterMax(0, 1, 0);
        float knob = rlo + 0.42f * (rhi - rlo);
        rack.SetChainDeviceParameter(0, 1, 0, knob);
        yield return (Same(t.Modulation.GetCvLinkBase(link), knob),
            $"links: turning the grouped Reverb's knob moves its CV link's base ({t.Modulation.GetCvLinkBase(link):F3}, knob {knob:F3})");
        yield return (t.Devices.GetMidiEffectCcDestinationDevice(arp) == 1 && t.Devices.GetMidiEffectCcDestinationPath(arp) == (0, 0),
            $"links: the Arp's CC lane drives the Delay in the rack ({t.Devices.GetMidiEffectCcDestinationDevice(arp)}, {t.Devices.GetMidiEffectCcDestinationPath(arp)})");
        yield return (t.Devices.GetRackChainSidechain(1, 0, 2) is { SourceTrack: var s } && s == src.Id,
            "links: the Compressor in the rack keeps its sidechain key");

        // The lane still drives the Delay: write the other value into it, play, read it back.
        t.Devices.SetMidiEffectCcDestination(arp, -1, -1);   // the Arp would drive the same param
        rack.SetChainDeviceParameter(0, 0, lanePar, lo);
        var buf = new float[512 * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int i = 0; i < 4; i++) e.RenderOffline(buf, 512, 44100);
        e.Transport.Stop();
        yield return (Same(rack.GetChainDeviceParameter(0, 0, lanePar), v),
            $"links: the nested lane plays (Delay param {rack.GetChainDeviceParameter(0, 0, lanePar):F3}, lane {v:F3})");
        t.Devices.SetMidiEffectCcDestination(arp, 1, 0);   // a live setting, not an undo step: put it back by hand
        t.Devices.SetMidiEffectCcDestinationPath(arp, 0, 0);

        // An edit inside the rack: the Delay moves to the end of its chain, its lane follows.
        rack.MoveChainDevice(0, 0, 2);
        t.Automation.TryGetPath(lane, out lChain, out lSlot);
        yield return ((lChain, lSlot) == (0, 2) && t.Modulation.GetCvLinkPath(link).TargetSlot == 0,
            $"links: a move inside the rack takes the lane along ({(lChain, lSlot)}, CV slot {t.Modulation.GetCvLinkPath(link).TargetSlot})");
        e.History.Undo();
        t.Automation.TryGetPath(lane, out lChain, out lSlot);
        yield return ((lChain, lSlot) == (0, 0), $"links: undo of the move puts the lane back ({(lChain, lSlot)})");

        // Save and reload: the nested references come back.
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-group-" + Guid.NewGuid().ToString("N") + ".nota");
        var transport = new TransportState(120.0, 1.0, false, false);
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), dir, e.Audio);
            using var d = new Nota.Engine.Engine();
            var w = ProjectService.Apply(ProjectService.Load(dir), d.Project(), dir);
            Track? dt = null, ds = null;
            for (int i = 0; i < d.Tracks.Count; i++)
                if (d.Tracks.TryGetSnapshot(i, out var ti) && d.Tracks.FindById(ti.Id) is { } tr)
                {
                    if (ti.Kind == TrackKind.Instrument) dt = tr;
                    else if (ds is null) ds = tr;
                }
            int dLane = -1, dLink = dt!.Modulation.CvLinkCount - 1;
            for (int l = 0; l < dt.Automation.Count; l++)
                if (dt.Automation.TryGetPath(l, out int c, out _) && c >= 0) dLane = l;
            dt.Automation.TryGetPath(dLane, out int dc, out int dsl);
            yield return (w.Count == 0 && dLane >= 0 && (dc, dsl) == (0, 0) && Chain(dt) == $"{Eq8},{AudioRack},{Utility}",
                $"reload: the nested lane comes back ({w.Count} warnings: {string.Join("; ", w)})");
            yield return (dLink >= 0 && dt.Modulation.GetCvLinkPath(dLink).TargetChain == 0 && dt.Modulation.GetCvLinkPath(dLink).TargetSlot == 1,
                "reload: the CV link into the rack comes back");
            yield return (dt.Devices.GetMidiEffectCcDestinationPath(0) == (0, 0) && dt.Devices.GetMidiEffectCcDestinationDevice(0) == 1, "reload: the Arp's CC target in the rack comes back");
            yield return (dt.Devices.GetRackChainSidechain(1, 0, 2) is { SourceTrack: var s2 } && s2 == ds!.Id, "reload: the keyed Compressor's source comes back");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // Ungroup: everything back at track level, in place.
        int n = t.Devices.UngroupRack((int)DeviceFamily.Audio, 1, out _);
        t.Automation.TryGetInfo(lane, out li);
        t.Automation.TryGetPath(lane, out lChain, out lSlot);
        t.Automation.TryGetInfo(utilLane, out uli);
        yield return (n == 3 && Chain(t) == $"{Eq8},{Delay},{Reverb},{Compressor},{Utility}" && (lChain, lSlot) == (-1, -1)
                      && li.DeviceIndex == 1 && uli.DeviceIndex == 4,
            $"ungroup: lanes return to the track's devices ({li.DeviceIndex}, {uli.DeviceIndex})");
        yield return (t.Modulation.GetCvLinkDevice(link) == 2 && t.Modulation.GetCvLinkPath(link).TargetChain == -1 && t.Devices.GetMidiEffectCcDestinationDevice(arp) == 1
                      && t.Devices.GetMidiEffectCcDestinationPath(arp) == (-1, -1) && t.Devices.GetAudioEffectSidechainSource(3) == src.Id,
            "ungroup: the CV link, the Arp's CC target and the key return too");
        bool undone = e.History.Undo();
        t.Automation.TryGetPath(lane, out lChain, out lSlot);
        yield return (undone && (lChain, lSlot) == (0, 0) && Chain(t) == $"{Eq8},{AudioRack},{Utility}",
            "undo: ungroup steps back to the rack with its lanes inside");
    }

    private static IEnumerable<(bool, string)> InstrumentGroup()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        t.Devices.AddMidiEffect(Chord);
        t.Devices.AddMidiEffect(Scale);
        t.Devices.AddAudioEffectIndex(Eq8);
        t.Devices.AddAudioEffectIndex(Reverb);
        int lane = t.Automation.Add(AutomationTarget.DeviceParameter, 0, 1);
        int clip = t.Clips.AddMidi(0.0, 8.0);
        t.Clips.SetNotes(clip, [new MidiNote(57, 0.0, 8.0, 0.9f)]);
        var buf = new float[512 * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int i = 0; i < 40; i++) e.RenderOffline(buf, 512, 44100);
        float before = Rms(buf);
        // Scale (the last MIDI effect), the instrument and the EQ-8 (the first audio effect).
        int r = t.Devices.GroupDevices(1, 1, true, 0, 1);
        e.RenderOffline(buf, 512, 44100);
        float after = Rms(buf);
        e.Transport.Stop();
        var ir = t.Rack;
        var er = t.Devices.EffectRackAt(-1);
        yield return (r == -1 && t.Devices.InstrumentKind == 3 && ir.ChainCount == 1 && ir.GetChainMidiCount(0) == 1
                      && ir.GetChainMidiKind(0, 0) == Scale && ir.GetChainInstrumentKind(0) == Volt
                      && er.GetChainDeviceCount(0) == 1 && er.GetChainDeviceBuiltinKind(0, 0) == Eq8
                      && Midi(t) == $"{Chord}" && Chain(t) == $"{Reverb}",
            $"instrument group: an Instrument Rack whose chain is Scale → Volt → EQ-8; Chord and Reverb stay around it ({Midi(t)} / {Chain(t)})");
        double db = before > 1e-5f && after > 1e-5f ? 20 * Math.Log10(after / before) : 99;
        yield return (Math.Abs(db) < 1.5, $"instrument group: the held note plays on through the edit ({db:+0.00;-0.00} dB)");
        t.Automation.TryGetInfo(lane, out var li);
        t.Automation.TryGetPath(lane, out int lChain, out int lSlot);
        yield return (li.DeviceIndex == -1 && (lChain, lSlot) == (0, 0),
            "instrument group: the EQ-8's lane points into the Instrument Rack's chain");
        int n = t.Devices.UngroupRack((int)DeviceFamily.Instrument, 0, out _);
        t.Automation.TryGetInfo(lane, out li);
        t.Automation.TryGetPath(lane, out lChain, out lSlot);
        yield return (n == 3 && t.Devices.InstrumentKind == Volt && Midi(t) == $"{Chord},{Scale}" && Chain(t) == $"{Eq8},{Reverb}"
                      && li.DeviceIndex == 0 && (lChain, lSlot) == (-1, -1),
            $"instrument ungroup: MIDI effects after the track's, the instrument back, effects before the track's ({Midi(t)} / {Chain(t)})");
        yield return (e.History.Undo() && t.Devices.InstrumentKind == 3 && e.History.Undo() && t.Devices.InstrumentKind == Volt && Chain(t) == $"{Eq8},{Reverb}",
            "instrument group: undo steps back through ungroup and group");
    }

    private static IEnumerable<(bool, string)> MidiGroup()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(Volt);
        t.Devices.AddMidiEffect(Chord);
        t.Devices.AddMidiEffect(Scale);
        t.Devices.AddMidiEffect(Arp);
        int r = t.Devices.GroupDevices(0, 3, false, -1, 0);
        var mr = t.Devices.MidiRackAt(0);
        yield return (r == -1000 && Midi(t) == $"{MidiRackKind}" && mr.ChainCount == 1 && mr.GetChainDeviceCount(0) == 3
                      && mr.GetChainDeviceKind(0, 2) == Arp,
            $"MIDI group: Chord, Scale, Arp become one MIDI Effect Rack ({Midi(t)})");
        int n = t.Devices.UngroupRack((int)DeviceFamily.Midi, 0, out _);
        yield return (n == 3 && Midi(t) == $"{Chord},{Scale},{Arp}", $"MIDI ungroup: the three come back in order ({Midi(t)})");
    }

    private static IEnumerable<(bool, string)> Clipboard()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddInstrument();
        a.Devices.SetInstrument(Volt);
        a.Devices.AddMidiEffect(Chord);
        a.Devices.AddAudioEffectIndex(Eq8);
        a.Devices.AddAudioEffectIndex(Delay);
        a.Devices.AddAudioEffectIndex(Reverb);
        a.Devices.SetAudioEffectParameter(2, 1, a.Devices.GetAudioEffectParameterMin(2, 1) + 0.61f * (a.Devices.GetAudioEffectParameterMax(2, 1) - a.Devices.GetAudioEffectParameterMin(2, 1)));
        var b = e.Tracks.AddInstrument();
        b.Devices.SetInstrument(0);
        b.Devices.AddAudioEffectIndex(Utility);
        yield return (a.Devices.CopyDevices([0], false, [0, 2]) == 3 && a.Devices.DeviceClipboardKind == 4 && a.Devices.DeviceClipboardCount == 3,
            "clipboard: Chord, EQ-8 and Reverb copied together");
        int n = b.Devices.PasteDevices(-1, 0, out int skipped);
        yield return (n == 3 && skipped == 0 && Chain(b) == $"{Eq8},{Reverb},{Utility}" && Midi(b) == $"{Chord}"
                      && Same(b.Devices.GetAudioEffectParameter(1, 1), a.Devices.GetAudioEffectParameter(2, 1)),
            $"clipboard: pasted in order into their sections, settings kept ({Chain(b)} / {Midi(b)})");
        yield return (e.History.Undo() && Chain(b) == $"{Utility}" && Midi(b) == "", "clipboard: one undo takes the whole paste back");
        var audio = e.Tracks.AddAudio();
        n = audio.Devices.PasteDevices(-1, -1, out skipped);
        yield return (n == 2 && skipped == 1 && Chain(audio) == $"{Eq8},{Reverb}", $"clipboard: an audio track takes the effects and skips the MIDI effect ({n}, {skipped})");
        yield return (a.Devices.CopyDevices([0], true, [1]) == 3, "clipboard: the instrument copies with its effects");
        b.Devices.PasteDevices(-1, -1, out _);
        yield return (b.Devices.InstrumentKind == Volt && Midi(b) == $"{Chord}" && Chain(b) == $"{Utility},{Delay}",
            $"clipboard: pasting it replaces the target's instrument and adds the effects ({b.Devices.InstrumentKind} / {Chain(b)})");
        yield return (e.History.Undo() && b.Devices.InstrumentKind == 0 && Chain(b) == $"{Utility}", "clipboard: one undo restores the target's instrument");
    }
}
