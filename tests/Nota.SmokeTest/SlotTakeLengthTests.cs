// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A Session slot's next-take length (#503, specs/106): an empty slot records a take of its own
// length — or follows the Session record length (Global), or runs until stopped (Open) — while
// the tempo, the global length, other slots and existing clips stay as they are. The value
// belongs to the slot: a cancelled count-in, a retry, a kept take, Undo/Redo, clip edits, scene
// edits and save/reopen all leave it where it was. Device-free: MIDI takes from the live note
// path, audio takes from internal resampling.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SlotTakeLengthTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;   // frames per beat at 120 BPM
    private const int Chunk = 256;

    private static readonly SlotTakeLengthInfo Global = new(TakeLengthMode.Global);
    private static readonly SlotTakeLengthInfo Open = new(TakeLengthMode.Open);
    private static SlotTakeLengthInfo Bars(int bars, int beats = 0) => new(TakeLengthMode.Fixed, bars, beats);

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Values()) yield return r;
        foreach (var r in Meter()) yield return r;
        foreach (var r in TwoSlots()) yield return r;
        foreach (var r in GlobalAndOpen()) yield return r;
        foreach (var r in SeveralSlotsAtOnce()) yield return r;
        foreach (var r in AudioSlot()) yield return r;
        foreach (var r in FixedAtOrOverTheLoop()) yield return r;
        foreach (var r in FixedTwiceTheLoop()) yield return r;
        foreach (var r in FixedTwiceTheLoopWithTempoMap()) yield return r;
        foreach (var r in FixedBeforeTheLoop()) yield return r;
        foreach (var r in FixedLoopEnabledLate()) yield return r;
        foreach (var r in FixedSeekPastTheLoop()) yield return r;
        foreach (var r in FixedAcrossTempoChange()) yield return r;
        foreach (var r in FixedFromTheQuantumWithTempoMap()) yield return r;
        foreach (var r in StoppedByHandStaysOnTheGrid()) yield return r;
        foreach (var r in FixedLoopsWithoutLag()) yield return r;
        foreach (var r in RecordingAcrossTheLoop()) yield return r;
        foreach (var r in BoundaryRightBeforeTheLoopEnd()) yield return r;
        foreach (var r in LoopWrapAcrossTempoChange()) yield return r;
        foreach (var r in TempoEditedWhileWaiting()) yield return r;
        foreach (var r in SeekBackBeforeTheBoundary()) yield return r;
        foreach (var r in JoinedSlotWaits()) yield return r;
        foreach (var r in FixedAudioRetry()) yield return r;
        foreach (var r in CancelledCountIn()) yield return r;
        foreach (var r in StoppedWhileWaiting()) yield return r;
        foreach (var r in StoppedEarly()) yield return r;
        foreach (var r in StoppedAfterBackToArrangement()) yield return r;
        foreach (var r in StoppedAfterCancelLaunch()) yield return r;
        foreach (var r in AudioStoppedEarly()) yield return r;
        foreach (var r in KeptUndoRedo()) yield return r;
        foreach (var r in BelongsToTheSlot()) yield return r;
        foreach (var r in SceneEdits()) yield return r;
        foreach (var r in Retry(Global)) yield return r;
        foreach (var r in Retry(Bars(1))) yield return r;
        foreach (var r in SaveAndReopen()) yield return r;
    }

    private static bool Same(SlotTakeLengthInfo a, SlotTakeLengthInfo b) => a.Mode == b.Mode && a.Bars == b.Bars && a.Beats == b.Beats;
    private static SlotTakeLengthInfo Get(Nota.Engine.Engine e, Track t, int s) => e.Session.TryGetSlotTakeLength(t, s, out var v) ? v : new SlotTakeLengthInfo(TakeLengthMode.Global, -1, -1);
    private static string Show(SlotTakeLengthInfo v) => $"{v.Mode} {v.Bars}.{v.Beats}";

    // Set, read back, refuse what's out of range, resolve to beats.
    private static IEnumerable<(bool, string)> Values()
    {
        using var e = Armed(out var t);
        yield return (Same(Get(e, t, 0), Global), $"a slot starts Global ({Show(Get(e, t, 0))})");
        bool set3 = e.Session.SetSlotTakeLength(t, 0, Bars(3));
        yield return (set3 && Same(Get(e, t, 0), Bars(3)), $"Fixed 3 bars reads back ({Show(Get(e, t, 0))})");
        bool setOpen = e.Session.SetSlotTakeLength(t, 1, new SlotTakeLengthInfo(TakeLengthMode.Open, 5, 2));
        yield return (setOpen && Same(Get(e, t, 1), Open), "Open reads back with no bars or beats");
        var refused = new[]
        {
            ("0 + 0", Bars(0)), ("65 bars", Bars(65)), ("64 bars + 1", Bars(64, 1)), ("beats 32", Bars(0, 32)),
            ("negative", Bars(-1)), ("mode 7", new SlotTakeLengthInfo((TakeLengthMode)7)),
        };
        foreach (var (what, v) in refused)
            yield return (!e.Session.SetSlotTakeLength(t, 0, v) && Same(Get(e, t, 0), Bars(3)), $"refused: {what}; the value stays");
        using (var probe = new Nota.Engine.Engine())
        {
            var rogue = probe.Tracks.AddInstrument();
            // Same track instance isn't valid on e, so test out-of-range scene and cross-engine behavior separately; check sceneCount here.
            _ = rogue;
        }
        yield return (!e.Session.SetSlotTakeLength(t, e.Session.SceneCount, Bars(1))
                      && !e.Session.TryGetSlotTakeLength(t, e.Session.SceneCount, out _),
            "an unknown scene is refused");
        yield return (e.Session.SetSlotTakeLength(t, 2, Bars(64)) && e.Session.SetSlotTakeLength(t, 3, Bars(0, 1)), "1 beat and 64 bars are the limits");

        e.Session.RecordLengthBeats = 8;
        yield return (Near(e.Session.GetSlotTakeBeats(t, 0), 12) && Near(e.Session.GetSlotTakeBeats(t, 1), 0) && Near(e.Session.GetSlotTakeBeats(t, 4), 8)
                      && Near(e.Session.GetSlotTakeBeats(t, 3), 1),
            $"resolved beats: Fixed 3 bars = 12, Open = 0, Global = the record length ({e.Session.GetSlotTakeBeats(t, 0)}, {e.Session.GetSlotTakeBeats(t, 1)}, {e.Session.GetSlotTakeBeats(t, 4)})");
        e.Session.SetSlotTakeLength(t, 0, Bars(2, 3));
        yield return (Near(e.Session.GetSlotTakeBeats(t, 0), 11), "2 bars 3 beats in 4/4 = 11 beats");
    }

    // Bars count in the meter in effect: 3 bars of 7/8 are 21 beats; the bar count is kept.
    private static IEnumerable<(bool, string)> Meter()
    {
        using var e = Armed(out var t);
        e.Session.SetSlotTakeLength(t, 0, Bars(3));
        e.Transport.SetTimeSignature(7, 8);
        Beats(e, 0.1); // the meter reaches the transport on a render
        yield return (Near(e.Session.GetSlotTakeBeats(t, 0), 21) && Same(Get(e, t, 0), Bars(3)),
            $"3 bars in 7/8 = 21 beats, still 3 bars ({e.Session.GetSlotTakeBeats(t, 0)})");
        bool beats6 = e.Session.SetSlotTakeLength(t, 1, Bars(1, 6));
        yield return (beats6 && Near(e.Session.GetSlotTakeBeats(t, 1), 13), "1 bar 6 beats in 7/8 = 13 beats");
    }

    // Slot A 3 bars, slot B 8 bars on another track: A's take is 3 bars and nothing else changes.
    private static IEnumerable<(bool, string)> TwoSlots()
    {
        using var e = Armed(out var a);
        var b = e.Tracks.AddInstrument();
        var other = e.Tracks.AddInstrument();
        e.Session.AddMidiClip(other, 0, 4);
        e.Session.SetSlotTakeLength(a, 0, Bars(3));
        e.Session.SetSlotTakeLength(b, 0, Bars(8));
        e.Session.RecordLengthBeats = 0;
        Rolling(e);
        e.Recorder.RecordSlot(a, 0);                    // records from beat 4
        Beats(e, 3.6);                                // ~beat 4.1
        bool recording = e.Session.GetSlotState(a, 0) == SlotState.Recording;
        Beats(e, 11.6);                               // ~beat 15.7
        bool stillRecording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 0.6);                                // ~beat 16.3
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stillRecording && stopped && e.Session.GetSlotState(a, 0) == SlotState.Playing,
            $"a 3-bar slot records from the boundary and stops after 3 bars by itself (rec {recording}, at 15.7 {stillRecording}, at 16.3 stopped {stopped}, state {e.Session.GetSlotState(a, 0)})");
        yield return (Near(e.Session.GetSlotLength(a, 0), 12, 1e-9), $"the take is 3 bars long ({e.Session.GetSlotLength(a, 0)})");
        yield return (Same(Get(e, b, 0), Bars(8)) && e.Session.RecordLengthBeats == 0 && Near(e.Transport.Bpm, 120, 1e-9)
                      && Near(e.Session.GetSlotLength(other, 0), 4, 1e-9),
            "slot B, the global length, the tempo and other clips are unchanged");

        // A slot's own length wins over the global one.
        e.Session.RecordLengthBeats = 16;
        e.Session.SetSlotTakeLength(a, 1, Bars(3));
        e.Recorder.RecordSlot(a, 1);
        Beats(e, 0.01);
        yield return (Near(e.Session.GetSlotLength(a, 1), 12, 1e-9), $"with the global length at 4 bars the slot still makes 3 bars ({e.Session.GetSlotLength(a, 1)})");
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Global follows the toolbar's length; Open runs until stopped even with a global length.
    private static IEnumerable<(bool, string)> GlobalAndOpen()
    {
        using var e = Armed(out var t);
        e.Session.RecordLengthBeats = 8;
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 0.01);
        yield return (Near(e.Session.GetSlotLength(t, 0), 8, 1e-9), $"a Global slot records the record length ({e.Session.GetSlotLength(t, 0)})");
        e.Recorder.StopSessionRecording();
        e.Session.RecordLengthBeats = 16;
        yield return (Near(e.Session.GetSlotTakeBeats(t, 1), 16), "a Global slot follows a changed record length");

        e.Session.RecordLengthBeats = 8;
        e.Session.SetSlotTakeLength(t, 1, Open);
        e.Recorder.RecordSlot(t, 1);
        double from = e.Transport.PositionBeats;
        Beats(e, 4.0 - from % 4.0 + 12.5);             // 12.5 beats into the take
        bool runs = e.Session.TryGetRecordTarget(out _, out _, out _);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        double len = e.Session.GetSlotLength(t, 1);
        yield return (runs && Near(len % 4.0, 0, 1e-9) && len >= 12,
            $"an Open slot runs past the record length until stopped, then is cut to whole bars ({runs}, {len})");
        e.Session.SetSlotTakeLength(t, 2, Bars(2));
        e.Session.SetSlotTakeLength(t, 2, Global);
        yield return (Same(Get(e, t, 2), Global), "a slot set back to Global reads Global");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Two slots recording together (specs/086), 1 bar and 2 bars: each lands on its own length.
    private static IEnumerable<(bool, string)> SeveralSlotsAtOnce()
    {
        using var e = Armed(out var a);
        var b = e.Tracks.AddInstrument();
        b.Devices.TrySetBuiltinInstrument(0);
        b.SetArmed(true);
        e.Session.SetSlotTakeLength(a, 0, Bars(1));
        e.Session.SetSlotTakeLength(b, 0, Bars(2));
        Rolling(e);
        e.Recorder.RecordSlot(a, 0);                    // from beat 4
        Beats(e, 0.5);
        e.Recorder.RecordSlot(b, 0);                    // joins, from beat 4 as well
        Beats(e, 7.6);                                // ~beat 8.6: a landed, b records on
        SlotState sa = e.Session.GetSlotState(a, 0), sb = e.Session.GetSlotState(b, 0);
        yield return (sa == SlotState.Playing && sb == SlotState.Recording, $"the 1-bar slot lands while the 2-bar slot keeps recording (states {sa}, {sb})");
        Beats(e, 4.0);                                // ~beat 12.6
        sb = e.Session.GetSlotState(b, 0);
        yield return (sb == SlotState.Playing && !e.Session.TryGetRecordTarget(out _, out _, out _)
                      && Near(e.Session.GetSlotLength(a, 0), 4, 1e-9) && Near(e.Session.GetSlotLength(b, 0), 8, 1e-9),
            $"the 2-bar slot lands after 2 bars and the take ends (state {sb}, lengths {e.Session.GetSlotLength(a, 0)}, {e.Session.GetSlotLength(b, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // An audio slot prepared for 1 bar keeps a 1-bar take.
    private static IEnumerable<(bool, string)> AudioSlot()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Bars(1));
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 3.6);                                // ~beat 4.1
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        Beats(e, 5.0);                                // ~beat 9.1
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stopped && Near(e.Session.GetSlotLength(rec, 0), 4, 1e-9) && Same(Get(e, rec, 0), Bars(1)),
            $"an audio slot prepared for 1 bar records 1 bar and stops (rec {recording}, stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A Fixed length of a loop's length or more still stops after one loop (#1439): the audio
    // lane's elapsed grows with the recorded frames, not with the wrapped playhead, which resets
    // at every wrap and never reaches a length as long as the loop.
    private static IEnumerable<(bool, string)> FixedAtOrOverTheLoop()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Bars(1)); // Fixed 1 bar = 4 beats
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 0.0, 4.0); // the loop is exactly the take's length
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 0.5); // ~beat 1 of the loop
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        Beats(e, 5.0); // past one full loop
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stopped && Near(e.Session.GetSlotLength(rec, 0), 4, 1e-9),
            $"a Fixed length equal to the loop stops after one loop (rec {recording}, stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A Fixed length twice the loop still stops after its own length, not after one loop
    // (#1439): the lane's elapsed grows with its captured frames, so the take records two
    // loops' worth before it lands.
    private static IEnumerable<(bool, string)> FixedTwiceTheLoop()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Bars(2)); // Fixed 2 bars = 8 beats
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 0.0, 4.0); // the loop is half the take's length
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 0.5); // ~beat 1 of the loop
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        Beats(e, 4.0); // ~beat 4.5: four beats in, past the loop's length — the take runs on
        bool stillRecording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 4.3); // ~beat 8.8: past two loops
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stillRecording && stopped && Near(e.Session.GetSlotLength(rec, 0), 8, 0.2),
            $"a Fixed length twice the loop stops after its length (rec {recording}, at 4.5 {stillRecording}, at 8.8 stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A looped fixed take counts the loop's own tempo repeated per pass, not a straight map run
    // past the loop end (#1441 review): the transport replays the loop region at its tempo, so
    // eight beats of it are four seconds at 120 — the map's slower half after beat 4 is never
    // heard while the loop runs, and the take must not wait for it.
    private static IEnumerable<(bool, string)> FixedTwiceTheLoopWithTempoMap()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 60)]);
        e.Session.SetSlotTakeLength(rec, 0, Bars(2)); // Fixed 2 bars = 8 beats
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 0.0, 4.0); // the loop is half the take's length
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 0.5); // ~beat 1 of the loop
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        Beats(e, 4.0); // four beats of the loop at 120: two seconds — the take runs on
        bool stillRecording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 4.3); // past two passes of the loop: eight beats — the take stops
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stillRecording && stopped && Near(e.Session.GetSlotLength(rec, 0), 8, 0.2),
            $"a looped Fixed length stops after its length with a tempo map (rec {recording}, at 4.5 {stillRecording}, at 8.8 stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A take starting before the loop counts its initial stretch on the straight map (#1441
    // review): folding a negative elapsed back through the map's tempo change at the loop start
    // reported four covered beats before any audio was captured — a four-beat take ended at once.
    private static IEnumerable<(bool, string)> FixedBeforeTheLoop()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(8, 60)]);
        e.Session.SetSlotTakeLength(rec, 0, Bars(1)); // Fixed 1 bar = 4 beats
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 8.0, 12.0); // the loop opens where the tempo changes
        Rolling(e);
        e.Session.SetLaunchQuantization(0.0); // the take records from the press, not the next quantum (#1440)
        e.Recorder.RecordSlot(rec, 0); // from ~beat 0.5, before the loop
        Beats(e, 1.0); // ~beat 1.5: a second and a half of playback — the take records on
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        Beats(e, 4.0); // ~beat 6: past the stretch's four beats at 120 — the take has stopped
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (recording && stopped && Near(e.Session.GetSlotLength(rec, 0), 4, 0.3),
            $"a take starting before the loop counts its stretch normally (rec {recording}, stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A loop switched on with the playhead already past its end plays on past it (#981): no pass
    // ever happens, so a looped fixed take counts the straight map, not the loop's tempo (#1441
    // review). The map halves at beat 4; the loop is 0–4, enabled at beat 6 — the take must wait
    // for its eight beats of real playback, not six.
    private static IEnumerable<(bool, string)> FixedLoopEnabledLate()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 60)]);
        e.Session.SetSlotTakeLength(rec, 0, Bars(2)); // Fixed 2 bars = 8 beats
        e.Transport.SetCountIn(0);
        Rolling(e);
        e.Session.SetLaunchQuantization(0.0); // the take records from the press, not the next quantum (#1440)
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 7.5); // ~beat 6: the playhead has passed the loop's end (4)
        e.Transport.SetLoop(true, 0.0, 4.0); // the loop takes over never — it plays on (#981)
        Beats(e, 3.0); // ~beat 7.5: six played beats — the straight clock says seven and a half
        bool stillRecording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 3.0); // ~beat 9: eight played beats — the take stops
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (stillRecording && stopped && Near(e.Session.GetSlotLength(rec, 0), 8, 0.3),
            $"a loop enabled past its end does not shorten a fixed take (at 7.5 recording {stillRecording}, at 9 stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A seek past the loop end during a looped take keeps the beats counted before it (#1441
    // review): the transport plays on from the seek, and the elapsed clock would re-map every
    // frame captured during the loop passes through the straight map — the map's slower half
    // after beat 4 is time the looping never played, so the count drops and the take runs on
    // past its length. Greptile's example: 120 at 0, 60 at 4, 120 at 8, loop 0–4, a twelve-
    // beat take from 0, seek to 8 after two passes — eight counted beats must stay eight.
    private static IEnumerable<(bool, string)> FixedSeekPastTheLoop()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 60), new TempoPoint(8, 120)]);
        e.Session.SetSlotTakeLength(rec, 0, Bars(3)); // Fixed 3 bars = 12 beats
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 0.0, 4.0);
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 8.0); // two passes of the loop: eight beats counted (four seconds at 120)
        e.Transport.Seek(8.0); // past the loop end: the transport plays on (#981)
        Beats(e, 1.0); // one beat at 120: the count is nine — the take records on
        bool stillRecording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 3.5); // three and a half played beats: the count passes twelve — the take stops
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        yield return (stillRecording && stopped && Near(e.Session.GetSlotLength(rec, 0), 12, 0.3),
            $"a seek past the loop end keeps the counted beats (at 9 still recording {stillRecording}, at 12.5 stopped {stopped}, length {e.Session.GetSlotLength(rec, 0)})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A tempo-map change mid-take moves the stop with the map, not with the frame count (#1441
    // review): a fixed length counts the beats its frames cover — eight beats from the press,
    // the map halving at beat 4, the take ends at musical beat 8.5. Counting the frames at the
    // new tempo alone would stretch the clock and stop the take two beats late.
    private static IEnumerable<(bool, string)> FixedAcrossTempoChange()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 60)]); // the map halves at beat 4
        e.Session.SetSlotTakeLength(rec, 0, Bars(2)); // Fixed 2 bars = 8 beats
        e.Transport.SetCountIn(0);
        Rolling(e);
        e.Session.SetLaunchQuantization(0.0); // the take records from the press, not the next quantum (#1440)
        e.Recorder.RecordSlot(rec, 0); // capture from the press (~beat 0.5)
        Beats(e, 3.5);                 // ~beat 4: three and a half beats at 120 — 1.75 s of audio
        Beats(e, 8.0);                 // 4 s at 60 = four musical beats: ~beat 8
        Beats(e, 2.0);                 // one more second = one beat: past the take's end (beat 8.5)
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        int idx = e.Session.SlotToArrangement(rec, 0, 32.0);
        long frames = idx >= 0 && rec.Clips.TryGetAudioClipInfo(idx, out var ci) && e.Audio.TryGetSampleInfo(ci.SampleId, out var si) ? si.Frames : -1;
        double seconds = frames / Sr;
        yield return (stopped && Math.Abs(seconds - 6.25) < 0.3,
            $"a tempo-map change mid-take still ends a fixed take at its length (stopped {stopped}, {seconds:F2} s, want 6.25)");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // The same map with the launch quantum on (#1440): the press at ~beat 0.5 waits for beat 4,
    // where the map halves, so the length counts from there — four beats at 60, four seconds —
    // and nothing captured while waiting is spent on it.
    private static IEnumerable<(bool, string)> FixedFromTheQuantumWithTempoMap()
    {
        using var e = Resampling(out var rec);
        e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 60)]);
        e.Session.SetSlotTakeLength(rec, 0, Bars(1)); // Fixed 1 bar = 4 beats
        Rolling(e);                                    // quantum 4
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 3.0);                                 // ~beat 3.5: still waiting
        bool pending = e.Session.GetSlotState(rec, 0) == SlotState.RecordPending;
        Beats(e, 7.5);                                 // 0.25 s to beat 4, then 3.5 s of the take's 4
        bool recording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 2.0);                                 // one more second: past its length
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        int idx = e.Session.SlotToArrangement(rec, 0, 32.0);
        long frames = idx >= 0 && rec.Clips.TryGetAudioClipInfo(idx, out var ci) && e.Audio.TryGetSampleInfo(ci.SampleId, out var si) ? si.Frames : -1;
        double seconds = frames / Sr;
        yield return (pending && recording && stopped && Math.Abs(seconds - 4.0) < 0.1,
            $"a fixed take from the quantum counts its length on the tempo map (pending {pending}, recording {recording}, stopped {stopped}, {seconds:F2} s, want 4)");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // How far the playing slot's loop start sits from the grid of one bar, in beats (-2..2).
    private static double OffGrid(Nota.Engine.Engine e, Track t)
    {
        double d = (e.Transport.PositionBeats - e.Session.GetSlotPosition(t)) % 4.0;
        return d > 2.0 ? d - 4.0 : d < -2.0 ? d + 4.0 : d;
    }

    // As Beats, polling only every `chunks` blocks, as the app's timer does (~33 ms).
    private static void BeatsPolled(Nota.Engine.Engine e, double beats, int chunks)
    {
        var b = new float[Chunk * 2];
        int blocks = (int)Math.Round(beats * Spb / Chunk);
        for (int i = 1; i <= blocks; i++) { e.RenderOffline(b, Chunk, Sr); if (i % chunks == 0) e.Poll(); }
    }

    // An audio take stopped by hand is cut to whole quanta and waits for the quantum to play on
    // (#1442 review): starting at the press would leave the clip off the grid for good.
    private static IEnumerable<(bool, string)> StoppedByHandStaysOnTheGrid()
    {
        foreach (double at in new[] { 3.6, 4.3, 7.5 })
        {
            using var e = Resampling(out var rec);
            e.Session.SetSlotTakeLength(rec, 0, Open);
            e.Transport.SetCountIn(0);
            e.Session.SetLaunchQuantization(4.0);
            e.Transport.Seek(0.0);
            e.Recorder.RecordSlot(rec, 0); // from beat 0, a boundary
            Beats(e, at);
            e.Recorder.StopSessionRecording();
            Beats(e, 5.0);
            double off = OffGrid(e, rec);
            yield return (e.Session.GetSlotState(rec, 0) == SlotState.Playing && Near(off, 0.0, 0.03),
                $"a take stopped by hand at beat {at} plays on the grid (off by {off:F3} beats)");
            e.Session.StopAll();
            e.Transport.Stop();
        }
    }

    // A fixed take loops at once, and its end is only seen on the next poll (#1442 review): the
    // clip starts as far in as the playhead has moved on, also when the transport loop wraps there.
    private static IEnumerable<(bool, string)> FixedLoopsWithoutLag()
    {
        foreach (bool loop in new[] { false, true })
        {
            using var e = Resampling(out var rec);
            e.Session.SetSlotTakeLength(rec, 0, Bars(1));
            e.Transport.SetCountIn(0);
            e.Session.SetLaunchQuantization(16.0); // at once, not at the quantum
            if (loop) e.Transport.SetLoop(true, 0.0, 4.0);
            e.Transport.Seek(0.0);
            e.Recorder.RecordSlot(rec, 0);
            BeatsPolled(e, 5.5, 13); // a poll every ~70 ms: 0.14 beats
            double off = OffGrid(e, rec);
            yield return (e.Session.GetSlotState(rec, 0) == SlotState.Playing && Near(off, 0.0, 0.03),
                $"a fixed take loops from its own end, not from the poll that saw it (loop {loop}, off by {off:F3} beats)");
            e.Session.StopAll();
            e.Transport.Stop();
        }
    }

    // Under a transport loop the playhead comes back before the boundary the take started on
    // (#1442 review): the slot still records, it does not wait again on every pass.
    private static IEnumerable<(bool, string)> RecordingAcrossTheLoop()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Open);
        e.Transport.SetLoop(true, 0.0, 8.0);
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 2.0); // ~beat 2.5: the boundary at 4 is ahead
        var before = e.Session.GetSlotState(rec, 0);
        Beats(e, 3.0); // ~beat 5.5
        var first = e.Session.GetSlotState(rec, 0);
        Beats(e, 4.0); // ~beat 1.5 of the next pass
        var second = e.Session.GetSlotState(rec, 0);
        yield return (before == SlotState.RecordPending && first == SlotState.Recording && second == SlotState.Recording,
            $"a take reads as waiting only before its boundary, not on the next pass of the loop ({before}, {first}, {second})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // The boundary sits right before the loop's end (#1442 review): the playhead crosses it and
    // wraps between two polls, and the take must still open there — it used to be dropped whole.
    private static IEnumerable<(bool, string)> BoundaryRightBeforeTheLoopEnd()
    {
        int kept = 0;
        const int n = 8;
        double worst = 0.0;
        for (int k = 0; k < n; k++)
        {
            using var e = Resampling(out var rec);
            e.Session.SetSlotTakeLength(rec, 0, Open);
            e.Transport.SetLoop(true, 0.0, 4.01);
            Rolling(e);
            BeatsPolled(e, k * 0.03, 1);
            double press = e.Transport.PositionBeats;
            e.Recorder.RecordSlot(rec, 0);
            BeatsPolled(e, 7.0 - press, 6); // three beats past the boundary at 4
            e.Recorder.StopSessionRecording();
            Beats(e, 0.05);
            double beats = e.Session.TryGetAudioSlot(rec, 0, out var slot) && e.Audio.TryGetSampleInfo(slot.SampleId, out var si) ? si.Frames / Spb : 0.0;
            if (beats > 0.0) kept++;
            worst = Math.Max(worst, Math.Abs(beats - 3.0));
            e.Session.StopAll();
            e.Transport.Stop();
        }
        yield return (kept == n && worst < 0.1,
            $"a boundary right before the loop's end still opens the take ({kept} of {n} kept, at most {worst:F3} beats off)");
    }

    // The tempo differs before and after the wrap (#1442 review): the frames since the boundary are
    // counted at both tempos, or the take opens late and loses its first sound.
    private static IEnumerable<(bool, string)> LoopWrapAcrossTempoChange()
    {
        double worst = 0.0;
        for (int k = 0; k < 8; k++)
        {
            using var e = Resampling(out var rec);
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 30)]);
            e.Session.SetSlotTakeLength(rec, 0, Open);
            e.Transport.SetLoop(true, 0.0, 4.05); // the last stretch plays four times slower: 0.1 s
            Rolling(e);
            BeatsPolled(e, k * 0.08, 1);
            double press = e.Transport.PositionBeats;
            e.Recorder.RecordSlot(rec, 0);
            BeatsPolled(e, 7.0 - press, 48); // 0.26 s: the boundary at 4 and the wrap can fall between two polls
            e.Recorder.StopSessionRecording();
            Beats(e, 0.05);
            double beats = e.Session.TryGetAudioSlot(rec, 0, out var slot) && e.Audio.TryGetSampleInfo(slot.SampleId, out var si) ? si.Frames / Spb : 0.0;
            worst = Math.Max(worst, Math.Abs(beats - 3.0)); // in beats at 120: the time since the boundary
            e.Session.StopAll();
            e.Transport.Stop();
        }
        yield return (worst < 0.1, $"a take keeps everything from its boundary when the tempo changes at the loop's wrap (at most {worst:F3} beats off)");
    }

    // The Tempo lane is edited while the take waits (#1442 review): the frames since the boundary
    // follow the tempo played, not the one the take began with.
    private static IEnumerable<(bool, string)> TempoEditedWhileWaiting()
    {
        double worst = 0.0;
        for (int k = 0; k < 6; k++)
        {
            using var e = Resampling(out var rec);
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(16, 60)]);
            e.Session.SetSlotTakeLength(rec, 0, Open);
            Rolling(e);
            BeatsPolled(e, k * 0.08, 1);
            double press = e.Transport.PositionBeats;
            e.Recorder.RecordSlot(rec, 0);
            BeatsPolled(e, 1.0, 1);
            e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(4, 30)]); // slower from the boundary on
            BeatsPolled(e, 6.0 - press, 48);
            e.Recorder.StopSessionRecording();
            Beats(e, 0.05);
            double beats = e.Session.TryGetAudioSlot(rec, 0, out var slot) && e.Audio.TryGetSampleInfo(slot.SampleId, out var si) ? si.Frames / Spb : 0.0;
            worst = Math.Max(worst, Math.Abs(beats - 3.0)); // in beats at 120: the time since the boundary
            e.Session.StopAll();
            e.Transport.Stop();
        }
        yield return (worst < 0.1, $"a tempo edit while a take waits keeps its first sound (at most {worst:F3} beats off)");
    }

    // A seek back from right before the loop's end is no wrap (#1442 review): the boundary there was
    // never reached, so the take waits on and opens when the playhead does reach it.
    private static IEnumerable<(bool, string)> SeekBackBeforeTheBoundary()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Open);
        e.Transport.SetLoop(true, 0.0, 4.01);
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        BeatsPolled(e, 3.96 - e.Transport.PositionBeats, 1);
        double from = e.Transport.PositionBeats;
        e.Transport.Seek(1.0);
        BeatsPolled(e, 1.0, 1); // ~beat 2
        var waiting = e.Session.GetSlotState(rec, 0);
        BeatsPolled(e, 5.0 - e.Transport.PositionBeats, 1); // one beat past the boundary at 4
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        double beats = e.Session.TryGetAudioSlot(rec, 0, out var slot) && e.Audio.TryGetSampleInfo(slot.SampleId, out var si) ? si.Frames / Spb : 0.0;
        yield return (from is > 3.9 and < 4.0 && waiting == SlotState.RecordPending && Near(beats, 1.0, 0.1),
            $"a seek back from {from:F2} is not taken for a wrap ({waiting}, {beats:F3} beats kept, want 1)");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A second audio slot pressed before the boundary joins the take and waits with it (#1442 review).
    private static IEnumerable<(bool, string)> JoinedSlotWaits()
    {
        using var e = new Nota.Engine.Engine();
        e.Diagnostics.SetTestInputDevice(2); // only slots on hardware inputs share a take
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        Track a = e.Tracks.AddAudio(), b = e.Tracks.AddAudio();
        a.SetArmed(true);
        b.SetArmed(true);
        e.Session.SetSlotTakeLength(a, 0, Open);
        e.Session.SetSlotTakeLength(b, 0, Open);
        Rolling(e);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 1.0);
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 1.0); // ~beat 2.5: the boundary at 4 is ahead of both
        var (a1, b1) = (e.Session.GetSlotState(a, 0), e.Session.GetSlotState(b, 0));
        Beats(e, 2.5); // ~beat 5
        var (a2, b2) = (e.Session.GetSlotState(a, 0), e.Session.GetSlotState(b, 0));
        yield return (a1 == SlotState.RecordPending && b1 == SlotState.RecordPending && a2 == SlotState.Recording && b2 == SlotState.Recording,
            $"a slot that joins a take before its boundary waits with it ({a1}/{b1}, then {a2}/{b2})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A retried fixed-length audio take keeps its full length: the frames captured between the
    // retry press and the launch boundary are trimmed when the take lands, so the take must run
    // a whole length after the boundary — not stop a length short of it.
    private static IEnumerable<(bool, string)> FixedAudioRetry()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Bars(1)); // Fixed 1 bar = 4 beats
        Rolling(e);                                    // quantum 4, rolling from beat 0
        e.Recorder.RecordSlot(rec, 0);                  // capture from the press (~beat 0.5)
        Beats(e, 1.5);                                   // ~beat 2
        var r = e.Recorder.RetryTake();                  // the retried take starts at beat 4
        Beats(e, 0.01);
        bool pending = e.Session.GetSlotState(rec, 0) == SlotState.RecordPending;
        Beats(e, 5.4);                                   // ~beat 7.9: still recording
        bool recording = e.Session.TryGetRecordTarget(out _, out _, out _);
        Beats(e, 0.9);                                   // ~beat 8.8: past its length
        bool stopped = !e.Session.TryGetRecordTarget(out _, out _, out _);
        int idx = e.Session.SlotToArrangement(rec, 0, 32.0);
        long frames = idx >= 0 && rec.Clips.TryGetAudioClipInfo(idx, out var ci) && e.Audio.TryGetSampleInfo(ci.SampleId, out var si) ? si.Frames : -1;
        double beats = frames / Spb;
        yield return (r == TakeRetryResult.Session && pending && recording && stopped && Math.Abs(beats - 4.0) < 0.2,
            $"a retried fixed-length audio take keeps its length ({r}, pending {pending}, at 7.9 {recording}, stopped {stopped}, {beats:F2} beats, want 4)");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Cancelling a take during its count-in leaves the slot empty with its value; nothing else moves.
    private static IEnumerable<(bool, string)> CancelledCountIn()
    {
        using var e = Armed(out var t);
        var other = e.Tracks.AddInstrument();
        e.Session.AddMidiClip(other, 0, 4);
        e.Session.SetSlotTakeLength(t, 0, Bars(3));
        e.Transport.SetCountIn(1);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 1.0);                                // inside the count-in
        e.Recorder.StopSessionRecording();
        Beats(e, 0.1);
        yield return (e.Session.GetSlotState(t, 0) == SlotState.Empty && Same(Get(e, t, 0), Bars(3)) && Near(e.Session.GetSlotLength(other, 0), 4, 1e-9),
            $"a take cancelled in its count-in leaves the slot empty and still 3 bars (state {e.Session.GetSlotState(t, 0)}, {Show(Get(e, t, 0))})");
        e.Transport.SetCountIn(0);
        e.Transport.Stop();
    }

    // Stopped while it still waits for its launch boundary: nothing was recorded, so the slot is
    // empty again with its value, no history step is left, and the track's clip plays on.
    private static IEnumerable<(bool, string)> StoppedWhileWaiting()
    {
        foreach (bool own in new[] { true, false })
        {
            using var e = Armed(out var t);
            e.Session.AddMidiClip(t, 1, 4);
            if (own) e.Session.SetSlotTakeLength(t, 0, Bars(3)); else e.Session.RecordLengthBeats = 8;
            Rolling(e);
            e.Session.LaunchSlot(t, 1);
            Beats(e, 4.0);                            // ~beat 4.5: scene 2's clip plays
            e.Recorder.RecordSlot(t, 0);                // waits for beat 8
            Beats(e, 1.0);
            SlotState pending = e.Session.GetSlotState(t, 0);
            e.Recorder.StopSessionRecording();
            Beats(e, 4.0);                            // past beat 8
            string what = own ? "a 3-bar slot" : "a Global slot (Fixed 2 bars)";
            yield return (pending == SlotState.RecordPending && e.Session.GetSlotState(t, 0) == SlotState.Empty && Same(Get(e, t, 0), own ? Bars(3) : Global)
                          && !e.Session.TryGetRecordTarget(out _, out _, out _),
                $"{what} stopped while waiting for its boundary stays empty with its value (pending {pending}, then {e.Session.GetSlotState(t, 0)})");
            yield return (e.Session.GetPlayingSlot(t) == 1, $"{what}: the track's clip plays on ({e.Session.GetPlayingSlot(t)})");
            e.Session.StopAll();
            e.Transport.Stop();
            Beats(e, 0.05);
            bool undo = e.History.Undo();
            yield return (e.Session.GetSlotState(t, 0) == SlotState.Empty && (!own || Same(Get(e, t, 0), Global)) && (own || e.Session.GetSlotState(t, 1) == SlotState.Empty),
                $"{what}: the dropped take leaves no undo step (undo {undo} goes to the edit before it)");
        }
    }

    // A take that recorded, then its track went back to the Arrangement (the slot stopped playing):
    // stopping the take now keeps what it recorded — it had started, it is not a waiting take.
    private static IEnumerable<(bool, string)> StoppedAfterBackToArrangement()
    {
        using var e = Armed(out var t);
        e.Session.SetSlotTakeLength(t, 0, Bars(4));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);                    // from beat 4
        Beats(e, 4.0);                                // ~beat 4.5
        e.Midi.NoteOn(60, 0.8f); Beats(e, 0.5); e.Midi.NoteOff(60);
        Beats(e, 0.5);
        e.Session.ReturnTrackToArrangement(t);
        Beats(e, 0.5);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.1);
        var notes = e.Session.GetNotes(t, 0);
        yield return (e.Session.GetSlotState(t, 0) != SlotState.Empty && notes.Any(n => n.Pitch == 60),
            $"a take stopped after Back to Arrangement keeps what it recorded (state {e.Session.GetSlotState(t, 0)}, {notes.Length} notes)");
        e.Transport.Stop();
    }

    // The take's launch cancelled before its boundary (#480), then the take stopped: it never
    // started, so the slot is empty again with its value, and a new take is a fresh one.
    private static IEnumerable<(bool, string)> StoppedAfterCancelLaunch()
    {
        using var e = Armed(out var t);
        e.Session.SetSlotTakeLength(t, 0, Bars(3));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);                    // waits for beat 4
        Beats(e, 1.0);
        bool cancelled = e.Session.CancelSlotLaunch(t, 0);
        Beats(e, 4.0);                                // past beat 4: nothing started
        e.Recorder.StopSessionRecording();
        Beats(e, 0.1);
        yield return (cancelled && e.Session.GetSlotState(t, 0) == SlotState.Empty && Same(Get(e, t, 0), Bars(3)),
            $"a take whose launch was cancelled, then stopped, leaves the slot empty with its value (state {e.Session.GetSlotState(t, 0)})");
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 0.01);
        yield return (Near(e.Session.GetSlotLength(t, 0), 12, 1e-9), $"recording into it again is a fresh 3-bar take ({e.Session.GetSlotLength(t, 0)})");
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Stopped by hand before its length: a slot's own length is cut to whole bars of what was
    // recorded; a Global (Fixed) take keeps its length as before.
    private static IEnumerable<(bool, string)> StoppedEarly()
    {
        foreach (bool own in new[] { true, false })
        {
            using var e = Armed(out var t);
            if (own) e.Session.SetSlotTakeLength(t, 0, Bars(4)); else e.Session.RecordLengthBeats = 16;
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);                // from beat 4
            Beats(e, 3.5 + 9.0);                      // 9 beats in
            e.Recorder.StopSessionRecording();
            Beats(e, 0.05);
            double len = e.Session.GetSlotLength(t, 0);
            yield return (own ? Near(len, 8, 1e-9) : Near(len, 16, 1e-9),
                own ? $"a 4-bar slot stopped after 9 beats is cut to 2 bars ({len})"
                    : $"a Global take (Fixed 4 bars) stopped early keeps 4 bars, as before ({len})");
            e.Session.StopAll();
            e.Transport.Stop();
        }
        // Landing on a length that isn't whole bars keeps it exactly.
        using var f = Armed(out var u);
        f.Session.SetSlotTakeLength(u, 0, Bars(3, 1));
        Rolling(f);
        f.Recorder.RecordSlot(u, 0);
        Beats(f, 3.5 + 14.0);
        yield return (!f.Session.TryGetRecordTarget(out _, out _, out _) && Near(f.Session.GetSlotLength(u, 0), 13, 1e-9),
            $"a slot of 3 bars 1 beat lands at 13 beats, not rounded ({f.Session.GetSlotLength(u, 0)})");
        f.Session.StopAll();
        f.Transport.Stop();
    }

    // The same for an audio slot.
    private static IEnumerable<(bool, string)> AudioStoppedEarly()
    {
        using var e = Resampling(out var rec);
        e.Session.SetSlotTakeLength(rec, 0, Bars(4));
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);               // waits for beat 4, as a MIDI take does
        Beats(e, 3.5 + 9.0);                         // 9 beats in
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        double len = e.Session.GetSlotLength(rec, 0);
        yield return (Near(len, 8, 1e-9), $"an audio slot of 4 bars stopped after 9 beats is cut to 2 bars ({len})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Kept → hidden under the clip; Undo → empty with the value; Redo → the clip again. Changing
    // the value is an undo step of its own.
    private static IEnumerable<(bool, string)> KeptUndoRedo()
    {
        using var e = Armed(out var t);
        e.Session.SetSlotTakeLength(t, 0, Bars(1));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 8.0);
        bool kept = e.Session.GetSlotState(t, 0) == SlotState.Playing && Near(e.Session.GetSlotLength(t, 0), 4, 1e-9);
        e.Session.StopAll();
        e.Transport.Stop();
        Beats(e, 0.1);
        yield return (kept && Same(Get(e, t, 0), Bars(1)), "a kept take keeps the slot's value under the clip");
        int undos = 0;
        while (e.Session.GetSlotState(t, 0) != SlotState.Empty && undos < 6 && e.History.Undo()) undos++;
        yield return (e.Session.GetSlotState(t, 0) == SlotState.Empty && Same(Get(e, t, 0), Bars(1)),
            $"undoing the take leaves the slot empty with its value ({undos} undo, {Show(Get(e, t, 0))})");
        int redos = 0;
        while (e.Session.GetSlotState(t, 0) == SlotState.Empty && redos < 6 && e.History.Redo()) redos++;
        yield return (e.Session.GetSlotState(t, 0) != SlotState.Empty && Same(Get(e, t, 0), Bars(1)), "redo brings the take back");

        e.Session.SetSlotTakeLength(t, 1, Bars(2));
        e.Session.SetSlotTakeLength(t, 1, Bars(4));
        bool u = e.History.Undo();
        bool afterUndo = Same(Get(e, t, 1), Bars(2));
        bool r = e.History.Redo();
        yield return (u && afterUndo && r && Same(Get(e, t, 1), Bars(4)), "changing the value is one undo step; redo applies it again");
    }

    // The value belongs to the slot, not to the clip.
    private static IEnumerable<(bool, string)> BelongsToTheSlot()
    {
        using var e = Armed(out var t);
        e.Session.AddMidiClip(t, 0, 8);
        e.Session.SetSlotTakeLength(t, 0, Bars(3));     // hidden under the clip
        e.Session.SetSlotTakeLength(t, 1, Bars(5));
        e.Session.ClearSlot(t, 0);
        yield return (e.Session.GetSlotState(t, 0) == SlotState.Empty && Same(Get(e, t, 0), Bars(3)), "deleting the clip shows the slot's value again");

        e.Session.AddMidiClip(t, 0, 8);
        e.Session.CopySlot(t, 0, t, 1);                 // a clip onto prepared slot 1
        yield return (e.Session.GetSlotState(t, 1) != SlotState.Empty && Same(Get(e, t, 1), Bars(5)), "a clip copied onto a prepared slot keeps that slot's value");
        e.Session.ClearSlot(t, 1);                      // moved away again
        yield return (Same(Get(e, t, 1), Bars(5)), "moving the clip away leaves the slot's own value");

        int clip = t.Clips.AddMidi(0, 4);
        e.Session.SetSlotTakeLength(t, 2, Open);
        e.Session.CopyFromArrangement(t, clip, 2);
        yield return (e.Session.GetSlotState(t, 2) != SlotState.Empty && Same(Get(e, t, 2), Open), "an Arrangement clip dropped into a prepared slot keeps its value");

        // Copy to Session / Arrangement paste land a block of clips over a row of slots.
        e.Session.SetSlotTakeLength(t, 3, Bars(6));
        int clip2 = t.Clips.AddMidi(8, 4);
        int row = e.Tracks.ArrangementClipsToSession([new(t.Id, clip2)], 3);
        bool landed = row == 3 && e.Session.GetSlotState(t, 3) != SlotState.Empty;
        e.Session.ClearSlot(t, 3);
        yield return (landed && Same(Get(e, t, 3), Bars(6)), $"Copy to Session over a prepared slot keeps its value ({Show(Get(e, t, 3))})");
    }

    // Scene moves and duplicates carry the value with the row; delete drops it; a new row is Global.
    private static IEnumerable<(bool, string)> SceneEdits()
    {
        using var e = Armed(out var t);
        while (e.Session.SceneCount < 4) e.Session.AddScene();
        e.Session.SetSlotTakeLength(t, 1, Bars(3));
        e.Session.MoveScene(1, 3);
        yield return (Same(Get(e, t, 3), Bars(3)) && Same(Get(e, t, 1), Global), "moving a scene carries the slot's value");
        int dup = e.Session.DuplicateScene(3);
        yield return (dup >= 0 && Same(Get(e, t, dup), Bars(3)), "duplicating a scene copies the value");
        int ins = e.Session.InsertScene(0);
        yield return (ins == 0 && Same(Get(e, t, 0), Global) && Same(Get(e, t, 4), Bars(3)), "an inserted scene's slots are Global; the rest shift");
        e.Session.RemoveScene(4);
        yield return (Same(Get(e, t, 4), Bars(3)) && e.Session.SceneCount >= 5, "deleting a scene drops its value, the next row moves up");
    }

    // The outgoing slot keeps playing while the retry waits for its own bar (#678).
    private static IEnumerable<(bool, string)> Retry(SlotTakeLengthInfo length)
    {
        using var e = Armed(out var t);
        e.Session.RecordLengthBeats = length.Mode == TakeLengthMode.Global ? 4 : 0;
        e.Session.SetSlotTakeLength(t, 0, length);
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);                    // from beat 4
        Beats(e, 5.5);                                  // ~beat 6
        var r = e.Recorder.RetryTake();
        Beats(e, 0.2);
        bool waiting = e.Session.GetSlotState(t, 0) == SlotState.RecordPending
            && e.Session.TryGetRecordTarget(out _, out _, out double elapsed) && elapsed == 0;
        yield return (r == TakeRetryResult.Session && Same(Get(e, t, 0), length) && waiting,
            $"retry keeps {Show(length)} and waits with a fresh clock ({r}, waiting {waiting})");
        Beats(e, 2.0);                                  // ~beat 8.2
        bool recording = e.Session.GetSlotState(t, 0) == SlotState.Recording;
        e.Midi.NoteOn(60, 0.8f);
        Beats(e, 0.5);
        e.Midi.NoteOff(60);
        Beats(e, 3.0);                                  // ~beat 11.7
        bool stillRecording = e.Session.GetSlotState(t, 0) == SlotState.Recording;
        Beats(e, 0.5);                                  // ~beat 12.2
        bool landed = e.Session.GetSlotState(t, 0) == SlotState.Playing && Near(e.Session.GetSlotLength(t, 0), 4, 1e-9);
        yield return (recording && stillRecording && landed && e.Session.GetNotes(t, 0).Any(n => n.Pitch == 60),
            $"retry records a full bar from its own start ({Show(length)}, rec {recording}, still {stillRecording}, landed {landed})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Values on empty and filled slots survive save/reopen; a project without them is all Global.
    private static IEnumerable<(bool, string)> SaveAndReopen()
    {
        using var e = Armed(out var t);
        e.Session.AddMidiClip(t, 0, 4);
        e.Session.SetSlotTakeLength(t, 0, Bars(2, 1));  // under a clip
        e.Session.SetSlotTakeLength(t, 1, Bars(3));
        e.Session.SetSlotTakeLength(t, 2, Open);
        var w = new List<string>();
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), w);
        var saved = doc.Tracks.Find(x => x.SessionTakeLengths is { Count: > 0 });
        yield return (saved?.SessionTakeLengths?.Count == 3, $"three slot values are written ({saved?.SessionTakeLengths?.Count ?? 0})");
        string bundle = Path.Combine(Path.GetTempPath(), "nota-take-length-" + Guid.NewGuid().ToString("N") + ".nota");
        ProjectService.Save(doc, bundle, e.Audio);
        using var e2 = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
        var t2 = FirstInstrument(e2);
        yield return (t2 is not null && Same(Get(e2, t2, 0), Bars(2, 1)) && Same(Get(e2, t2, 1), Bars(3)) && Same(Get(e2, t2, 2), Open)
                      && Same(Get(e2, t2, 3), Global) && warnings.Count == 0,
            $"slot values survive save/reopen ({(t2 is not null ? $"{Show(Get(e2, t2, 0))}, {Show(Get(e2, t2, 1))}, {Show(Get(e2, t2, 2))}" : "missing")})");

        foreach (var tr in doc.Tracks) tr.SessionTakeLengths = null; // a project from before #503
        string old = Path.Combine(Path.GetTempPath(), "nota-take-length-old-" + Guid.NewGuid().ToString("N") + ".nota");
        ProjectService.Save(doc, old, e.Audio);
        using var e3 = new Nota.Engine.Engine();
        ProjectService.Apply(ProjectService.Load(old), e3.Project(), old);
        var t3 = FirstInstrument(e3);
        bool allGlobal = t3 is not null;
        if (t3 is not null)
            for (int s = 0; s < e3.Session.SceneCount; s++) allGlobal &= Same(Get(e3, t3, s), Global);
        yield return (allGlobal, "a project without slot values opens with every slot Global");
        try { Directory.Delete(bundle, true); Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static Track? FirstInstrument(Nota.Engine.Engine e)
    {
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Instrument) return e.Tracks.FindById(ti.Id);
        return null;
    }

    // Transport rolling from beat 0 with a 1-bar launch quantum and no count-in.
    private static void Rolling(Nota.Engine.Engine e)
    {
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
    }

    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }

    private static Nota.Engine.Engine Armed(out Track track)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        track = e.Tracks.AddInstrument();
        track.Devices.TrySetBuiltinInstrument(0);
        track.SetArmed(true);
        e.Transport.Stop();
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        return e;
    }

    // An instrument track sounding a long note, recorded into an armed audio track.
    private static Nota.Engine.Engine Resampling(out Track rec)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        var src = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int mc = src.Clips.AddMidi(0, 64);
        src.Clips.SetNotes(mc, [new MidiNote(36, 0.0, 64.0, 1.0f)]);
        rec = e.Tracks.AddAudio();
        rec.RecordInputSource = src.Id;
        rec.SetArmed(true);
        e.Transport.Stop();
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        return e;
    }

    private static bool Near(double a, double b, double tol = 0.05) => Math.Abs(a - b) <= tol;
}
