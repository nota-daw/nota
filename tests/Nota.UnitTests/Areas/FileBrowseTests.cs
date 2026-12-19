// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

public class FileBrowseTests
{
    [Fact]
    public async Task F1_OlderFolderCannotPublishAfterANewerListing()
    {
        var listing = new FolderListing();
        var old = new TaskCompletionSource<(List<BrowserItem>, BrowseListState)>();
        var states = new List<BrowseListState>();
        void Publish(List<BrowserItem> rows, BrowseListState state) => states.Add(state);
        var first = listing.RefreshAsync(_ => old.Task, Publish);
        await listing.RefreshAsync(_ => Task.FromResult((new List<BrowserItem>(), BrowseListState.Empty)), Publish);
        old.SetResult(([], BrowseListState.Unreadable));
        await first;
        Assert.Equal([BrowseListState.Empty], states);
    }

    [Fact]
    public async Task F2_RemovingTheLocationIgnoresAnOutstandingRead()
    {
        var listing = new FolderListing();
        var read = new TaskCompletionSource<(List<BrowserItem>, BrowseListState)>();
        var pending = listing.RefreshAsync(_ => read.Task, (_, _) => Assert.Fail("stale listing"));
        listing.Cancel();
        read.SetResult(([], BrowseListState.Empty));
        await pending;
    }
}
