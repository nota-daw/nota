// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

public class RenderTests
{
    private static Task Ready() => Task.CompletedTask;

    [Fact]
    public async Task R1_ReserveBeforeSettlingAndSuspendOnlyDuringRender()
    {
        var ready = new TaskCompletionSource();
        var gate = new RenderGate();
        var pending = gate.TryAcquireAsync(() => ready.Task);
        Assert.False(gate.Suspended);
        Assert.Null(await gate.TryAcquireAsync(Ready));
        ready.SetResult();
        using var owner = await pending;
        Assert.NotNull(owner);
        Assert.True(gate.Suspended);
        Assert.Null(await gate.TryAcquireAsync(Ready));
        var closing = gate.Stop();
        Assert.False(closing.IsCompleted);
        owner.Dispose();
        await closing;
        Assert.False(gate.Suspended);
        Assert.Null(await gate.TryAcquireAsync(Ready));
    }

    // A plug-in starts on its clips only once it has loaded, so the analysis comes after the loads.
    [Fact]
    public async Task R1_WaitsForWorkThatStartsWhileSettling()
    {
        var gate = new RenderGate();
        bool unfinished = false;
        int settled = 0, finished = 0;
        Task Settle() { if (settled++ == 0) unfinished = true; return Task.CompletedTask; }
        async Task<bool> Finish()
        {
            Assert.False(gate.Suspended);
            using (var free = await gate.TryAcquireAsync(Ready)) Assert.NotNull(free);
            finished++;
            unfinished = false;
            return true;
        }
        using (var owner = await gate.TryAcquireAsync(Settle, () => unfinished, Finish))
        {
            Assert.NotNull(owner);
            Assert.True(gate.Suspended);
            Assert.Equal((2, 1), (settled, finished));
        }
        (settled, unfinished) = (0, false);
        Assert.Null(await gate.TryAcquireAsync(Settle, () => unfinished, () => Task.FromResult(false)));
        Assert.False(gate.Suspended);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task R2_FailedOrCancelledRenderReleasesOnlyItsOwnReservation(bool cancelled)
    {
        var gate = new RenderGate();
        var first = await gate.TryAcquireAsync(Ready);
        Assert.NotNull(first);
        Exception failure = cancelled ? new OperationCanceledException() : new IOException();
        void Fail() { using (first) throw failure; }
        var caught = Record.Exception(Fail);
        Assert.Same(failure, caught);
        Assert.False(gate.Suspended);
        using var next = await gate.TryAcquireAsync(Ready);
        Assert.NotNull(next);
        first.Dispose();
        Assert.True(gate.Suspended);
    }

    [Fact]
    public async Task R2_FailureBeforeTheDialogOpensReleasesTheReservation()
    {
        var gate = new RenderGate();
        await Assert.ThrowsAsync<IOException>(() => gate.TryAcquireAsync(() => Task.FromException(new IOException())));
        using var next = await gate.TryAcquireAsync(Ready);
        Assert.NotNull(next);
    }
}
