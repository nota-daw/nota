// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia.Input;
using Nota.App.Input;
using Nota.Application.Editing;
using Nota.Application.Palette;

namespace Nota.App;

public sealed partial class SessionView
{
    // Match the binding only on press. Each key owns its release even if modifiers, selection
    // or visible columns change while it is down (#1102).
    internal sealed class SessionLaunches(SessionView grid)
    {
        private readonly HeldLaunches<object> _held = new();   // by key or pointer

        internal ClipTransfer.Slots Slots => new(grid._engine.Session, grid._engine.Tracks, grid._engine.Mixer);

        internal bool KeyDown(KeyEventArgs e, HeldKeys held, CommandRegistry commands)
        {
            var command = Keys.Which(e, "session.launchSelection", "session.stopTrack", "session.launchScene", "session.stopAll");
            if (command is null) return false;
            e.Handled = true;
            if (!held.Press(e.Key)) return true;   // auto-repeat must not end a take (#364)
            if (command == "session.launchSelection") Hold(e.Key, LaunchSelection());
            else commands.Run(command);
            return true;
        }

        internal void KeyUp(Key key, HeldKeys held)
        {
            // Both the tunnel and the window's bubbling handler can see the same release.
            LetGo(key);
            held.Release(key);
        }

        /// <summary>The keyboard went to another window: end the launches its keys hold.</summary>
        internal void LetGoOfKeys()
        {
            foreach (var key in _held.Buttons.OfType<Key>().ToArray()) LetGo(key);
        }

        private void Hold(object button, (int[] Tracks, int Scene) launch) => _held.Press(button, launch.Tracks, launch.Scene);

        /// <summary>A launch button in a cell went down. The view takes the pointer, so the release
        /// arrives when the cell is built again meanwhile. Hiding the view lets go too.</summary>
        internal void Press(PointerPressedEventArgs e, int[] tracks, int scene)
        {
            Hold(e.Pointer, (tracks, scene));
            e.Pointer.Capture(grid);
            grid.UpdateStates();
        }

        internal bool LetGo(object button)
        {
            if (!_held.LetGo(button, out int[] tracks, out int scene)) return false;
            foreach (int id in tracks)
                if (grid._tracks.FindById(id) is { IsAvailable: true } track)
                    grid._engine.Session.ReleaseSlot(track, scene);
            if (tracks.Length > 0) grid.UpdateStates();
            return true;
        }

        /// <summary>Rows were added, moved or deleted here: where each one is now, −1 for a deleted one.</summary>
        internal event Action<Func<int, int>>? RowsMoved;

        // Mirror SessionOps::remapPlayers only after the engine accepts a row edit.
        private void RemapScenes(Func<int, int> map)
        {
            ClipTransfer.RowsMoved(Slots, map);
            _held.RowsMoved(map);
            RowsMoved?.Invoke(map);
        }

        /// <summary>Lets go of a pointer's launch when its button goes up or the view loses it.</summary>
        internal SessionLaunches FollowPointer()
        {
            grid.AddHandler(PointerReleasedEvent, (_, e) => LetGo(e.Pointer), handledEventsToo: true);
            grid.AddHandler(PointerCaptureLostEvent, (_, e) => LetGo(e.Pointer), Avalonia.Interactivity.RoutingStrategies.Direct);
            return this;
        }

        internal bool MoveScene(int from, int to)
        {
            if (!grid._engine.Session.MoveScene(from, to)) return false;
            RemapScenes(scene =>
            {
                if (scene == from) return to;
                if (from < scene && scene <= to) return scene - 1;
                if (to <= scene && scene < from) return scene + 1;
                return scene;
            });
            return true;
        }

        internal int SceneInserted(int at)
        {
            if (at >= 0) RemapScenes(scene => scene >= at ? scene + 1 : scene);
            return at;
        }

        internal bool RemoveScene(int at)
        {
            if (!grid._engine.Session.RemoveScene(at)) return false;
            RemapScenes(scene => scene == at ? -1 : scene > at ? scene - 1 : scene);
            return true;
        }

        internal (int[] Tracks, int Scene) LaunchSelection()
        {
            var (kind, id, scene) = grid._sel;
            if (kind == SelKind.Scene) { grid.LaunchSceneRow(scene); return ([], scene); }
            if (grid.ColumnFor(id) is not { } column) return ([], scene);
            if (column.Kind == ColKind.Group) return (grid.LaunchGroup(column, scene), scene);
            if (column.Kind != ColKind.Track || grid._tracks.FindById(id) is not { } track) return ([], scene);

            switch (SessionLaunchKey.Resolve(grid.SlotFilled(id, scene), grid._armed.Contains(id), grid.SlotRecording(id, scene)))
            {
                case SlotLaunchAction.StopRecording:
                    grid._engine.Session.StopRecordingSlot(track);
                    break;
                case SlotLaunchAction.Record:
                    SessionSlotRecording.Start(grid._engine.Recorder, track, scene, grid.Say);
                    break;
                default:
                    grid.LaunchSlotHere(id, scene);
                    grid.UpdateStates();
                    return ([id], scene);
            }
            grid.Refresh();
            return ([], scene);
        }
    }
}
