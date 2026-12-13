// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MIDI routing (specs/115, #1103): an External MIDI track sends its post-MIDI-effect stream to a
// MIDI output, releases what it owns on every route change, survives unplug and reconnect, and
// can follow a project output role; the MIDI routes panel's query reads it all back. Driven
// without hardware: test ports stand in for devices and record what Nota sends them, with when
// each message was due on the render clock.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class MidiRoutingTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0; // frames per beat at 120 BPM
    private const int Chunk = 256;
    private const int Arp = 0;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in ArpSessionClipToChannel5()) yield return r;
        foreach (var r in LiveInputThroughArp()) yield return r;
        foreach (var r in EveryRouteChangeReleases()) yield return r;
        foreach (var r in UnplugAndReturn()) yield return r;
        foreach (var r in TwoRoutesOneChannel()) yield return r;
        foreach (var r in MissingOutputSendsNothing()) yield return r;
        foreach (var r in KeepChannelsIsMpe()) yield return r;
        foreach (var r in KeepChannelsSharedPitch()) yield return r;
        foreach (var r in MutedKeySourceSendsNothing()) yield return r;
        foreach (var r in UnmuteRestoresHeldPedal()) yield return r;
        foreach (var r in PedalLetGoWhileMutedStaysUp()) yield return r;
        foreach (var r in SharedPedalStaysDownThroughMute()) yield return r;
        foreach (var r in RepeatedNoteOnsAllEnd()) yield return r;
        foreach (var r in NoteHeardOnlyWhileMutedDoesNotHold()) yield return r;
        foreach (var r in NoteLetGoWhileMutedDoesNotHold()) yield return r;
        foreach (var r in RemovedInputLiftsEveryPedal()) yield return r;
        foreach (var r in TwoInputsHoldOnePedal()) yield return r;
        foreach (var r in EightArpTracksDropNothing()) yield return r;
        foreach (var r in RoutesOverview()) yield return r;
        foreach (var r in MultipleSourceOverview()) yield return r;
        foreach (var r in OutputRoleRebind()) yield return r;
    }

    // ---- US3: the MIDI routes overview --------------------------------------------------------

    private static IEnumerable<(bool, string)> MultipleSourceOverview()
    {
        using var e = Engine();
        int a = e.Tracks.AddInstrument().Id, b = e.Tracks.AddInstrument().Id, d = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(a)?.Name = "Alpha"; e.Tracks.FindById(b)?.Name = "Beta"; e.Tracks.FindById(d)?.SetMidiSources([a, b]); e.History.Clear();
        var row = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi).Single(r => r.TrackId == d);
        yield return (row.MidiSources.Select(s => s.Key).SequenceEqual(new[] { "track:" + a, "track:" + b })
            && row.MidiFrom == row.MidiSources[0] && !row.HasMissing
            && Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi, "track:" + b).Select(r => r.TrackId).SequenceEqual(new[] { d }) && !e.History.CanUndo,
            "MIDI routes lists and filters every internal source while retaining the first-source compatibility field");
        var tools = new Nota.Mcp.Tools.MidiTools(e.Tracks, e.Transport, e.Midi, e.History, new SyncDispatch(), new NoRefresh());
        var exposed = tools.GetMidiRoutes(source: "track:" + b).GetAwaiter().GetResult().Single();
        yield return (exposed.TrackId == d && exposed.MidiSources.Select(s => s.Name).SequenceEqual(new[] { "Alpha", "Beta" })
            && exposed.MidiFrom?.Name == "Alpha", "get_midi_routes exposes the complete source list and can filter by its second source");
        e.Tracks.Remove(e.Tracks.FindById(b)!); e.History.Clear();
        var missing = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi).Single(r => r.TrackId == d);
        yield return (missing.HasMissing && missing.MidiSources[0].Availability == Nota.Application.Midi.RouteAvailability.Available
            && missing.MidiSources[1].Availability == Nota.Application.Midi.RouteAvailability.Missing && !e.History.CanUndo,
            "a missing nonprimary MIDI source remains visible and marks the routes row missing without changing history");
    }

    // Story 3: A on a controller channel, B taking MIDI from A, C on another port, D sending out —
    // one row each; filters by source and destination; a missing port flagged; names follow
    // renames; reading changes nothing (FR-021).
    private static IEnumerable<(bool, string)> RoutesOverview()
    {
        using var e = Engine();
        e.Midi.AddTestPort("Keys");
        e.Midi.AddTestPort("Pads");
        int a = e.Tracks.AddInstrument().Id, b = e.Tracks.AddInstrument().Id, c = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(a)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.Mask(new[] { 2 }), "Keys")]);
        e.Tracks.FindById(b)?.SetMidiSource(a);
        e.Tracks.FindById(c)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        int d = External(e, "Synth", 5);
        e.Tracks.FindById(a)?.Name = "Lead";
        double pos = e.Transport.PositionBeats;
        var rows = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi);
        var ra = rows.FirstOrDefault(r => r.TrackId == a);
        var rb = rows.FirstOrDefault(r => r.TrackId == b);
        var rd = rows.FirstOrDefault(r => r.TrackId == d);
        yield return (rows.Count == 4 && ra?.Inputs is [{ Name: "Keys", Detail: "2" }] && rb?.MidiFrom?.Name == "Lead"
                      && rd?.Destination is { Name: "Synth", Detail: "5", Availability: Nota.Application.Midi.RouteAvailability.Available },
            $"MIDI routes: one row per instrument track — inputs with channels, MIDI In by the source's current name, External MIDI's port and channel ({rows.Count} rows)");
        var fromA = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi, source: "track:" + a);
        var toSynth = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi, destination: "test:Synth");
        var fromKeys = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi, source: "test:Keys");
        yield return (fromA.Select(r => r.TrackId).SequenceEqual(new[] { b }) && toSynth.Select(r => r.TrackId).SequenceEqual(new[] { d })
                      && fromKeys.Select(r => r.TrackId).SequenceEqual(new[] { a }),
            "…filtered by a source track, a source port or a destination");
        e.Midi.RemoveTestPort("Keys");
        var gone = Nota.Application.Midi.MidiRoutesQuery.Rows(e.Tracks, e.Midi).First(r => r.TrackId == a);
        yield return (gone.Inputs is [{ Availability: Nota.Application.Midi.RouteAvailability.Missing, Name: "Keys" }] && gone.HasMissing,
            "…a disconnected controller's route stays listed, marked missing, by its saved name");
        yield return (e.Transport.PositionBeats == pos && (e.Tracks.FindById(b)?.GetMidiSource() ?? -1) == a && e.Tracks.FindById(d)?.GetExternalMidi()?.OutputUid == "test:Synth",
            "…and reading it changes neither playback nor routing");
    }

    // ---- US4: output roles ---------------------------------------------------------------------

    // Story 4: two tracks follow Stage Synth on channels 2 and 5; the port goes, a similarly named
    // spare gets nothing; rebinding is refused while playing, moves both when stopped, keeps their
    // channels, is one undo step, and survives save and load.
    private static IEnumerable<(bool, string)> OutputRoleRebind()
    {
        using var e = Engine();
        e.Midi.AddTestPort("X");
        e.Midi.AddTestPort("X2");
        e.Midi.AddTestPort("Y");
        string role = Nota.Application.Midi.MidiOutputRoles.Create(e.Midi, "Stage Synth", "test:X", "X");
        int t2 = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi).Id, t5 = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi).Id;
        e.Tracks.FindById(t2)?.SetExternalMidi("", 2, "", "");
        e.Tracks.FindById(t5)?.SetExternalMidi("", 5, "", "");
        Nota.Application.Midi.MidiOutputRoles.Assign(e.Midi, e.Tracks.FindById(t2)!, role);
        Nota.Application.Midi.MidiOutputRoles.Assign(e.Midi, e.Tracks.FindById(t5)!, role);
        yield return (e.Tracks.FindById(t2)?.GetExternalMidi() is { OutputUid: "test:X", Channel: 2 } dd && dd.RoleId == role && e.Tracks.FindById(t5)?.GetExternalMidi()?.Channel == 5,
            "roles: two tracks follow Stage Synth on their own channels");
        e.Midi.RemoveTestPort("X");
        TrackArm.Set(e.Tracks, e.Recorder, t2, true, additive: false);
        Beats(e, 0.1);
        e.Midi.SendTrackNoteOn(t2, 60, 0.8f);
        Beats(e, 0.25);
        e.Midi.SendTrackNoteOff(t2, 60);
        Beats(e, 0.25);
        int spare = e.Midi.ReadTestOutput("X2").Count;   // reading lets the MIDI out thread look at the ports
        yield return ((e.Tracks.FindById(t2)?.ExternalMidiStatus ?? -1) == 2 && spare == 0,
            "…its port gone, the role reads unavailable and a similarly named spare gets nothing");
        var preview = Nota.Application.Midi.MidiOutputRoles.UsedBy(e.Tracks, role);
        yield return (preview.OrderBy(x => x).SequenceEqual(new[] { t2, t5 }.OrderBy(x => x)), "…the rebind preview lists exactly the two tracks");
        e.Transport.Play();
        Beats(e, 0.1); // the transport is rolling once a block has run
        bool refused = false;
        try { Nota.Application.Midi.MidiOutputRoles.Rebind(e.Transport, e.Midi, role, "test:Y", "Y"); } catch (InvalidOperationException) { refused = true; }
        e.Transport.Stop();
        Beats(e, 0.1);
        yield return (refused && e.Tracks.FindById(t2)?.GetExternalMidi()?.OutputUid == "test:X", "…refused while the transport plays");
        e.History.Clear();
        Nota.Application.Midi.MidiOutputRoles.Rebind(e.Transport, e.Midi, role, "test:Y", "Y");
        e.Midi.SendTrackNoteOn(t2, 62, 0.8f);
        e.Midi.SendTrackNoteOn(t5, 64, 0.8f);
        Beats(e, 0.25);
        e.Midi.SendTrackNoteOff(t2, 62);
        e.Midi.SendTrackNoteOff(t5, 64);
        Beats(e, 0.25);
        var y = e.Midi.ReadTestOutput("Y");
        bool on2 = y.Any(m => IsOn(m.Bytes) && m.Bytes[1] == 62 && (m.Bytes[0] & 0x0F) == 1);
        bool on5 = y.Any(m => IsOn(m.Bytes) && m.Bytes[1] == 64 && (m.Bytes[0] & 0x0F) == 4);
        yield return (on2 && on5, $"…rebound with the transport stopped: both play the new port, on channels 2 and 5 ({Hex(y)})");
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        e.History.Undo();
        yield return (e.Tracks.FindById(t2)?.GetExternalMidi()?.OutputUid == "test:X" && e.Tracks.FindById(t5)?.GetExternalMidi()?.OutputUid == "test:X"
                      && e.Midi.GetRoles().First().OutputUid == "test:X", "…one undo puts the role and both tracks back");
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-midi-roles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            using var back = Engine();
            ProjectService.Apply(ProjectService.Load(dir), back.Project(), dir);
            var ext = new List<ExternalMidiInfo>();
            for (int i = 0; i < back.Tracks.Count; i++)
                if (back.Tracks.TryGetSnapshot(i, out var ti) && back.Tracks.FindById(ti.Id)?.GetExternalMidi() is { } x) ext.Add(x);
            yield return (back.Midi.GetRoles() is [{ Name: "Stage Synth", OutputUid: "test:Y" }] && ext.Count == 2
                          && ext.All(x => x.RoleId == role && x.OutputUid == "test:Y") && ext.Select(x => x.Channel).OrderBy(c => c).SequenceEqual(new[] { 2, 5 }),
                "…saved and reopened, both tracks still follow the role, no per-track edit");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        bool deleteRefused = false;
        try { Nota.Application.Midi.MidiOutputRoles.Delete(e.Tracks, e.Midi, role); } catch (ArgumentException) { deleteRefused = true; }
        yield return (deleteRefused && e.Midi.GetRoles().Count == 1, "…a role tracks still follow can't be deleted");
    }

    // ---- helpers ------------------------------------------------------------------------------

    private static Nota.Engine.Engine Engine()
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        return e;
    }

    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }

    // An External MIDI track sending to test port `port` on `channel`.
    private static int External(Nota.Engine.Engine e, string port, int channel)
    {
        e.Midi.AddTestPort(port);
        var track = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        track.SetExternalMidi("test:" + port, channel);
        return track.Id;
    }

    private static bool IsOn(byte[] m) => m.Length == 3 && (m[0] & 0xF0) == 0x90 && m[2] > 0;
    private static bool IsOff(byte[] m) => m.Length == 3 && ((m[0] & 0xF0) == 0x80 || ((m[0] & 0xF0) == 0x90 && m[2] == 0));

    // Note Ons that no later Note Off (same channel and pitch) or All Notes Off ends.
    private static int Unpaired(IReadOnlyList<MidiOutputMessage> msgs)
    {
        var open = new Dictionary<(int, int), int>();
        foreach (var m in msgs)
        {
            var b = m.Bytes;
            int ch = b[0] & 0x0F;
            if (IsOn(b)) open[(ch, b[1])] = open.GetValueOrDefault((ch, b[1])) + 1;
            else if (IsOff(b)) { if (open.TryGetValue((ch, b[1]), out int n) && n > 0) open[(ch, b[1])] = n - 1; }
            else if ((b[0] & 0xF0) == 0xB0 && b.Length == 3 && (b[1] == 123 || b[1] == 120))
                foreach (var k in open.Keys.Where(k => k.Item1 == ch).ToList()) open[k] = 0;
        }
        return open.Values.Sum();
    }

    private static string Hex(IEnumerable<MidiOutputMessage> msgs, int max = 12) =>
        string.Join(" ", msgs.Take(max).Select(m => Convert.ToHexString(m.Bytes)));

    // ---- US1: External MIDI -------------------------------------------------------------------

    // Story 1 #1: a Session clip through Nota Arp reaches the port on channel 5, every Note On
    // paired, in order, at the arp's steady step on the render clock.
    private static IEnumerable<(bool, string)> ArpSessionClipToChannel5()
    {
        using var e = Engine();
        int t = External(e, "X", 5);
        e.Tracks.FindById(t)?.Devices.AddMidiEffect(Arp);
        e.Session.AddMidiClip(e.Tracks.FindById(t)!, 0, 4.0);
        e.Session.SetNotes(e.Tracks.FindById(t)!, 0, new[] { new MidiNote(60, 0.0, 4.0, 0.9f), new MidiNote(64, 0.0, 4.0, 0.9f) });
        e.Transport.Play();
        e.Session.LaunchSlot(e.Tracks.FindById(t)!, 0);
        Beats(e, 3.0);
        e.Session.StopSlot(e.Tracks.FindById(t)!);
        Beats(e, 1.0);
        e.Transport.Stop();
        Beats(e, 0.25);
        var msgs = e.Midi.ReadTestOutput("X");
        var ons = msgs.Where(m => IsOn(m.Bytes)).ToList();
        bool ch5 = msgs.All(m => (m.Bytes[0] & 0x0F) == 4);
        bool ordered = msgs.Zip(msgs.Skip(1)).All(p => p.First.DueNanoseconds <= p.Second.DueNanoseconds);
        var steps = ons.Zip(ons.Skip(1)).Select(p => (double)(p.Second.DueNanoseconds - p.First.DueNanoseconds)).Where(d => d > 0).ToList();
        bool steady = steps.Count >= 2 && steps.Max() - steps.Min() < 1e9 / Sr * 2; // within 2 samples
        yield return (ons.Count >= 4 && ch5, $"External MIDI: a Session clip through Nota Arp reaches the port on channel 5 ({ons.Count} notes; {Hex(msgs)})");
        yield return (Unpaired(msgs) == 0, $"…every Note On has its Note Off ({Unpaired(msgs)} left sounding)");
        yield return (ordered && steady, $"…in order, at the arp's steady step on the render clock (steps {(steps.Count > 0 ? steps.Min() / 1e6 : 0):F2}–{(steps.Count > 0 ? steps.Max() / 1e6 : 0):F2} ms)");
    }

    // Story 1 #2: the same stream from live input.
    private static IEnumerable<(bool, string)> LiveInputThroughArp()
    {
        using var e = Engine();
        int t = External(e, "X", 5);
        e.Tracks.FindById(t)?.Devices.AddMidiEffect(Arp);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        e.Transport.Play();
        Beats(e, 0.1);
        e.Midi.SendTrackNoteOn(t, 60, 0.8f);
        Beats(e, 2.0);
        e.Midi.SendTrackNoteOff(t, 60);
        Beats(e, 1.0);
        var msgs = e.Midi.ReadTestOutput("X");
        int ons = msgs.Count(m => IsOn(m.Bytes));
        yield return (ons >= 3 && msgs.All(m => (m.Bytes[0] & 0x0F) == 4) && Unpaired(msgs) == 0,
            $"External MIDI: a key held through Nota Arp plays the port on channel 5 and lets go with the key ({ons} notes, {Unpaired(msgs)} left)");
    }

    // Story 1 #3, FR-010: stop, remove the track, re-route, mute, undo — each while a clip note
    // sounds — leave nothing sounding at the output it went to.
    private static IEnumerable<(bool, string)> EveryRouteChangeReleases()
    {
        foreach (var change in new[] { "stop", "remove", "re-route", "mute", "undo" })
        {
            using var e = Engine();
            int t = External(e, "X", 5);
            e.Midi.AddTestPort("Y");
            e.Tracks.FindById(t)!.Clips.AddMidi(0.0, 8.0);
            e.Tracks.FindById(t)!.Clips.SetNotes(0, new[] { new MidiNote(60, 0.0, 8.0, 0.9f) });
            if (change == "undo") e.Tracks.FindById(t)?.SetExternalMidi("test:Y", 5, "", ""); // undo goes back to X
            string at = change == "undo" ? "Y" : "X";
            e.Transport.Play();
            Beats(e, 1.0);
            bool sent = e.Midi.ReadTestOutput(at).Any(m => IsOn(m.Bytes));
            switch (change)
            {
                case "stop": e.Transport.Stop(); break;
                case "remove": e.Tracks.Remove(e.Tracks.FindById(t)!); break;
                case "re-route": e.Tracks.FindById(t)?.SetExternalMidi("test:Y", 5, "", ""); break;
                case "mute": e.Tracks.FindById(t)?.SetMute(true); break;
                case "undo": e.History.Undo(); break;
            }
            Beats(e, 0.5);
            var after = e.Midi.ReadTestOutput(at);
            bool released = after.Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60 && (m.Bytes[0] & 0x0F) == 4);
            yield return (sent && released, $"External MIDI: {change} while a clip note sounds sends its Note Off to test:{at} ({Hex(after)})");
            if (change == "re-route")
            {
                var y = e.Midi.ReadTestOutput("Y");
                yield return (!y.Any(m => IsOff(m.Bytes)), $"…and nothing of it to the new output ({Hex(y)})");
            }
            if (change == "undo")
                yield return (e.Tracks.FindById(t)?.GetExternalMidi()?.OutputUid == "test:X", "…and undo restores the old destination");
        }
    }

    // Story 1 #4, FR-011: unplugged while a key is held, nothing reaches the port; when it comes
    // back, the held note's Note Off, Sustain off and All Notes Off go out before anything new.
    private static IEnumerable<(bool, string)> UnplugAndReturn()
    {
        using var e = Engine();
        int t = External(e, "X", 5);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.SendTrackNoteOn(t, 60, 0.8f);
        Beats(e, 0.5);
        e.Midi.ReadTestOutput("X");
        e.Midi.RemoveTestPort("X");
        e.Midi.ReadTestOutput("X");                 // the service notices it gone
        int gone = e.Tracks.FindById(t)?.ExternalMidiStatus ?? -1;
        e.Midi.SendTrackNoteOn(t, 64, 0.8f);                // nothing reaches a missing device
        Beats(e, 0.5);
        e.Midi.SendTrackNoteOff(t, 64);
        Beats(e, 0.25);
        e.Midi.AddTestPort("X");                    // plugged back in
        var back = e.Midi.ReadTestOutput("X");
        e.Midi.SendTrackNoteOn(t, 67, 0.8f);
        Beats(e, 0.25);
        var next = e.Midi.ReadTestOutput("X");
        bool order = back.Count >= 3 && IsOff(back[0].Bytes) && back[0].Bytes[1] == 60
                     && back.Any(m => m.Bytes.SequenceEqual(new byte[] { 0xB4, 64, 0 }))
                     && back.Any(m => m.Bytes.SequenceEqual(new byte[] { 0xB4, 123, 0 }))
                     && !back.Any(m => IsOn(m.Bytes) || (IsOff(m.Bytes) && m.Bytes[1] == 64));
        yield return (gone == 2, $"External MIDI: an unplugged output reads as unavailable (status {gone})");
        yield return (order, $"…on its return: the held note's Note Off, Sustain off and All Notes Off, nothing else ({Hex(back)})");
        yield return (next.Any(m => IsOn(m.Bytes) && m.Bytes[1] == 67) && (e.Tracks.FindById(t)?.ExternalMidiStatus ?? -1) == 1,
            $"…then it plays again ({Hex(next)})");
        e.Midi.SendTrackNoteOff(t, 60);
        e.Midi.SendTrackNoteOff(t, 67);
    }

    // Two routes on one output and channel: each releases its own note, one reset per channel.
    private static IEnumerable<(bool, string)> TwoRoutesOneChannel()
    {
        using var e = Engine();
        int a = External(e, "X", 2), b = External(e, "X", 2);
        TrackArm.Set(e.Tracks, e.Recorder, a, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, b, true, additive: true);
        Beats(e, 0.1);
        e.Midi.SendTrackNoteOn(a, 60, 0.8f);
        e.Midi.SendTrackNoteOn(b, 64, 0.8f);
        Beats(e, 0.5);
        e.Midi.ReadTestOutput("X");
        e.Midi.RemoveTestPort("X");
        e.Midi.ReadTestOutput("X");
        e.Midi.AddTestPort("X");
        var back = e.Midi.ReadTestOutput("X");
        int resets = back.Count(m => m.Bytes.SequenceEqual(new byte[] { 0xB1, 123, 0 }));
        bool both = back.Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60) && back.Any(m => IsOff(m.Bytes) && m.Bytes[1] == 64);
        yield return (both && resets == 1, $"two routes on one output and channel: each sends its Note Off, one All Notes Off ({Hex(back)})");
        e.Midi.SendTrackNoteOff(a, 60);
        e.Midi.SendTrackNoteOff(b, 64);
    }

    // Story 1 #5, SC-003: a destination that isn't there sends nothing — not to a similarly
    // named port either.
    private static IEnumerable<(bool, string)> MissingOutputSendsNothing()
    {
        using var e = Engine();
        e.Midi.AddTestPort("Synth 2");
        int t = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi).Id;
        e.Tracks.FindById(t)?.SetExternalMidi("test:Synth", 1, "", "");
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.SendTrackNoteOn(t, 60, 0.8f);
        Beats(e, 0.5);
        e.Midi.SendTrackNoteOff(t, 60);
        Beats(e, 0.25);
        var near = e.Midi.ReadTestOutput("Synth 2");
        yield return ((e.Tracks.FindById(t)?.ExternalMidiStatus ?? -1) == 2 && near.Count == 0,
            $"External MIDI: a missing output reads as unavailable and a similarly named port gets nothing (status {e.Tracks.FindById(t)?.ExternalMidiStatus ?? -1}, {near.Count} messages)");
    }

    // Story 1 #7, research R5: Keep channels sends the MPE configuration, then each note on its own
    // member channel with its pitch bend there; switching to channel 5 releases those and plays on 5.
    private static IEnumerable<(bool, string)> KeepChannelsIsMpe()
    {
        using var e = Engine();
        int src = e.Midi.AddTestPort("Seaboard");
        int t = External(e, "X", 0);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x91, 60, 100 });   // MPE: member channel 2
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x92, 64, 100 });   // member channel 3
        e.Midi.TryInjectTestMessage(src, new byte[] { 0xE1, 0x00, 0x50 }); // a bend on the first note
        Beats(e, 0.5);
        var msgs = e.Midi.ReadTestOutput("X");
        bool config = msgs.Count >= 3 && msgs[0].Bytes.SequenceEqual(new byte[] { 0xB0, 101, 0 })
                      && msgs[1].Bytes.SequenceEqual(new byte[] { 0xB0, 100, 6 }) && msgs[2].Bytes.SequenceEqual(new byte[] { 0xB0, 6, 15 });
        var on60 = msgs.FirstOrDefault(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        var on64 = msgs.FirstOrDefault(m => IsOn(m.Bytes) && m.Bytes[1] == 64);
        int c60 = on60.Bytes is null ? -1 : on60.Bytes[0] & 0x0F, c64 = on64.Bytes is null ? -1 : on64.Bytes[0] & 0x0F;
        bool bendThere = msgs.Any(m => (m.Bytes[0] & 0xF0) == 0xE0 && (m.Bytes[0] & 0x0F) == c60);
        yield return (config, $"Keep channels: the MPE configuration message goes first ({Hex(msgs, 5)})");
        yield return (c60 > 0 && c64 > 0 && c60 != c64 && bendThere,
            $"…each note on its own member channel, its bend on that channel (channels {c60 + 1}, {c64 + 1}; {Hex(msgs)})");
        e.Tracks.FindById(t)?.SetExternalMidi("test:X", 5, "", "");
        Beats(e, 0.25);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x91, 67, 100 });
        Beats(e, 0.25);
        var after = e.Midi.ReadTestOutput("X");
        bool released = after.Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60 && (m.Bytes[0] & 0x0F) == c60);
        bool on5 = after.Any(m => IsOn(m.Bytes) && m.Bytes[1] == 67 && (m.Bytes[0] & 0x0F) == 4);
        yield return (released && on5, $"…switched to channel 5: the member channels' notes end, the next note plays on 5 ({Hex(after)})");
        foreach (var b in new byte[][] { [0x81, 60, 0], [0x82, 64, 0], [0x81, 67, 0] }) e.Midi.TryInjectTestMessage(src, b);
    }

    // Two ports hold one pitch: each Note On is owed its Note Off on the member channel it went
    // out on, so the channel stays the note's until the last release.
    private static IEnumerable<(bool, string)> KeepChannelsSharedPitch()
    {
        using var e = Engine();
        int a = e.Midi.AddTestPort("KeysA"), b = e.Midi.AddTestPort("KeysB");
        int t = External(e, "X", 0);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(a, new byte[] { 0x91, 60, 100 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(b, new byte[] { 0x91, 60, 100 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(a, new byte[] { 0x81, 60, 0 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(b, new byte[] { 0x81, 60, 0 });
        Beats(e, 0.25);
        var msgs = e.Midi.ReadTestOutput("X");
        var ons = msgs.Where(m => IsOn(m.Bytes) && m.Bytes[1] == 60).ToList();
        var offs = msgs.Where(m => IsOff(m.Bytes) && m.Bytes[1] == 60).ToList();
        int ch = ons.Count > 0 ? ons[0].Bytes[0] & 0x0F : -1;
        bool same = ch > 0 && ons.All(m => (m.Bytes[0] & 0x0F) == ch) && offs.Count == ons.Count
                    && offs.All(m => (m.Bytes[0] & 0x0F) == ch);
        yield return (same && Unpaired(msgs) == 0,
            $"Keep channels: two ports on one pitch keep its member channel until the last Note Off ({Hex(msgs)})");
    }

    // A muted External MIDI track that keys another track's device still renders for the key, but
    // its synth hears nothing: the held note ends at the mute and no new one goes out.
    private static IEnumerable<(bool, string)> MutedKeySourceSendsNothing()
    {
        using var e = Engine();
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.Clips.AddMidi(0.0, 8.0);
        e.Tracks.FindById(t)!.Clips.SetNotes(0, new[] { new MidiNote(60, 0.0, 1.5, 0.8f), new MidiNote(62, 2.0, 1.0, 0.8f) });
        int d = e.Tracks.AddAudio().Id;
        int keyed = e.Tracks.FindById(d)?.Devices.AddAudioEffectIndex(1) ?? -1;
        e.Tracks.FindById(d)?.Devices.SetAudioEffectSidechainSource(keyed, t);
        e.Transport.Play();
        Beats(e, 1.0);
        bool before = e.Midi.ReadTestOutput("X").Any(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 3.0);
        e.Transport.Stop();
        Beats(e, 0.25);
        var muted = e.Midi.ReadTestOutput("X");
        bool released = muted.Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60)
                        || muted.Any(m => (m.Bytes[0] & 0xF0) == 0xB0 && m.Bytes.Length == 3 && m.Bytes[1] == 123);
        bool silent = !muted.Any(m => IsOn(m.Bytes));
        yield return (before && released && silent,
            $"a muted External MIDI track that keys a device releases its note and sends no new one (before {before}, released {released}; {Hex(muted)})");
    }

    // A pedal held through a mute: the mute releases it at the synth, the unmute presses it again
    // before the next note, so that note sustains.
    private static IEnumerable<(bool, string)> UnmuteRestoresHeldPedal()
    {
        using var e = Engine();
        int src = e.Midi.AddTestPort("Keys");
        int t = External(e, "X", 1);
        int d = e.Tracks.AddAudio().Id;
        e.Tracks.FindById(d)?.Devices.SetAudioEffectSidechainSource(e.Tracks.FindById(d)?.Devices.AddAudioEffectIndex(1) ?? -1, t); // keeps the muted track rendering
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0xB0, 64, 127 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.25);
        e.Tracks.FindById(t)?.SetMute(false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int up = msgs.FindLastIndex(m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64 && m.Bytes[2] < 64);
        int down = msgs.FindLastIndex(m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64 && m.Bytes[2] >= 64);
        int on = msgs.FindIndex(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        yield return (up >= 0 && down > up && on > down,
            $"unmute presses a held pedal again before the next note ({Hex(msgs)})");
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x80, 60, 0 });
        e.Midi.TryInjectTestMessage(src, new byte[] { 0xB0, 64, 0 });
    }

    // A pedal let go while the track was muted (and skipped: no key, no Cue) stays up on unmute.
    private static IEnumerable<(bool, string)> PedalLetGoWhileMutedStaysUp()
    {
        using var e = Engine();
        int src = e.Midi.AddTestPort("Keys");
        int t = External(e, "X", 1);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0xB0, 64, 127 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0xB0, 64, 0 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int on = msgs.FindIndex(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        int lastPedal = msgs.FindLastIndex(on < 0 ? msgs.Count - 1 : on,
            m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64);
        bool up = lastPedal >= 0 && msgs[lastPedal].Bytes[2] < 64;
        yield return (on >= 0 && up, $"a pedal let go while muted stays up on unmute ({Hex(msgs)})");
        e.Midi.TryInjectTestMessage(src, new byte[] { 0x80, 60, 0 });
    }

    // A pedal two MIDI sources hold: the track's own player lets go while it is muted, but the
    // routed-in source still holds it, so the unmute presses it again before the next note.
    private static IEnumerable<(bool, string)> SharedPedalStaysDownThroughMute()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys"), pads = e.Midi.AddTestPort("Pads");
        int s = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(s)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.AllChannels, "Keys")]);
        e.Tracks.FindById(t)?.SetMidiSources([s]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, s, true, additive: true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 64, 127 });
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0xB0, 64, 127 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 64, 0 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int on = msgs.FindIndex(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        int lastPedal = msgs.FindLastIndex(on < 0 ? msgs.Count - 1 : on,
            m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64);
        bool down = lastPedal >= 0 && msgs[lastPedal].Bytes[2] >= 64;
        yield return (on >= 0 && down, $"a pedal another source still holds stays down through a mute ({Hex(msgs)})");
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x80, 60, 0 });
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0xB0, 64, 0 });
    }

    // Two sources press one pitch: however many Note Ons reached the output, a mute sends as many
    // Note Offs, so a synth that keeps a voice per Note On is left with none.
    private static IEnumerable<(bool, string)> RepeatedNoteOnsAllEnd()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys"), pads = e.Midi.AddTestPort("Pads");
        int s = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(s)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.AllChannels, "Keys")]);
        e.Tracks.FindById(t)?.SetMidiSources([s]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, s, true, additive: true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x90, 60, 100 });
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.25);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int ons = msgs.Count(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        yield return (ons > 0 && Unpaired(msgs) == 0,
            $"every Note On two sources sent on one pitch ends at a mute ({ons} on; {Hex(msgs)})");
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x80, 60, 0 });
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x80, 60, 0 });
    }

    // A routed note pressed while the receiver was muted never reached its synth: after the
    // unmute, the player's own note on that pitch ends with its own Note Off.
    private static IEnumerable<(bool, string)> NoteHeardOnlyWhileMutedDoesNotHold()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys"), pads = e.Midi.AddTestPort("Pads");
        int s = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(s)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.AllChannels, "Keys")]);
        e.Tracks.FindById(t)?.SetMidiSources([s]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, s, true, additive: true);
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(false);
        Beats(e, 0.1);
        e.Midi.ReadTestOutput("X");
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x80, 60, 0 });
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int on = msgs.FindIndex(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        bool off = on >= 0 && msgs.Skip(on + 1).Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60);
        yield return (off, $"a routed note pressed only while muted doesn't hold the next note on its pitch ({Hex(msgs)})");
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x80, 60, 0 });
    }

    // A routed note held from before the mute and let go while muted no longer holds its pitch:
    // after the unmute, the player's own note on that pitch ends with its own Note Off.
    private static IEnumerable<(bool, string)> NoteLetGoWhileMutedDoesNotHold()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys"), pads = e.Midi.AddTestPort("Pads");
        int s = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(s)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.AllChannels, "Keys")]);
        e.Tracks.FindById(t)?.SetMidiSources([s]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, s, true, additive: true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(true);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0x80, 60, 0 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)?.SetMute(false);
        Beats(e, 0.1);
        e.Midi.ReadTestOutput("X");
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x90, 60, 100 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0x80, 60, 0 });
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        int on = msgs.FindIndex(m => IsOn(m.Bytes) && m.Bytes[1] == 60);
        bool off = on >= 0 && msgs.Skip(on + 1).Any(m => IsOff(m.Bytes) && m.Bytes[1] == 60);
        yield return (off, $"a routed note let go while muted doesn't hold the next note on its pitch ({Hex(msgs)})");
    }

    // Sostenuto and soft pedal held on an input that is taken off the list go up, as sustain does.
    private static IEnumerable<(bool, string)> RemovedInputLiftsEveryPedal()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys");
        e.Midi.AddTestPort("Pads");
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Keys", TrackMidiRoute.AllChannels, "Keys")]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 66, 127 });
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 67, 127 });
        Beats(e, 0.1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels, [new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        Beats(e, 0.1);
        var msgs = e.Midi.ReadTestOutput("X").ToList();
        bool Last(int cc, out bool up)
        {
            int i = msgs.FindLastIndex(m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == cc);
            up = i >= 0 && msgs[i].Bytes[2] < 64;
            return i >= 0;
        }
        bool sent66 = Last(66, out bool up66), sent67 = Last(67, out bool up67);
        yield return (sent66 && up66 && sent67 && up67,
            $"sostenuto and soft pedal held on a removed input go up ({Hex(msgs)})");
    }

    // Two inputs hold sustain on one track: one letting go leaves it down; the last lifts it.
    private static IEnumerable<(bool, string)> TwoInputsHoldOnePedal()
    {
        using var e = Engine();
        int keys = e.Midi.AddTestPort("Keys"), pads = e.Midi.AddTestPort("Pads");
        int t = External(e, "X", 1);
        e.Tracks.FindById(t)!.SetMidiInputs(false, TrackMidiRoute.AllChannels,
            [new("test:Keys", TrackMidiRoute.AllChannels, "Keys"), new("test:Pads", TrackMidiRoute.AllChannels, "Pads")]);
        TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: false);
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 64, 127 });
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0xB0, 64, 127 });
        Beats(e, 0.1);
        e.Midi.TryInjectTestMessage(keys, new byte[] { 0xB0, 64, 0 });
        Beats(e, 0.1);
        bool LastSustainUp(List<MidiOutputMessage> msgs) // true when the last CC64 sent is a pedal-up
        {
            int i = msgs.FindLastIndex(m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64);
            return i >= 0 && msgs[i].Bytes[2] < 64;
        }
        var first = e.Midi.ReadTestOutput("X").ToList();
        yield return (first.Any(m => m.Bytes.Length == 3 && m.Bytes[0] == 0xB0 && m.Bytes[1] == 64) && !LastSustainUp(first),
            $"sustain one input lets go stays down while another holds it ({Hex(first)})");
        e.Midi.TryInjectTestMessage(pads, new byte[] { 0xB0, 64, 0 });
        Beats(e, 0.1);
        var last = e.Midi.ReadTestOutput("X").ToList();
        yield return (LastSustainUp(last), $"the last input letting go lifts the shared sustain ({Hex(last)})");
    }

    // SC-005: eight External MIDI tracks with Nota Arp for a minute lose no message.
    private static IEnumerable<(bool, string)> EightArpTracksDropNothing()
    {
        using var e = Engine();
        var tracks = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            int t = External(e, "P" + i, i + 1);
            e.Tracks.FindById(t)?.Devices.AddMidiEffect(Arp);
            e.Tracks.FindById(t)!.Clips.AddMidi(0.0, 120.0);
            e.Tracks.FindById(t)!.Clips.SetNotes(0, new[] { new MidiNote(48 + i, 0.0, 120.0, 0.8f), new MidiNote(55 + i, 0.0, 120.0, 0.8f) });
            tracks.Add(t);
        }
        e.Transport.Play();
        Beats(e, 120.0); // a minute at 120 BPM
        uint dropped = 0;
        int notes = 0;
        foreach (var (t, i) in tracks.Select((t, i) => (t, i)))
        {
            dropped += e.Tracks.FindById(t)?.ExternalMidiDropped ?? 0;
            notes += e.Midi.ReadTestOutput("P" + i).Count(m => IsOn(m.Bytes));
        }
        yield return (dropped == 0 && notes > 8 * 100, $"eight External MIDI tracks through Nota Arp for a minute drop nothing ({notes} notes, {dropped} dropped)");
    }
}
