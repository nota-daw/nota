// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Nota.Application.Localization;
using Nota.Presentation.Detail;

namespace Nota.App;

public partial class MainWindow
{
    // The adapter borrows the current controls. No clip index or floating window
    // survives a notification in the coordinator.
    private sealed class DetailHost(MainWindow window)
    {
        public const double ClipDefaultHeight = 380;

        // Only completed drags and explicit resets count. The panel inside the row is
        // one pixel shorter, so saving its bounds would shrink the editor each time (#53).
        public void RememberEditorHeight(double height)
        {
            if (window._vm is not { } vm || Surface is not (DetailSurface.Clip or DetailSurface.Pattern)
                || window._detailMaximized || vm.Settings.Current.ClipDockHeight == height) return;
            vm.Settings.Current.ClipDockHeight = height;
            vm.Settings.Save();
        }

        public void ResetHeight()
        {
            if (window._detailMaximized || !window.DetailPanel.IsVisible) return;
            RememberEditorHeight(0);
            window._detailWanted = window._detailDefault;
            window._detailRow.Height = new GridLength(window._detailDefault);
            window.FitBottomPanels();
        }

        private readonly DetailCoordinator _coordinator = new();
        public bool Following => _coordinator.Following;

        private DetailSurface Surface
        {
            get
            {
                if (window.DetailFloating) return DetailSurface.Floating;
                if (!window.DetailPanel.IsVisible) return DetailSurface.Closed;
                if (!window.ClipTabOpen) return DetailSurface.Devices;
                return window.DetailBody.Content switch
                {
                    Pattern.PatternView => DetailSurface.Pattern,
                    ClipEditorView or AudioClipEditorView => DetailSurface.Clip,
                    _ => DetailSurface.Empty
                };
            }
        }

        public void Track(int trackId) => _coordinator.FollowTrack(trackId,
            id => TrackArming.FollowSelection(window.Engine.Tracks, window.Engine.Recorder, id), CaptureTrack, Apply);

        private TrackSelection CaptureTrack(int id)
        {
            var surface = Surface;
            if (window._editorRoll != null && window._clipEditor is { } editor &&
                TopLevel.GetTopLevel(editor) != null && window.Timeline.SelectedMidiClips().Count > 1)
                return new(id, surface, ProtectSelection: true);

            bool session = window._session?.IsVisible == true;
            bool owns = window._editorTrackId == id || window._audioEditorTrackId == id ||
                (session && window._sessionSlotTrack == id);
            // ResetClipEditor clears the Pattern target before the editor is chosen.
            bool visible = owns && window.EditorOnScreenFor(id);
            DetailTarget? selected = null;
            ArrangementClip? first = null;
            if (surface is DetailSurface.Clip or DetailSurface.Pattern or DetailSurface.Empty)
            {
                if (session && owns && window.SessionEditorTrack == id)
                {
                    selected = CurrentSlot(id);
                }
                if (!session)
                {
                    selected = ArrangementTarget();
                    if (selected == null && !visible && window.ClipTrackMode &&
                        window.MidiClipsOf(id) is { Count: > 0 } clips)
                        first = new(id, clips[0].ClipIndex, true);
                }
            }
            return new(id, surface, Session: session, OwnsEditor: owns, EditorOnScreen: visible,
                Selected: selected, FirstMidi: first);
        }

        private SessionSlot CurrentSlot(int id)
        {
            if (ReferenceEquals(window._lastClipEditor, window._patternView))
                return new(id, window._patternScene, true);
            if (ReferenceEquals(window._lastClipEditor, window._audioEditor))
                return new(id, Nota.Engine.Session.AudioClipScene(window._audioEditorClipIndex), false);
            return new(id, window._sessionSlotScene, true);
        }

        private ArrangementClip? ArrangementTarget() =>
            window.SelectedClip(out int id, out int index, out bool midi) ? new(id, index, midi) : null;

