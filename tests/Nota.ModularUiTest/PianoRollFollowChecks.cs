// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Follow Playhead in the Piano Roll and the Arrangement (--piano-roll-follow, #1259).

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class PianoRollFollowChecks
{
    private static T Prop<T>(object obj, string name) => EnvelopeEditingChecks.Prop<T>(obj, name);
    private static object? Invoke(object obj, string name, params object?[] values) => EnvelopeEditingChecks.Invoke(obj, name, values);

    /// <summary>Runs the scenario and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        void Pump() => pump();
        using var followEngine = new Engine();
        var trackObj = followEngine.Tracks.AddInstrument();
        int track = trackObj.Id;
        int clip = trackObj.Clips.AddMidi(12, 4);
        var note = new MidiNote(60, 1, 1, 0.75f);
        trackObj.Clips.SetNotes(clip, [new MidiNote(60, 1, 1, 0.75f)]);
        var arrangement = new ArrangementView(followEngine);
        var roll = new PianoRollView { FollowTimeline = arrangement };
        var clips = ClipSet.Single(track, clip, 12, 4);
        roll.SetClipIdentity(track, clip);
        void Reload(bool recordingRefresh = false, bool preserveView = false)
        {
            trackObj.Clips.TryGetSnapshot(clip, out var info);
            clips.UpdateGeometry(track, clip, info.StartBeat, info.LengthBeats);
            roll.SetClips(clips, [new(track, clip, trackObj.Clips.GetNotes(clip))],
                _ => Avalonia.Media.Brushes.Blue, recordingRefresh: recordingRefresh, preserveView: preserveView);
        }
        Reload();
        var editor = new ClipEditorView(roll, "MIDI take", 12, followEngine.Tracks, track, clip, 4);
        var dock = new ContentControl { Content = editor };
        var docked = new Window { Width = 1000, Height = 660, Content = dock };
        docked.Show();
        Pump();

        var grid = Prop<Control>(roll, "_gridControl");
        var bar = Prop<ScrollBar>(roll, "_hScroll");
        var pitch = Prop<ScrollViewer>(roll, "_bodyScroll");
        roll.EnsurePpb(grid.Bounds.Width);
        Pump();
        bool Centered(double projectBeat) =>
            Math.Abs(roll.BeatToX(projectBeat - roll.Origin) - grid.Bounds.Width / 2) < 0.001
            && roll.DisplayPlayheadBeat == projectBeat - roll.Origin;

        followEngine.Transport.Play();
        followEngine.Diagnostics.RenderDeviceBlock(new float[256], 128);
        double transportPosition = followEngine.Transport.PositionBeats;
        roll.SetArrangementPlayhead(25, playing: true, recording: false);
        Check(roll.ScrollBeats == 0 && roll.DisplayPlayheadBeat is null, "Follow off leaves the clip view alone");
        roll.ZoomAt(1.3, 2);
        pitch.Offset = new Vector(0, Math.Clamp(pitch.Offset.Y + 54, 0, Math.Max(0, pitch.Extent.Height - pitch.Viewport.Height)));
        Pump();
        double zoom = roll.PixelsPerBeat;
        var pitchOffset = pitch.Offset;
        arrangement.FollowPlayhead = true;
        arrangement.SetPlayheadFrame(25, 25, true);
        roll.SetArrangementPlayhead(25, playing: true, recording: false);
        Check(Centered(25), "docked Piano Roll follows the Arrangement beat past the open clip");

        roll.SetArrangementPlayhead(112, playing: true, recording: true);
        Check(Centered(112) && bar.Maximum >= roll.ScrollBeats && bar.Value == roll.ScrollBeats,
            "recording through silence extends the ruler and scrollbar past the last clip");
        Reload(recordingRefresh: true);
        Pump();
        Check(Centered(112) && bar.Value == roll.ScrollBeats && roll.PixelsPerBeat == zoom && pitch.Offset == pitchOffset,
            "live recording reload retains the followed beat, zoom, and pitch");
        double visibleArrangementBeat = roll.Origin + roll.ScrollBeats;
        trackObj.Clips.Trim(clip, 11, 5); // the editor may receive an in-place change to the clip start
        Reload(recordingRefresh: true);
        Check(roll.Origin == 11 && roll.Origin + roll.ScrollBeats == visibleArrangementBeat,
            "a recording reload with a new clip origin retains the same Arrangement beat in view");
        Check(followEngine.History.Undo(), "restore the original clip geometry for the remaining follow checks");
        Reload(recordingRefresh: true);

        var pointer = grid.TranslatePoint(new Point(grid.Bounds.Width / 2, pitch.Offset.Y + 70), docked)!.Value;
        docked.MouseDown(pointer, Avalonia.Input.MouseButton.Left);
        double beforeDrag = roll.ScrollBeats;
        roll.SetArrangementPlayhead(115, playing: true, recording: true);
        Check(roll.ScrollBeats == beforeDrag, "following waits while the note grid has a pointer gesture");
        var dragEnd = pointer + new Vector(22, 0);
        docked.MouseMove(dragEnd, Avalonia.Input.RawInputModifiers.LeftMouseButton);
        docked.MouseUp(dragEnd, Avalonia.Input.MouseButton.Left);
        roll.SetArrangementPlayhead(116, playing: true, recording: true);
        Check(Centered(116), "following resumes after the gesture ends");

        double beforeWheel = roll.ScrollBeats;
        docked.MouseWheel(pointer, new Vector(0, 1), Avalonia.Input.RawInputModifiers.Shift);
        double manualScroll = roll.ScrollBeats;
        roll.SetArrangementPlayhead(120, playing: true, recording: true);
        Check(arrangement.FollowSuspended && manualScroll != beforeWheel && roll.ScrollBeats == manualScroll,
            "manual Piano Roll scrolling pauses the shared Follow state");
        arrangement.RevealPlayhead();
        roll.SetArrangementPlayhead(120, playing: true, recording: true, reveal: true);
        Check(!arrangement.FollowSuspended && Centered(120), "Show Playhead resumes the shared view");

        dock.Content = null;
        var detachedType = typeof(PianoRollView).Assembly.GetType("Nota.App.DetailWindow")!;
        var detached = (Window)Activator.CreateInstance(detachedType, new MainWindow(), new SettingsService())!;
        Prop<ContentControl>(detached, "ClipHost").Content = editor;
        detached.Show(docked);
        Pump();
        roll.SetArrangementPlayhead(180, playing: true, recording: true);
        Reload(recordingRefresh: true);
        Pump();
        Check(Centered(180), "detached Piano Roll follows beyond the last clip across recording reloads");
        double recordedView = roll.ScrollBeats;
        var detachedPitch = pitch.Offset;
        Reload(preserveView: true); // Record off materializes the take through TracksChanged.
        roll.SetArrangementPlayhead(180, playing: false, recording: false);
        Reload(recordingRefresh: true); // the last live preview clears on the next transport tick
        Pump();
        Check(roll.ScrollBeats == recordedView && bar.Value == recordedView
              && roll.PixelsPerBeat == zoom && pitch.Offset == detachedPitch,
            "stopping and refreshing the final take preserve the followed beat, zoom, and pitch");
        Check(trackObj.Clips.TryGetSnapshot(clip, out var geometry)
            && geometry.StartBeat == 12 && geometry.LengthBeats == 4
            && trackObj.Clips.GetNotes(clip).Single() == note
            && followEngine.Transport.PositionBeats == transportPosition,
            "following leaves the transport, clip geometry, and notes intact");

        var sessionRoll = new PianoRollView { IsSessionSlot = true };
        sessionRoll.SetNotes([note], 4);
        sessionRoll.SetPlayhead(2, true);
        Check(sessionRoll.DisplayPlayheadBeat == 2 && sessionRoll.ScrollBeats == 0,
            "Session Piano Roll still shows its clip-local cursor without following Arrangement");
        detached.Close();
        docked.Close();

        // Time signature markers stay anchored to their beats when Follow Playhead scrolls or recenters.
        using var meterEngine = new Nota.Engine.Engine();
        var meterTrack = meterEngine.Tracks.AddInstrument();
        meterTrack.Clips.AddMidi(0, 128);
        meterEngine.Transport.TrySetMeterMarkers([new(0, 4, 4), new(4, 3, 4), new(8, 5, 4)]);
        var meterArr = new ArrangementView(meterEngine) { ShowMeterTrack = true, FollowPlayhead = true };
        var meterHost = new Window { Width = 900, Height = 500, Content = meterArr };
        meterHost.Show();
        meterArr.Refresh();
        Pump();
        var meterLane = Prop<Canvas>(meterArr, "_meterLane");
        var meterGrid = meterArr.ProjectMeterGrid!;
        bool MeterMarkersAligned()
        {
            if (meterLane.Children.Count != meterGrid.Regions.Count) return false;
            for (int i = 0; i < meterGrid.Regions.Count; i++)
            {
                double expected = (double)Invoke(meterArr, "BeatToX", meterGrid.Regions[i].StartBeat)!;
                if (Math.Abs(Canvas.GetLeft(meterLane.Children[i]) - expected) > 1e-6) return false;
            }
            return true;
        }
        Check(MeterMarkersAligned(), "time signature markers start aligned to their beats");
        double initialMarkerX = Canvas.GetLeft(meterLane.Children[1]);
        meterArr.SetPlayheadFrame(40, 40, true);
        Pump();
        Check(meterArr.ScrollBeats > 0 && MeterMarkersAligned()
            && Canvas.GetLeft(meterLane.Children[1]) < initialMarkerX,
            "time signature markers scroll with the arrangement during Follow Playhead");
        meterArr.SetPlayheadFrame(72, 72, false);
        meterArr.RecenterOnPlayhead();
        Pump();
        Check(MeterMarkersAligned(),
            "time signature markers stay aligned after RecenterOnPlayhead");

        // Dragging a time signature marker pauses Follow Playhead so the dragged marker does not jump back.
        meterArr.SetPlayheadFrame(20, 20, false);
        meterArr.RecenterOnPlayhead();
        Pump();
        var draggedMarker = meterLane.Children[1];
        var markerPoint = draggedMarker.TranslatePoint(new Point(4, 4), meterHost)!.Value;
        var markerDragTo = markerPoint + new Vector(40, 0);
        meterHost.MouseDown(markerPoint, Avalonia.Input.MouseButton.Left);
        meterHost.MouseMove(markerDragTo, Avalonia.Input.RawInputModifiers.LeftMouseButton);
        Pump();
        double draggedX = Canvas.GetLeft(draggedMarker);
        double scrollDuringDrag = meterArr.ScrollBeats;
        meterArr.SetPlayheadFrame(60, 60, true);
        Pump();
        Check(meterArr.ScrollBeats == scrollDuringDrag && Math.Abs(Canvas.GetLeft(draggedMarker) - draggedX) < 1e-6,
            "Follow Playhead waits while dragging a time signature marker");
        meterHost.MouseUp(markerDragTo, Avalonia.Input.MouseButton.Left);
        Pump();
        meterHost.Close();

        // Follow Playhead and Show Playhead extend the arrangement range beyond the last clip during playback/recording.
        using var emptyEngine = new Engine();
        emptyEngine.Tracks.AddAudio();
        var extArr = new ArrangementView(emptyEngine) { FollowPlayhead = true };
        var extHost = new Window { Width = 900, Height = 500, Content = extArr };
        extHost.Show();
        extArr.Refresh();
        Pump();
        var extLanes = Prop<Control>(extArr, "_lanes");
        var extScroll = Prop<ThinScrollBar>(extArr, "_hScroll");
        var extRange = Prop<TextBlock>(extArr, "_overviewRange");
        double initialEnd = extArr.TimelineEndBeat;
        string initialRangeText = extRange.Text ?? "";
        bool ExtCentered(double beat)
            => Math.Abs(extArr.ScrollBeats - Math.Max(0, beat - extLanes.Bounds.Width / (2.0 * extArr.PixelsPerBeat))) < 1e-3;
        extArr.SetPlayheadFrame(120, 120, true);
        Pump();
        Check(extArr.TimelineEndBeat > 120 && extArr.PlayheadOffscreen() == 0 && ExtCentered(120)
              && extScroll.Maximum >= extArr.ScrollBeats && Math.Abs(extScroll.Value - extArr.ScrollBeats) < 1e-6
              && (extRange.Text ?? "") != initialRangeText,
            "Follow Playhead extends arrangement range, updates overview bar count, and keeps playhead centered beyond the end");
        extArr.SetPlayheadFrame(220, 220, true);
        Pump();
        Check(extArr.TimelineEndBeat > 220 && extArr.PlayheadOffscreen() == 0 && ExtCentered(220),
            "Follow Playhead continues scrolling as playback/recording advances further");
        double stoppedScroll = extArr.ScrollBeats;
        double stoppedEnd = extArr.TimelineEndBeat;
        extArr.SetPlayheadFrame(220, 220, false);
        extArr.Refresh();
        Pump();
        Check(Math.Abs(extArr.ScrollBeats - stoppedScroll) < 1e-6 && extArr.TimelineEndBeat >= stoppedEnd,
            "stopping and refreshing without new clips keeps the extended arrangement view in place");
        extArr.SetPlayheadFrame(340, 340, false);
        Check(extArr.RevealPlayhead() && extArr.TimelineEndBeat > 340 && extArr.PlayheadOffscreen() == 0,
            "Show Playhead extends arrangement range to reveal a playhead beyond the end");
        // Switching or creating a project reuses the same engine: ResetFollowRange drops the extension and resets scroll.
        extArr.ResetFollowRange();
        extArr.Refresh();
        Pump();
        Check(extArr.TimelineEndBeat == initialEnd && extArr.ScrollBeats == 0,
            "ResetFollowRange restores default arrangement end and scroll when loading a new project");
        extHost.Close();

        // Changing-tempo arrangement (TempoAxis): Follow Playhead and Show Playhead keep the playhead on screen beyond the end.
        using var tempoEngine = new Engine();
        tempoEngine.Tracks.AddAudio();
        int tempoLane = tempoEngine.MasterTrack.Automation.Add(Nota.Engine.AutomationTarget.Tempo);
        tempoEngine.MasterTrack.Automation.SetPoints(tempoLane,
            [new(0, 120f), new(32, 60f), new(96, 180f)]);
        var tempoArr = new ArrangementView(tempoEngine) { FollowPlayhead = true };
        var tempoHost = new Window { Width = 900, Height = 500, Content = tempoArr };
        tempoHost.Show();
        tempoArr.Refresh();
        Pump();
        var tempoLanes = Prop<Control>(tempoArr, "_lanes");
        var beatToXMethod = typeof(ArrangementView).GetMethod("BeatToX", BindingFlags.Instance | BindingFlags.NonPublic)!;
        double TempoBeatToX(double b) => (double)beatToXMethod.Invoke(tempoArr, [b])!;
        tempoArr.SetPlayheadFrame(140, 140, true);
        Pump();
        Check(tempoEngine.Transport.IsTempoAutomated && tempoArr.TimelineEndBeat > 140 && tempoArr.PlayheadOffscreen() == 0
              && Math.Abs(TempoBeatToX(140) - tempoLanes.Bounds.Width / 2.0) < 2.0,
            "Follow Playhead centers playhead beyond the end on a tempo-automated timeline");
        tempoArr.SetPlayheadFrame(260, 260, false);
        Check(tempoArr.RevealPlayhead() && tempoArr.TimelineEndBeat > 260 && tempoArr.PlayheadOffscreen() == 0
              && TempoBeatToX(260) >= 0 && TempoBeatToX(260) <= tempoLanes.Bounds.Width,
            "Show Playhead reveals a playhead beyond the end on a tempo-automated timeline");
        tempoHost.Close();
        return ran;
    }
}
