// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Areas;

public class ConnectionsTests
{
    [Fact]
    public void C1_StageBeforeApplyingOnce()
    {
        var choice = new AudioDeviceChoice(["first", "second"], "first");
        var calls = new List<string>();
        Assert.Equal(1, choice.SelectedIndex);
        foreach (int row in new[] { 1, 2, 2 })
            choice.Select(row, _ => true, calls.Add, () => calls.Add("apply"));
        Assert.Equal(["second", "apply"], calls);
        Assert.Equal(2, choice.SelectedIndex);
        choice.Select(0, _ => false, calls.Add, () => calls.Add("apply"));
        Assert.Equal(["second", "apply", "", "apply"], calls);
    }

    [Fact]
    public void C2_CancelOrMissingRowKeepsWorkingDevice()
    {
        var choice = new AudioDeviceChoice(["working", "unplugged"], "working");
        foreach (int row in new[] { -1, 2, 3 })
            choice.Select(row, _ => false, _ => Assert.Fail(), () => Assert.Fail());
        Assert.Equal(1, choice.SelectedIndex);
        Assert.Equal(0, new AudioDeviceChoice([], "disconnected").SelectedIndex);
    }
}
