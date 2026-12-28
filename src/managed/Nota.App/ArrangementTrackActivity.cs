// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · deactivated tracks (specs/153): the menu item and key 0 on the header selection,
// the power key beside the name, and "Loading 2 plug-ins…" while a track that came back waits.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <param name="shown">The view's rows, refilled in place on a reload.</param>
internal sealed class ArrangementTrackActivity(List<ArrangementView.TrackVM> shown, Func<TrackCollection?> tracks, Action refresh, Action rebuildHeaders)
{
    // Tracks that came back since the last build and may still be loading plug-ins, with the count shown.
    private readonly Dictionary<int, int> _loadingPlugins = new();
    private HashSet<int> _wasOff = [];

    /// <summary>Raised after tracks were switched on or off here.</summary>
    public event Action? Changed;

    public bool IsOff(int trackId) => trackId > 0 && shown.Find(t => t.Id == trackId)?.Off == true;

    /// <summary>Switches the tracks off, or back on when all of them are off. Returns the new state,
    /// or null when nothing changed.</summary>
    public bool? Toggle(IReadOnlyList<int> ids)
    {
        if (tracks() is not { } all || TrackPower.Toggle(all, ids) is not { } on) return null;
        refresh();
        Changed?.Invoke();
        return on;
    }

    public Control MenuItem(IReadOnlyList<int> ids)
    {
        bool anyOn = ids.Any(id => !IsOff(id));
        string label = ids.Count > 1
            ? anyOn ? Loc.F("track_power.deactivate_tracks", ids.Count) : Loc.F("track_power.activate_tracks", ids.Count)
            : anyOn ? Loc.T("track_power.deactivate") : Loc.T("track_power.activate");
        return MenuKit.Item(label, GlyphKind.Power, () => Toggle(ids), MenuKit.ActivateKey);
    }

    /// <summary>The name with the power key before it while the track is off.</summary>
    public Control WithPowerKey(ArrangementView.TrackVM t, Control name)
    {
        if (!t.Off) return name;
        var key = TrackPower.CreateKey(t.Name, 16, () => Toggle([t.Id]));
        DockPanel.SetDock(key, Dock.Left);
        return new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center, Children = { key, name } };
    }

    /// <summary>The type tag, or in its place how many plug-ins the track still waits for.</summary>
    public Control TagOf(ArrangementView.TrackVM t, Control typeTag)
    {
        if (t.Off || !_loadingPlugins.TryGetValue(t.Id, out int n) || n == 0) return typeTag;
        var note = TrackHeaderParts.TypeTag(n == 1 ? Loc.T("track_power.loading_one") : Loc.F("track_power.loading_n", n));
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        return note;
    }

    public void BeforeReload() => _wasOff = shown.Where(t => t.Off).Select(t => t.Id).ToHashSet();

    /// <summary>Notes the tracks that were off and no longer are, however that came about (undo too).</summary>
    public void AfterReload()
    {
        foreach (var t in shown)
            if (!t.Off && _wasOff.Contains(t.Id) && tracks()?.FindById(t.Id) is { LoadingPlugins: > 0 and var n }) _loadingPlugins[t.Id] = n;
    }

    /// <summary>Keeps the counts current as the plug-ins arrive.</summary>
    public void Follow()
    {
        if (_loadingPlugins.Count == 0) return;
        bool changed = false;
        foreach (var (id, count) in _loadingPlugins.ToArray())
        {
            int now = tracks()?.FindById(id)?.LoadingPlugins ?? 0;
            if (now == count) continue;
            changed = true;
            if (now == 0) _loadingPlugins.Remove(id); else _loadingPlugins[id] = now;
        }
        if (changed) rebuildHeaders();
    }
}
