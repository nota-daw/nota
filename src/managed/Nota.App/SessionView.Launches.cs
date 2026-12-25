// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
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
        private readonly Dictionary<Key, (int[] Tracks, int Scene)> _pending = new();

        internal ClipTransfer.Slots Slots => new(grid._engine.Session, grid._engine.Tracks, grid._engine.Mixer);

        internal bool KeyDown(KeyEventArgs e, HashSet<Key> held, CommandRegistry commands)
        {
            var command = Keys.Which(e, "session.launchSelection", "session.stopTrack", "session.launchScene", "session.stopAll");
            if (command is null) return false;
            e.Handled = true;
            if (!held.Add(e.Key)) return true;   // auto-repeat must not end a take (#364)
            if (command == "session.launchSelection") _pending[e.Key] = LaunchSelection();
            else commands.Run(command);
            return true;
        }

        internal void KeyUp(Key key, HashSet<Key> held)
        {
            // Both the tunnel and the window's bubbling handler can see the same release.
            if (!_pending.Remove(key, out var launch)) return;
            held.Remove(key);
            foreach (int id in launch.Tracks)
                if (grid._tracks.FindById(id) is { IsAvailable: true } track)
                    grid._engine.Session.ReleaseSlot(track, launch.Scene);
            if (launch.Tracks.Length > 0) grid.UpdateStates();
        }

        // Mirror SessionOps::remapPlayers only after the engine accepts a row edit. Keep a
        // deleted launch until key-up so it clears the held key without touching a replacement.
        private void RemapScenes(Func<int, int> map)
        {
            ClipTransfer.RowsMoved(Slots, map);
            foreach (var (key, launch) in _pending)
            {
                if (launch.Tracks.Length == 0) continue;
                int scene = map(launch.Scene);
                _pending[key] = (scene < 0 ? [] : launch.Tracks, scene);
            }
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
                    grid._engine.Recorder.RecordSlot(track, scene);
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
