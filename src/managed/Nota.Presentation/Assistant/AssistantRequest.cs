// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Threading;
using System.Threading.Tasks;
using Nota.Application.Assistant;

namespace Nota.Presentation.Assistant;

/// <summary>A call that waits for the user: what it will do, in words.</summary>
public sealed class PendingConfirmation(string what)
{
    public string What { get; } = what;
    internal TaskCompletionSource<ConfirmationAnswer> Answered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>The request the Assistant is running and the confirmation it waits for, apart from how the
/// panel draws them. A confirmation is answered once, or cancelled with its request. UI thread only.</summary>
public sealed class AssistantRequest
{
    private CancellationTokenSource? _cancel;
    private TaskCompletionSource _ended = new();

    public AssistantRequest() => _ended.SetResult();

    /// <summary>Until the request has ended, also while it stops.</summary>
    public bool IsBusy => _cancel is not null;

    public PendingConfirmation? Waiting { get; private set; }

    /// <summary>A confirmation is asked, or the one that waited is gone.</summary>
    public event Action? WaitingChanged;

    /// <summary>Completes when the running request has ended.</summary>
    public Task Ended => _ended.Task;

    public CancellationToken Begin()
    {
        if (IsBusy) throw new InvalidOperationException("A request is running.");
        _cancel = new CancellationTokenSource();
        _ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _cancel.Token;
    }

    /// <summary>False when nothing runs or it is stopping already.</summary>
    public bool Stop()
    {
        if (_cancel is null || _cancel.IsCancellationRequested) return false;
        _cancel.Cancel();
        Drop();
        return true;
    }

    /// <summary>The request has ended. <paramref name="show"/> runs before anyone who waits for it goes on.</summary>
    public void End(Action show)
    {
        _cancel?.Dispose();
        _cancel = null;
        Drop();
        show();
        _ended.TrySetResult();
    }

    /// <summary>Ask the user. Cancelled when the request is not running any more.</summary>
    public Task<ConfirmationAnswer> AskAsync(string what)
    {
        if (_cancel is not { IsCancellationRequested: false }) return Task.FromCanceled<ConfirmationAnswer>(new CancellationToken(true));
        Drop();
        var asked = new PendingConfirmation(what);
        Waiting = asked;
        WaitingChanged?.Invoke();
        return asked.Answered.Task;
    }

    /// <summary>Does nothing when <paramref name="asked"/> does not wait any more.</summary>
    public void Answer(PendingConfirmation asked, ConfirmationAnswer answer)
    {
        if (!ReferenceEquals(Waiting, asked)) return;
        Waiting = null;
        WaitingChanged?.Invoke();
        asked.Answered.TrySetResult(answer);
    }

    private void Drop()
    {
        if (Waiting is not { } asked) return;
        Waiting = null;
        asked.Answered.TrySetCanceled();
        WaitingChanged?.Invoke();
    }
}
