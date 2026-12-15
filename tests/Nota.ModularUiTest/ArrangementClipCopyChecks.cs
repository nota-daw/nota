// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Arrangement clip copy and linked placement (--arrangement-clip-copy): the copy drag, linked
// copies, audio copies, source IDs through save and reopen, and Make unique. Moved out of
// Program.cs unchanged (#1247, 009).

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class ArrangementClipCopyChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;

    internal static void Run(Action<bool, string> check, Action pump, string scratch)
    {
        var c4 = new MidiNote(60, 0, 1, 0.8f);
        var e4 = new MidiNote(64, 1, 1, 0.8f);
        MidiNote[] linkedBaseline = [c4, e4];
        check(MainWindow.MergeLinkedNoteEdits(linkedBaseline, [(linkedBaseline, new[] { e4 }, 0.0), (linkedBaseline, new[] { c4 }, 0.0)]).Length == 0,
            "one linked edit combines deletions across both open copies");
        check(MainWindow.MergeLinkedNoteEdits([e4], [(linkedBaseline, new[] { c4 }, 0.0)]).Length == 0,
            "an edit from a stale linked copy does not restore a note deleted earlier");
        check(MainWindow.MergeLinkedNoteEdits([c4, c4], [([c4, c4], [c4], 0.0), ([c4, c4], [c4], 0.0)]).Length == 1,
            "the same deletion across linked copies removes one source occurrence");

        check(MainWindow.RestorePreviewNotes([c4], [e4], [e4, e4]).OrderBy(n => n.Pitch).SequenceEqual([c4, e4]),
            "restoring a linked tool preview keeps an identical note added by recording");
        check(MainWindow.RestorePreviewNotes([c4], [e4], [e4]).SequenceEqual([c4]),
            "restoring a linked tool preview without recording recovers the exact original notes");

        var linkedRoll = new PianoRollView { HasOpenLinkedCopies = () => true };
        var linkedSet = new ClipSet([new OpenClip(1, 0, 0, 4), new OpenClip(2, 0, 4, 4)], 1, 0);
        ClipNotes[] originalCopies = [new(1, 0, [c4]), new(2, 0, [c4])];
        static Avalonia.Media.ISolidColorBrush ClipBrush(int _) => Avalonia.Media.Brushes.Gray;
        linkedRoll.SetClips(linkedSet, originalCopies, ClipBrush);
        linkedRoll.CommitClips = (changed, _) =>
        {
            var notes = changed[0].Notes;
            linkedRoll.SetClips(linkedSet, [new(1, 0, notes), new(2, 0, notes)], ClipBrush,
                keepSelection: true, keepPlacement: true);
        };
        Prop<HashSet<int>>(linkedRoll, "_selection").Add(0);
        check(linkedRoll.CopySelection() && linkedRoll.PasteClipboard() && linkedRoll.SettlePlacement()
            && linkedRoll.SourceNotes.Count == 2,
            "refreshing linked copies after paste preserves the pending overwrite of an identical note");

        MidiNote[] heard = [c4];
        linkedRoll.PreviewLinkedClips = (changed, baseline) =>
            heard = MainWindow.MergeLinkedNoteEdits([c4],
                changed.Select(c => (baseline.First(b => b.TrackId == c.TrackId).Notes, c.Notes, 0.0)));
        linkedRoll.RestoreLinkedPreview = () => heard = [c4];
        linkedRoll.ShowPreview([new ClipNotes(1, 0, [e4]), new ClipNotes(2, 0, [e4])]);
        check(heard.SequenceEqual([e4]), "linked tool preview streams one shared edit");
        linkedRoll.ShowPreview([new ClipNotes(1, 0, [c4])]);
        check(heard.SequenceEqual([c4]), "a revised tool preview can return to the original notes");
        linkedRoll.ShowPreview([new ClipNotes(2, 0, [e4])]);
        linkedRoll.CancelPreview();
        check(heard.SequenceEqual([c4]), "canceling a linked tool preview restores the audible notes");

        using var arrangementEngine = new Engine();
        var firstObj = arrangementEngine.Tracks.AddInstrument();
        var secondObj = arrangementEngine.Tracks.AddInstrument();
        var thirdObj = arrangementEngine.Tracks.AddInstrument();
        var fourthObj = arrangementEngine.Tracks.AddInstrument();
        var audioObj = arrangementEngine.Tracks.AddAudio();
        int first = firstObj.Id, second = secondObj.Id, third = thirdObj.Id, fourth = fourthObj.Id, audio = audioObj.Id;
        int a = firstObj.Clips.AddMidi(1, 2);
        int b = secondObj.Clips.AddMidi(2, 2);
        firstObj.Clips.SetNotes(a, [new MidiNote(60, 0.25, 0.5, 0.7f)]);
        secondObj.Clips.SetNotes(b, [new MidiNote(67, 0.5, 0.25, 0.9f)]);
        const ulong midiSource = 0x100000001;
        check(firstObj.Clips.RestoreSourceId(a, midiSource), "restoring a MIDI source ID succeeds");
        check(arrangementEngine.Tracks.CopyClipBlock([new ClipRef(first, a)]), "clipboard contains the original one-clip block");
        check(!arrangementEngine.Tracks.CopyClipBlockAt([new ClipPlacementMove(first, a, third, 8), new ClipPlacementMove(second, b, audio, 9)])
            && !thirdObj.Clips.TryGetSnapshot(0, out _), "incompatible destination rejects the entire block");
        check(!arrangementEngine.Tracks.CopyClipBlockAt([new ClipPlacementMove(first, a, first, 2)])
            && firstObj.Clips.TryGetSnapshot(a, out var original) && original.LengthBeats == 2,
            "copying onto a source rejects the drop and preserves the original");

        var arrangement = new ArrangementView(arrangementEngine);
        var host = new Window { Width = 1000, Height = 650, Content = arrangement };
        host.Show();
        pump();
        var lanes = Prop<Control>(arrangement, "_lanes");
        Point At(double beat, int row)
        {
            double y = ((double)Invoke(arrangement, "RowTop", row)! + (double)Invoke(arrangement, "RowTop", row + 1)!) / 2;
            var local = new Point((double)Invoke(arrangement, "BeatToX", beat)!, y);
            return lanes.TranslatePoint(local, host)!.Value;
        }
        var primary = OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
        var from = At(2, 0);
        var to = At(9, 2);
        var selectPoint = At(3, 1);
        host.MouseDown(selectPoint, Avalonia.Input.MouseButton.Left, primary);
        host.MouseUp(selectPoint, Avalonia.Input.MouseButton.Left, primary);
        check((bool)Invoke(arrangement, "IsSelected", second, b)!, "primary click still toggles a clip in the selection");
        Invoke(arrangement, "SetSelection", new[] { (first, a), (second, b) });
        host.MouseDown(from, Avalonia.Input.MouseButton.Left, primary);
        host.MouseMove(to, primary | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        pump();
        check(Prop<bool>(lanes, "_copyDestinationValid") && !thirdObj.Clips.TryGetSnapshot(0, out _),
            "the copy preview keeps the authoring state intact");
        host.MouseUp(to, Avalonia.Input.MouseButton.Left, primary);
        pump();
        var placed = arrangementEngine.Tracks.GetLastPlacedClips();
        check(placed.SequenceEqual([new ClipRef(third, 0), new ClipRef(fourth, 0)])
            && thirdObj.Clips.TryGetSnapshot(0, out var copyA) && Math.Abs(copyA.StartBeat - 8) < 0.01
            && fourthObj.Clips.TryGetSnapshot(0, out var copyB) && Math.Abs(copyB.StartBeat - 9) < 0.01,
            "primary drag copies the block at the preview position with its relative timing and tracks");
        bool hasCopies = placed.Length == 2;
        check(hasCopies && arrangementEngine.Tracks.ClipboardBlockCount == 1 && thirdObj.Clips.GetNotes(0).Single().Pitch == 60
            && fourthObj.Clips.GetNotes(0).Single().Pitch == 67, "copies preserve note content and leave the clipboard intact");
        check(hasCopies && thirdObj.Clips.GetSourceId(0) == 0
            && firstObj.Clips.GetSourceId(a) == midiSource, "independent duplication keeps the source ID on the original only");
        if (hasCopies)
        {
            thirdObj.Clips.SetNotes(0, [new MidiNote(72, 0.25, 0.5, 0.7f)]);
            check(firstObj.Clips.GetNotes(a).Single().Pitch == 60, "editing an independent copy leaves its source notes intact");
            check(arrangementEngine.History.Undo() && arrangementEngine.History.Undo()
                && !thirdObj.Clips.TryGetSnapshot(0, out _) && !fourthObj.Clips.TryGetSnapshot(0, out _),
                "one undo removes the copied block");
        }
        arrangement.Refresh();
        Invoke(arrangement, "SetSelection", new[] { (first, a), (second, b) });
        var linkModifiers = primary | Avalonia.Input.RawInputModifiers.Shift;
        var linkFrom = At(2.35, 0);
        var linkTo = At(9.35, 2);
        host.MouseDown(linkFrom, Avalonia.Input.MouseButton.Left, linkModifiers);
        host.MouseMove(linkTo, linkModifiers | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        pump();
        check(Prop<bool>(lanes, "_copyDestinationValid"), "primary plus Shift starts a linked placement preview");
        host.MouseUp(linkTo, Avalonia.Input.MouseButton.Left, linkModifiers);
        pump();
        ulong newSource = secondObj.Clips.GetSourceId(b);
        bool linkedBlock = thirdObj.Clips.GetSourceId(0) == midiSource
            && newSource != 0 && newSource != midiSource && fourthObj.Clips.GetSourceId(0) == newSource;
        check(linkedBlock, "linked block reuses existing source IDs and allocates distinct IDs for new groups");
        if (linkedBlock)
        {
            check(Prop<bool>(Invoke(arrangement, "FindClipVM", second, b)!, "SharesSource")
                && Prop<bool>(Invoke(arrangement, "FindClipVM", fourth, 0)!, "SharesSource"),
                "both the original and the new copy show the link indicator");
            fourthObj.Clips.SetNotes(0, [new MidiNote(79, 0.25, 0.5, 0.7f)]);
            check(secondObj.Clips.GetNotes(b).Single().Pitch == 79, "editing a newly linked copy updates its source");
            check(arrangementEngine.History.Undo() && arrangementEngine.History.Undo()
                && secondObj.Clips.GetSourceId(b) == 0
                && !fourthObj.Clips.TryGetSnapshot(0, out _),
                "one undo removes linked placement and restores previous group membership");
        }
        Directory.CreateDirectory(scratch);
        string wave = Path.Combine(scratch, "silent-mono.wav");
        using (var writer = new BinaryWriter(File.Create(wave)))
        {
            const int rate = 8000;
            const int dataBytes = rate;
            writer.Write("RIFF"u8);
            writer.Write(36 + dataBytes);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(dataBytes);
            writer.Write(new byte[dataBytes]);
        }
        int sourceAudio = audioObj.Clips.AddAudio(wave, 0);
        audioObj.Clips.SetGain(sourceAudio, 0.5f);
        audioObj.Clips.SetPitch(sourceAudio, 2);
        var destinationAudioObj = arrangementEngine.Tracks.AddAudio();
        int destinationAudio = destinationAudioObj.Id;
        check(arrangementEngine.Tracks.CopyClipBlockAt([new ClipPlacementMove(audio, sourceAudio, destinationAudio, 8)])
            && audioObj.Clips.TryGetAudioClipInfo(sourceAudio, out var sourceShape)
            && destinationAudioObj.Clips.TryGetAudioClipInfo(0, out var copyShape)
            && copyShape.SampleId == sourceShape.SampleId && copyShape.StartBeat == 8
            && copyShape.Gain == sourceShape.Gain && copyShape.PitchSemitones == sourceShape.PitchSemitones,
            "audio copying shares the media and preserves independent gain and pitch settings");
        check(arrangementEngine.Tracks.LinkClipBlockAt([new ClipPlacementMove(audio, sourceAudio, destinationAudio, 12)])
            && destinationAudioObj.Clips.TryGetAudioClipInfo(1, out var linkedAudio)
            && linkedAudio.StartBeat == 12 && audioObj.Clips.GetSourceId(sourceAudio) is > 0 and var linkedAudioId
            && destinationAudioObj.Clips.GetSourceId(1) == linkedAudioId,
            "linked audio placement keeps the source identity and independent timeline position");
        arrangementEngine.History.Undo();
        const ulong audioSource = 0x200000001;
        check(audioObj.Clips.RestoreSourceId(sourceAudio, audioSource)
            && destinationAudioObj.Clips.RestoreSourceId(0, audioSource)
            && secondObj.Clips.RestoreSourceId(b, midiSource)
            && !secondObj.Clips.RestoreSourceId(999, midiSource), "source restoration accepts existing clips and rejects missing slots");
        secondObj.Clips.SetNotes(b, firstObj.Clips.GetNotes(a));
        thirdObj.Clips.AddMidi(4, 2);
        string sourceBundle = Path.Combine(scratch, "clip-sources.nota");
        var warnings = new List<string>();
        var document = ProjectService.Capture(arrangementEngine.Project(), new TransportState(120, 1, false, false), warnings);
        ProjectService.Save(document, sourceBundle, arrangementEngine.Audio);
        using var reopened = new Engine();
        ProjectService.Apply(ProjectService.Load(sourceBundle), reopened.Project(), sourceBundle);
        ulong SourceAt(int row) => reopened.Tracks.At(row) is { } track
            ? track.Clips.GetSourceId(0) : ulong.MaxValue;
        check(SourceAt(0) == midiSource && SourceAt(1) == midiSource && SourceAt(2) == 0
            && SourceAt(4) == audioSource && SourceAt(5) == audioSource,
            "MIDI and audio source IDs survive save and reopen and independent clips default to zero");
        if (reopened.Tracks.At(0) is not { } linkedFirst || reopened.Tracks.At(1) is not { } linkedSecond)
            throw new InvalidOperationException("Failed to reload the linked MIDI tracks.");
        linkedSecond.Clips.SetNotes(0, [new MidiNote(81, 0.25, 0.5, 0.7f)]);
        check(linkedFirst.Clips.GetNotes(0).Single().Pitch == 81
            && linkedSecond.Clips.GetNotes(0).Single().Pitch == 81
            && linkedFirst.Clips.TryGetSnapshot(0, out var firstInstance) && firstInstance.StartBeat == 1
            && linkedSecond.Clips.TryGetSnapshot(0, out var secondInstance) && secondInstance.StartBeat == 2,
            "editing restored linked MIDI copies updates both while retaining their placements");
        check(reopened.History.Undo() && linkedFirst.Clips.GetNotes(0).Single().Pitch == 60
            && linkedSecond.Clips.GetNotes(0).Single().Pitch == 60,
            "one undo restores all copies of the shared MIDI note payload");
        linkedFirst.Clips.SetNotes(0, [new MidiNote(82, 0.25, 0.5, 0.7f)], live: true);
        check(linkedSecond.Clips.GetNotes(0).Single().Pitch == 82,
            "live edits propagate from either instance of a shared MIDI source");
        check(linkedSecond.Clips.MakeUnique(0)
            && linkedSecond.Clips.GetSourceId(0) == 0
            && linkedFirst.Clips.GetSourceId(0) == midiSource
            && linkedSecond.Clips.GetNotes(0).Single().Pitch == 82
            && linkedSecond.Clips.TryGetSnapshot(0, out var uniqueInstance) && uniqueInstance.StartBeat == 2,
            "Make unique unlinks only that clip and retains its placement and notes");
        check(reopened.History.Undo() && linkedSecond.Clips.GetSourceId(0) == midiSource,
            "one undo restores the original source link");
        var unlinkView = new ArrangementView(reopened);
        MidiNote[] originalBeforeUnlink = linkedFirst.Clips.GetNotes(0);
        linkedFirst.Clips.SetNotes(0, [new MidiNote(83, 0.25, 0.5, 0.7f)], live: true);
        unlinkView.ClipSourcesChanging += () => linkedFirst.Clips.SetNotes(0, originalBeforeUnlink, live: true);
        unlinkView.MakeClipsUnique([(linkedFirst.Id, 0), (linkedSecond.Id, 0)]);
        check(linkedFirst.Clips.GetSourceId(0) == 0 && linkedSecond.Clips.GetSourceId(0) == 0
            && linkedFirst.Clips.GetNotes(0).SequenceEqual(originalBeforeUnlink)
            && linkedSecond.Clips.GetNotes(0).SequenceEqual(originalBeforeUnlink),
            "Make all unique cancels a live preview before either clip detaches");
        check(reopened.History.Undo() && linkedSecond.Clips.GetSourceId(0) == midiSource
            && linkedSecond.Clips.GetNotes(0).SequenceEqual(originalBeforeUnlink),
            "undoing Make all unique restores the link without bringing back a canceled preview");
        linkedFirst.Clips.Trim(0, 1.25, 1.75);
        check(linkedFirst.Clips.GetSourceId(0) == 0
            && linkedSecond.Clips.GetSourceId(0) == midiSource
            && Math.Abs(linkedSecond.Clips.GetNotes(0).Single().StartBeat - 0.25) < 1e-9,
            "left trim keeps the other linked clip's note timing intact");
        int scene = arrangementEngine.Session.AddScene();
        arrangementEngine.Tracks.ArrangementClipsToSession([new ClipRef(first, a)], scene);
        int fromSession = arrangementEngine.Tracks.SessionSlotsToArrangement([new ClipRef(first, scene)], 12);
        check(fromSession >= 0 && firstObj.Clips.GetSourceId(fromSession) == 0,
            "converting through Session creates independent Arrangement content");
        var duplicateTrack = arrangementEngine.Tracks.Duplicate(firstObj);
        check(duplicateTrack is not null && duplicateTrack.Clips.GetSourceId(0) == 0
            && firstObj.Clips.GetSourceId(a) == midiSource,
            "duplicating a track keeps its copies independent of the original track");
        host.Close();
    }
}
