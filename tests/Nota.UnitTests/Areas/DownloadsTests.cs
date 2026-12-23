// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Areas;

public class DownloadsTests
{
    [Fact]
    public async Task ScanPublishesOnceOnlyOnSuccess()
    {
        int refreshes = 0;
        void Refresh() => refreshes++;
        Assert.Null(await PluginRescan.RunAsync(null, Refresh));
        await Assert.ThrowsAsync<IOException>(() =>
            PluginRescan.RunAsync(() => Task.FromException<int>(new IOException()), Refresh));
        Assert.Equal(0, refreshes);
        var pending = new TaskCompletionSource<int>();
        var scan = PluginRescan.RunAsync(() => pending.Task, Refresh);
        Assert.Equal(0, refreshes);
        pending.SetResult(0);
        Assert.Equal(0, await scan);
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public void ReopeningReplacesBothListeners()
    {
        var jobs = new Jobs();
        int lists = 0, progress = 0;
        IDisposable Open() => DownloadSubscription.Listen(jobs, () => lists++, () => progress++);
        var first = Open();
        jobs.Report();
        Assert.Equal((1, 1), (lists, progress));
        first.Dispose();
        jobs.Report();
        Assert.Equal((1, 1), (lists, progress));
        using var second = Open();
        first.Dispose();
        jobs.Report();
        Assert.Equal((2, 2), (lists, progress));
    }

    private sealed class Jobs : IDownloadEvents
    {
        public event Action? Changed;
        public event Action? ProgressChanged;
        public void Report()
        {
            Changed?.Invoke();
            ProgressChanged?.Invoke();
        }
    }
}
