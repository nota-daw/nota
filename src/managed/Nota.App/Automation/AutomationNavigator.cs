// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Takes the user from a control to its automation (specs/138, #144): the Arrangement shows the
// owning track's lane for that parameter and scrolls the track into view. Kept out of the
// ArrangementView partials, which are at their size limit, and used by the main window's
// right-click menu host.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.App;

internal sealed class AutomationNavigator(TrackCollection tracks, ArrangementView timeline, Action showArrangement, Action overridesChanged)
    : IAutomationMenuHost
{
    public void ShowAutomation(AutomationAddress a)
    {
        if (tracks.FindById(a.TrackId) is not { } track) return;
        showArrangement();
        var ancestors = new HashSet<int>();
        while (track.TryGetSnapshot(out var info) && info.GroupId >= 0 && ancestors.Add(info.GroupId)
            && tracks.FindById(info.GroupId) is { } parent)
            track = parent;
        if (ancestors.Count > 0) timeline.Fold.Set(timeline.CollapsedGroups.Except(ancestors));
        // Both unfolding and showing a lane rebuild the rows.
        timeline.AutoShown.Set(a.TrackId, true);
        if (timeline.AutomationRow(a.TrackId) is not { } row) return;
        if (a.IsNested)
        {
            int lane = tracks.FindById(a.TrackId)?.Automation is { } lanes ? a.FindLane(lanes) : -1;
            timeline.SetAutoNestedTarget(row, a.Target, a.DeviceIndex, a.Chain, a.Slot, a.ParamIndex, a.ParamId, lane);
        }
        else if (a.Target == Nota.Engine.AutomationTarget.PluginParameter)
            timeline.SetAutoPluginTarget(row, a.DeviceIndex, a.ParamId);
        else
            timeline.SetAutoTarget(row, a.Target, a.DeviceIndex, a.ParamIndex);
        timeline.RevealTrack(a.TrackId);
    }

    public void AutomationChanged(int trackId)
    {
        timeline.Refresh();
        overridesChanged();
    }
}
