// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Changing a track's MIDI In while a note it routes is held (#504): the note the old route
// started on the destination ends at the switch, whether MIDI In goes to None or to another
// track, or its track is removed; the new route plays; switching away and back before the next
// block leaves the note to end with its own note-off; the destination's own notes keep sounding;
// a transport stop ends the voices, and a switched-off instrument never heard the route's
// notes, so a later switch has no old note left to release. A replaced instrument never heard
// them either, while an edit that keeps the instrument (a rack chain renamed) keeps them to end.
// A note the destination plays itself on a pitch takes it over: a switch never cuts it.
// The source tracks are muted, so what reaches the master is the destination alone.

using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class MidiSourceSwitchTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0; // frames per beat at 120 BPM
    private const int Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in SwitchReleasesHeldNote()) yield return r;
        foreach (var r in SwitchAndBackKeepsNote()) yield return r;
        foreach (var r in RemovedSourceReleases()) yield return r;
        foreach (var r in OwnNotesKeepSounding()) yield return r;
        foreach (var r in StopForgetsRoutedNotes()) yield return r;
        foreach (var r in BypassedForgetsRoutedNotes()) yield return r;
        foreach (var r in SessionLaunchForgetsRoutedNotes()) yield return r;
        foreach (var r in ReplacedInstrumentForgetsRoutedNotes()) yield return r;
        foreach (var r in RackEditKeepsRoutedNotes()) yield return r;
        foreach (var r in RackChainSwapKeepsOwnNote()) yield return r;
    }

    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) e.RenderOffline(b, Chunk, Sr);
    }

    private static float Peak(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        float peak = 0;
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk)
        {
            e.RenderOffline(b, Chunk, Sr);
            foreach (var x in b) peak = Math.Max(peak, Math.Abs(x));
        }
        return peak;
    }

    // Sources a and b (muted, a armed) and destination d taking its MIDI from a.
    private static Nota.Engine.Engine Routed(out int a, out int b, out int d)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        a = e.Tracks.AddInstrument().Id;
        b = e.Tracks.AddInstrument().Id;
        d = e.Tracks.AddInstrument().Id;
        foreach (int t in new[] { a, b, d }) e.Tracks.FindById(t)?.Devices.TrySetBuiltinInstrument(0);
        e.Tracks.FindById(a)?.SetMute(true);
        e.Tracks.FindById(b)?.SetMute(true);
        e.Tracks.FindById(d)?.SetMidiSource(a);
        TrackArm.Set(e.Tracks, e.Recorder, a, true, additive: false);
        return e;
    }

    // A key held on the source, then the destination's MIDI In switched to None or to the other
    // track: the destination's note ends at once, the key still down; the new route plays.
    private static IEnumerable<(bool, string)> SwitchReleasesHeldNote()
    {
        foreach (bool toTrack in new[] { false, true })
        {
            using var e = Routed(out int a, out int b, out int d);
            e.Midi.NoteOn(60, 0.9f);
            float held = Peak(e, 0.5);
            e.Tracks.FindById(d)?.SetMidiSource(toTrack ? b : -1);
            Beats(e, 2.0);                     // past the release, the key still down
            float after = Peak(e, 0.5);
            string to = toTrack ? "another track" : "None";
            yield return (held > 0.01f && after < 1e-4f,
                $"MIDI In switched to {to} while a routed note is held releases it (peak {held:F3} → {after:G2})");
            yield return ((e.Tracks.FindById(d)?.GetMidiSource() ?? -1) == (toTrack ? b : -1), $"MIDI In reads back as {to} after the switch");
            if (toTrack)
            {
                e.Midi.SendTrackNoteOn(b, 64, 0.9f);
                float routed = Peak(e, 0.5);
                e.Midi.SendTrackNoteOff(b, 64);
                Beats(e, 2.0);
                float ended = Peak(e, 0.5);
                yield return (routed > 0.01f && ended < 1e-4f,
                    $"the new MIDI In plays through the destination and ends with its note-off (peak {routed:F3} → {ended:G2})");
            }
            e.Midi.NoteOff(60);
            Beats(e, 2.0);
            float released = Peak(e, 0.5);
            yield return (released < 1e-4f, $"the old route's note-off after the switch leaves nothing sounding (peak {released:G2})");
        }
    }

    // Switched away and back between two blocks: nothing changed for the destination, so its
    // note keeps sounding and ends with the key.
    private static IEnumerable<(bool, string)> SwitchAndBackKeepsNote()
    {
        using var e = Routed(out int a, out int b, out int d);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(b);
        e.Tracks.FindById(d)?.SetMidiSource(a);
        Beats(e, 2.0);
        float kept = Peak(e, 0.5);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (kept > 0.01f && released < 1e-4f,
            $"MIDI In switched away and back keeps the note until its own note-off (peak {kept:F3} → {released:G2})");
    }

    // The source track removed while its note is held: the destination's note ends; MIDI In
    // still names the removed track (the pickers say so), and undo brings the route back.
    private static IEnumerable<(bool, string)> RemovedSourceReleases()
    {
        using var e = Routed(out int a, out _, out int d);
        e.Midi.NoteOn(60, 0.9f);
        float held = Peak(e, 0.5);
        bool removed = e.Tracks.Remove(e.Tracks.FindById(a)!);
        Beats(e, 2.0);
        float after = Peak(e, 0.5);
        e.Midi.NoteOff(60);
        yield return (removed && held > 0.01f && after < 1e-4f,
            $"removing the MIDI In track while its note is held releases it (peak {held:F3} → {after:G2})");
        yield return ((e.Tracks.FindById(d)?.GetMidiSource() ?? -1) == a, "MIDI In still names the removed track");
        e.History.Undo();
        TrackArm.Set(e.Tracks, e.Recorder, a, true, additive: false);
        e.Midi.NoteOn(62, 0.9f);
        float back = Peak(e, 0.5);
        e.Midi.NoteOff(62);
        yield return (back > 0.01f, $"undoing the removal plays the route again (peak {back:F3})");
    }

    // The destination's own note (Nota Remote on it) isn't part of the route: it keeps sounding
    // through the switch and ends with its own note-off.
    private static IEnumerable<(bool, string)> OwnNotesKeepSounding()
    {
        using var e = Routed(out _, out _, out int d);
        e.Midi.SendTrackNoteOn(d, 72, 0.9f);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 72);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        e.Midi.NoteOff(60);
        yield return (own > 0.01f && released < 1e-4f,
            $"the destination's own note keeps sounding through the switch (peak {own:F3} → {released:G2})");
    }

    // A key held on the source through a transport stop: the stop ends the destination's voices,
    // so a note played on the destination afterwards survives a MIDI In switch.
    private static IEnumerable<(bool, string)> StopForgetsRoutedNotes()
    {
        using var e = Routed(out _, out _, out int d);
        e.Transport.Seek(0); e.Transport.Play();
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Transport.Stop();
        Beats(e, 0.5);                         // the stop flushes the voices, the key still down
        e.Midi.SendTrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 60);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (own > 0.01f && released < 1e-4f,
            $"a switch after a transport stop doesn't cut the destination's new note (peak {own:F3} → {released:G2})");
    }

    // A key held on the source while the destination's instrument is switched off: the instrument
    // never heard it, so a note played on the destination after switching it on survives a switch.
    private static IEnumerable<(bool, string)> BypassedForgetsRoutedNotes()
    {
        using var e = Routed(out _, out _, out int d);
        e.Tracks.FindById(d)?.Devices.SetAudioEffectBypassed(-1, true);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.Devices.SetAudioEffectBypassed(-1, false);
        e.Midi.SendTrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 60);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (own > 0.01f && released < 1e-4f,
            $"a switch doesn't cut a note after the instrument was switched off while the route held one (peak {own:F3} → {released:G2})");
    }

    // A key held on the source while a Session slot starts and stops on the destination: both end
    // the destination's voices, so a note played on the destination afterwards survives a switch.
    private static IEnumerable<(bool, string)> SessionLaunchForgetsRoutedNotes()
    {
        using var e = Routed(out _, out _, out int d);
        e.Session.SetLaunchQuantization(0.0);
        e.Session.AddMidiClip(e.Tracks.FindById(d)!, 0, 4.0);
        e.Session.SetNotes(e.Tracks.FindById(d)!, 0, new[] { new Nota.Engine.MidiNote(72, 3.0, 0.5, 0.9f) });
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Session.LaunchSlot(e.Tracks.FindById(d)!, 0);
        Beats(e, 0.5);
        e.Session.StopSlot(e.Tracks.FindById(d)!);
        Beats(e, 1.0);
        e.Midi.SendTrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 60);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (own > 0.01f && released < 1e-4f,
            $"a switch after a Session slot started and stopped doesn't cut the destination's new note (peak {own:F3} → {released:G2})");
    }

    // A key held on the source, then the destination's instrument replaced: the new instrument never
    // heard that note, so a note played on the destination afterwards survives a switch.
    private static IEnumerable<(bool, string)> ReplacedInstrumentForgetsRoutedNotes()
    {
        using var e = Routed(out _, out _, out int d);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.Devices.TrySetBuiltinInstrument(0);
        Beats(e, 0.5);
        e.Midi.SendTrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 60);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (own > 0.01f && released < 1e-4f,
            $"a switch after the destination's instrument was replaced doesn't cut its new note (peak {own:F3} → {released:G2})");
    }

    // A key held on the source into an Instrument Rack, then a rack chain renamed: the edit forks
    // the rack but keeps its voices, so the note still sounds and a switch must still end it.
    private static IEnumerable<(bool, string)> RackEditKeepsRoutedNotes()
    {
        using var e = Routed(out int a, out _, out int plain);
        e.Tracks.FindById(plain)?.SetMute(true);
        int d = e.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack).Id;
        e.Tracks.FindById(d)?.Rack?.AddChain(0); // a Synth chain (a new rack starts empty)
        e.Tracks.FindById(d)?.SetMidiSource(a);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.Rack?.SetChainName(0, "Lead");
        Beats(e, 0.5);
        float held = Peak(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float after = Peak(e, 0.5);
        e.Midi.NoteOff(60);
        yield return (held > 0.01f && after < 1e-4f,
            $"a switch after a rack chain was renamed still ends the routed note (peak {held:F3} → {after:G2})");
    }

    // A key held on the source into an Instrument Rack, then the chain's instrument replaced (the
    // rack keeps its uid, the child and its voices are new), then the same pitch played on the
    // destination itself: that note is the destination's own, and a switch doesn't cut it.
    private static IEnumerable<(bool, string)> RackChainSwapKeepsOwnNote()
    {
        using var e = Routed(out int a, out _, out int plain);
        e.Tracks.FindById(plain)?.SetMute(true);
        int d = e.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack).Id;
        e.Tracks.FindById(d)?.Rack?.AddChain(0); // a Synth chain (a new rack starts empty)
        e.Tracks.FindById(d)?.SetMidiSource(a);
        e.Midi.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        bool swapped = e.Tracks.FindById(d)?.Rack?.SetChainInstrument(0, 0) ?? false;
        Beats(e, 0.5);
        e.Midi.SendTrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.Tracks.FindById(d)?.SetMidiSource(-1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.Midi.SendTrackNoteOff(d, 60);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (swapped && own > 0.01f && released < 1e-4f,
            $"a switch after a rack chain's instrument was replaced doesn't cut the destination's new note (peak {own:F3} → {released:G2})");
    }
}
