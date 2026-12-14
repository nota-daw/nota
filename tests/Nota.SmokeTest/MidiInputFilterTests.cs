// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Several instrument tracks recording at once, each through its own MIDI input (specs/086,
// #528): a track on All inputs takes every device and the computer keyboard, a track on one
// device and channel takes only that; linked group tracks record the same notes in one undo
// step; the pick survives save and load, and a device that isn't connected sends nothing.
// Driven without hardware: messages pushed as if a source sent them.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class MidiInputFilterTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0; // frames per beat at 120 BPM
    private const int Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in FilterPerTrack()) yield return r;
        foreach (var r in InputChangedWhileHeld()) yield return r;
        foreach (var r in OtherInputKeepsHeld()) yield return r;
        foreach (var r in LinkedGroupRecordsBoth()) yield return r;
        foreach (var r in OverdubPerTrack()) yield return r;
        foreach (var r in SavedAndDisconnected()) yield return r;
        foreach (var r in SessionSlotsTogether()) yield return r;
        foreach (var r in SessionSlotsRetry()) yield return r;
        foreach (var r in SessionFirstSlotStops()) yield return r;
        foreach (var r in PedalSeedsItsOwnTrack()) yield return r;
        foreach (var r in SharedPedalRecordsAsHeard()) yield return r;
        foreach (var r in RemovedPedalOwnerLeavesTheTake()) yield return r;
        foreach (var r in SessionSceneInsertFollows()) yield return r;
        foreach (var r in SeventeenthPortNeverShares()) yield return r;
        foreach (var r in TwoPortsTheirOwnChannels()) yield return r;
        foreach (var r in ChannelSetOnOnePort()) yield return r;
        foreach (var r in DisabledPortReleasesOnlyItsNotes()) yield return r;
        foreach (var r in RemovedChannelReleasesNoteAndPedal()) yield return r;
        foreach (var r in SameKeyFromTwoPorts()) yield return r;
        foreach (var r in LegacyPicksAndProjects()) yield return r;
        foreach (var r in InputChangeUndoes()) yield return r;
    }

    // FR-022: an input change is one undo step, and redo puts it back.
    private static IEnumerable<(bool, string)> InputChangeUndoes()
    {
        using var e = Engine();
        e.Midi.AddTestPort("A");
        var t = Instrument(e);
        e.History.Clear();
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3, 7))));
        bool set = !t.GetMidiInputs().AllInputs;
        e.History.Undo();
        bool undone = t.GetMidiInputs().AllInputs;
        e.History.Redo();
        var redone = t.GetMidiInputs();
        yield return (set && undone && !redone.AllInputs && redone.Routes[0].Channels == Ch(3, 7), "a MIDI input change undoes and redoes as one step");
    }

    // ---- specs/115 US2: ports and channel sets --------------------------------------------------

    private static List<Track> Instruments(Nota.Engine.Engine e)
    {
        var list = new List<Track>();
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Instrument && e.Tracks.FindById(ti.Id) is { } tr) list.Add(tr);
        return list;
    }

    private static ushort Ch(params int[] channels) => TrackMidiRoute.Mask(channels);

    private static TrackMidiRoute[] Ports(params (string Port, ushort Channels)[] routes) =>
        routes.Select(r => new TrackMidiRoute("test:" + r.Port, r.Channels, r.Port)).ToArray();

    // A note on test port `source`, channel 1-16.
    private static void On(Nota.Engine.Engine e, int source, int channel, int pitch) => e.Midi.TryInjectTestMessage(source, new byte[] { (byte)(0x90 | (channel - 1)), (byte)pitch, 100 });
    private static void Off(Nota.Engine.Engine e, int source, int channel, int pitch) => e.Midi.TryInjectTestMessage(source, new byte[] { (byte)(0x80 | (channel - 1)), (byte)pitch, 0 });
    private static void Tap(Nota.Engine.Engine e, int source, int channel, int pitch)
    {
        On(e, source, channel, pitch);
        Beats(e, 0.25);
        Off(e, source, channel, pitch);
        Beats(e, 0.1);
    }

    // An External MIDI track whose instrument-level events land on test output `outPort`: what
    // the track plays, Note Off by Note Off.
    private static Track Listener(Nota.Engine.Engine e, string outPort)
    {
        e.Midi.AddTestPort(outPort);
        var t = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        t.SetExternalMidi("test:" + outPort, 1);
        return t;
    }

    private static List<byte[]> Sent(Nota.Engine.Engine e, string outPort) => e.Midi.ReadTestOutput(outPort).Select(m => m.Bytes).ToList();
    private static bool HasOff(List<byte[]> m, int pitch) => m.Any(b => (b[0] & 0xF0) == 0x80 && b.Length > 1 && b[1] == pitch);

    // Story 2 #1: Port A channel 3 and Port B channel 7 on one track, in one take; A on 7 and port
    // C are not its.
    private static IEnumerable<(bool, string)> TwoPortsTheirOwnChannels()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("A"), b = e.Midi.AddTestPort("B"), c = e.Midi.AddTestPort("C");
        var t = Instrument(e);
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3)), ("B", Ch(7))));
        t.SetArmed(true);
        Record(e, () =>
        {
            Tap(e, a, 3, 60);
            Tap(e, b, 7, 62);
            Tap(e, a, 7, 64);
            Tap(e, c, 3, 65);
        });
        var got = Pitches(t);
        yield return (got.SequenceEqual([60, 62]), $"ports A ch 3 + B ch 7: both record into one take, A ch 7 and port C don't ({string.Join(",", got)})");
        var back = t.GetMidiInputs();
        yield return (!back.AllInputs && back.Routes.Count == 2 && back.Routes[0].Channels == Ch(3) && back.Routes[1].Channels == Ch(7),
            "…and the list reads back as set");
    }

    // Story 2 #2: one port on channels 3, 7 and 11 records exactly what it monitors.
    private static IEnumerable<(bool, string)> ChannelSetOnOnePort()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("A");
        var t = Instrument(e);
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3, 7, 11))));
        t.SetArmed(true);
        var mon = Listener(e, "Out");
        mon.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3, 7, 11))));
        mon.SetArmed(true);
        Record(e, () =>
        {
            Tap(e, a, 3, 60);
            Tap(e, a, 4, 61);
            Tap(e, a, 7, 62);
            Tap(e, a, 11, 63);
        });
        var got = Pitches(t);
        var heard = Sent(e, "Out").Where(m => (m[0] & 0xF0) == 0x90 && m[2] > 0).Select(m => (int)m[1]).OrderBy(p => p).ToList();
        yield return (got.SequenceEqual([60, 62, 63]) && heard.SequenceEqual(got),
            $"channels 3, 7, 11 on one port: monitored and recorded alike, channel 4 left out ({string.Join(",", got)} / {string.Join(",", heard)})");
    }

    // Story 2 #3: A and B held, A taken off the list: A's note ends, B's keeps sounding.
    private static IEnumerable<(bool, string)> DisabledPortReleasesOnlyItsNotes()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("A"), b = e.Midi.AddTestPort("B");
        var t = Listener(e, "Out");
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3)), ("B", Ch(7))));
        t.SetArmed(true);
        Beats(e, 0.1);
        On(e, a, 3, 60);
        On(e, b, 7, 64);
        Beats(e, 0.5);
        Sent(e, "Out");
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("B", Ch(7))));
        Beats(e, 0.5);
        var m = Sent(e, "Out");
        yield return (HasOff(m, 60) && !HasOff(m, 64), $"Port A taken off while A and B hold notes: A's ends, B's keeps sounding ({string.Join(" ", m.Select(Convert.ToHexString))})");
        Off(e, b, 7, 64);
        Off(e, a, 3, 60);
        Beats(e, 0.25);
        m = Sent(e, "Out");
        yield return (HasOff(m, 64) && !HasOff(m, 60), "…B's ends with its key; A's late key-up sends nothing twice");
    }

    // Story 2 #4: channels 7 and 11 held with the pedal down on 7; channel 7 removed: its note and
    // the pedal let go, 11 keeps sounding, another track's note on channel 7 is untouched.
    private static IEnumerable<(bool, string)> RemovedChannelReleasesNoteAndPedal()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("A");
        var t = Listener(e, "Out");
        var other = Listener(e, "Other");
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(7, 11))));
        other.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(7))));
        t.SetArmed(true);
        other.SetArmed(true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(a, new byte[] { 0xB6, 64, 127 }); // sustain down on channel 7
        On(e, a, 7, 60);
        On(e, a, 11, 64);
        Beats(e, 0.5);
        Sent(e, "Out");
        Sent(e, "Other");
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(11))));
        Beats(e, 0.5);
        var m = Sent(e, "Out");
        var o = Sent(e, "Other");
        bool pedalUp = m.Any(b => b.Length == 3 && (b[0] & 0xF0) == 0xB0 && b[1] == 64 && b[2] == 0);
        yield return (HasOff(m, 60) && pedalUp && !HasOff(m, 64), $"channel 7 removed while 7 and 11 hold: 7's note and pedal let go, 11 keeps sounding ({string.Join(" ", m.Select(Convert.ToHexString))})");
        yield return (!HasOff(o, 60), "…another track's note on channel 7 is untouched");
        e.Midi.TryInjectTestMessage(a, new byte[] { 0xB6, 64, 0 });
        Off(e, a, 7, 60);
        Off(e, a, 11, 64);
        Beats(e, 0.25);
    }

    // Edge case: the same key from two listed ports sounds once and ends with the last to let go.
    private static IEnumerable<(bool, string)> SameKeyFromTwoPorts()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("A"), b = e.Midi.AddTestPort("B");
        var t = Listener(e, "Out");
        t.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3)), ("B", Ch(7))));
        t.SetArmed(true);
        Beats(e, 0.1);
        On(e, a, 3, 60);
        Beats(e, 0.25);
        On(e, b, 7, 60);
        Beats(e, 0.25);
        Off(e, a, 3, 60);
        Beats(e, 0.25);
        var first = Sent(e, "Out");
        Off(e, b, 7, 60);
        Beats(e, 0.25);
        var last = Sent(e, "Out");
        int ons = first.Count(x => (x[0] & 0xF0) == 0x90 && x[2] > 0);
        yield return (ons == 1 && !HasOff(first, 60) && HasOff(last, 60),
            $"the same key from two ports sounds once and ends with the last to let go ({ons} on, then {string.Join(" ", last.Select(Convert.ToHexString))})");
    }

    // FR-001, SC-008: the specs/086 picks behave as before, and a v35 project loads unchanged; a
    // list survives save and load.
    private static IEnumerable<(bool, string)> LegacyPicksAndProjects()
    {
        using var e = Engine();
        e.Midi.AddTestPort("A");
        var t = Instrument(e); var all = Instrument(e); var multi = Instrument(e);
        t.SetMidiInput("test:A", 3);
        var l = t.GetMidiInputs();
        yield return (!l.AllInputs && l.Routes.Count == 1 && l.Routes[0].Uid == "test:A" && l.Routes[0].Channels == Ch(3) && t.GetMidiInput().Channel == 3,
            "a device and a channel (specs/086) is a one-port list on that channel");
        all.SetMidiInput(null, 5);
        var la = all.GetMidiInputs();
        yield return (la.AllInputs && la.AllChannels == Ch(5) && all.GetMidiInput() is { Uid: null, Channel: 5 }, "All inputs on one channel stays All inputs");
        multi.SetMidiInputs(false, TrackMidiRoute.AllChannels, Ports(("A", Ch(3, 7)), ("Gone", Ch(9))));
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-midi-inputs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            using (var back = Engine())
            {
                ProjectService.Apply(ProjectService.Load(dir), back.Project(), dir);
                var tracks = Instruments(back);
                var m = tracks[2].GetMidiInputs();
                yield return (!m.AllInputs && m.Routes.Count == 2 && m.Routes[0].Channels == Ch(3, 7) && m.Routes[1].Uid == "test:Gone"
                              && m.Routes[1].Name == "Gone",
                    "a port list survives save and load, a missing port kept by its saved name");
            }
            // The same project as v35 wrote it: no list, only the specs/086 fields.
            string json = Path.Combine(dir, "project.json");
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(json))!.AsObject();
            root["formatVersion"] = 35;
            foreach (var tr in root["tracks"]!.AsArray()) tr!.AsObject().Remove("midiInputs");
            File.WriteAllText(json, root.ToJsonString());
            using (var old = Engine())
            {
                ProjectService.Apply(ProjectService.Load(dir), old.Project(), dir);
                var tracks = Instruments(old);
                var a0 = tracks[0].GetMidiInput();
                var a1 = tracks[1].GetMidiInput();
                yield return (a0.Uid == "test:A" && a0.Channel == 3 && a1.Uid is null && a1.Channel == 5,
                    $"a v35 project's MIDI inputs load unchanged ({a0.Uid} ch {a0.Channel}; {a1.Uid ?? "All"} ch {a1.Channel})");
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // #1011 (specs/115 R7): past 16 enabled inputs a port gets no source index instead of sharing
    // the last one, so a track listening to input 16 can never hear input 17.
    private static IEnumerable<(bool, string)> SeventeenthPortNeverShares()
    {
        int st = MidiIo.RunIndexSelfTest(17);
        yield return (st == 0, $"#1011: 17 enabled inputs → 16 distinct indices, the 17th over the limit (self-test {st})");
        yield return (MidiIo.RunIndexSelfTest(40) == 0, "#1011: …and every later one too");
        using var e = Engine();
        var sources = new List<int>();
        for (int i = 0; i < 17; i++) sources.Add(e.Midi.AddTestPort($"limit-{i}"));
        bool distinct = sources.Take(16).Distinct().Count() == 16 && sources.Take(16).All(s => s >= 0);
        yield return (distinct && sources[16] == -1,
            $"#1011: the 17th port gets no source rather than another port's ({string.Join(",", sources)})");
        var t = Instrument(e);
        t.SetMidiInputSource(sources[15], 0);
        t.SetArmed(true);
        Record(e, () =>
        {
            e.Midi.TryInjectTestMessage(sources[16], new byte[] { 0x90, 70, 100 }); // nothing to inject into
            Beats(e, 0.25);
            e.Midi.TryInjectTestMessage(sources[16], new byte[] { 0x80, 70, 0 });
            HwTap(e, sources[15], 0, 72);
        });
        var got = Pitches(t);
        yield return (got.SequenceEqual([72]), $"#1011: a track on input 16 records only input 16 ({string.Join(",", got)})");
    }

    private static Nota.Engine.Engine Engine()
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        return e;
    }

    private static Track Instrument(Nota.Engine.Engine e)
    {
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(0);
        return t;
    }

    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }

    // A hardware note: on, held, off (channel 0-15).
    private static void HwTap(Nota.Engine.Engine e, int source, int channel, int pitch)
    {
        e.Midi.PushTestMessage(source, 0x90, channel, pitch, 100);
        Beats(e, 0.25);
        e.Midi.PushTestMessage(source, 0x80, channel, pitch, 0);
        Beats(e, 0.1);
    }

    private static void KeyTap(Nota.Engine.Engine e, int pitch)
    {
        e.Midi.NoteOn(pitch, 0.8f);
        Beats(e, 0.25);
        e.Midi.NoteOff(pitch);
        Beats(e, 0.1);
    }

    private static List<int> Pitches(Track track)
    {
        var all = new List<int>();
        for (int c = 0; c < 64 && track.Clips.TryGetSnapshot(c, out _); c++)
            all.AddRange(track.Clips.GetNotes(c).Select(n => n.Pitch));
        all.Sort();
        return all;
    }

    private static int ClipCount(Track track)
    {
        int n = 0;
        while (n < 64 && track.Clips.TryGetSnapshot(n, out _)) n++;
        return n;
    }

    private static void Record(Nota.Engine.Engine e, Action play)
    {
        e.Transport.Stop();
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.1);
        play();
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
    }

    // T058: P on All inputs, Q on source 1 channel 1.
    private static IEnumerable<(bool, string)> FilterPerTrack()
    {
        using var e = Engine();
        var p = Instrument(e); var q = Instrument(e);
        q.SetMidiInputSource(1, 1);
        p.SetArmed(true);
        q.SetArmed(true);
        Record(e, () =>
        {
            HwTap(e, 0, 0, 60); // source 0, channel 1
            HwTap(e, 1, 0, 62); // source 1, channel 1: Q's
            HwTap(e, 1, 1, 64); // source 1, channel 2
            KeyTap(e, 67);      // the computer keyboard
        });
        var pp = Pitches(p);
        var qp = Pitches(q);
        yield return (pp.SequenceEqual([60, 62, 64, 67]), $"a track on All inputs records every device and the keyboard ({string.Join(",", pp)})");
        yield return (qp.SequenceEqual([62]), $"a track on one device and channel records only that ({string.Join(",", qp)})");
        var mi = q.GetMidiInput();
        yield return (mi.Channel == 1, $"…and reads its channel back ({mi.Channel})");
    }

    // The input switched while a key is held: its note-off, from the old input, still ends the
    // note, both the sound and the recorded note.
    private static IEnumerable<(bool, string)> InputChangedWhileHeld()
    {
        using var e = Engine();
        var t = Instrument(e);
        t.SetMidiInputSource(0, 0);
        t.SetArmed(true);
        e.Transport.Stop();
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.1);
        e.Midi.PushTestMessage(0, 0x90, 0, 60, 100);
        Beats(e, 0.25);
        t.SetMidiInputSource(1, 0);   // now device 1
        Beats(e, 0.1);
        e.Midi.PushTestMessage(0, 0x80, 0, 60, 0);        // the key comes up on device 0
        Beats(e, 2.0);
        var tail = new float[Chunk * 2];
        e.RenderOffline(tail, Chunk, Sr);
        float peak = tail.Max(MathF.Abs);
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
        var notes = t.Clips.TryGetSnapshot(0, out _) ? t.Clips.GetNotes(0) : [];
        double len = notes.Length == 1 ? notes[0].LengthBeats : -1;
        yield return (peak < 1e-4f && notes.Length == 1 && len > 0.25 && len < 0.5,
            $"a key held while the track's MIDI input changes still ends: sound and recorded note (peak {peak:E1}, length {len:F2})");
    }

    // …but only the input that played it: the same key released on a keyboard the track
    // doesn't listen to leaves the note sounding and recording.
    private static IEnumerable<(bool, string)> OtherInputKeepsHeld()
    {
        using var e = Engine();
        var t = Instrument(e);
        t.SetMidiInputSource(0, 0);
        t.SetArmed(true);
        e.Transport.Stop();
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.1);
        e.Midi.PushTestMessage(0, 0x90, 0, 60, 100);
        Beats(e, 0.25);
        e.Midi.PushTestMessage(1, 0x80, 0, 60, 0);        // the same key up on device 1
        Beats(e, 1.0);
        var tail = new float[Chunk * 2];
        e.RenderOffline(tail, Chunk, Sr);
        float peak = tail.Max(MathF.Abs);
        e.Midi.PushTestMessage(0, 0x80, 0, 60, 0);        // and on device 0, which played it
        Beats(e, 0.25);
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
        var notes = t.Clips.TryGetSnapshot(0, out _) ? t.Clips.GetNotes(0) : [];
        double len = notes.Length == 1 ? notes[0].LengthBeats : -1;
        yield return (peak > 1e-3f && notes.Length == 1 && len > 1.2,
            $"…releasing the same key on another device doesn't end it (peak {peak:E1}, length {len:F2})");
    }

    // T059: #528 for instrument groups — arming one linked track arms both, both record.
    private static IEnumerable<(bool, string)> LinkedGroupRecordsBoth()
    {
        using var e = Engine();
        var a = Instrument(e); var b = Instrument(e);
        var g = e.Tracks.Group([a.Id, b.Id])!;
        g.SetEditLink(true);
        TrackArm.Set(e.Tracks, e.Recorder, a.Id, true, additive: false);
        e.History.Clear();
        Record(e, () => { KeyTap(e, 60); KeyTap(e, 64); });
        var pa = Pitches(a);
        var pb = Pitches(b);
        yield return (ClipCount(a) == 1 && ClipCount(b) == 1 && pa.SequenceEqual([60, 64]) && pb.SequenceEqual(pa),
            $"both linked instrument tracks record the same notes (#528; {string.Join(",", pa)} / {string.Join(",", pb)})");
        bool undone = e.History.Undo();
        yield return (undone && ClipCount(a) == 0 && ClipCount(b) == 0,
            $"one Undo takes both clips back ({ClipCount(a)}, {ClipCount(b)})");
        e.History.Redo();
        yield return (ClipCount(a) == 1 && ClipCount(b) == 1, "one Redo brings both back");
    }

    // Each track overdubs into its own clip under the playhead.
    private static IEnumerable<(bool, string)> OverdubPerTrack()
    {
        using var e = Engine();
        var a = Instrument(e); var b = Instrument(e);
        int ca = a.Clips.AddMidi(0, 8);
        a.Clips.SetNotes(ca, [new MidiNote(48, 4.0, 1.0, 0.8f)]);
        a.SetArmed(true);
        b.SetArmed(true);
        Record(e, () => KeyTap(e, 72));
        var pa = Pitches(a);
        yield return (ClipCount(a) == 1 && pa.SequenceEqual([48, 72]) && ClipCount(b) == 1 && Pitches(b).SequenceEqual([72]),
            $"one track overdubs its clip, the other opens one ({string.Join(",", pa)})");
    }

    // T060: the pick survives save and load; a device that isn't connected sends nothing.
    private static IEnumerable<(bool, string)> SavedAndDisconnected()
    {
        using var e = Engine();
        var t = Instrument(e); _ = Instrument(e);
        t.SetMidiInput("nota-test-not-connected", 3);
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-midi-input-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            using var back = Engine();
            ProjectService.Apply(ProjectService.Load(dir), back.Project(), dir);
            var tracks = Instruments(back);
            var mi = tracks.Count == 2 ? tracks[0].GetMidiInput() : default;
            var ma = tracks.Count == 2 ? tracks[1].GetMidiInput() : default;
            yield return (mi.Uid == "nota-test-not-connected" && mi.Channel == 3 && !mi.Connected,
                $"the MIDI input survives save and load, marked not connected ({mi.Uid}, ch {mi.Channel}, connected {mi.Connected})");
            yield return (ma.Uid is null && ma.Channel == 0 && ma.Connected, "a track on All inputs stays on All inputs");
            if (tracks.Count != 2) yield break;
            tracks[0].SetArmed(true);
            Record(back, () => { HwTap(back, 0, 2, 60); KeyTap(back, 62); });
            var got = Pitches(tracks[0]);
            yield return (got.Count == 0, $"a track on a device that isn't connected records nothing ({got.Count} notes)");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static int[] SlotPitches(Nota.Engine.Engine e, Track track, int scene)
        => e.Session.GetNotes(track, scene).Select(n => n.Pitch).OrderBy(p => p).ToArray();

    // T065: two MIDI slots in one Session take, each through its own input; one stops early.
    private static IEnumerable<(bool, string)> SessionSlotsTogether()
    {
        using var e = Engine();
        e.Session.SetLaunchQuantization(0.0);
        var a = Instrument(e); var b = Instrument(e);
        b.SetMidiInputSource(1, 0);   // b: source 1 only
        a.SetArmed(true);
        b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 0.1);
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 0.1);
        yield return (e.Session.GetSlotState(a, 0) == SlotState.Recording && e.Session.GetSlotState(b, 0) == SlotState.Recording,
            $"two MIDI slots record at once (states {e.Session.GetSlotState(a, 0)}, {e.Session.GetSlotState(b, 0)})");
        KeyTap(e, 60);           // All inputs: a only (b listens to source 1)
        HwTap(e, 1, 0, 62);      // source 1: both
        e.Session.StopRecordingSlot(b);
        Beats(e, 0.1);
        yield return (e.Session.GetSlotState(a, 0) == SlotState.Recording && e.Session.GetSlotState(b, 0) == SlotState.Playing,
            $"stopping one slot leaves the other recording, the stopped one plays (states {e.Session.GetSlotState(a, 0)}, {e.Session.GetSlotState(b, 0)})");
        HwTap(e, 1, 0, 64);
        e.Recorder.StopSessionRecording();
        e.Poll();
        var pa = SlotPitches(e, a, 0);
        var pb = SlotPitches(e, b, 0);
        yield return (pa.SequenceEqual([60, 62, 64]) && pb.SequenceEqual([62]),
            $"each slot holds what its input played while it recorded ({string.Join(",", pa)} / {string.Join(",", pb)})");
        yield return (e.Session.GetSlotLength(a, 0) == 4.0 && e.Session.GetSlotLength(b, 0) == 4.0,
            $"open-ended takes are cut to whole bars ({e.Session.GetSlotLength(a, 0)}, {e.Session.GetSlotLength(b, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Discard and Retry drops and restarts every MIDI slot still recording.
    private static IEnumerable<(bool, string)> SessionSlotsRetry()
    {
        using var e = Engine();
        e.Session.SetLaunchQuantization(0.0);
        var a = Instrument(e); var b = Instrument(e);
        a.SetArmed(true);
        b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 0.1);
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 0.1);
        KeyTap(e, 60);
        var r = e.Recorder.RetryTake();
        Beats(e, 0.1);
        yield return (r == TakeRetryResult.Session && e.Session.GetSlotState(a, 0) == SlotState.Recording && e.Session.GetSlotState(b, 0) == SlotState.Recording
                      && e.Session.GetNotes(a, 0).Length == 0 && e.Session.GetNotes(b, 0).Length == 0,
            $"retry empties and restarts both MIDI slots ({r}, states {e.Session.GetSlotState(a, 0)}, {e.Session.GetSlotState(b, 0)})");
        KeyTap(e, 67);
        e.Recorder.StopSessionRecording();
        e.Poll();
        var pa = SlotPitches(e, a, 0);
        var pb = SlotPitches(e, b, 0);
        yield return (pa.SequenceEqual([67]) && pb.SequenceEqual([67]),
            $"…and both keep only what followed ({string.Join(",", pa)} / {string.Join(",", pb)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // The take's first slot stops: the second carries the take on (its clock, its stop).
    private static IEnumerable<(bool, string)> SessionFirstSlotStops()
    {
        using var e = Engine();
        e.Session.SetLaunchQuantization(0.0);
        var a = Instrument(e); var b = Instrument(e);
        a.SetArmed(true);
        b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 0.1);
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 0.1);
        KeyTap(e, 60);
        e.Session.StopRecordingSlot(a);
        Beats(e, 0.1);
        yield return (e.Session.GetSlotState(a, 0) == SlotState.Playing && e.Session.GetSlotState(b, 0) == SlotState.Recording && e.Recorder.IsRecording,
            $"stopping the first slot leaves the second recording (states {e.Session.GetSlotState(a, 0)}, {e.Session.GetSlotState(b, 0)})");
        KeyTap(e, 64);
        e.Session.StopRecordingSlot(b);
        e.Poll();
        var pa = SlotPitches(e, a, 0);
        var pb = SlotPitches(e, b, 0);
        yield return (!e.Recorder.IsRecording && pa.SequenceEqual([60]) && pb.SequenceEqual([60, 64]),
            $"…which then ends the take, each slot with its notes ({string.Join(",", pa)} / {string.Join(",", pb)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }
    // A pedal already down when Record is pressed starts the take only on the tracks that
    // listen to the keyboard it came from (#536 review).
    private static IEnumerable<(bool, string)> PedalSeedsItsOwnTrack()
    {
        using var e = Engine();
        var p = Instrument(e); var q = Instrument(e);
        q.SetMidiInputSource(1, 0);   // q: source 1 only
        p.SetArmed(true);
        q.SetArmed(true);
        e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 127);   // the pedal on source 0
        Beats(e, 0.05);
        Record(e, () => { HwTap(e, 0, 0, 60); HwTap(e, 1, 0, 62); });
        bool pHas = p.Clips.GetMidiControllers(0).Contains(MidiController.Sustain);
        bool qHas = ClipCount(q) > 0 && q.Clips.GetMidiControllers(0).Contains(MidiController.Sustain);
        yield return (pHas && !qHas, $"a pedal held on one keyboard seeds only the take of the track that listens to it (p {pHas}, q {qHas})");
    }

    // Two keyboards hold sustain (one already down when Record is pressed): one letting go leaves
    // the pedal down in the take, as it sounded; it goes up only when the last one lets go.
    private static IEnumerable<(bool, string)> SharedPedalRecordsAsHeard()
    {
        using var e = Engine();
        var p = Instrument(e);
        p.SetArmed(true);
        e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 127);
        e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 127);
        Beats(e, 0.05);
        Record(e, () =>
        {
            HwTap(e, 0, 0, 60);
            e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 0);   // the other keyboard still holds it
            Beats(e, 0.25);
            e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 0);   // up
            Beats(e, 0.25);
            e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 127); // down
            Beats(e, 0.1);
            e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 127);
            Beats(e, 0.1);
            e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 0);   // keyboard 0 still holds it
            Beats(e, 0.25);
            e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 0);   // up
            Beats(e, 0.25);
        });
        var sus = ClipCount(p) > 0 ? p.Clips.GetMidiController(0, MidiController.Sustain) : [];
        int ups = 0;
        for (int i = 1; i < sus.Length; i++)
            if (sus[i - 1].Value >= 0.5f && sus[i].Value < 0.5f) ups++;
        bool startsDown = sus.Length > 0 && sus[0].Value >= 0.5f;
        yield return (startsDown && ups == 2 && sus[^1].Value < 0.5f,
            $"a pedal two keyboards hold records up only when the last lets go ({string.Join(" ", sus.Select(x => $"{x.Beat:0.00}:{x.Value:0.0}"))})");
    }

    // Two keyboards hold sustain in a take; one is taken off the track's inputs, then the other
    // lets go: the take's pedal goes up there, as monitoring's did.
    private static IEnumerable<(bool, string)> RemovedPedalOwnerLeavesTheTake()
    {
        using var e = Engine();
        var p = Instrument(e);
        p.SetArmed(true);
        Record(e, () =>
        {
            HwTap(e, 0, 0, 60);
            e.Midi.PushTestMessage(0, 0xB0, 0, MidiController.Sustain, 127);
            e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 127);
            Beats(e, 0.25);
            p.SetMidiInputSource(1, 0); // keyboard 0 is taken off
            Beats(e, 0.25);
            e.Midi.PushTestMessage(1, 0xB0, 0, MidiController.Sustain, 0);
            Beats(e, 0.25);
        });
        var sus = ClipCount(p) > 0 ? p.Clips.GetMidiController(0, MidiController.Sustain) : [];
        yield return (sus.Any(x => x.Value >= 0.5f) && sus.Length > 0 && sus[^1].Value < 0.5f,
            $"a pedal whose other holder was taken off goes up in the take when the last lets go ({string.Join(" ", sus.Select(x => $"{x.Beat:0.00}:{x.Value:0.0}"))})");
    }

    // A scene row inserted above the slots while they record: their notes follow them to the
    // row they moved to (#536 review).
    private static IEnumerable<(bool, string)> SessionSceneInsertFollows()
    {
        using var e = Engine();
        e.Session.SetLaunchQuantization(0.0);
        var a = Instrument(e); var b = Instrument(e);
        a.SetArmed(true);
        b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 0.1);
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 0.1);
        KeyTap(e, 60);
        e.Session.InsertScene(0);
        Beats(e, 0.1);
        KeyTap(e, 62);
        e.Recorder.StopSessionRecording();
        e.Poll();
        var a1 = SlotPitches(e, a, 1); var b1 = SlotPitches(e, b, 1);
        bool rowEmpty = e.Session.GetNotes(a, 0).Length == 0 && e.Session.GetNotes(b, 0).Length == 0;
        yield return (rowEmpty && a1.SequenceEqual([60, 62]) && b1.SequenceEqual([60, 62]),
            $"a scene inserted above recording slots: the notes follow the slots to their new row ({string.Join(",", a1)} / {string.Join(",", b1)}, new row empty {rowEmpty})");
        e.Session.StopAll();
        e.Transport.Stop();
    }
}
