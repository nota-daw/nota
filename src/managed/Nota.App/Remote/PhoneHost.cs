// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the phones see and do in the app: the transport, the Session's selection, the controller's
// focus, MIDI Learn, undo. The window gives it the views that come and go (Views).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nota.Application;
using Nota.Application.Remote;
using Nota.Application.Localization;
using Nota.Application.Themes;
using Nota.App.Controllers;
using Nota.Presentation;

namespace Nota.App;

internal sealed class PhoneHost(MainWindowViewModel vm, ArrangementView timeline, PhoneHost.Views views) : IRemoteHost
{
    /// <summary>The window's side. The functions are asked on every use: these views open, close
    /// and move between hosts.</summary>
    internal sealed class Views
    {
        public required Func<string> Name { get; init; }
        /// <summary>The piano roll while the user can see it.</summary>
        public required Func<PianoRollView?> ShownRoll { get; init; }
        public required Func<SessionView?> Session { get; init; }
        public required Func<ControllerService?> Controllers { get; init; }
        public required Func<Nota.Application.Controllers.IDevicePageSource?> DevicePages { get; init; }
        public required Func<MidiLearnService?> Learn { get; init; }
        public required Action<Nota.Application.Controllers.DeviceAddress> FocusDevice { get; init; }
        /// <summary>The Assistant or a script is editing the project.</summary>
        public required Func<bool> ToolsBusy { get; init; }
        public required Func<Task> StopTools { get; init; }
        /// <summary>Closes the roll's open edits, so an undo takes them.</summary>
        public required Action EndRollEdits { get; init; }
        public required Action Undone { get; init; }
        public required Action Changed { get; init; }
        public required Action LearnBound { get; init; }
        public required Action PhonesChanged { get; init; }
    }

    private readonly MainWindowViewModel _vm = vm;
    private readonly ArrangementView _timeline = timeline;
    private readonly Views _views = views;
    private readonly PhoneLook _look = new();

    public (int Count, int Articulation, int Revision) SelectedNotes(int trackId)
        => _views.ShownRoll() is { } roll ? PianoRollView.ArticulationSelection.Read(roll, trackId) : default;

    public bool AssignArticulation(int trackId, int articulation)
        => _views.ShownRoll() is { } roll && roll.SetArticulation(PianoRollView.ArticulationSelection.Targets(roll, trackId), articulation);

    public string HostName => _views.Name();

    public RemoteAppearance Appearance => _look.Current;

    public string ClipColor(int trackId, int scene)
    {
        if (_vm.Engine.Tracks.FindById(trackId) is { } tr && _vm.Engine.Session.TryGetClipProps(tr, scene, out var p) && p.Color >= 0)
            return PhoneLook.CssHex(ArrangementView.TrackBrush(p.Color).Color);
        return TrackColor(trackId);
    }

    public string ArticulationColor(Nota.Application.Articulations.Articulation articulation)
        => PhoneLook.CssHex(ArticulationImportPreview.ColourOf(articulation));

