// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.SmokeTest;

// External MIDI releases: a Note Off must reach the wire even while the outgoing ring is
// saturated — parked in the instrument and retried ahead of newer messages — and the sustain
// pedal must pass through untouched (the synth owns its holding).
internal static class ExternalMidiReleaseTests
{
    private const string Port = "extmidi-releases";
    private const int Channel = 3;
    private const byte kStatusMask = 0xf0;
    private const byte kNoteOn = 0x90;
    private const byte kNoteOff = 0x80;
    private const byte kControlChange = 0xb0;
    private const byte kSustainPedal = 64;       // the sustain pedal's CC number
    private const byte kSustainFullValue = 127;  // pedal pressed all the way down
    private const byte kSustainReleasedValue = 0;
    private const int TestPitch = 60;

    private static void Tick(Nota.Engine.Engine e)
    {
        var buffer = new float[512];
        for (int i = 0; i < 4; ++i) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
    }

    private static byte[][] Read(Nota.Engine.Engine e) => e.Midi.ReadTestOutput(Port).Select(x => x.Bytes).ToArray();

    // A wire note-on for the test pitch: real velocity; the status byte's channel nibble carries
    // the destination's channel.
    private static bool NoteOn(byte[] b, int pitch) => b.Length == 3 && (b[0] & kStatusMask) == kNoteOn && b[1] == pitch && b[2] > 0;

    // A wire note-off: explicit 0x80 status, or the note-on with velocity 0 spelling (MIDI's
    // second, equivalent Note Off spelling).
    private static bool NoteOff(byte[] b, int pitch) => b.Length == 3 && b[1] == pitch
        && ((b[0] & kStatusMask) == kNoteOff || ((b[0] & kStatusMask) == kNoteOn && b[2] == 0));

    private static Nota.Engine.Engine Setup(out Track source, out Track external)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        source = e.Tracks.AddInstrument();
        source.Devices.SetInstrument(0); // an active instrument: the track's MIDI chain runs
        e.Midi.AddTestPort(Port); // the wire the External MIDI destination sends to
        external = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        external.SetExternalMidi("test:" + Port, Channel);
        external.SetMidiSources([source.Id]);
        Tick(e);
        return e;
    }

    private static (bool, string) ParkedReleasesStillSent()
    {
        using var e = Setup(out var source, out _);
        // A dense clip floods the External MIDI ring faster than the out thread drains it:
        // the offs park while it is full and must all drain — a dropped release would leave a
        // hanging note at the synth. The wire invariant: every pitch's offs equal its ons.
        const int notes = 3000;
        int clip = source.Clips.AddMidi(0, 32);
        var midiNotes = new List<MidiNote>();
        for (int i = 0; i < notes; ++i)
            midiNotes.Add(new MidiNote(36 + (i % 48), i * 0.01, 0.005, 0.8f));
        source.Clips.SetNotes(clip, midiNotes.ToArray());
        e.Transport.Seek(0);
        e.Transport.Play();
        var buffer = new float[512];
        for (int i = 0; i < 32 * 24000; i += 256) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
        e.Transport.Stop();
        Tick(e);
        var sent = Read(e);
        bool paired = true;
        for (int pitch = 36; pitch < 84 && paired; ++pitch)
        {
            int ons = sent.Count(b => NoteOn(b, pitch));
            int offs = sent.Count(b => NoteOff(b, pitch));
            paired = ons == offs;
        }
        int totalOns = sent.Count(b => b.Length == 3 && (b[0] & kStatusMask) == kNoteOn && b[2] > 0);
        return (paired && totalOns > 0, $"every release of a ring-flooding clip reaches the wire ({totalOns} notes, all paired)");
    }

    private static (bool, string) SustainPedalPassesThrough()
    {
        using var e = Setup(out var source, out _);
        e.Midi.SendController(source, kSustainPedal, 1);
        e.Midi.NoteOn(source, TestPitch, 0.8f);
        e.Midi.NoteOff(source, TestPitch);
        e.Midi.SendController(source, kSustainPedal, 0);
        Tick(e);
        var sent = Read(e);
        bool on = sent.Any(b => NoteOn(b, TestPitch));
        bool pedalDown = sent.Any(b => b.Length == 3 && (b[0] & kStatusMask) == kControlChange && b[1] == kSustainPedal && b[2] == kSustainFullValue);
        bool off = sent.Any(b => NoteOff(b, TestPitch));
        bool pedalUp = sent.Any(b => b.Length == 3 && (b[0] & kStatusMask) == kControlChange && b[1] == kSustainPedal && b[2] == kSustainReleasedValue);
        return (on && pedalDown && off && pedalUp, "sustain down, note and pedal-up all reach the wire");
    }

    public static IEnumerable<(bool, string)> Run()
    {
        yield return ParkedReleasesStillSent();
        yield return SustainPedalPassesThrough();
    }
}
