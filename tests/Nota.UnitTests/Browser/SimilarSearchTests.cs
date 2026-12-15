// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation;
using Nota.Tests.Browser;
using Xunit;
using static Nota.Tests.Browser.BrowserFixture;

namespace Nota.UnitTests.Browser;

public class SimilarSearchTests : IDisposable
{
    private readonly BrowserFixture _fixture = new();
    private BrowserViewModel Model => _fixture.Model;
    public void Dispose() => _fixture.Dispose();

    private async Task<(ControlledSampleIndex.Request Request, Task Completion)> Start(BrowserItem item)
    {
        var request = _fixture.Index.Expect(item.Path);
        var task = Model.ShowSimilarAsync(item);
        await request.Started.Task.WaitAsync(ControlledSampleIndex.Timeout);
        return (request, task.WaitAsync(ControlledSampleIndex.Timeout));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("hit")]
    [InlineData("error")]
    public async Task B1_LatestSearchOwnsRowsAndFeedback(string late)
    {
        await Model.RebuildSamplesAsync();
        var (first, obsolete) = await Start(Sample("A.wav"));
        var anchor = Sample("B.wav");
        var (second, current) = await Start(anchor);
        int resets = 0;
        Model.Samples.CollectionChanged += (_, _) => resets++;
        second.Finish("neighbour.wav");
        await current;
        if (late == "error") first.Fail();
        else first.Finish(late == "empty" ? null : "obsolete.wav");
        await obsolete;
        Assert.Same(anchor, Model.SimilarAnchor);
        Assert.Equal("neighbour.wav", Assert.Single(Model.Samples).Path);
        Assert.Equal(1, resets);
        Assert.Null(Model.SimilarPending);
        Assert.False(Model.SimilarUnavailable);
    }

    [Fact]
    public async Task B1_RepeatedPathHasDistinctRequests()
    {
        await Model.RebuildSamplesAsync();
        var anchor = Sample("same.wav");
        var (first, obsolete) = await Start(anchor);
        var (second, current) = await Start(anchor);
        first.Fail();
        await obsolete;
        Assert.Same(anchor, Model.SimilarPending);
        Assert.False(Model.SimilarUnavailable);
        second.Finish("current.wav");
        await current;
        Assert.Equal("current.wav", Assert.Single(Model.Samples).Path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task B2_ClearRestoresFoldersEvenWithoutAnAnchor(bool replace)
    {
        await Model.RebuildSamplesAsync();
        var folders = Model.Samples.ToArray();
        Assert.NotEmpty(folders);
        if (replace)
        {
            var (seed, done) = await Start(Sample("seed.wav"));
            seed.Finish("old.wav");
            await done;
        }
        var (request, completion) = await Start(Sample("A.wav"));
        Model.ClearSimilar();
        request.Finish("late.wav");
        await completion;
        Assert.Null(Model.SimilarPending);
        Assert.False(Model.SimilarUnavailable);
        Assert.Null(Model.SimilarAnchor);
        Assert.Equal(folders, Model.Samples.ToArray());
    }

    [Fact]
    public async Task B2_StatusFollowsSuccessAndClear()
    {
        await Model.RebuildSamplesAsync();
        var (request, completion) = await Start(Sample("A.wav"));
        int signals = 0;
        Model.SimilarStatusChanged += () =>
        {
            Assert.Null(Model.SimilarPending);
            signals++;
        };
        request.Finish("neighbour.wav");
        await completion;
        Assert.Equal(1, signals);
        Model.ClearSimilar();
        Assert.Equal(2, signals);
    }

    [Fact]
    public async Task B3_CurrentEmptyKeepsTheAnchor()
    {
        await Model.RebuildSamplesAsync();
        var anchor = Sample("A.wav");
        var (request, completion) = await Start(anchor);
        request.Finish();
        await completion;
        Assert.Same(anchor, Model.SimilarAnchor);
        Assert.Empty(Model.Samples);
        Assert.True(Model.SimilarUnavailable);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task B4_AppliedTreeOrSuccessfulRevealWins(bool reveal, bool fail)
    {
        await Model.RebuildSamplesAsync();
        var (request, completion) = await Start(Sample("A.wav"));
        if (reveal) Assert.NotNull(Model.RevealSample(_fixture.FilePath));
        else await Model.RebuildSamplesAsync();
        var rows = Model.Samples.ToArray();
        Assert.Contains(rows, r => r.Path == _fixture.FilePath);
        if (fail) request.Fail();
        else request.Finish("late.wav");
        await completion;
        Assert.Null(Model.SimilarPending);
        Assert.False(Model.SimilarUnavailable);
        Assert.Null(Model.SimilarAnchor);
        Assert.Equal(rows, Model.Samples.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task B4_UnrelatedListingOrFailedRevealLeavesSearchActive(bool list)
    {
        await Model.RebuildSamplesAsync();
        var anchor = Sample("A.wav");
        var (request, completion) = await Start(anchor);
        if (list) await Model.RefreshBrowseAsync();
        else Assert.Null(Model.RevealSample("missing.wav"));
        request.Finish("current.wav");
        await completion;
        Assert.Same(anchor, Model.SimilarAnchor);
        Assert.Equal("current.wav", Assert.Single(Model.Samples).Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposalSuppressesPublication(bool fail)
    {
        await Model.RebuildSamplesAsync();
        var (request, completion) = await Start(Sample("A.wav"));
        int notifications = 0;
        Model.SimilarStatusChanged += () => notifications++;
        Model.Samples.CollectionChanged += (_, _) => notifications++;
        Model.Dispose();
        if (fail) request.Fail();
        else request.Finish("late.wav");
        await completion;
        Assert.Equal(0, notifications);
        Assert.Null(Model.SimilarAnchor);
    }

    [Fact]
    public async Task CurrentFailureKeepsCommittedRowsAndReportsAnalysisFailure()
    {
        await Model.RebuildSamplesAsync();
        var previous = Sample("seed.wav");
        var (seed, committed) = await Start(previous);
        seed.Finish("kept.wav");
        await committed;
        var (request, completion) = await Start(Sample("A.wav"));
        int feedback = 0;
        Model.SimilarStatusChanged += () => feedback++;
        request.Fail();
        await completion;
        Assert.Same(previous, Model.SimilarAnchor);
        Assert.Equal("kept.wav", Assert.Single(Model.Samples).Path);
        Assert.Null(Model.SimilarPending);
        Assert.True(Model.SimilarUnavailable);
        Assert.Equal(1, feedback);
    }
}
