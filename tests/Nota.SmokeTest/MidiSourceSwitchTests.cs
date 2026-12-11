// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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

    private static void Beats(NotaEngine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) e.RenderOffline(b, Chunk, Sr);
    }

    private static float Peak(NotaEngine e, double beats)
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
    private static NotaEngine Routed(out int a, out int b, out int d)
    {
        var e = new NotaEngine();
        e.SetBpm(120);
        e.SetMetronome(false);
        a = e.AddInstrumentTrack();
        b = e.AddInstrumentTrack();
        d = e.AddInstrumentTrack();
        foreach (int t in new[] { a, b, d }) e.SetTrackBuiltinInstrument(t, 0);
        e.SetTrackMute(a, true);
        e.SetTrackMute(b, true);
        e.SetTrackMidiSource(d, a);
        TrackArm.Set(e.RawEngine, a, true, additive: false);
        return e;
    }

    // A key held on the source, then the destination's MIDI In switched to None or to the other
    // track: the destination's note ends at once, the key still down; the new route plays.
    private static IEnumerable<(bool, string)> SwitchReleasesHeldNote()
    {
        foreach (bool toTrack in new[] { false, true })
        {
            using var e = Routed(out int a, out int b, out int d);
            e.NoteOn(60, 0.9f);
            float held = Peak(e, 0.5);
            e.SetTrackMidiSource(d, toTrack ? b : -1);
            Beats(e, 2.0);                     // past the release, the key still down
            float after = Peak(e, 0.5);
            string to = toTrack ? "another track" : "None";
            yield return (held > 0.01f && after < 1e-4f,
                $"MIDI In switched to {to} while a routed note is held releases it (peak {held:F3} → {after:G2})");
            yield return (e.GetTrackMidiSource(d) == (toTrack ? b : -1), $"MIDI In reads back as {to} after the switch");
            if (toTrack)
            {
                e.TrackNoteOn(b, 64, 0.9f);
                float routed = Peak(e, 0.5);
                e.TrackNoteOff(b, 64);
                Beats(e, 2.0);
                float ended = Peak(e, 0.5);
                yield return (routed > 0.01f && ended < 1e-4f,
                    $"the new MIDI In plays through the destination and ends with its note-off (peak {routed:F3} → {ended:G2})");
            }
            e.NoteOff(60);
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
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, b);
        e.SetTrackMidiSource(d, a);
        Beats(e, 2.0);
        float kept = Peak(e, 0.5);
        e.NoteOff(60);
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
        e.NoteOn(60, 0.9f);
        float held = Peak(e, 0.5);
        bool removed = e.RemoveTrack(a);
        Beats(e, 2.0);
        float after = Peak(e, 0.5);
        e.NoteOff(60);
        yield return (removed && held > 0.01f && after < 1e-4f,
            $"removing the MIDI In track while its note is held releases it (peak {held:F3} → {after:G2})");
        yield return (e.GetTrackMidiSource(d) == a, "MIDI In still names the removed track");
        e.Undo();
        TrackArm.Set(e.RawEngine, a, true, additive: false);
        e.NoteOn(62, 0.9f);
        float back = Peak(e, 0.5);
        e.NoteOff(62);
        yield return (back > 0.01f, $"undoing the removal plays the route again (peak {back:F3})");
    }

    // The destination's own note (Nota Remote on it) isn't part of the route: it keeps sounding
    // through the switch and ends with its own note-off.
    private static IEnumerable<(bool, string)> OwnNotesKeepSounding()
    {
        using var e = Routed(out _, out _, out int d);
        e.TrackNoteOn(d, 72, 0.9f);
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 72);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        e.NoteOff(60);
        yield return (own > 0.01f && released < 1e-4f,
            $"the destination's own note keeps sounding through the switch (peak {own:F3} → {released:G2})");
    }

    // A key held on the source through a transport stop: the stop ends the destination's voices,
    // so a note played on the destination afterwards survives a MIDI In switch.
    private static IEnumerable<(bool, string)> StopForgetsRoutedNotes()
    {
        using var e = Routed(out _, out _, out int d);
        e.Seek(0); e.Play();
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.StopTransport();
        Beats(e, 0.5);                         // the stop flushes the voices, the key still down
        e.TrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 60);
        e.NoteOff(60);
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
        e.SetDeviceBypassed(d, -1, true);
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.SetDeviceBypassed(d, -1, false);
        e.TrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 60);
        e.NoteOff(60);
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
        e.SetLaunchQuant(0.0);
        e.AddSessionMidiClip(d, 0, 4.0);
        e.SetSessionNotes(d, 0, new[] { new NotaNote(72, 3.0, 0.5, 0.9f) });
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.LaunchSlot(d, 0);
        Beats(e, 0.5);
        e.StopSlot(d);
        Beats(e, 1.0);
        e.TrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 60);
        e.NoteOff(60);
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
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackBuiltinInstrument(d, 0);
        Beats(e, 0.5);
        e.TrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 60);
        e.NoteOff(60);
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
        e.SetTrackMute(plain, true);
        int d = e.AddInstrumentRackTrack();
        e.RackAddChain(d, 0); // a Synth chain (a new rack starts empty)
        e.SetTrackMidiSource(d, a);
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        e.RackSetChainName(d, 0, "Lead");
        Beats(e, 0.5);
        float held = Peak(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float after = Peak(e, 0.5);
        e.NoteOff(60);
        yield return (held > 0.01f && after < 1e-4f,
            $"a switch after a rack chain was renamed still ends the routed note (peak {held:F3} → {after:G2})");
    }

    // A key held on the source into an Instrument Rack, then the chain's instrument replaced (the
    // rack keeps its uid, the child and its voices are new), then the same pitch played on the
    // destination itself: that note is the destination's own, and a switch doesn't cut it.
    private static IEnumerable<(bool, string)> RackChainSwapKeepsOwnNote()
    {
        using var e = Routed(out int a, out _, out int plain);
        e.SetTrackMute(plain, true);
        int d = e.AddInstrumentRackTrack();
        e.RackAddChain(d, 0); // a Synth chain (a new rack starts empty)
        e.SetTrackMidiSource(d, a);
        e.NoteOn(60, 0.9f);
        Beats(e, 0.5);
        bool swapped = e.RackSetChainInstrument(d, 0, 0);
        Beats(e, 0.5);
        e.TrackNoteOn(d, 60, 0.9f);
        Beats(e, 0.5);
        e.SetTrackMidiSource(d, -1);
        Beats(e, 2.0);
        float own = Peak(e, 0.5);
        e.TrackNoteOff(d, 60);
        e.NoteOff(60);
        Beats(e, 2.0);
        float released = Peak(e, 0.5);
        yield return (swapped && own > 0.01f && released < 1e-4f,
            $"a switch after a rack chain's instrument was replaced doesn't cut the destination's new note (peak {own:F3} → {released:G2})");
    }
}
