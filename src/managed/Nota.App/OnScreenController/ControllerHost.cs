// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Nota.App.Input;
using Nota.App.OnScreenController;
using Nota.Application.Controllers;
using Nota.Application.Displays;
using Nota.Presentation.OnScreenController;
using Nota.Presentation.Shell;

namespace Nota.App;

public partial class MainWindow
{
    /// <summary>The on-screen MIDI controller in this window (specs/151): the notes the app plays,
    /// the docked panel, and the link to the selected track. While it is shown, typed notes play its
    /// track; hidden, the armed tracks.</summary>
    private sealed class ControllerHost
    {
        private readonly MainWindow _window;
        private readonly NoteHolds _holds;
        private ControllerDock? _dock;

        public ControllerHost(MainWindow window)
        {
            _window = window;
            _holds = new(new EngineNoteOutput(window.Engine.Midi));
            Typed = new(_holds);
        }

        /// <summary>Notes from the computer keyboard, in this window, over plug-in windows and on the
        /// controller: the held keys, the Z/X octave and the C/V velocity.</summary>
        public TypedNotePlayer Typed { get; }

        public ControllerDock? Dock => _dock;
        public BottomPanel Asks => _dock?.Asks ?? default;
        public double Height => _dock?.Row.ActualHeight ?? 0;

        public void Toggle() => _dock?.Toggle();

        public void Init()
        {
            if (_dock is not null || _window._vm is not { } vm) return;
            var devices = new ControllerDevices(_window.Engine.Tracks, _window.Engine.Mixer, _window.Engine.Automation, new DisplaySession(_window.Engine), () => _window._devicePages);
            var session = new ControllerSession(_window.Engine.Tracks, devices, _holds, Typed, vm.Settings, StepOrder, () => _window._vm?.Transport.Key, Selected, Select, Control);
            session.Focus.SetFollow(vm.Settings.Current.ControllerFollow);
            _window.Timeline.TrackSelected += _ => session.FollowNota();
            if (_window._controllers is { } controllers)
                _window._bindings.Listen<Action>(session.FollowNota, h => controllers.FocusChanged += h, h => controllers.FocusChanged -= h);
            _window.Deactivated += (_, _) => { if (session.Shown) session.ReleaseAll(); };

            var view = new ControllerView(session, new ControllerTransport(vm.Transport, id => _window._commands.Run(id)));
            vm.PlayheadUpdated += _ => view.Tick();
            var dock = _dock = new ControllerDock(_window.ControllerPanel, view, _window.LayoutBottomPanels, OpenWindow, () => _window._shuttingDown || _window._quitRequested);
            dock.PlaceChanged += SyncToggle;
            _ = new PanelEdge(_window.ControllerEdge, _window.BodyGrid, () => dock.Row.ActualHeight, dock.Resize, dock.ResetHeight);
            _window.ControllerToggle.Click += (_, _) =>
            {
                _window._commands.Run("view.controller");
                SyncToggle();   // the click flipped the button by itself
            };
            _window.Opened += (_, _) =>
            {
                SyncToggle();
                if (vm.Settings.Current.ControllerShown) dock.Show(true);
            };
        }

        private ControllerWindow OpenWindow(ControllerView view)
        {
            var window = new ControllerWindow(_window, view.Session.Settings, view);
            window.EnableMidiLearn(_window._learn);
            _window._automationUi?.Attach(window);
            _window._controllerMenu?.Attach(window);
            window.Deactivated += (_, _) => view.Session.ReleaseAll();
            window.Show(_window);
            return window;
        }

        private ControllerSession.Selection Selected()
        {
            int track = _window.Timeline.SelectedTrackId;
            var device = _window._controllers?.Focused?.Address;
            if (device?.TrackId != track) device = null;
            // A device in a rack is shown as its rack, which has pages of its own.
            return new(track, device, device is { Rack: null } ? _window._controllers?.KnobFocus()?.Page : null);
        }

        // As Track, Device and Page do on a hardware controller: the selection moves, its banks with it.
        private void Select(ControllerFocusModel focus)
        {
            var controllers = _window._controllers;
            if (_window.Timeline.SelectedTrackId != focus.TrackId) controllers?.SelectTrackFromRemote(focus.TrackId);
            // The track itself has no card to select (specs/163): Nota keeps its device.
            if (focus.Device is not { Section: not FocusSection.Track } device || _window._deviceChain is not { } chain) return;
            if (controllers?.Focused?.Address != device)
            {
                if (chain.TrackId != device.TrackId) _window.ShowDevices(device.TrackId, takeOverPanel: false);
                chain.SelectAddress(device);
            }
            int page = focus.Page - (_dock?.View.Session.Device?.ExtraPages ?? 0);
            if (page >= 0) controllers?.SetPage(page);
        }

        // The track may have been deleted a moment ago.
        private void Control(int track, int controller, float value)
        {
            if (_window.Engine.Tracks.FindById(track) is not null) _window.Engine.Midi.SendTrackController(track, controller, value);
        }

        private IReadOnlyList<int> StepOrder()
            => _window._controllers?.TrackStepOrder() ?? [.. ArrangementView.HierarchyOrder(_window.Engine.Tracks).Select(r => r.Id)];

        private void SyncToggle()
        {
            _window.ControllerToggle.IsChecked = _dock?.Shown == true;
            if (_window.MenuItemFor("view.controllerFloat") is { } item) item.IsChecked = Floating;
        }

        private bool Floating => _window._vm?.Settings.Current.ControllerFloating == true;
        public void ToggleFloating() => _dock?.SetFloating(!Floating);

        /// <summary>Adds the panel's row under the others. It stays when the panel is hidden, at no height.</summary>
        public void AddRow(RowDefinitions rows)
        {
            if (_dock is null) return;
            Grid.SetRow(_window.ControllerPanel, rows.Count);
            Grid.SetRow(_window.ControllerEdge, rows.Count);
            rows.Add(_dock.Row);
            _window.ControllerPanel.IsVisible = _window.ControllerEdge.IsVisible = _dock.Docked;
        }

        /// <summary>With the clip editor filling the window it stays, to play into the open clip.</summary>
        public void FitUnderDetail(double total)
            => _dock?.SetRow(BottomPanelFit.Fit(total, _window.DetailMinimumHeight, default, Asks, default).Controller);

        /// <summary>The Mixer is docked but this screen is too low for it beside the controller.</summary>
        public bool MixerFolded { get; private set; }

        /// <summary>The most room the window can give its panels on this screen. Without the docked
        /// controller there is no limit: the Mixer never folds.</summary>
        public double MostRoom(double total)
        {
            if (_dock?.Docked != true || total <= 0 || (_window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary) is not { } screen) return double.PositiveInfinity;
            double other = _window.ClientSize.Height / NotaUiScale.Factor - total;
            return Math.Max(total, screen.WorkingArea.Height / screen.Scaling / NotaUiScale.Factor - other);
        }

        public void FoldMixer(bool folded)
        {
            if (!folded && !MixerFolded) return;
            MixerFolded = folded;
            bool shown = _window._mixerDocked && !folded;
            _window._mixerRow.MinHeight = shown ? _window.MixerPanelMin : 0;
            _window.MixerPanel.IsVisible = _window.MixerSplitter.IsVisible = shown;
            _window.SyncMixerToggle();
        }

        /// <summary>The Mixer was asked for, so it must be seen: the controller makes room.</summary>
        public void UnfoldMixer()
        {
            if (MixerFolded) _dock?.Show(false);
        }
    }
}