    public string TrackColor(int trackId)
        => PhoneLook.CssHex(ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(_vm.Engine.Tracks, trackId)).Color);

    public int SelectedTrackId => _timeline.SelectedTrackId;

    // specs/107: what the phone outlines on its Scenes grid and shows as the controller's focus.
    public RemoteSessionSelection SessionSelection
    {
        get
        {
            if (_views.Session() is not { IsEffectivelyVisible: true } s) return RemoteSessionSelection.None;
            var sel = s.CurrentSelection;
            return sel.Kind switch
            {
                SessionView.SelKind.Slot when sel.TrackId > 0 => new RemoteSessionSelection(true, false, sel.TrackId, sel.Scene),
                SessionView.SelKind.Scene => new RemoteSessionSelection(false, true, 0, sel.Scene),
                _ => RemoteSessionSelection.None,
            };
        }
    }

    // specs/108: the desktop's Session grid orientation, for remotes set to "As in Nota".
    public bool SessionAcross => Nota.Application.Editing.SessionGridNav.IsAcross(_vm.Settings.Current.SessionGrid);

    public RemoteControllerFocus? ControllerFocus
    {
        get
        {
            if (_views.Controllers()?.CurrentSummary is not { } f) return null;
            string mode = f.Mode.Kind switch
            {
                Nota.Application.Controllers.KnobModeKind.Volume => "volume",
                Nota.Application.Controllers.KnobModeKind.Pan => "pan",
                Nota.Application.Controllers.KnobModeKind.Send => "send",
                _ => "device",
            };
            // The phone's Macros list for a track: the instrument (or rack) at −1, then the audio effects.
            // A device inside a rack shows as its rack (the same index); MIDI effects aren't on the phone.
            int? md = f.Address?.Section switch
            {
                Nota.Application.Controllers.FocusSection.Instrument => -1,
                Nota.Application.Controllers.FocusSection.Audio => f.Address.Index,
                _ => null,
            };
            return new RemoteControllerFocus(f.Controller, mode, f.Mode.Send, f.TrackId, f.TrackName, f.Device, md,
                f.Page, f.PageCount, f.PageName, f.BankFirst, f.BankLast) { Address = f.Address };
        }
    }

    // specs/114: the phone's Macros screen walks the controller's pages and moves its focus.
    public Nota.Application.Controllers.IDevicePageSource? DevicePages => _views.DevicePages();

    public void SelectTrack(int trackId)
    {
        if (trackId <= 0) return;
        if (_views.Controllers() is { } svc) svc.SelectTrackFromRemote(trackId);   // as Track ◀ ▶ do: selection + banks (specs/107)
        else if (_timeline.SelectedTrackId != trackId) _timeline.SelectTrackFromOutside(trackId);
    }

    public void FocusDevice(Nota.Application.Controllers.DeviceAddress device)
    {
        if (device.TrackId > 0) _views.FocusDevice(device);
    }

    public void SetDevicePage(int page) => _views.Controllers()?.SetPage(page);
    public int ProjectKeyCode => _vm.Transport.KeyCode;

    public IReadOnlyList<(string Name, double StartBeat)> Sections =>
        _timeline.SectionList.Select((s, i) => (SectionNames.Display(s.Name, i), s.StartBeat)).ToList();

    public bool Recording => _vm.Transport.RecordOn;
    public bool LoopOn => _vm.Transport.LoopOn;
    public bool MetronomeOn => _vm.Transport.MetronomeOn;

    public void Play() { if (!_vm.Engine.Transport.IsPlaying) _vm.Transport.PlayCommand.Execute(null); }

    // Stop as the transport bar does: a take ends first; pressed when stopped, back to the start.
    public void Stop() => _vm.Transport.StopCommand.Execute(null);

    public void SetRecord(bool on) => _vm.Transport.RecordOn = on;
    public void SetLoop(bool on) => _vm.Transport.LoopOn = on;

    public void SetLoopRange(double startBeat, double endBeat)
    {
        _vm.Engine.Transport.SetLoop(_vm.Engine.Transport.LoopEnabled, startBeat, endBeat);
        _vm.Transport.SyncLoop();
        _timeline.Refresh(rebuildHeaders: false);
    }

    public void SetMetronome(bool on) => _vm.Transport.MetronomeOn = on;
    public void SetBpm(double bpm) => _vm.Transport.Bpm = (decimal)bpm;

    public double MasterVolume
    {
        get => _vm.Transport.MasterVolume;
        set => _vm.Transport.MasterVolume = value;
    }

    public bool Undo()
    {
        // The Assistant is editing: stop it, then undo once its step has closed (R6).
        if (_views.ToolsBusy())
        {
            _ = _views.StopTools().ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() => Undo()),
                TaskScheduler.Default);
            return true;
        }
        _views.EndRollEdits();
        if (!_vm.Engine.History.Undo()) return false;
        _views.Undone();
        _vm.StatusText = Loc.T("main.remote.undo_from_a_phone");
        return true;
    }

    public void Refresh() => _views.Changed();

    public bool LearnArmed => _views.Learn()?.Armed ?? false;
    public string? LearnPendingName => _views.Learn()?.Pending?.Name;

    public PhoneControlResult PhoneControl(int controlId, int trackId, double norm)
    {
        if (_views.Learn() is not { } learn) return PhoneControlResult.None;
        var r = learn.HandlePhoneControl(controlId, trackId, norm);
        if (r == PhoneControlResult.Bound) _views.LearnBound();
        return r;
    }

    public string? PhoneMappingName(int controlId, int trackId) => _views.Learn()?.PhoneMappingFor(controlId, trackId)?.DisplayName;

    public void DevicesChanged() => _views.PhonesChanged();

    public void Activity() { }
}
