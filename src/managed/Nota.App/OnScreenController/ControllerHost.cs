// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.App.Input;
using Nota.App.OnScreenController;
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
            var session = new ControllerSession(_window.Engine.Tracks, _holds, Typed, vm.Settings, StepOrder, () => _window._vm?.Transport.Key);
            session.Focus.SetFollow(vm.Settings.Current.ControllerFollow);
            session.Select(_window.Timeline.SelectedTrackId);
            // As Track ◀ ▶ on a hardware controller: the selection moves, and its banks with it.
            session.Focus.Stepped += () => _window._controllers?.SelectTrackFromRemote(session.Focus.TrackId);
            _window.Timeline.TrackSelected += session.Select;
            _window.Deactivated += (_, _) => { if (session.Shown) session.ReleaseAll(); };

            var dock = _dock = new ControllerDock(_window.ControllerPanel, session, _window.LayoutBottomPanels);
            dock.ShownChanged += SyncToggle;
            _ = new PanelEdge(_window.ControllerEdge, _window.BodyGrid, () => dock.Row.ActualHeight, dock.Resize, dock.ResetHeight);
            _window.ControllerToggle.Click += (_, _) =>
            {
                _window._commands.Run("view.controller");
                SyncToggle();   // the click flipped the button by itself
            };
            _window.Opened += (_, _) => { if (vm.Settings.Current.ControllerShown) dock.Show(true); };
        }

        private IReadOnlyList<int> StepOrder()
            => _window._controllers?.TrackStepOrder() ?? [.. ArrangementView.HierarchyOrder(_window.Engine.Tracks).Select(r => r.Id)];

        private void SyncToggle() => _window.ControllerToggle.IsChecked = _dock?.Shown == true;

        /// <summary>Adds the panel's row under the others. It stays when the panel is hidden, at no height.</summary>
        public void AddRow(Avalonia.Controls.RowDefinitions rows)
        {
            if (_dock is null) return;
            Avalonia.Controls.Grid.SetRow(_window.ControllerPanel, rows.Count);
            Avalonia.Controls.Grid.SetRow(_window.ControllerEdge, rows.Count);
            rows.Add(_dock.Row);
            _window.ControllerPanel.IsVisible = _window.ControllerEdge.IsVisible = _dock.Shown;
        }

        /// <summary>With the clip editor filling the window it stays, to play into the open clip.</summary>
        public void FitUnderDetail(double total)
            => _dock?.SetRow(BottomPanelFit.Fit(total, _window.DetailMinimumHeight, default, Asks, default).Controller);
    }
}
