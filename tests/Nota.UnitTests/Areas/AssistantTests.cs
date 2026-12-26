// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Assistant;
using Nota.Presentation.Assistant;
using Xunit;

namespace Nota.UnitTests.Areas;

// A request and the confirmation it waits for (#1247, 052).
public sealed class AssistantTests
{
    private readonly AssistantRequest _request = new();

    [Fact]
    public async Task AConfirmationIsAnsweredOnce()
    {
        _request.Begin();
        var answer = _request.AskAsync("Delete track 1");
        var asked = _request.Waiting!;
        _request.Answer(asked, ConfirmationAnswer.Deny);
        _request.Answer(asked, ConfirmationAnswer.Allow);
        Assert.Null(_request.Waiting);
        Assert.Equal(ConfirmationAnswer.Deny, await answer);
    }

    [Fact]
    public async Task AnOldCardDoesNotAnswerTheNextQuestion()
    {
        _request.Begin();
        _ = _request.AskAsync("Delete track 1");
        var first = _request.Waiting!;
        _request.Answer(first, ConfirmationAnswer.Allow);
        var second = _request.AskAsync("Delete track 2");
        _request.Answer(first, ConfirmationAnswer.Allow);
        Assert.False(second.IsCompleted);
        _request.Answer(_request.Waiting!, ConfirmationAnswer.Deny);
        Assert.Equal(ConfirmationAnswer.Deny, await second);
    }

    [Fact]
    public async Task StopCancelsTheConfirmationAndWaitsForTheEnd()
    {
        int changes = 0;
        _request.WaitingChanged += () => changes++;
        var stop = _request.Begin();
        var answer = _request.AskAsync("Delete track 1");
        var asked = _request.Waiting!;
        var ended = _request.Ended;
        Assert.True(_request.Stop());
        Assert.False(_request.Stop());
        _request.Answer(asked, ConfirmationAnswer.Allow);
        Assert.True(stop.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _request.AskAsync("Delete track 2"));
        Assert.Equal(2, changes);
        Assert.True(_request.IsBusy);
        Assert.False(ended.IsCompleted);

        bool shown = false;
        _request.End(() => shown = !_request.IsBusy && !ended.IsCompleted);
        await ended;
        Assert.True(shown);
    }

    [Fact]
    public async Task TheEndCancelsAForgottenConfirmation()
    {
        _request.Begin();
        var answer = _request.AskAsync("Delete track 1");
        _request.End(() => { });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer);
        Assert.Null(_request.Waiting);
        Assert.False(_request.IsBusy);
    }

    [Fact]
    public async Task NothingIsAskedWithoutARequest()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _request.AskAsync("Delete track 1"));
        Assert.True(_request.Ended.IsCompleted);
        Assert.False(_request.Stop());
    }
}
