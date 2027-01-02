// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

    private static void CheckTemplateFeedback(Action<bool, string> check)
    {
        using var engine = new Engine();
        var group = engine.Tracks.AddGroup();
        var nested = engine.Tracks.AddGroup();
        var child = engine.Tracks.AddAudio();
        engine.Tracks.SetGroup(nested, group);
        engine.Tracks.SetGroup(child, nested);
        engine.Tracks.AddAudio();
        var view = new ArrangementView(engine);
        view.Refresh();
        var ring = Prop<Border>(view, "_headerDropRing");
        var line = Prop<Border>(view, "_trackDropLine");
        var feedback = Prop<TrackDropFeedback>(view, "_dropFeedback");
        void Hover(int row, bool template) => Invoke(view, "SetDropTrack", row, template);
        Hover(2, false);
        check(ring.IsVisible && !line.IsVisible && feedback.Row == 2, "ordinary drops highlight the target row");
        Hover(2, true);
        check(!ring.IsVisible && feedback.Row == -1 && line.IsVisible && feedback.Gap == 3 &&
            Canvas.GetTop(line) == view.RowTop(3) - 1, "templates show an insertion boundary after the track");
        Hover(0, true);
        check(feedback.Gap == 3, "template marker follows the last visible descendant");
        Hover(-1, true);
        check(feedback.Gap == 4 && Canvas.GetTop(line) == view.RowsHeight - 1, "empty space previews append");
        Hover(-1, false);
        check(!line.IsVisible && !ring.IsVisible && feedback.Gap == -1, "leaving clears the template marker");
    }

    internal static void Run(Action<bool, string> check, Action pump, string scratch)
    {
        CheckTemplateFeedback(check);
        TrackTemplateChecks.Run(check, pump, scratch);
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
        arrangement.AutoShown.Set(third, true);   // Crossing a visible lane must not steal the clip drag.
        host.MouseDown(from, Avalonia.Input.MouseButton.Left, primary);
        host.MouseMove(to, primary | Avalonia.Input.RawInputModifiers.LeftMouseButton);
        pump();
        check(Prop<bool>(lanes, "_copyDestinationValid") && !thirdObj.Clips.TryGetSnapshot(0, out _),
            "the copy preview keeps the authoring state intact");
        host.MouseUp(to, Avalonia.Input.MouseButton.Left, primary);
        pump();
        arrangement.AutoShown.Set(third, false);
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
        GroupMove(check, pump, scratch);
    }

    // G1–G2 in the real lanes (#1247, 009): where a dragged group lands against where its
    // preview put it, linked partners on move and copy, rows that hold no clips, focus loss and
    // a project change during the drag.
    private static void GroupMove(Action<bool, string> check, Action pump, string scratch)
    {
        Directory.CreateDirectory(scratch);
        string wave = Path.Combine(scratch, "group-move.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(new float[48000 * 4], 48000 * 4);

        using var engine = new Engine();
        engine.Audio.Stop();
        var i0 = engine.Tracks.AddInstrument();
        var i1 = engine.Tracks.AddInstrument();
        var au = engine.Tracks.AddAudio();
        var i3 = engine.Tracks.AddInstrument();
        var i4 = engine.Tracks.AddInstrument();
        var group = engine.Tracks.AddGroup();
        var ga = engine.Tracks.AddInstrument();
        var gb = engine.Tracks.AddInstrument();
        var gc = engine.Tracks.AddInstrument();
        var gd = engine.Tracks.AddAudio();
        var au2 = engine.Tracks.AddAudio();
        engine.Tracks.SetGroup(ga, group);
        engine.Tracks.SetGroup(gb, group);
        i0.Clips.AddMidi(0, 2);
        i1.Clips.AddMidi(0, 2);
        ga.Clips.AddMidi(0, 2);
        gb.Clips.AddMidi(0, 2);
        gd.Clips.AddAudio(wave, 0);
        au2.Clips.AddAudio(wave, 0);
        group.SetEditLink(true);
        engine.History.Clear();

        var view = new ArrangementView(engine);
        var host = new Window { Width = 1200, Height = 900, Content = view };
        host.Show();
        pump();
        var lanes = Prop<Control>(view, "_lanes");
        int RowOf(Track t) => Prop<System.Collections.IList>(view, "_tracks").Cast<object>().ToList().FindIndex(r => Prop<int>(r, "Id") == t.Id);
        Point At(double beat, int row)
        {
            double y = ((double)Invoke(view, "RowTop", row)! + (double)Invoke(view, "RowTop", row + 1)!) / 2;
            return lanes.TranslatePoint(new Point((double)Invoke(view, "BeatToX", beat)!, y), host)!.Value;
        }
        double Start(Track t, int clip = 0) => t.Clips.TryGetSnapshot(clip, out var c) ? c.StartBeat : double.NaN;
        int Count(Track t) { int n = 0; while (t.Clips.TryGetSnapshot(n, out _)) n++; return n; }
        var primary = OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
        int previewShift = 0;
        void Press(Track t, double beat, Avalonia.Input.RawInputModifiers mods = default)
            => host.MouseDown(At(beat, RowOf(t)), Avalonia.Input.MouseButton.Left, mods);
        void Hover(Track t, double beat, Avalonia.Input.RawInputModifiers mods = default)
        {
            host.MouseMove(At(beat, RowOf(t)), mods | Avalonia.Input.RawInputModifiers.LeftMouseButton);
            pump();
            previewShift = Prop<int>(lanes, "_moveRowDelta");
        }
        void Release(Track t, double beat, Avalonia.Input.RawInputModifiers mods = default)
        {
            host.MouseUp(At(beat, RowOf(t)), Avalonia.Input.MouseButton.Left, mods);
            pump();
        }
        void Pick(params (Track t, int clip)[] clips) => Invoke(view, "SetSelection", clips.Select(c => (c.t.Id, c.clip)).ToArray());
        void Reset() { while (engine.History.CanUndo) engine.History.Undo(); engine.History.Clear(); view.Refresh(); pump(); }

        int r0 = RowOf(i0), r3 = RowOf(i3);
        check(r0 >= 0 && RowOf(i1) == r0 + 1 && RowOf(au) == r0 + 2 && r3 == r0 + 3 && RowOf(i4) == r0 + 4,
            "G1 group move rows: instrument, instrument, audio, instrument, instrument");

        // G1: an incompatible destination keeps the whole group on its tracks.
        Pick((i0, 0), (i1, 0));
        Press(i0, 1);
        Hover(i1, 1);
        Release(i1, 1);
        check(previewShift == 0 && Count(i0) == 1 && Count(i1) == 1 && Start(i0) == 0 && Start(i1) == 0 && !engine.History.CanUndo,
            "G1 a group that would put a MIDI clip on an audio row stays on its tracks, preview and drop");

        // G1: a legal shift lands where the preview showed it.
        Pick((i0, 0), (i1, 0));
        Press(i0, 1.5);
        Hover(i3, 3.5);
        Release(i3, 3.5);
        check(previewShift == 3 && Count(i0) == 0 && Count(i1) == 0 && Start(i3) == 2 && Start(i4) == 2,
            $"G1 a legal three-row shift lands where the preview drew it, two beats later (preview {previewShift}, i0 {Count(i0)} i1 {Count(i1)} i3 {Count(i3)}@{Start(i3)} i4 {Count(i4)}@{Start(i4)})");
        check(engine.History.Undo() && Start(i0) == 0 && Start(i1) == 0 && Count(i3) == 0 && Count(i4) == 0,
            "G1 one undo returns the moved group");
        Reset();

        // G1: one member landing on a row of the other kind (here the group row under i4)
        // cancels the shift for all of them but keeps the time move.
        Pick((i0, 0), (i1, 0));
        Press(i0, 0.5);
        Hover(i4, 1.5);
        Release(i4, 1.5);
        check(previewShift == 0 && Start(i0) == 1 && Start(i1) == 1 && Count(i4) == 0,
            "G1 a member that would land on a row of the other kind keeps the group on its tracks and keeps the horizontal move");
        Reset();

        // G1: a destination below the last row. The audio clips on gd and au2 (the last row)
        // move down one: gd's lands on au2, au2's has no row.
        int lastRow = Prop<System.Collections.IList>(view, "_tracks").Count - 1;
        Pick((gd, 0), (au2, 0));
        Press(gd, 2.5);
        Hover(au2, 3.5);
        Release(au2, 3.5);
        check(RowOf(au2) == lastRow && RowOf(gd) == lastRow - 1 && previewShift == 0
            && Count(gd) == 1 && Count(au2) == 1 && Start(gd) == 1 && Start(au2) == 1,
            $"G1 a row past the end keeps the group on its tracks and keeps the horizontal move (preview {previewShift}, gd {Start(gd)}, au2 {Start(au2)})");
        Reset();

        // G1: a group row holds no clips and never takes a moved clip. The audio clip passes
        // the kind check there (a group row is not an instrument row).
        Pick((au2, 0));
        Press(au2, 1.25);
        Hover(group, 1.25);
        Release(group, 1.25);
        check(previewShift == 0 && Count(au2) == 1 && Start(au2) == 0 && !engine.History.CanUndo,
            $"G1 an audio clip dragged onto a group row shows and stays on its track (preview {previewShift})");
        Reset();

        // G2: a linked partner keeps its track on move and does not limit the shift.
        int ra = RowOf(ga);
        check(RowOf(gb) == ra + 1 && RowOf(gc) == ra + 2 && RowOf(gd) == ra + 3, "G2 linked rows: a, b linked, then c and an audio row");
        Invoke(view, "SetSelection", new[] { (ga.Id, 0) });
        Invoke(view, "AddMatches", ga.Id, 0);
        check((bool)Invoke(view, "IsLinkedPartner", gb.Id, 0)!, "G2 picking the clip on a linked track picks its partner");
        Press(ga, 1);
        Hover(gc, 1);
        Release(gc, 1);
        check(previewShift == 2 && Count(ga) == 0 && Count(gc) == 1 && Count(gb) == 1 && Start(gb) == 0,
            "G2 on move the partner stays on its track, and the audio row two below it does not stop the shift");
        Reset();

        // G2: a copy checks the partner's destination too.
        Invoke(view, "SetSelection", new[] { (ga.Id, 0) });
        Invoke(view, "AddMatches", ga.Id, 0);
        Press(ga, 1.5, primary);
        Hover(gc, 1.5, primary);
        bool copyValid = Prop<bool>(lanes, "_copyDestinationValid");
        Release(gc, 1.5, primary);
        check(!copyValid && Count(gc) == 0 && Count(gd) == 1 && !engine.History.CanUndo,
            "G2 on copy the partner's audio destination rejects the whole copy");
        Reset();

        // G2: a copy never lands on a group row, even for an audio clip the kind check allows.
        Pick((au2, 0));
        Press(au2, 0.5, primary);
        Hover(group, 0.5, primary);
        bool groupValid = Prop<bool>(lanes, "_copyDestinationValid");
        Release(group, 0.5, primary);
        check(!groupValid && Count(au2) == 1 && !engine.History.CanUndo, "G2 a copy onto a group row is refused");
        Reset();

        // Focus loss cancels: the window's Deactivated path, then the button comes up.
        Pick((i0, 0), (i1, 0));
        Press(i0, 1.25);
        Hover(i3, 3.25);
        bool focusPreview = previewShift == 3;
        view.CancelActiveGesture();
        Release(i3, 3.25);
        check(focusPreview && Start(i0) == 0 && Start(i1) == 0 && Count(i3) == 0 && !engine.History.CanUndo,
            "focus loss during a group move leaves every clip in place and no undo step");

        host.Close();

        // A project change during the drag: a track above the group goes away, so every row
        // index the drag captured now names the next track down.
        using var shifted = new Engine();
        shifted.Audio.Stop();
        var top = shifted.Tracks.AddInstrument();
        var rows = Enumerable.Range(0, 5).Select(_ => shifted.Tracks.AddInstrument()).ToArray();
        rows[0].Clips.AddMidi(0, 2);
        rows[1].Clips.AddMidi(0, 2);
        shifted.History.Clear();
        view = new ArrangementView(shifted);
        host = new Window { Width = 1200, Height = 700, Content = view };
        host.Show();
        pump();
        lanes = Prop<Control>(view, "_lanes");
        Pick((rows[0], 0), (rows[1], 0));
        Press(rows[0], 0.75);
        Hover(rows[2], 0.75);
        bool rowChangePreview = previewShift == 2;
        shifted.Tracks.Remove(top);
        view.Refresh();
        pump();
        Release(rows[2], 0.75);
        string where = string.Join(" ", rows.Select(t => Count(t)));
        check(rowChangePreview && where == "1 1 0 0 0",
            $"a row change during the drag cancels the move instead of applying it to other tracks (clips per row {where})");
        host.Close();
    }
}
