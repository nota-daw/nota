// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/138 US4: overridden lanes one at a time through the C ABI — the list, re-enabling one
// lane while the others stay overridden, and removing a lane taking its override with it.

using Nota.Engine;

namespace Nota.SmokeTest;

internal static class AutomationOverrideTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();
        var lanes = track.Automation;
        int vol = lanes.Add(AutomationTarget.Volume);
        int pan = lanes.Add(AutomationTarget.Pan);
        lanes.SetPoints(vol, new[] { new AutomationPoint(0, 1, 0), new AutomationPoint(4, .5f, 0) });
        lanes.SetPoints(pan, new[] { new AutomationPoint(0, 0, 0), new AutomationPoint(4, .5f, 0) });

        e.Automation.IsRecording = false;
        void Touch(AutomationTarget t)
        {
            e.Automation.BeginWrite(track, t, -1, -1, "");
            e.Automation.EndWrite(track, t, -1, -1, "");
        }
        Touch(AutomationTarget.Volume);
        Touch(AutomationTarget.Pan);
        var both = e.Automation.Overrides;
        yield return (both.Count == 2 && lanes.IsOverridden(vol) && lanes.IsOverridden(pan),
            $"automation overrides: two hand-moved lanes are listed ({both.Count})");

        bool reenabled = lanes.Reenable(vol), again = lanes.Reenable(vol);
        yield return (reenabled && !again && !lanes.IsOverridden(vol) && lanes.IsOverridden(pan) && e.Automation.IsOverridden,
            "automation overrides: re-enabling one lane leaves the other overridden");

        Touch(AutomationTarget.Volume);
        lanes.Remove(vol);   // Pan moves from lane 1 to lane 0, its override with it
        var shifted = e.Automation.Overrides;
        yield return (shifted.Count == 1 && shifted[0] == (track.Id, 0) && lanes.IsOverridden(0),
            "automation overrides: removing a lane drops its override and shifts the later ones");

        lanes.Remove(0);
        yield return (e.Automation.Overrides.Count == 0 && !e.Automation.IsOverridden,
            "automation overrides: removing an overridden lane leaves nothing overridden");

        yield return (e.Automation.RunAutomationWriteSelfTest(), "automation overrides: engine write self-test incl. per-lane (device-free)");
    }
}