        public void Slot(int id, int scene) => _coordinator.Follow(() =>
        {
            SessionSlot? slot = null;
            if (scene >= 0 && window.Engine.Tracks.FindById(id) is { } track &&
                window.Engine.Session.GetSlotState(track, scene) != Nota.Engine.SlotState.Empty)
                slot = new(id, scene, window.IsMidiTrack(id));
            return DetailDecision.FollowSessionSlot(new(Surface, id, slot, window.Timeline.SelectedTrackId == id));
        }, Apply);

        public void Clips() => _coordinator.Follow(() =>
        {
            if (window._session?.IsVisible == true || window._vm == null) return DetailDecision.Keep;
            var surface = Surface;
            bool shown = window.DetailFloating
                ? window._clipEditor != null && ReferenceEquals(window._lastClipEditor, window._clipEditor)
                : window.DetailPanel.IsVisible && window.DetailBody.Content is ClipEditorView;
            if (!shown && surface != DetailSurface.Empty) return DetailDecision.Keep;
            var midi = window.Timeline.SelectedMidiClips();
            var single = midi.Count == 1 ? new ArrangementClip(midi[0].TrackId, midi[0].ClipIndex, true) : null;
            return DetailDecision.FollowClips(new(surface, shown, window.ClipTrackMode,
                window.MultiClipEditorOpen, window._editorRoll != null && midi.Count > 1, ArrangementTarget(), single));
        }, Apply);

        private void Apply(DetailDecision decision)
        {
            // A filled slot must be ready before Select synchronously follows its track.
            // An empty slot clears the editor after that notification.
            if (decision.Target is SessionSlot slot && decision.Action is
                EditorAction.PrepareSlot or EditorAction.ShowSlot or EditorAction.ShowSlotThenPattern)
            {
                if (decision.Action == EditorAction.PrepareSlot)
                {
                    if (!window.SessionAudioEditorOn(slot.TrackId, slot.Scene) &&
                        !window.SessionMidiEditorOpen(slot.TrackId, slot.Scene))
                        window.OpenSessionClipEditor(slot.TrackId, slot.Scene, show: false);
                    window.SyncClipTab();
                }
                else window.ShowSessionSlot(slot.TrackId, slot.Scene);
            }
            if (decision.SelectTrack is int selected) window.Timeline.Select(selected, -1);
            if (decision.Reset) window.ResetClipEditor();
            if (decision.DeviceTrack is int track)
            {
                window.ShowDevices(track, decision.ShowDevices);
                if (window._modular?.IsVisible == true) window._modular.Show(track);
                window.SyncClipTab();
            }
            else if (decision.Reset) window.SyncClipTab();

            ApplyEditor(decision);
        }

        private void ApplyEditor(DetailDecision decision)
        {
            switch (decision.Action)
            {
                case EditorAction.Pattern:
                    if (window.DetailPatternBtn.IsEnabled) window.ActivatePattern();
                    else window.ActivateClip();
                    break;
                case EditorAction.ShowSlotThenPattern:
                    if (window.DetailPatternBtn.IsEnabled) window.ActivatePattern();
                    break;
                case EditorAction.Clip when decision.Target is ArrangementClip clip:
                    window.ShowArrangementClip(clip.TrackId, clip.Index, clip.Midi);
                    break;
                case EditorAction.Clip:
                    window.ActivateClip();
                    break;
                case EditorAction.EmptySlot:
                    window.ShowEmptyClipTab(Loc.T("main.detail.empty_slot"));
                    break;
                case EditorAction.EmptyClip:
                    window.ShowEmptyClipTab(Loc.T("main.detail.no_clip_selected"));
                    break;
                case EditorAction.SyncTrack:
                    window.SyncTrackModeClips();
                    break;
                case EditorAction.FocusTrack:
                case EditorAction.BuildMidi:
                    if (decision.Target is not ArrangementClip midi) throw new System.InvalidOperationException("A MIDI editor needs an arrangement clip.");
                    if (decision.Action == EditorAction.FocusTrack && window.FocusTrackClip(midi.TrackId, midi.Index))
                        break;
                    window.BuildClipEditor(midi.TrackId, midi.Index);
                    window.ShowClipPanel();
                    break;
            }
        }
    }
}
