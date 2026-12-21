// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A Follow Action when a recorded take lands (#481, specs/111): a Session slot's landing rule
// launches a scene once a fresh take recorded into it has become a playable clip — once per take,
// on the next launch boundary — and never for a take that did not land (count-in stopped, stopped
// while waiting, empty, overdub), a global stop, with Follow off, or on Undo / Redo / reopen. The
// rule belongs to the slot and follows its target scene through row edits. Device-free: MIDI takes
// from the live note path, audio takes from internal resampling.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TakeLandedFollowTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;   // frames per beat at 120 BPM
    private const int Chunk = 256;

    private static SlotLandingRuleInfo ToScene(int scene, double quant = -1) => new(TakeLandingAction.Scene, scene, quant);
    private static readonly SlotLandingRuleInfo Next = new(TakeLandingAction.NextScene);
    private static readonly SlotTakeLengthInfo OneBar = new(TakeLengthMode.Fixed, 1);

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Values()) yield return r;
        foreach (var r in IssueExample()) yield return r;
        foreach (var r in OwnQuantum()) yield return r;
        foreach (var r in OpenTake()) yield return r;
        foreach (var r in AudioTake()) yield return r;
        foreach (var r in NextSceneWraps()) yield return r;
        foreach (var r in NeverFires()) yield return r;
        foreach (var r in GlobalStops()) yield return r;
        foreach (var r in Retry()) yield return r;
        foreach (var r in UndoBeforeAndAfter()) yield return r;
        foreach (var r in OncePerTake()) yield return r;
        foreach (var r in SceneEdits()) yield return r;
        foreach (var r in JumpSceneEdits()) yield return r;
        foreach (var r in SaveAndReopen()) yield return r;
        foreach (var r in ReviewFollowUps()) yield return r;
    }

    // Review of PR #990: Stop all before the landing is served, a row inserted while the launch
    // waits (or before the landing is served), and a note captured just before the stop.
    private static IEnumerable<(bool, string)> ReviewFollowUps()
    {
        {
            using var e = Armed(out var t, out var other);
            e.Session.RecordLengthBeats = 0;
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 2.0);
            e.Recorder.StopSessionRecording();                  // lands; not served until the next poll
            e.Session.StopAll();
            Beats(e, 6.0);
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1,
                "Stop all clips right after a take lands drops its rule's launch");
            Done(e);
        }
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotTakeLength(t, 0, OneBar);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 3.6);                          // ~8.2: landed, Chorus queued for 12
            e.Session.InsertScene(0);                       // the take moves to row 1, Chorus to row 2
            Beats(e, 0.2);
            bool stillQueued = e.Session.IsSceneQueued(2);
            Beats(e, 4.0);                          // ~12.4
            yield return (stillQueued && e.Session.GetPlayingSlot(other) == 2,
                $"a row inserted above while the launch waits keeps it (queued {stillQueued}, playing {e.Session.GetPlayingSlot(other)})");
            Done(e);
        }
        {
            using var e = Armed(out var t, out var other);
            e.Session.RecordLengthBeats = 0;
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 2.0);
            e.Recorder.StopSessionRecording();                  // landed, not served yet
            e.Session.InsertScene(0);                       // before it is served: the take is now row 1
            Beats(e, 0.1);
            bool queued = e.Session.IsSceneQueued(2) && !e.Session.IsSceneQueued(1);
            yield return (queued, "a row inserted before the landing is served: the take's own rule still fires, for the moved Chorus");
            Done(e);
        }
        {
            using var e = Armed(out var t, out var other);
            e.Session.RecordLengthBeats = 0;
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 4.6);                          // ~5.1, recording, nothing played yet
            var b = new float[Chunk * 2];
            e.Midi.NoteOn(60, 0.8f);
            for (int i = 0; i < 8; i++) e.RenderOffline(b, Chunk, Sr); // no poll from here on
            e.Midi.NoteOff(60);
            for (int i = 0; i < 4; i++) e.RenderOffline(b, Chunk, Sr);
            e.Recorder.StopSessionRecording();
            Beats(e, 0.1);
            yield return (e.Session.GetNotes(t, 0).Length > 0 && e.Session.IsSceneQueued(1),
                $"a note captured just before the stop counts: the take is not empty and fires (notes {e.Session.GetNotes(t, 0).Length})");
            Done(e);
        }
    }

    private static SlotLandingRuleInfo Get(Nota.Engine.Engine e, Track t, int s)
        => e.Session.TryGetSlotLandingRule(t, s, out var v) ? v : new SlotLandingRuleInfo((TakeLandingAction)(-1));
    private static bool Same(SlotLandingRuleInfo a, SlotLandingRuleInfo b)
        => a.Action == b.Action && a.Scene == b.Scene && Math.Abs(a.QuantBeats - b.QuantBeats) < 1e-9;
    private static string Show(SlotLandingRuleInfo v) => $"{v.Action} {v.Scene} q{v.QuantBeats}";

    // Set, read back, refuse what's out of range; a change is one undo step.
    private static IEnumerable<(bool, string)> Values()
    {
        using var e = Armed(out var t, out _);
        yield return (Same(Get(e, t, 0), SlotLandingRuleInfo.Off), $"a slot's rule starts Off ({Show(Get(e, t, 0))})");
        bool set = e.Session.SetSlotLandingRule(t, 0, ToScene(1, 4));
        yield return (set && Same(Get(e, t, 0), ToScene(1, 4)), $"Launch scene 2 on 1 bar reads back ({Show(Get(e, t, 0))})");
        e.Session.SetSlotLandingRule(t, 1, new SlotLandingRuleInfo(TakeLandingAction.NextScene, 5, -7));
        yield return (Same(Get(e, t, 1), Next), $"Next scene stores no target and any negative quantum as Global ({Show(Get(e, t, 1))})");
        foreach (var (what, v) in new[]
        {
            ("action 7", new SlotLandingRuleInfo((TakeLandingAction)7)), ("target past the last scene", ToScene(e.Session.SceneCount)),
            ("negative target", ToScene(-1)), ("quantum 33", ToScene(1, 33)), ("quantum NaN", ToScene(1, double.NaN)),
        })
            yield return (!e.Session.SetSlotLandingRule(t, 0, v) && Same(Get(e, t, 0), ToScene(1, 4)), $"refused: {what}; the rule stays");
        using (var foreign = new Nota.Engine.Engine())
        {
            var badTrack = foreign.Tracks.AddAudio();
            yield return (!e.Session.SetSlotLandingRule(t, e.Session.SceneCount, Next)
                          && !e.Session.TryGetSlotLandingRule(t, e.Session.SceneCount, out _),
                "refused: slot out of range");
        }
        e.Session.SetSlotLandingRule(t, 2, ToScene(0));
        e.History.Undo();
        bool undone = Same(Get(e, t, 2), SlotLandingRuleInfo.Off);
        e.History.Redo();
        yield return (undone && Same(Get(e, t, 2), ToScene(0)), "setting a rule is one Undo / Redo step");
    }

    // The issue's example: a 1-bar take into an empty slot with "launch scene 2"; the scene is queued
    // only once the take has landed, launches on the next bar, and exactly once.
    private static IEnumerable<(bool, string)> IssueExample()
    {
        using var e = Armed(out var t, out var other);
        e.Session.SetSlotTakeLength(t, 0, OneBar);
        e.Session.SetSlotLandingRule(t, 0, ToScene(1));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);                  // records from beat 4
        Beats(e, 3.6);                              // ~beat 4.1
        bool recording = e.Session.GetSlotState(t, 0) == SlotState.Recording;
        PlayNote(e);                                // ~4.6
        Beats(e, 2.9);                              // ~7.5: still recording
        bool notYet = !e.Session.IsSceneQueued(1);
        Beats(e, 0.7);                              // ~8.2: landed at 8, served on the next poll
        bool landed = !e.Session.TryGetRecordTarget(out _, out _, out _) && e.Session.GetSlotState(t, 0) != SlotState.Empty;
        bool queued = e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1;
        yield return (recording && notYet && landed && queued,
            $"the scene is queued only once the take has landed (rec {recording}, before {notYet}, landed {landed}, queued {queued})");
        Beats(e, 3.6);                              // ~11.8
        bool waits = e.Session.GetPlayingSlot(other) != 1;
        Beats(e, 0.5);                              // ~12.3
        yield return (waits && e.Session.GetPlayingSlot(other) == 1 && !e.Session.IsSceneQueued(1),
            $"it launches on the next bar after landing (waits {waits}, playing {e.Session.GetPlayingSlot(other)})");
        bool again = false;
        for (int i = 0; i < 16; i++) { Beats(e, 0.5); again |= e.Session.IsSceneQueued(1) || e.Session.IsSceneQueued(0); }
        yield return (!again && e.Session.GetPlayingSlot(other) == 1, "exactly once: nothing is queued again over the next two bars");
        Done(e);
    }

    // A rule with its own quantum: 2 bars, so a take landing at beat 8 launches at 16, not 12.
    private static IEnumerable<(bool, string)> OwnQuantum()
    {
        using var e = Armed(out var t, out var other);
        e.Session.SetSlotTakeLength(t, 0, OneBar);
        e.Session.SetSlotLandingRule(t, 0, ToScene(1, 8));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 3.6);
        PlayNote(e);
        Beats(e, 7.6);                              // ~12.2
        bool waits = e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1;
        Beats(e, 4.0);                              // ~16.2
        yield return (waits && e.Session.GetPlayingSlot(other) == 1,
            $"a rule on 2 bars launches on the 2-bar boundary after landing (at 12 waiting {waits}, at 16 playing {e.Session.GetPlayingSlot(other)})");
        Done(e);
    }

    // An open take: the Stop request lands it, and only then is the scene queued.
    private static IEnumerable<(bool, string)> OpenTake()
    {
        using var e = Armed(out var t, out var other);
        e.Session.RecordLengthBeats = 0;
        e.Session.SetSlotLandingRule(t, 0, ToScene(1));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 3.6);
        PlayNote(e);
        Beats(e, 6.0);                              // ~10.6, still recording
        bool notYet = !e.Session.IsSceneQueued(1) && e.Session.TryGetRecordTarget(out _, out _, out _);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        yield return (notYet && e.Session.IsSceneQueued(1) && e.Session.GetSlotState(t, 0) != SlotState.Empty,
            $"an open take queues the scene once the stop lands it (before {notYet}, queued {e.Session.IsSceneQueued(1)})");
        Beats(e, 2.0);
        yield return (e.Session.GetPlayingSlot(other) == 1, $"and the scene launches on the next bar ({e.Session.GetPlayingSlot(other)})");
        Done(e);
    }

    // An audio take fires the same way once its clip is built.
    private static IEnumerable<(bool, string)> AudioTake()
    {
        using var e = Resampling(out var rec);
        var other = e.Tracks.AddInstrument();
        other.Devices.SetInstrument(0);
        e.Session.AddMidiClip(other, 1, 4);
        e.Session.SetSlotTakeLength(rec, 0, OneBar);
        e.Session.SetSlotLandingRule(rec, 0, ToScene(1));
        Rolling(e);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 3.6);                              // ~4.1
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        bool notYet = true;
        double landedAt = -1;
        for (int i = 0; i < 120 && landedAt < 0; i++) // the audio take lands near beat 8
        {
            notYet &= !e.Session.IsSceneQueued(1);
            Beats(e, 0.05);
            if (!e.Session.TryGetRecordTarget(out _, out _, out _) && e.Session.GetSlotState(rec, 0) is not (SlotState.Empty or SlotState.Recording or SlotState.RecordPending))
                landedAt = e.Transport.PositionBeats;
        }
        Beats(e, 0.05);
        bool queued = e.Session.IsSceneQueued(1);
        Beats(e, 12.2 - e.Transport.PositionBeats);           // ~12.2
        yield return (recording && notYet && landedAt > 0 && queued && e.Session.GetPlayingSlot(other) == 1,
            $"an audio take launches the scene after it lands (rec {recording}, before {notYet}, landed at {landedAt:0.00}, queued {queued}, playing {e.Session.GetPlayingSlot(other)})");
        Done(e);
    }

    // "Next scene" from the last scene wraps to the first, as scene follow does.
    private static IEnumerable<(bool, string)> NextSceneWraps()
    {
        using var e = Armed(out var t, out var other);
        int last = e.Session.SceneCount - 1;
        e.Session.AddMidiClip(other, 0, 4);
        e.Session.SetSlotTakeLength(t, last, OneBar);
        e.Session.SetSlotLandingRule(t, last, Next);
        Rolling(e);
        e.Recorder.RecordSlot(t, last);
        Beats(e, 3.6);
        PlayNote(e);
        Beats(e, 7.6);                              // ~12.2: landed at 8, launched at 12
        yield return (e.Session.GetPlayingSlot(other) == 0, $"next scene from the last scene launches the first ({e.Session.GetPlayingSlot(other)})");
        Done(e);
    }

    // Takes that never land, and rules that must not run.
    private static IEnumerable<(bool, string)> NeverFires()
    {
        // Count-in stopped.
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            e.Transport.SetCountIn(1);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 1.0);
            e.Recorder.StopSessionRecording();
            Beats(e, 4.0);
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1 && e.Session.GetSlotState(t, 0) == SlotState.Empty,
                "a take stopped in its count-in launches nothing");
            e.Transport.SetCountIn(0);
            Done(e);
        }
        // Stopped while waiting for its launch boundary.
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);              // waits for beat 4
            Beats(e, 1.0);
            e.Recorder.StopSessionRecording();
            Beats(e, 8.0);
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1 && e.Session.GetSlotState(t, 0) == SlotState.Empty,
                "a take stopped before its boundary launches nothing");
            Done(e);
        }
        // Empty MIDI take (no notes).
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotTakeLength(t, 0, OneBar);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 12.0);                         // landed at 8 with nothing in it
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1, "an empty MIDI take launches nothing");
            Done(e);
        }
        // Follow off globally.
        {
            using var e = Armed(out var t, out var other);
            e.Session.FollowEnabled = false;
            e.Session.SetSlotTakeLength(t, 0, OneBar);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 8.0);
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1 && e.Session.GetSlotState(t, 0) != SlotState.Empty,
                "with Follow off globally the take lands and nothing launches");
            Done(e);
        }
        // Overdub into a slot that holds a clip.
        {
            using var e = Armed(out var t, out var other);
            e.Session.AddMidiClip(t, 0, 4);
            e.Session.SetNotes(t, 0, new[] { new MidiNote(48, 0.0, 1.0, 0.8f) });
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            e.Session.RecordLengthBeats = 4;
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 8.0);
            yield return (!e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1, "an overdub into a filled slot launches nothing");
            Done(e);
        }
    }

    // Stopping everything lands the take but never fires its rule.
    private static IEnumerable<(bool, string)> GlobalStops()
    {
        foreach (bool transport in new[] { true, false })
        {
            using var e = Armed(out var t, out var other);
            e.Session.RecordLengthBeats = 0;
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 2.0);
            if (transport) e.Transport.Stop(); else e.Session.StopAll();
            Beats(e, 6.0);
            bool kept = e.Session.GetSlotState(t, 0) != SlotState.Empty;
            yield return (kept && !e.Session.IsSceneQueued(1) && e.Session.GetPlayingSlot(other) != 1,
                $"{(transport ? "stopping the transport" : "Stop all clips")} keeps the take and launches nothing (kept {kept})");
            Done(e);
        }
    }

    // A retried take: the discarded attempt fires nothing; the retried take fires once when it lands.
    private static IEnumerable<(bool, string)> Retry()
    {
        using var e = Armed(out var t, out var other);
        e.Session.RecordLengthBeats = 0;
        e.Session.SetSlotLandingRule(t, 0, ToScene(1));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 3.6);
        PlayNote(e);
        Beats(e, 1.0);                              // ~5.6
        e.Recorder.RetryTake();                              // records again from beat 8
        Beats(e, 0.2);
        bool none = !e.Session.IsSceneQueued(1);
        Beats(e, 2.6);                              // ~8.4
        PlayNote(e);
        Beats(e, 1.0);                              // ~9.9
        bool stillNone = !e.Session.IsSceneQueued(1);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        bool queued = e.Session.IsSceneQueued(1);
        Beats(e, 2.5);
        yield return (none && stillNone && queued && e.Session.GetPlayingSlot(other) == 1,
            $"the retried attempt fires nothing; the retried take fires once it lands (after retry {none}, before stop {stillNone}, queued {queued})");
        Done(e);
    }

    // Undo before the boundary withdraws the launch; Undo / Redo after it launched change nothing.
    private static IEnumerable<(bool, string)> UndoBeforeAndAfter()
    {
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotTakeLength(t, 0, OneBar);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.History.Clear();
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 3.6);                          // ~8.2: landed, queued for 12
            bool queued = e.Session.IsSceneQueued(1);
            bool undone = e.History.Undo();
            Beats(e, 0.1);
            bool withdrewLaunch = !e.Session.IsSceneQueued(1);
            // The slot state also reflects the player. Clip props read the authored slot.
            bool removedClip = !e.Session.TryGetClipProps(t, 0, out _);
            Beats(e, 4.5);                          // past 12
            yield return (queued && undone && removedClip && withdrewLaunch && e.Session.GetPlayingSlot(other) != 1,
                $"undoing the take before its boundary withdraws the scene launch (queued {queued}, removed clip {removedClip}, withdrawn {withdrewLaunch}, playing {e.Session.GetPlayingSlot(other)})");
            Done(e);
        }
        {
            using var e = Armed(out var t, out var other);
            e.Session.SetSlotTakeLength(t, 0, OneBar);
            e.Session.SetSlotLandingRule(t, 0, ToScene(1));
            Rolling(e);
            e.History.Clear();
            e.Recorder.RecordSlot(t, 0);
            Beats(e, 3.6);
            PlayNote(e);
            Beats(e, 7.7);                          // ~12.3: launched
            bool launched = e.Session.GetPlayingSlot(other) == 1;
            bool undone = e.History.Undo();
            Beats(e, 2.0);
            bool afterUndo = undone && !e.Session.TryGetClipProps(t, 0, out _)
                && !e.Session.IsSceneQueued(1) && !e.Session.IsSceneQueued(0) && e.Session.GetPlayingSlot(other) == 1;
            bool redone = e.History.Redo();
            Beats(e, 4.0);
            bool afterRedo = redone && e.Session.TryGetClipProps(t, 0, out _)
                && !e.Session.IsSceneQueued(1) && !e.Session.IsSceneQueued(0) && e.Session.GetPlayingSlot(other) == 1;
            yield return (launched && afterUndo && afterRedo,
                $"Undo / Redo after the launch neither reverse it nor fire again (launched {launched}, undo {afterUndo}, redo {afterRedo})");
            Done(e);
        }
    }

    // The rule stays with the slot: a new take after the clip is deleted fires once more.
    private static IEnumerable<(bool, string)> OncePerTake()
    {
        using var e = Armed(out var t, out var other);
        e.Session.AddMidiClip(other, 2, 4);
        e.Session.SetSlotTakeLength(t, 0, OneBar);
        e.Session.SetSlotLandingRule(t, 0, ToScene(1));
        Rolling(e);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 3.6);
        PlayNote(e);
        Beats(e, 7.7);                              // ~12.3: scene 2 launched
        bool first = e.Session.GetPlayingSlot(other) == 1;
        e.Session.LaunchScene(2);
        e.Session.ClearSlot(t, 0);
        Beats(e, 4.0);                              // ~16.3: scene 3 plays
        bool moved = e.Session.GetPlayingSlot(other) == 2 && Same(Get(e, t, 0), ToScene(1));
        e.Recorder.RecordSlot(t, 0);                  // from 20
        Beats(e, 3.9);
        PlayNote(e);
        Beats(e, 7.7);                              // landed at 24, launched at 28
        yield return (first && moved && e.Session.GetPlayingSlot(other) == 1,
            $"after the clip is deleted the rule stays and a new take fires it again (first {first}, kept {moved}, again {e.Session.GetPlayingSlot(other)})");
        Done(e);
    }

    // A rule follows the scene it names through row edits; deleting that scene turns it Off.
    private static IEnumerable<(bool, string)> SceneEdits()
    {
        using var e = Armed(out var t, out _);
        e.Session.SetSlotLandingRule(t, 0, ToScene(2));
        e.Session.SetSlotLandingRule(t, 3, ToScene(1, 8));
        e.Session.InsertScene(1);                           // old rows 1.. move down by one
        bool inserted = Same(Get(e, t, 0), ToScene(3)) && Same(Get(e, t, 4), ToScene(2, 8));
        e.Session.MoveScene(3, 1);                          // the target row moves up to 1
        bool moved = Same(Get(e, t, 0), ToScene(1));
        e.Session.RemoveScene(1);                           // the target is deleted
        bool off = Same(Get(e, t, 0), SlotLandingRuleInfo.Off);
        yield return (inserted && moved && off,
            $"a rule follows its target through insert and move, and turns Off when it is deleted ({inserted}, {moved}, {off}: {Show(Get(e, t, 0))})");
    }

    // Jump A and B share a target, but deleting it must leave other actions alone (#679).
    private static IEnumerable<(bool, string)> JumpSceneEdits()
    {
        using var e = Armed(out var t, out _);
        const int jump = (int)SessionFollowAction.Jump, stop = (int)SessionFollowAction.Stop;
        e.Session.AddMidiClip(t, 0, 4);
        e.Session.AddMidiClip(t, 2, 4);
        e.Session.TryGetClipProps(t, 0, out var props);
        e.Session.SetClipProps(t, 0, props with { FollowA = jump, FollowB = stop, JumpScene = 2, FollowBeats = 1 });
        e.Session.InsertScene(1);
        yield return (e.Session.TryGetClipProps(t, 0, out var inserted) && inserted.JumpScene == 3,
            "Jump follows its scene through insertion");
        e.Session.DuplicateScene(0);
        yield return (e.Session.TryGetClipProps(t, 0, out var original) && original.JumpScene == 4
            && e.Session.TryGetClipProps(t, 1, out var copy) && copy.JumpScene == 4,
            "both copies jump to the original destination after duplication");
        Rolling(e);
        e.Session.FollowEnabled = true;
        e.Session.LaunchSlot(t, 0);
        Beats(e, 5.0); // launches at beat 4 and jumps at beat 5
        yield return (e.Session.GetPlayingSlot(t) == 4, "playback jumps to the same scene after row edits");
        Done(e);
        e.Session.SetClipProps(t, 1, props with { FollowA = stop, FollowB = jump, JumpScene = 4 });
        e.Session.MoveScene(4, 2);
        yield return (e.Session.TryGetClipProps(t, 0, out var a) && a.JumpScene == 2
            && e.Session.TryGetClipProps(t, 1, out var b) && b.JumpScene == 2,
            "Jump in either action follows a moved scene");
        e.Session.RemoveScene(2);
        yield return (e.Session.TryGetClipProps(t, 0, out a) && a.FollowA == (int)SessionFollowAction.None && a.FollowB == stop
            && e.Session.TryGetClipProps(t, 1, out b) && b.FollowA == stop && b.FollowB == (int)SessionFollowAction.None,
            "deleting the target disables only Jump");
    }

    // Rules survive save/reopen and reopening fires nothing; a project without them is all Off.
    private static IEnumerable<(bool, string)> SaveAndReopen()
    {
        using var e = Armed(out var t, out _);
        e.Session.AddMidiClip(t, 0, 4);
        e.Session.SetNotes(t, 0, new[] { new MidiNote(60, 0.0, 1.0, 0.8f) });
        e.Session.SetSlotLandingRule(t, 0, ToScene(2, 8)); // under a clip
        e.Session.SetSlotLandingRule(t, 1, Next);
        var w = new List<string>();
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), w);
        var saved = doc.Tracks.Find(x => x.SessionLandingRules is { Count: > 0 });
        yield return (saved?.SessionLandingRules?.Count == 2, $"two rules are written ({saved?.SessionLandingRules?.Count ?? 0})");
        string bundle = Path.Combine(Path.GetTempPath(), "nota-landing-" + Guid.NewGuid().ToString("N") + ".nota");
        ProjectService.Save(doc, bundle, e.Audio);
        using var e2 = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
        var t2 = FirstInstrument(e2);
        yield return (t2 is not null && Same(Get(e2, t2, 0), ToScene(2, 8)) && Same(Get(e2, t2, 1), Next) && warnings.Count == 0,
            $"rules survive save/reopen ({(t2 is not null ? Show(Get(e2, t2, 0)) : "none")}, {(t2 is not null ? Show(Get(e2, t2, 1)) : "none")})");
        e2.Transport.SetBpm(120);
        Rolling(e2);
        bool any = false;
        for (int i = 0; i < 16; i++) { Beats(e2, 0.5); for (int s = 0; s < e2.Session.SceneCount; s++) any |= e2.Session.IsSceneQueued(s); }
        yield return (!any, "reopening a project fires no rule");

        foreach (var tr in doc.Tracks) tr.SessionLandingRules = null; // a project from before #481
        string old = Path.Combine(Path.GetTempPath(), "nota-landing-old-" + Guid.NewGuid().ToString("N") + ".nota");
        ProjectService.Save(doc, old, e.Audio);
        using var e3 = new Nota.Engine.Engine();
        ProjectService.Apply(ProjectService.Load(old), e3.Project(), old);
        var t3 = FirstInstrument(e3);
        bool allOff = t3 is not null;
        if (t3 is not null)
            for (int s = 0; s < e3.Session.SceneCount; s++) allOff &= Same(Get(e3, t3, s), SlotLandingRuleInfo.Off);
        yield return (allOff, "a project without rules opens with every rule Off");
        try { Directory.Delete(bundle, true); Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static Track? FirstInstrument(Nota.Engine.Engine e)
    {
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Instrument) return e.Tracks.FindById(ti.Id);
        return null;
    }

    private static void PlayNote(Nota.Engine.Engine e)
    {
        e.Midi.NoteOn(60, 0.8f);
        Beats(e, 0.5);
        e.Midi.NoteOff(60);
    }

    private static void Done(Nota.Engine.Engine e)
    {
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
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

    // An armed instrument track for the takes, and another instrument track with a clip in scene 2
    // (index 1) — "the Chorus" — so a scene launch shows on it.
    private static Nota.Engine.Engine Armed(out Track track, out Track other)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        track = e.Tracks.AddInstrument();
        track.Devices.SetInstrument(0);
        track.SetArmed(true);
        other = e.Tracks.AddInstrument();
        other.Devices.SetInstrument(0);
        e.Session.AddMidiClip(other, 1, 4);
        while (e.Session.SceneCount < 4) e.Session.AddScene();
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
        src.Clips.SetNotes(mc, new[] { new MidiNote(36, 0.0, 64.0, 1.0f) });
        rec = e.Tracks.AddAudio();
        rec.RecordInputSource = src.Id;
        rec.SetArmed(true);
        while (e.Session.SceneCount < 4) e.Session.AddScene();
        e.Transport.Stop();
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        return e;
    }
}
