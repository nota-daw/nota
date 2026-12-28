// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Discard and retry a take (#185, specs/078): the take in progress goes with no undo or redo
// step and records again — the Arrangement from where the transport was started (counting in
// again when the take did), a Session slot from the next launch quantum while the other clips
// keep playing. Device-free: MIDI takes from live notes, audio takes from internal resampling.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class RetryTakeTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;   // frames per beat at 120 BPM
    private const int Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Catalog()) yield return r;
        foreach (var r in NothingRecording()) yield return r;
        foreach (var r in MidiFromStopWithCountIn()) yield return r;
        foreach (var r in AudioFromStopWithCountIn()) yield return r;
        foreach (var r in OverdubIntoClip()) yield return r;
        foreach (var r in PunchIn()) yield return r;
        foreach (var r in HeldAcrossRetry()) yield return r;
        foreach (var r in Automation()) yield return r;
        foreach (var r in AudioTake()) yield return r;
        foreach (var r in LoopPasses()) yield return r;
        foreach (var r in SessionMidi()) yield return r;
        foreach (var r in SessionAudio()) yield return r;
        foreach (var r in SessionCountIn()) yield return r;
        foreach (var r in AutomationOnAnotherTrack()) yield return r;
        foreach (var r in EditsMadeMeanwhile()) yield return r;
        foreach (var r in GroupedSendDuringTake()) yield return r;
        foreach (var r in GroupedMainDuringTake()) yield return r;
        foreach (var r in GroupedMainDuringTake(mixGesture: true)) yield return r;
        foreach (var r in RecordingTrackEditedMeanwhile()) yield return r;
        foreach (var r in DeviceMovedMeanwhile()) yield return r;
        foreach (var r in DeviceReplacedMeanwhile()) yield return r;
        foreach (var r in EffectTransferredMeanwhile()) yield return r;
        foreach (var r in DisarmedTakeIsKept()) yield return r;
        foreach (var r in SessionHeldIntoRelaunch()) yield return r;
        foreach (var r in SessionToggleSlot()) yield return r;
        foreach (var r in SessionAudioTempoChange()) yield return r;
        foreach (var r in DisarmOneOfTwo()) yield return r;
        foreach (var r in DisarmOneOfTwoMidiKeepsControllers()) yield return r;
        foreach (var r in StoppedWhilePending()) yield return r;
        foreach (var r in NoEmptyUndoAfterPartialKeep()) yield return r;
        foreach (var r in JoinedSlotKeepsHeldNote()) yield return r;
        foreach (var r in JoinDuringCountInThenStop()) yield return r;
        foreach (var r in JoinAfterCountIn()) yield return r;
    }

    // Audio and MIDI into empty tracks, audio disarmed (kept), MIDI retried and kept: two undo
    // steps, each one undoing a recording — no step left that changes nothing.
    private static Nota.Engine.Engine TwoArmed(out Track a, out Track b)
    {
        var e = Armed(out a);
        b = e.Tracks.AddInstrument();
        b.Devices.SetInstrument(0);
        b.SetArmed(true);
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        return e;
    }

    // A slot that joins a running Session MIDI take records a key already held when it starts.
    private static IEnumerable<(bool, string)> JoinedSlotKeepsHeldNote()
    {
        using var e = TwoArmed(out var a, out var b);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(a, 0);               // records from beat 4
        Beats(e, 4.0);
        e.Midi.NoteOn(62, 0.8f);
        e.Recorder.RecordSlot(b, 0);               // joins; its slot starts at beat 8
        Beats(e, 4.5);
        e.Midi.NoteOff(62);
        Beats(e, 0.2);
        e.Recorder.StopSessionRecording();
        e.Poll();
        var notes = e.Session.GetNotes(b, 0);
        yield return (notes.Any(n => n.Pitch == 62),
            $"a joined slot records a key held when it starts ({string.Join(",", notes.Select(n => $"{n.Pitch}@{n.StartBeat:F2}"))})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Another track's slot pressed during a Session MIDI count-in leaves Stop able to end it.
    private static IEnumerable<(bool, string)> JoinDuringCountInThenStop()
    {
        using var e = TwoArmed(out var a, out var b);
        e.Transport.SetCountIn(1);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 1.0);
        e.Recorder.RecordSlot(b, 0);               // can't join yet: ignored
        Beats(e, 0.5);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.5);
        yield return (e.Transport.CountInBeats <= 0.0 && !e.Transport.IsPlaying,
            $"stopping a take a slot joined during its count-in stops the count-in ({e.Transport.CountInBeats:F2} beats left, playing {e.Transport.IsPlaying})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Once the count-in has run out, another track's slot joins the take as usual.
    private static IEnumerable<(bool, string)> JoinAfterCountIn()
    {
        using var e = TwoArmed(out var a, out var b);
        e.Transport.SetCountIn(1);
        e.Session.SetLaunchQuantization(0.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.RecordSlot(a, 0);
        Beats(e, 5.0);                           // the bar of count-in, then a beat of take
        e.Recorder.RecordSlot(b, 0);
        Beats(e, 0.2);
        yield return (e.Session.GetSlotState(a, 0) == SlotState.Recording && e.Session.GetSlotState(b, 0) == SlotState.Recording,
            $"a slot pressed after the count-in joins the take (states {e.Session.GetSlotState(a, 0)}, {e.Session.GetSlotState(b, 0)})");
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
    }

    private static IEnumerable<(bool, string)> NoEmptyUndoAfterPartialKeep()
    {
        using var e = Resampling(out var rec);
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(0);
        t.SetArmed(true);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.History.Clear();
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        rec.SetArmed(false);            // the audio take is kept
        e.Poll();
        e.Recorder.RetryTake();
        Beats(e, 0.5);
        Tap(e, 64, 0.5);
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
        bool u1 = e.History.Undo();
        bool midiGone = Notes(t).Count == 0 && AudioClips(rec) == 1;
        bool u2 = e.History.Undo();
        bool audioGone = AudioClips(rec) == 0;
        yield return (u1 && midiGone && u2 && audioGone && !e.History.CanUndo,
            $"retry after a partial keep: two undo steps, none empty (midi undone {midiGone}, audio undone {audioGone}, more {e.History.CanUndo})");
    }

    // Recording audio and MIDI together, one track disarmed: its take is kept, the other can
    // still be retried.
    private static IEnumerable<(bool, string)> DisarmOneOfTwo()
    {
        using var e = Resampling(out var rec);
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(0);
        t.SetArmed(true);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        rec.SetArmed(false);            // the audio take ends here and is kept
        e.Poll();
        int audio = AudioClips(rec);
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        yield return (audio == 1 && r == TakeRetryResult.Arrangement && AudioClips(rec) == 1 && Notes(t).Count == 0,
            $"retry after disarming one of two: the kept audio stays, the MIDI is retried ({r}, audio clips {AudioClips(rec)}, notes {Notes(t).Count})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Two instrument tracks record; one disarmed mid-move keeps its controller up to the last
    // move, as disarming a lone track does (specs/020, specs/086).
    private static IEnumerable<(bool, string)> DisarmOneOfTwoMidiKeepsControllers()
    {
        const int Mod = 1;
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument();
        a.Devices.SetInstrument(0);
        b.Devices.SetInstrument(0);
        a.SetArmed(true);
        b.SetArmed(true);
        e.Transport.Stop();
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.2);
        Tap(e, 60, 0.2);
        for (int k = 0; k <= 20; k++) { e.Midi.SendController(a, Mod, k / 20f); Beats(e, 0.1); }
        a.SetArmed(false);              // b records on
        e.Poll();
        var mod = a.Clips.TryGetSnapshot(0, out _) ? a.Clips.GetMidiController(0, Mod) : Array.Empty<AutomationPoint>();
        yield return (mod.Length >= 2 && Math.Abs(mod[^1].Value - 1f) < 0.03f,
            $"disarming one of two recording instrument tracks keeps its controllers up to the last move ({string.Join(" ", mod.Select(p => $"{p.Beat:F2}:{p.Value:F2}"))})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // A Session MIDI retry stopped before its slot relaunched: the next ordinary take records.
    private static IEnumerable<(bool, string)> StoppedWhilePending()
    {
        using var e = Armed(out var t);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 4.0);
        e.Recorder.RetryTake();                           // waits for beat 8
        Beats(e, 0.5);
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
        e.Session.ReturnToArrangement();
        Beats(e, 0.05);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(16.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 67, 0.5);
        e.Recorder.Stop();
        e.Poll();
        yield return (Notes(t).Any(n => n.Note.Pitch == 67),
            $"retry session stopped while pending: the next Arrangement take still records ({string.Join(",", Notes(t).Select(n => n.Note.Pitch))})");
        e.Transport.Stop();
    }

    // Review of #486. A lane written on a track the take doesn't record goes with the take too.
    private static IEnumerable<(bool, string)> AutomationOnAnotherTrack()
    {
        using var e = Armed(out _);
        var o = e.Tracks.AddInstrument();
        int lanes = o.Automation.Count;
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        o.Automation.BeginWrite(AutomationTarget.Volume, -1, -1, "");
        Beats(e, 0.5);
        o.Automation.EndWrite(AutomationTarget.Volume, -1, -1, "");
        bool wrote = o.Automation.Count > lanes;
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        yield return (wrote && o.Automation.Count == lanes,
            $"retry automation elsewhere: another track's lane written in the take goes too ({lanes} → {o.Automation.Count})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // An edit made during the take keeps its undo step, and undoing it doesn't bring the take back.
    private static IEnumerable<(bool, string)> EditsMadeMeanwhile()
    {
        using var e = Armed(out var t);
        var o = e.Tracks.AddInstrument();
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        o.Clips.AddMidi(8, 4);                 // the user's own edit, mid-take
        e.Recorder.RetryTake();
        Beats(e, 0.5);
        Tap(e, 62, 0.5);
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
        bool kept = Clips(o).Count == 1;
        e.History.Undo();                               // the kept take
        bool takeGone = Notes(t).Count == 0 && Clips(o).Count == 1;
        e.History.Undo();                               // the edit made during the discarded take
        bool editGone = Clips(o).Count == 0 && Notes(t).All(n => n.Note.Pitch != 60);
        yield return (kept && takeGone && editGone,
            $"retry: an edit made meanwhile keeps its undo step, without the discarded take in it (kept {kept}, take undone {takeGone}, edit undone {editGone})");
    }

    private static IEnumerable<(bool, string)> GroupedSendDuringTake()
    {
        using var e = Armed(out var track);
        var destination = e.Tracks.AddReturn();
        e.Transport.SetCountIn(0); e.Transport.Seek(0); Beats(e, 0.01); e.History.Clear();
        e.History.BeginGroup();
        e.Recorder.Start(); Beats(e, 0.2); Tap(e, 60, 0.2);
        bool connected = track.SetSendConnections([destination.Id], [0.4f]);
        e.History.EndGroup();
        e.Recorder.RetryTake(); Beats(e, 0.01);
        bool retained = track.GetSend(0) == 0.4f && Notes(track).Count == 0;
        Tap(e, 62, 0.2);
        e.Recorder.Stop(); e.Poll(); e.Transport.Stop();
        bool takeUndone = e.History.Undo() && track.GetSend(0) == 0.4f && Notes(track).Count == 0;
        bool undone = e.History.Undo() && track.GetSend(0) == 0 && Notes(track).Count == 0;
        bool redone = e.History.Redo() && track.GetSend(0) == 0.4f && Notes(track).Count == 0;
        yield return (connected && retained && takeUndone && undone && redone,
            $"retry preserves a send grouped with a take checkpoint and its history without reviving discarded notes (kept {retained}, take undo {takeUndone}, route undo {undone}, redo {redone})");
    }

    private static IEnumerable<(bool, string)> GroupedMainDuringTake(bool mixGesture = false)
    {
        using var e = Armed(out var track);
        var destination = e.Tracks.AddAudio();
        e.Transport.SetCountIn(0); e.Transport.Seek(0); Beats(e, 0.01); e.History.Clear();
        int gesture = mixGesture ? e.Mixer.BeginMixGesture(MixGestureTarget.Volume(track.Id)) : 0;
        if (!mixGesture) e.History.BeginGroup();
        e.Recorder.Start(); Beats(e, 0.2); Tap(e, 60, 0.2);
        bool connected = track.SetMainOutput(destination.Id) == RoutingResult.Ok;
        if (mixGesture) { track.SetVolume(0.6f); e.Mixer.EndMixGesture(gesture); }
        else e.History.EndGroup();
        e.Recorder.RetryTake(); Beats(e, 0.01);
        bool retained = track.GetMainOutput() == destination.Id && Notes(track).Count == 0;
        Tap(e, 62, 0.2);
        e.Recorder.Stop(); e.Poll(); e.Transport.Stop();
        bool takeUndone = e.History.Undo() && track.GetMainOutput() == destination.Id && Notes(track).Count == 0;
        bool undone = e.History.Undo() && track.GetMainOutput() == -2 && Notes(track).Count == 0;
        bool redone = e.History.Redo() && track.GetMainOutput() == destination.Id && Notes(track).Count == 0;
        yield return (connected && retained && takeUndone && undone && redone,
            $"retry preserves a main route grouped with a take checkpoint without reviving discarded notes (mix gesture {mixGesture}, kept {retained}, take undo {takeUndone}, route undo {undone}, redo {redone})");
    }

    // Renaming the recording track mid-take: the retry drops the recording, not the rename,
    // and the rename keeps its own undo step.
    private static IEnumerable<(bool, string)> RecordingTrackEditedMeanwhile()
    {
        using var e = Armed(out var t);
        t.Name = "Before";
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.History.Clear();
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        t.Name = "Renamed";            // the user's own edit on the recording track
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        bool named = t.Name == "Renamed";
        bool dropped = Notes(t).All(n => n.Note.Pitch != 60);
        e.Recorder.Stop();
        e.Poll();
        e.Transport.Stop();
        e.History.Undo();                                // the kept take
        e.History.Undo();                                // the rename
        bool renameUndone = t.Name == "Before" && Notes(t).All(n => n.Note.Pitch != 60);
        yield return (named && dropped && renameUndone,
            $"retry keeps a rename of the recording track (name kept {named}, take dropped {dropped}, rename undoes to the old name without the take {renameUndone})");
    }

    // Moving an automated effect mid-take: the pre-take lane comes back aimed at the effect
    // where it now sits; removing one takes its lane with it, even when a fresh effect of the
    // same kind is added.
    private static IEnumerable<(bool, string)> DeviceMovedMeanwhile()
    {
        const int Utility = 4, Delay = 3;
        using var e = Armed(out var t);
        t.Devices.AddAudioEffect(Utility);
        t.Devices.AddAudioEffect(Delay);
        int lane = t.Automation.Add(AutomationTarget.DeviceParameter, 0, 0);   // the Utility
        t.Automation.SetPoints(lane, new[] { new AutomationPoint(0, 0.2f), new AutomationPoint(4, 0.8f) });
        int lanes = t.Automation.Count;
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        t.Automation.BeginWrite(AutomationTarget.Pan, -1, -1, "");
        Beats(e, 0.5);
        t.Automation.EndWrite(AutomationTarget.Pan, -1, -1, "");
        t.Devices.MoveAudioEffect(0, 1);                   // the Utility now sits second
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        var moved = Enumerable.Range(0, t.Automation.Count)
            .Select(i => t.Automation.TryGetInfo(i, out var info) ? info : default)
            .Where(i => i.Target == AutomationTarget.DeviceParameter).ToArray();
        yield return (t.Automation.Count == lanes && moved.Length == 1 && moved[0].DeviceIndex == 1 && moved[0].PointCount == 2,
            $"retry after moving an automated effect: its lane follows it (lanes {lanes} → {t.Automation.Count}, device {(moved.Length == 1 ? moved[0].DeviceIndex : -9)})");
        t.Devices.RemoveAudioEffect(1);                    // the Utility goes, mid-take,
        t.Devices.AddAudioEffect(Utility);          // and a fresh one of the same kind comes in
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        bool gone = Enumerable.Range(0, t.Automation.Count)
            .All(i => t.Automation.TryGetInfo(i, out var info) && info.Target != AutomationTarget.DeviceParameter);
        yield return (gone, "retry after removing an automated effect and adding another of its kind: the lane goes, the new effect gets none");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Edits that swap a device for a copy in its slot — renaming a MIDI Effect Rack's macro,
    // loading a MIDI effect's state — keep its automation through a retry.
    private static IEnumerable<(bool, string)> DeviceReplacedMeanwhile()
    {
        const int Arp = 0, MidiEffectRack = 6;
        using var e = Armed(out var t);
        int arp = t.Devices.AddMidiEffect(Arp);
        int rack = t.Devices.AddMidiEffect(MidiEffectRack);
        foreach (int d in new[] { arp, rack })
        {
            int l = t.Automation.Add(AutomationTarget.MidiEffectParameter, d, 0);
            t.Automation.SetPoints(l, new[] { new AutomationPoint(0, 0.2f), new AutomationPoint(4, 0.8f) });
        }
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        var mr = t.Devices.MidiRackAt(rack);
        mr.SetMacroName(0, "Spread");      // forks the rack
        t.Devices.SetMidiEffectState(arp, t.Devices.GetMidiEffectState(arp), true);   // copies the Arp
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        var on = Enumerable.Range(0, t.Automation.Count)
            .Select(i => t.Automation.TryGetInfo(i, out var info) ? info : default)
            .Where(i => i.Target == AutomationTarget.MidiEffectParameter && i.PointCount == 2)
            .Select(i => i.DeviceIndex).OrderBy(x => x).ToArray();
        yield return (on.SequenceEqual(new[] { arp, rack }) && mr.GetMacroName(0) == "Spread",
            $"retry after editing a MIDI rack and loading an effect's state: their automation stays (lanes on {string.Join(",", on)})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Moving an effect to another track mid-take retargets the Arp whose CC lane points past
    // it (a copy of the same Arp): its automation stays through a retry.
    private static IEnumerable<(bool, string)> EffectTransferredMeanwhile()
    {
        const int Arp = 0, Utility = 4;
        using var e = Armed(out var t);
        var o = e.Tracks.AddInstrument();
        t.Devices.AddAudioEffect(Utility);
        t.Devices.AddAudioEffect(Utility);
        int arp = t.Devices.AddMidiEffect(Arp);
        t.Devices.SetMidiEffectCcDestination(arp, 1, 0);            // the second Utility
        int l = t.Automation.Add(AutomationTarget.MidiEffectParameter, arp, 0);
        t.Automation.SetPoints(l, new[] { new AutomationPoint(0, 0.2f), new AutomationPoint(4, 0.8f) });
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        int moved = t.Devices.TransferDevice((int)DeviceFamily.Audio, 0, o, -1, false, out _);   // the first Utility leaves
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        bool kept = Enumerable.Range(0, t.Automation.Count)
            .Select(i => t.Automation.TryGetInfo(i, out var info) ? info : default)
            .Any(i => i.Target == AutomationTarget.MidiEffectParameter && i.DeviceIndex == arp && i.PointCount == 2);
        yield return (moved >= 0 && kept,
            $"retry after moving an effect away: the retargeted Arp keeps its automation (moved {moved}, kept {kept})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Disarming the track ends (and keeps) its take: a retry afterwards has nothing to discard.
    private static IEnumerable<(bool, string)> DisarmedTakeIsKept()
    {
        using var e = Armed(out var t);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        t.SetArmed(false);
        e.Poll();
        var r = e.Recorder.RetryTake();
        yield return (r == TakeRetryResult.None && Notes(t).Any(n => n.Note.Pitch == 60),
            $"retry after disarm: the kept take stays ({r})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // A key pressed while the retried slot waits and released after it relaunched: the new
    // take holds it from the relaunch — no note wrapped round the open-ended slot.
    private static IEnumerable<(bool, string)> SessionHeldIntoRelaunch()
    {
        using var e = Armed(out var t);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 4.0);                          // recording from beat 4
        Tap(e, 60, 0.5);
        e.Recorder.RetryTake();                          // waits for beat 8
        Beats(e, 1.0);
        e.Midi.SendController(1, 0.7f);              // played while pending: not part of the take
        e.Midi.NoteOn(64, 0.8f);
        Beats(e, 2.5);                          // past the relaunch at 8
        e.Midi.NoteOff(64);
        Beats(e, 0.1);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        var notes = e.Session.GetNotes(t, 0);
        var n64 = notes.Where(n => n.Pitch == 64).ToList();
        yield return (notes.All(n => n.Pitch != 60) && n64.Count == 1 && n64[0].StartBeat < 0.1 && n64[0].LengthBeats < 1.0,
            $"retry session held key: starts with the relaunched take ({string.Join(",", notes.Select(n => $"{n.Pitch}@{n.StartBeat:F2}+{n.LengthBeats:F2}"))})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A Toggle slot relaunches for the retried take instead of stopping.
    private static IEnumerable<(bool, string)> SessionToggleSlot()
    {
        using var e = Armed(out var t);
        e.Session.AddMidiClip(t, 0, 4);
        e.Session.TryGetClipProps(t, 0, out var p);
        p = p with { LaunchMode = 2 };                        // Toggle
        e.Session.SetClipProps(t, 0, p);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 4.0);
        e.Recorder.RetryTake();
        Beats(e, 4.0);                           // past the relaunch at 8
        yield return (e.Session.GetPlayingSlot(t) == 0 && e.Session.GetSlotState(t, 0) == SlotState.Recording,
            $"retry toggle slot: relaunches and records (playing {e.Session.GetPlayingSlot(t)}, state {e.Session.GetSlotState(t, 0)})");
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A tempo change after the boundary doesn't move where the retried audio take begins.
    private static IEnumerable<(bool, string)> SessionAudioTempoChange()
    {
        using var e = Resampling(out var rec);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 0.5);
        e.Recorder.RetryTake();                           // boundary at 4
        Beats(e, 4.0);                           // ~1 beat past it at 120 BPM: 24000 frames
        e.Transport.SetBpm(60);
        Beats(e, 0.01);
        var b = new float[Chunk * 2];
        for (int done = 0; done < 48000; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }   // 1 s more
        e.Recorder.StopSessionRecording();
        Beats(e, 0.01);
        int idx = e.Session.SlotToArrangement(rec, 0, 32.0);
        long frames = idx >= 0 && rec.Clips.TryGetAudioClipInfo(idx, out var ci) && e.Audio.TryGetSampleInfo(ci.SampleId, out var si) ? si.Frames : -1;
        yield return (Math.Abs(frames - 72000) < 2500,
            $"retry session audio + tempo change: keeps what followed the boundary ({frames} frames, ~72000 expected)");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // A retry during a Session count-in starts the count-in over; nothing was recorded yet.
    private static IEnumerable<(bool, string)> SessionCountIn()
    {
        using var e = Armed(out var t);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.SetCountIn(1);
        e.Recorder.RecordSlot(t, 0);
        Beats(e, 2.5);
        double left = e.Transport.CountInBeats;
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        double again = e.Transport.CountInBeats;
        yield return (r == TakeRetryResult.Session && left < 2.0 && again > 3.5 && !e.Transport.IsPlaying && e.Recorder.IsRecording,
            $"retry session count-in: the count-in starts over ({left:F2} → {again:F2} beats left)");
        Beats(e, 4.5);
        yield return (e.Transport.IsPlaying && e.Session.GetPlayingSlot(t) == 0, "retry session count-in: then the slot records as it runs out");
        e.Recorder.StopSessionRecording();
        e.Session.StopAll();
        e.Transport.Stop();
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
        track.Devices.SetInstrument(0);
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
        src.Clips.SetNotes(mc, new[] { new MidiNote(36, 0.0, 64.0, 1.0f) });
        rec = e.Tracks.AddAudio();
        rec.RecordInputSource = src.Id;
        rec.SetArmed(true);
        e.Transport.Stop();
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        return e;
    }

    private static List<(ClipSnapshot Info, MidiNote[] Notes)> Clips(Track track)
    {
        var all = new List<(ClipSnapshot, MidiNote[])>();
        for (int c = 0; c < 64 && track.Clips.TryGetSnapshot(c, out var ci); c++) all.Add((ci, track.Clips.GetNotes(c)));
        return all;
    }

    private static List<(double Abs, MidiNote Note)> Notes(Track track)
        => Clips(track).SelectMany(c => c.Notes.Select(n => (c.Info.StartBeat + n.StartBeat, n))).ToList();

    private static int AudioClips(Track track)
    {
        int n = 0;
        while (n < 64 && track.Clips.TryGetAudioClipInfo(n, out _)) n++;
        return n;
    }

    private static void Tap(Nota.Engine.Engine e, int pitch, double holdBeats)
    {
        e.Midi.NoteOn(pitch, 0.8f);
        Beats(e, holdBeats);
        e.Midi.NoteOff(pitch);
        Beats(e, 0.05);
    }

    private static bool Near(double a, double b, double tol = 0.05) => Math.Abs(a - b) <= tol;

    // ⌘. (Ctrl+. elsewhere) runs it, from the Transport group; "retry" / "undo restart" find it.
    private static IEnumerable<(bool, string)> Catalog()
    {
        var c = Nota.Application.Palette.CommandCatalog.Create().FirstOrDefault(x => x.Id == "transport.retryTake");
        yield return (c is not null && c.Gesture == "⌘." && c.Aliases.Contains("retry") && c.Aliases.Contains("restart"),
            $"retry: the catalog holds transport.retryTake on ⌘. ({c?.Gesture ?? "missing"})");
    }

    private static IEnumerable<(bool, string)> NothingRecording()
    {
        using var e = Armed(out var t);
        bool undo = e.History.CanUndo, redo = e.History.CanRedo;
        var r = e.Recorder.RetryTake();
        yield return (r == TakeRetryResult.None && !e.Recorder.IsRecording && !e.Transport.IsPlaying && e.History.CanUndo == undo && e.History.CanRedo == redo && Clips(t).Count == 0,
            $"retry: nothing recording changes nothing ({r})");
    }

    // #521: an audio take on a hardware input counted in from stop, then retried. The retry
    // counts in again, and the input stays out of the take until the count-in runs out — the new
    // clip starts at the take start and holds only what came after it, not the count-in too.
    private static IEnumerable<(bool, string)> AudioFromStopWithCountIn()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Diagnostics.SetTestInputDevice(2);
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        var rec = e.Tracks.AddAudio();
        rec.SetInput(InputPick.Pair(0).First, InputPick.Pair(0).Width);
        rec.SetArmed(true);
        e.Transport.Stop();
        e.Transport.Seek(8.0);
        LiveBeats(e, 0.01);
        e.Transport.SetCountIn(1);
        e.Recorder.Start();
        LiveBeats(e, 6.0);                   // the bar of count-in, then two beats of take

        var r = e.Recorder.RetryTake();
        LiveBeats(e, 0.01);
        yield return (r == TakeRetryResult.Arrangement && e.Recorder.IsRecording && e.Transport.CountInBeats > 0 && !e.Transport.IsPlaying,
            $"retry audio count-in: counting in again ({r}, count-in {e.Transport.CountInBeats:F2})");
        LiveBeats(e, 6.0);                   // the bar of count-in again, then two beats
        e.Recorder.Stop();
        LiveBeats(e, 0.01);

        AudioClipInfo clip = default;
        double beats = -1.0;
        bool got = AudioClips(rec) == 1 && rec.Clips.TryGetAudioClipInfo(0, out clip) && clip.SampleId != 0;
        if (got && e.Audio.TryGetSampleInfo(clip.SampleId, out var info)) beats = info.Frames / Spb;
        yield return (got && Near(clip.StartBeat, 8.0) && Math.Abs(beats - 2.0) < 0.25,
            $"retry audio count-in: the take holds what came after the count-in, from the take start (at {clip.StartBeat:F2}, {beats:F2} beats, want 2)");
        e.Transport.Stop();
    }

    // Render and poll as the device would, the input thread handing over a block of input
    // (both channels at 0.5) before each one — through the capture gate, as a real device does.
    private static void LiveBeats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        var input = Enumerable.Repeat(0.5f, Chunk * 2).ToArray();
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk)
        {
            e.Recorder.RunInputBlockTest(input, Chunk, 2);
            e.RenderOffline(b, Chunk, Sr);
            e.Poll();
        }
    }

    // The issue's case: a take from stop with a count-in. Retry drops it (and the clip it made),
    // returns to the take start, counts in again and records; the kept take is one undo step.
    private static IEnumerable<(bool, string)> MidiFromStopWithCountIn()
    {
        using var e = Armed(out var t);
        e.Transport.Seek(8.0);
        Beats(e, 0.01);
        e.Transport.SetCountIn(1);
        e.Recorder.Start();
        Beats(e, 4.5);                       // the bar of count-in, then half a beat of take
        Tap(e, 60, 0.5);
        yield return (Notes(t).Any(n => n.Note.Pitch == 60), "retry count-in: the first take recorded a note");

        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        // The new take opens its clip at the start, as any take does: empty, the first take's note gone.
        yield return (r == TakeRetryResult.Arrangement && e.Recorder.IsRecording && Clips(t).Count <= 1 && Notes(t).Count == 0,
            $"retry count-in: the take's notes are gone, recording again ({r}, clips {Clips(t).Count}, notes {Notes(t).Count})");
        yield return (e.Transport.CountInBeats > 0 && !e.Transport.IsPlaying && Near(e.Transport.PositionBeats, 8.0),
            $"retry count-in: counting in again at the take start (count-in {e.Transport.CountInBeats:F2}, at {e.Transport.PositionBeats:F2})");
        yield return (!e.History.CanRedo, "retry count-in: no redo step");

        Beats(e, 4.5);
        Tap(e, 64, 0.5);
        e.Recorder.Stop();
        e.Poll();
        var notes = Notes(t);
        var n64 = notes.FirstOrDefault(n => n.Note.Pitch == 64);
        yield return (notes.All(n => n.Note.Pitch != 60) && notes.Any(n => n.Note.Pitch == 64) && Near(n64.Abs, 8.5, 0.06),
            $"retry count-in: only the second take is kept, where it was played ({string.Join(",", notes.Select(n => $"{n.Note.Pitch}@{n.Abs:F2}"))})");
        e.Transport.Stop();
        bool undone = e.History.Undo();
        yield return (undone && Clips(t).Count == 0, "retry count-in: one undo removes the kept take — the discarded one left no step");
        bool redone = e.History.Redo();
        yield return (redone && Notes(t).Any(n => n.Note.Pitch == 64) && !e.History.CanRedo,
            "retry count-in: redo brings back only the kept take");
    }

    // Overdubbing into a clip: the retry gives the clip its notes back, nothing more.
    private static IEnumerable<(bool, string)> OverdubIntoClip()
    {
        using var e = Armed(out var t);
        int c = t.Clips.AddMidi(0, 16);
        t.Clips.SetNotes(c, new[] { new MidiNote(50, 2.0, 1.0, 0.7f) });
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 1.0);
        Tap(e, 60, 0.5);
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        var notes = Notes(t);
        yield return (r == TakeRetryResult.Arrangement && Clips(t).Count == 1 && notes.Count == 1 && notes[0].Note.Pitch == 50,
            $"retry overdub: the clip holds what it held before the take ({string.Join(",", notes.Select(n => n.Note.Pitch))})");
        yield return (e.Transport.IsPlaying && e.Transport.PositionBeats < 0.5, $"retry overdub: rolling again from the take start (at {e.Transport.PositionBeats:F2})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Punched in during playback: the retry goes back to where Play was pressed and keeps rolling.
    private static IEnumerable<(bool, string)> PunchIn()
    {
        using var e = Armed(out var t);
        e.Transport.SetCountIn(1);                     // set, but a punch-in never counts in
        e.Transport.Seek(4.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 4.0);                       // ~beat 8
        e.Recorder.Start();
        Beats(e, 0.5);
        Tap(e, 60, 0.5);
        var r = e.Recorder.RetryTake();
        Beats(e, 0.05);
        yield return (r == TakeRetryResult.Arrangement && e.Recorder.IsRecording && e.Transport.IsPlaying && e.Transport.CountInBeats <= 0 && Near(e.Transport.PositionBeats, 4.05, 0.05),
            $"retry punch-in: back to where Play was pressed, rolling, no count-in ({r}, at {e.Transport.PositionBeats:F2}, count-in {e.Transport.CountInBeats:F2})");
        Beats(e, 0.45);
        Tap(e, 62, 0.5);
        e.Recorder.Stop();
        e.Poll();
        var notes = Notes(t);
        yield return (notes.All(n => n.Note.Pitch != 60) && notes.Any(n => n.Note.Pitch == 62 && Near(n.Abs, 4.5, 0.06)),
            $"retry punch-in: only the new take, recorded from the run-up ({string.Join(",", notes.Select(n => $"{n.Note.Pitch}@{n.Abs:F2}"))})");
        e.Transport.Stop();
    }

    // A key held through the retry joins the new take at its start, not at its old press beat.
    private static IEnumerable<(bool, string)> HeldAcrossRetry()
    {
        using var e = Armed(out var t);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 1.0);
        e.Midi.NoteOn(60, 0.8f);
        Beats(e, 0.5);
        e.Recorder.RetryTake();
        Beats(e, 1.0);
        e.Midi.NoteOff(60);
        Beats(e, 0.05);
        e.Recorder.Stop();
        e.Poll();
        var n60 = Notes(t).Where(n => n.Note.Pitch == 60).ToList();
        yield return (n60.Count == 1 && n60[0].Abs < 0.05 && Near(n60[0].Note.LengthBeats, 1.0, 0.06),
            $"retry held key: starts with the new take ({(n60.Count > 0 ? $"{n60[0].Abs:F2}+{n60[0].Note.LengthBeats:F2}" : "none")}, n={n60.Count})");
        e.Transport.Stop();
    }

    // Automation written while the record button is down goes with the take.
    private static IEnumerable<(bool, string)> Automation()
    {
        using var e = Armed(out var t);
        int lanes = t.Automation.Count;
        e.Transport.SetCountIn(0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 0.5);
        t.Automation.BeginWrite(AutomationTarget.Pan, -1, -1, "");
        Beats(e, 0.5);
        t.Automation.EndWrite(AutomationTarget.Pan, -1, -1, "");
        bool wrote = t.Automation.Count > lanes;
        e.Recorder.RetryTake();
        Beats(e, 0.01);
        yield return (wrote && t.Automation.Count == lanes && e.Automation.IsRecording,
            $"retry automation: the lane the take wrote is gone, record stays on (lanes {lanes} → {t.Automation.Count})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // An audio take: no clip survives the retry; the kept take sits where the first began.
    private static IEnumerable<(bool, string)> AudioTake()
    {
        using var e = Resampling(out var rec);
        e.Transport.SetCountIn(0);
        e.Transport.Seek(2.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 1.0);
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        yield return (r == TakeRetryResult.Arrangement && AudioClips(rec) == 0 && e.Recorder.IsRecording,
            $"retry audio: the capture is dropped unmaterialised ({r}, clips {AudioClips(rec)})");
        Beats(e, 1.0);
        e.Recorder.Stop();
        e.Poll();
        bool one = AudioClips(rec) == 1 && rec.Clips.TryGetAudioClipInfo(0, out var ci) && Near(ci.StartBeat, 2.0, 0.01);
        rec.Clips.TryGetAudioClipInfo(0, out var info);
        yield return (one, $"retry audio: one clip, at the original start (clips {AudioClips(rec)}, start {info.StartBeat:F3})");
        e.Transport.Stop();
    }

    // A loop take of several passes: none of them stays as a take lane.
    private static IEnumerable<(bool, string)> LoopPasses()
    {
        using var e = Resampling(out var rec);
        e.Transport.SetCountIn(0);
        e.Transport.SetLoop(true, 0.0, 2.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Recorder.Start();
        Beats(e, 5.0);                       // two full passes and a half
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        yield return (r == TakeRetryResult.Arrangement && rec.TakeCount == 0 && AudioClips(rec) == 0,
            $"retry loop: no pass is kept (takes {rec.TakeCount}, clips {AudioClips(rec)})");
        e.Recorder.Stop();
        e.Transport.Stop();
    }

    // Session MIDI: only the recording slot is dropped; the other track's clip plays on, the
    // slot waits for the next quantum (state 5), then records; stop keeps the new take only.
    private static IEnumerable<(bool, string)> SessionMidi()
    {
        using var e = Armed(out var t);
        var d = e.Tracks.AddInstrument();
        d.Devices.SetInstrument(0);
        e.Session.AddMidiClip(d, 0, 4);
        e.Session.SetNotes(d, 0, new[] { new MidiNote(40, 0.0, 1.0, 0.8f) });
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Session.LaunchSlot(d, 0);
        Beats(e, 1.0);
        e.Recorder.RecordSlot(t, 1);
        Beats(e, 3.5);                       // past the quantum at 4
        Tap(e, 60, 0.5);
        bool first = e.Session.GetNotes(t, 1).Any(n => n.Pitch == 60);

        var r = e.Recorder.RetryTake();
        var pending = e.Session.GetSlotState(t, 1);
        yield return (first && r == TakeRetryResult.Session && pending == SlotState.RecordPending && !e.Session.GetNotes(t, 1).Any(n => n.Pitch == 60),
            $"retry session: the slot's take is dropped and waits for the quantum ({r}, state {pending})");
        Beats(e, 0.5);
        yield return (e.Session.GetSlotState(d, 0) == SlotState.Playing && e.Transport.IsPlaying, "retry session: the other track's clip keeps playing");
        Beats(e, 2.5);                       // past the quantum at 8
        yield return (e.Session.GetSlotState(t, 1) == SlotState.Recording, $"retry session: recording from the quantum (state {e.Session.GetSlotState(t, 1)})");
        Tap(e, 62, 0.5);
        e.Recorder.StopSessionRecording();
        Beats(e, 0.1);
        var notes = e.Session.GetNotes(t, 1);
        yield return (notes.Any(n => n.Pitch == 62) && notes.All(n => n.Pitch != 60) && e.Session.GetSlotState(d, 0) == SlotState.Playing,
            $"retry session: stop keeps only the new take ({string.Join(",", notes.Select(n => n.Pitch))})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    // Session audio: the retried take starts on the launch quantum — what came before is trimmed.
    private static IEnumerable<(bool, string)> SessionAudio()
    {
        using var e = Resampling(out var rec);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Transport.Seek(0.0);
        Beats(e, 0.01);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Recorder.RecordSlot(rec, 0);
        Beats(e, 0.5);                       // ~beat 1
        var r = e.Recorder.RetryTake();
        Beats(e, 0.01);
        var pending = e.Session.GetSlotState(rec, 0);
        yield return (r == TakeRetryResult.Session && pending == SlotState.RecordPending, $"retry session audio: waits for the quantum ({r}, state {pending})");
        Beats(e, 3.5);                       // ~beat 4.5
        var recording = e.Session.GetSlotState(rec, 0);
        Beats(e, 1.5);                       // ~beat 6
        e.Recorder.StopSessionRecording();
        Beats(e, 0.05);
        int idx = e.Session.SlotToArrangement(rec, 0, 32.0);
        long frames = idx >= 0 && rec.Clips.TryGetAudioClipInfo(idx, out var ci) && e.Audio.TryGetSampleInfo(ci.SampleId, out var si) ? si.Frames : -1;
        double beats = frames / Spb;
        yield return (recording == SlotState.Recording && Near(beats, 2.0, 0.1),
            $"retry session audio: the take starts on the quantum ({beats:F2} beats kept, state then {recording})");
        e.Session.StopAll();
        e.Transport.Stop();
    }
}
