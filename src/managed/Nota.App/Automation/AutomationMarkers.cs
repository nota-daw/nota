// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Keeps every bound control's automation marker current (specs/138, #253): whether its parameter
// has a lane with points, and whether a hand move has taken that lane over. Controls register
// themselves by getting a MIDI Learn binding — the same tag the right-click menu uses — so no
// card or mixer strip needs code of its own. Driven by the main window's UI tick, a few times a
// second; the lanes of each track are read once per pass.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.Engine;

namespace Nota.App;

internal sealed class AutomationMarkers(TrackCollection tracks, AutomationController automation, Mixer mixer)
{
    private static readonly List<WeakReference<Control>> Bound = new();
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(200);
    private DateTime _last;
    private string _overriddenKey = "";

    /// <summary>The lanes overridden at the last pass, for the Arrangement to dim (read at render,
    /// so it never asks the engine per frame).</summary>
    public static IReadOnlyList<(int TrackId, LaneSnapshot Lane)> Overridden { get; private set; } = Array.Empty<(int, LaneSnapshot)>();

    /// <summary>Raised when <see cref="Overridden"/> changed: the Arrangement redraws its lanes.</summary>
    public event Action? OverridesChanged;

    /// <summary>How opaque the Arrangement draws the lane at <paramref name="a"/>: dimmed while a
    /// hand move has taken it over (Ableton greys it the same way).</summary>
    public static double LaneOpacity(AutomationAddress a) => IsOverridden(a) ? 0.4 : 1.0;

    /// <summary>Whether the lane at <paramref name="a"/> was overridden at the last pass.</summary>
    public static bool IsOverridden(AutomationAddress a)
    {
        foreach (var (track, lane) in Overridden)
            if (track == a.TrackId && a.Matches(lane)) return true;
        return false;
    }

    /// <summary>Called by MidiLearn when a control first gets a binding.</summary>
    internal static void Register(Control c) => Bound.Add(new WeakReference<Control>(c));

    /// <summary>Recompute the markers if a pass is due; <paramref name="now"/> forces one (a lane
    /// was just removed or re-enabled).</summary>
    public void Tick(bool now = false)
    {
        var t = DateTime.UtcNow;
        if (!now && t - _last < Every) return;
        _last = t;
        var overridden = new HashSet<(int, int)>(automation.Overrides);
        var lanesByTrack = new Dictionary<int, List<LaneSnapshot>?>();
        PublishOverridden(overridden, lanesByTrack);
        for (int i = Bound.Count - 1; i >= 0; i--)
        {
            if (!Bound[i].TryGetTarget(out var c)) { Bound.RemoveAt(i); continue; }
            if (!c.IsAttachedToVisualTree() || MidiLearn.GetBinding(c) is not { } b) continue;
            var state = StateOf(b.Target, overridden, lanesByTrack);
            if (AutomationMarker.GetState(c) != state) AutomationMarker.SetState(c, state);
        }
    }

    private void PublishOverridden(HashSet<(int, int)> overridden, Dictionary<int, List<LaneSnapshot>?> cache)
    {
        var list = new List<(int, LaneSnapshot)>();
        foreach (var (track, lane) in overridden)
            if (Lanes(track, cache) is { } lanes && lane < lanes.Count) list.Add((track, lanes[lane]));
        string key = string.Join(";", list);
        if (key == _overriddenKey) return;
        _overriddenKey = key;
        Overridden = list;
        OverridesChanged?.Invoke();
    }

    private List<LaneSnapshot>? Lanes(int trackId, Dictionary<int, List<LaneSnapshot>?> cache)
    {
        if (!cache.TryGetValue(trackId, out var lanes))
            cache[trackId] = lanes = tracks.FindById(trackId)?.Automation is { } l ? LaneSnapshot.Read(l) : null;
        return lanes;
    }

    private AutomationState StateOf(MidiTarget target, HashSet<(int, int)> overridden, Dictionary<int, List<LaneSnapshot>?> cache)
    {
        if (AutomationAddress.FromMidiTarget(target, tracks) is not { } a) return AutomationState.None;
        if (a.IsMasterVolume(tracks)) return mixer.HasMasterVolumeAutomation ? AutomationState.Automated : AutomationState.None;
        if (Lanes(a.TrackId, cache) is not { } lanes) return AutomationState.None;
        int lane = a.FindLane(lanes);
        if (lane < 0 || lanes[lane].Info.PointCount <= 0) return AutomationState.None;
        return overridden.Contains((a.TrackId, lane)) ? AutomationState.Overridden : AutomationState.Automated;
    }
}
