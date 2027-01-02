// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The engine lane behind the target a track shows in the Arrangement.

using Nota.Engine;

namespace Nota.App;

internal static class ShownLane
{
    /// <summary>The lane of <paramref name="t"/>'s shown target, added when there is none yet; −1
    /// when the engine refuses it.</summary>
    public static int Open(AutomationLanes lanes, ArrangementView.TrackVM t, TrackCollection tracks)
        => t.AutoChain >= 0   // a lane into a rack (specs/044): reused, never a new track-level one
            ? lanes.AddNested(t.AutoTarget, t.AutoDeviceIndex, t.AutoChain, t.AutoSlot, t.AutoParamIndex,
                t.AutoParamId.Length > 0 ? t.AutoParamId : null)
            : t.AutoTarget switch
            {
                AutomationTarget.PluginParameter => lanes.AddPluginLane(t.AutoDeviceIndex, t.AutoParamId),
                AutomationTarget.Send => lanes.AddSend(SendControl.ReturnOnBus(tracks, t.AutoDeviceIndex)),
                _ => lanes.Add(t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex),
            };
}
