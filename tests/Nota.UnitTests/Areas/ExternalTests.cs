// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

public class ExternalTests
{
    [Fact]
    public void AContentEditRefreshesEachShownViewOnceInOrder()
    {
        var log = new List<string>();
        var edits = new OutsideEdits()
            .Always(() => true, () => log.Add("tracks"))
            .Always(() => false, () => log.Add("hidden"))
            .OnContent(() => true, () => log.Add("notes"));
        edits.ContentChanged();
        Assert.Equal(["tracks", "notes"], log);
    }

    [Fact]
    public void AValueEditLeavesContentViewsAlone()
    {
        var log = new List<string>();
        var edits = new OutsideEdits().Always(() => true, () => log.Add("tracks")).OnContent(() => true, () => log.Add("notes"));
        edits.ValuesChanged();
        Assert.Equal(["tracks"], log);
    }

    [Fact]
    public void AViewIsAskedWhetherItShowsOnEveryEdit()
    {
        bool shown = false;
        int refreshed = 0;
        var edits = new OutsideEdits().Always(() => shown, () => refreshed++);
        edits.ValuesChanged();
        shown = true;
        edits.ValuesChanged();
        Assert.Equal(1, refreshed);
    }
}
