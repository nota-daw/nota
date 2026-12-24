// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// S2 (#1247, 014): the update decisions behind Help ▸ Check for updates…, apart from its
// dialogs. Only accepting acts; "Later" leaves the window and project open.

using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed class StartupTests
{
    [Theory]
    [InlineData(null, true, false, false, UpdatePrompt.CouldNotCheck)]
    [InlineData(false, false, false, false, UpdatePrompt.UpToDate)]
    [InlineData(true, false, false, false, UpdatePrompt.UpToDate)]
    [InlineData(true, true, true, false, UpdatePrompt.Downloading)]
    [InlineData(true, true, false, true, UpdatePrompt.ReadyToInstall)]
    [InlineData(true, true, false, false, UpdatePrompt.Available)]
    public void S2_ACheckShowsOnePrompt(bool? found, bool hasRelease, bool downloading, bool ready, UpdatePrompt expected)
        => Assert.Equal(expected, UpdatePrompts.After(found, hasRelease, downloading, ready));

    [Fact]
    public void S2_LaterLeavesTheWindowAndProjectOpen()
    {
        foreach (var prompt in Enum.GetValues<UpdatePrompt>())
            Assert.Equal(UpdateAnswer.Nothing, UpdatePrompts.Answer(prompt, accepted: false));
    }

    [Fact]
    public void S2_OnlyAcceptingADownloadedUpdateRestarts()
    {
        Assert.Equal(UpdateAnswer.Restart, UpdatePrompts.Answer(UpdatePrompt.ReadyToInstall, accepted: true));
        Assert.Equal(UpdateAnswer.Download, UpdatePrompts.Answer(UpdatePrompt.Available, accepted: true));
        foreach (var prompt in new[] { UpdatePrompt.CouldNotCheck, UpdatePrompt.UpToDate, UpdatePrompt.Downloading })
            Assert.Equal(UpdateAnswer.Nothing, UpdatePrompts.Answer(prompt, accepted: true));
    }
}
