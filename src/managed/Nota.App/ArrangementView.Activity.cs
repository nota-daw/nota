// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · deactivated tracks (specs/153): the menu item and key 0 on the header selection,
// the power key beside the name, and "Loading 2 plug-ins…" while a track that came back waits.

using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ArrangementView
{
    // Tracks that came back since the last build and may still be loading plug-ins, with the count shown.
    private readonly Dictionary<int, int> _loadingPlugins = new();

    private bool TrackOff(int trackId) => trackId > 0 && _tracks.Find(t => t.Id == trackId)?.Off == true;

    /// <summary>Key 0 on the track headers: switches the selected tracks off, or back on when all
    /// of them are off. Null when nothing changed.</summary>
    internal bool? ToggleSelectedTracksActive() => ToggleTracksActive(SelectedTrackIds());

    internal bool? ToggleTracksActive(IReadOnlyList<int> ids)
    {
        if (_engine is not { } engine || TrackPower.Toggle(engine.Tracks, ids) is not { } on) return null;
        engine.ServicePluginLoads();   // so the device cards read the new state at once
        RefreshAfterTrackEdit();
        TrackActivityChanged?.Invoke();
        return on;
    }

    /// <summary>Raised after tracks were switched on or off here.</summary>
    internal event System.Action? TrackActivityChanged;

    private Control ActivityItem(IReadOnlyList<int> ids)
    {
        bool anyOn = ids.Any(id => !TrackOff(id));
        string label = ids.Count > 1
            ? anyOn ? Loc.F("track_power.deactivate_tracks", ids.Count) : Loc.F("track_power.activate_tracks", ids.Count)
            : anyOn ? Loc.T("track_power.deactivate") : Loc.T("track_power.activate");
        return MenuKit.Item(label, GlyphKind.Power, () => ToggleTracksActive(ids), MenuKit.ActivateKey);
    }

    private Control WithPowerKey(TrackVM t, Control name)
    {
        if (!t.Off) return name;
        var key = TrackPower.CreateKey(t.Name, 16, () => ToggleTracksActive(new[] { t.Id }));
        DockPanel.SetDock(key, Dock.Left);
        return new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center, Children = { key, name } };
    }

    // Takes the type tag's place until the last plug-in is there.
    private Control? LoadingNote(TrackVM t)
    {
        if (t.Off || !_loadingPlugins.TryGetValue(t.Id, out int n) || n == 0) return null;
        var note = (TextBlock)TypeTag(LoadingText(n));
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        return note;
    }

    private static string LoadingText(int n) => n == 1 ? Loc.T("track_power.loading_one") : Loc.F("track_power.loading_n", n);

    // After a reload: tracks that were off and no longer are, however that came about (undo too).
    private void NoteTracksThatCameBack(HashSet<int> wasOff)
    {
        foreach (var t in _tracks)
            if (!t.Off && wasOff.Contains(t.Id) && _engine?.Tracks.FindById(t.Id) is { LoadingPlugins: > 0 and var n }) _loadingPlugins[t.Id] = n;
    }

    private void FollowLoadingPlugins()
    {
        if (_loadingPlugins.Count == 0) return;
        bool changed = false;
        foreach (var (id, shown) in _loadingPlugins.ToArray())
        {
            int now = _engine?.Tracks.FindById(id)?.LoadingPlugins ?? 0;
            if (now == shown) continue;
            changed = true;
            if (now == 0) _loadingPlugins.Remove(id); else _loadingPlugins[id] = now;
        }
        if (changed) RebuildHeaders();
    }
}
