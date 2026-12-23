// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

public class ImportsTests
{
    [Theory]
    [InlineData(SampleKind.OneShot, true, 0, 0)]
    [InlineData(SampleKind.Loop, false, 0, 2)]
    [InlineData(SampleKind.Loop, true, 110, 2)]
    [InlineData(SampleKind.Unknown, false, 110, 2)]
    public void I1_WarpAndPitchRespectSampleKind(SampleKind kind, bool loops, double tempo, int shift)
    {
        var sample = new SampleInfo("take", 4, kind, default, 110, default, new(0, KeyMode.Major), default, []);
        Assert.Equal((tempo, shift), ImportTiming.Adjustments(sample, 98, loops, new(2, KeyMode.Major)));
    }

    [Fact]
    public void I1_UnindexedSampleUsesMeasuredTempo()
        => Assert.Equal((98d, 0), ImportTiming.Adjustments(null, 98, true, null));

    [Fact]
    public void I1_ConversionUsesDisplayedLengthOrSourceDuration()
    {
        Assert.Equal(6, ImportTiming.Length(6, 48000, 48000, 120));
        Assert.Equal(2, ImportTiming.Length(0, 48000, 48000, 120));
        Assert.Equal(3, 24000 * ImportTiming.BeatsPerFrame(6, 48000));
    }

    [Fact]
    public async Task I2_ShutdownCancelsAndDrainsAllWorkAndRejectsNewImports()
    {
        var imports = new ImportSession();
        var release = new TaskCompletionSource();
        var work = imports.RunAsync(async token =>
        {
            await release.Task;
            Assert.True(token.IsCancellationRequested);
        });
        var stop = imports.StopAsync();
        Assert.False(stop.IsCompleted);
        Assert.False(imports.Accepting);
        await imports.RunAsync(_ => throw new InvalidOperationException());
        release.SetResult();
        await Task.WhenAll(stop, work);
    }

    [Fact]
    public void I2_FastDecodeStillFinishesThroughTheUiQueue()
    {
        var before = SynchronizationContext.Current;
        var ui = new QueuedContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        try
        {
            var decode = ImportSession.DecodeAsync(() => 7);
            Assert.True(ui.Posted.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
            Assert.False(decode.IsCompleted);
            ui.Run();
            Assert.True(decode.IsCompletedSuccessfully);
        }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        private Action? _next;
        public ManualResetEventSlim Posted { get; } = new();
        public override void Post(SendOrPostCallback d, object? state)
        {
            _next = () => d(state);
            Posted.Set();
        }
        public void Run() => _next!();
    }

    [Fact]
    public void I2_ReplacingProjectInvalidatesProgressAndCleanupEvenWithReusedTrackId()
    {
        var imports = new ImportSession();
        using var target = imports.BeginAudio(true, () => true, TestContext.Current.CancellationToken);
        Assert.True(target.Alive());
        imports.ChangeProject();
        Assert.False(target.AcceptProgress());
        Assert.True(target.Token.IsCancellationRequested);
        Assert.False(target.CurrentProject);
        Assert.False(target.Alive());
        Assert.False(target.RemoveEmptyTrack(false));
    }

    [Fact]
    public void I2_QueuedProgressAfterCompletionIsIgnored()
    {
        var target = new ImportSession().BeginAudio(true, () => true, TestContext.Current.CancellationToken);
        Assert.True(target.AcceptProgress());
        target.Dispose();
        Assert.False(target.AcceptProgress());
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void I2_OnlyAnUnplacedOwnedTrackCanBeRemoved(bool owns, bool available, bool placed, bool remove)
    {
        using var target = new ImportSession().BeginAudio(owns, () => available, TestContext.Current.CancellationToken);
        Assert.Equal(remove, target.RemoveEmptyTrack(placed));
    }
}
