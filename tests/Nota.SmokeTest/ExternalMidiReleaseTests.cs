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

    private static bool TryParkedReleasesOverflow(out uint dropped)
    {
        dropped = 0;
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        var external = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        e.Midi.AddTestPort(Port);
        external.SetExternalMidi("test:" + Port, Channel);
        Tick(e);

        // Fill the output ring with Note Ons only. Pitches 0..16 stay unused so the
        // release burst below consists of exactly 17 Note Offs and nothing else.
        var buffer = new float[512];
        uint previous = external.ExternalMidiDropped;
        bool saturated = false;
        for (int block = 0; block < 96 && !saturated; ++block)
        {
            for (int pitch = 40; pitch < 128; ++pitch) e.Midi.NoteOn(external, pitch, 0.8f);
            e.RenderOffline(buffer, 256, 48000);
            uint current = external.ExternalMidiDropped;
            saturated = current > previous;
            previous = current;
        }
        if (!saturated) return false;

        // The first 16 releases are parked without incrementing `dropped`. Any increase
        // here therefore proves that the 17th release overflowed the parking list. No
        // Transport.Stop() or output read is allowed to flush/cover the releases first.
        uint before = external.ExternalMidiDropped;
        for (int pitch = 0; pitch < 17; ++pitch) e.Midi.NoteOff(external, pitch);
        e.RenderOffline(buffer, 256, 48000);
        dropped = external.ExternalMidiDropped - before;
        return dropped > 0;
    }

    private static (bool, string) ParkedReleasesOverflow()
    {
        const int maxAttempts = 12; // only the thread scheduling varies between attempts
        for (int attempt = 1; attempt <= maxAttempts; ++attempt)
            if (TryParkedReleasesOverflow(out uint dropped))
                return (true, $"17 Note Offs overflowed the 16-slot parking list ({dropped} drops, attempt {attempt})");
        return (false, $"40 isolated Note Offs did not overflow the 16-slot parking list in {maxAttempts} attempts");
    }

    private static (bool, string) ParkedReleasesStillSent()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        e.Midi.AddTestPort(Port);

        var external = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        external.SetExternalMidi("test:" + Port, Channel);
        Tick(e);

        // Play so the MIDI pipeline runs normally
        e.Transport.Play();

        // Flood the External MIDI ring with live Note Ons (no clip). The offs will park while
        // it is full and must all drain — a dropped release would leave a hanging note at the
        // synth. The wire invariant: every pitch's offs equal its ons.
        const int notes = 3000;
        var buffer = new float[512];

        // First saturate the ring with Note Ons
        for (int i = 0; i < notes; i += 16)
        {
            for (int j = 0; j < 16 && (i + j) < notes; ++j)
                e.Midi.NoteOn(external, 36 + ((i + j) % 48), 0.8f);
            e.RenderOffline(buffer, 256, 48000);
            e.Poll();
        }

        // Then send all Note Offs — they must park and drain without drops
        for (int i = 0; i < notes; i += 16)
        {
            for (int j = 0; j < 16 && (i + j) < notes; ++j)
                e.Midi.NoteOff(external, 36 + ((i + j) % 48));
            e.RenderOffline(buffer, 256, 48000);
            e.Poll();
        }

        // Give the MIDI out thread ample time to drain all parked releases
        for (int i = 0; i < 256; ++i) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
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

    private static (bool, string) SustainPedalUpOverflow()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120); e.Transport.SetMetronome(false);
        e.Midi.AddTestPort(Port);
        var external = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        external.SetExternalMidi("test:" + Port, Channel);
        e.Transport.Play();
        Tick(e);

        var buffer = new float[512];
        // Saturate the ring with Note Ons so subsequent messages are parked
        const int notes = 3000;
        for (int i = 0; i < notes; i += 16)
        {
            for (int j = 0; j < 16 && (i + j) < notes; ++j)
                e.Midi.NoteOn(external, 36 + ((i + j) % 48), 0.8f);
            e.RenderOffline(buffer, 256, 48000);
            e.Poll();
        }

        // Send sustain pedal-up (CC 64, value 0) — it is a release message and will be parked
        e.Midi.SendController(external, kSustainPedal, kSustainReleasedValue);
        // Give the MIDI out thread time to drain the parked pedal-up
        for (int i = 0; i < 256; ++i) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
        Tick(e);

        var sent = Read(e);
        bool pedalUp = sent.Any(b => b.Length == 3 && (b[0] & kStatusMask) == kControlChange
            && b[1] == kSustainPedal && b[2] == kSustainReleasedValue);
        return (pedalUp, "sustain pedal-up queued while ring is full reaches the wire");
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
        yield return ParkedReleasesOverflow();
        yield return ParkedReleasesStillSent();
        yield return SustainPedalPassesThrough();
        yield return SustainPedalUpOverflow();
    }
}
