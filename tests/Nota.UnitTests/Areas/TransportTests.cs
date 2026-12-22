// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

public class TransportTests
{
    private sealed class Timers : IPeriodicTimerFactory
    {
        private sealed class Timer : IPeriodicTimer
        {
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
        }

        public Dictionary<TimeSpan, Action> Ticks { get; } = [];
        public IPeriodicTimer Create(TimeSpan interval, Action onTick)
        {
            Ticks.Add(interval, onTick);
            return new Timer();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task P1_ServiceAndAutosaveResumeOnceAfterRender(bool fail)
    {
        var timers = new Timers();
        var gate = new RenderGate();
        int polls = 0, saves = 0;
        var clocks = new TransportClocks(timers, () => gate.Suspended, () => polls++, () => saves++,
            ex => Assert.Fail(ex.ToString()));
        void Tick()
        {
            timers.Ticks[TimeSpan.FromMilliseconds(33)]();
            timers.Ticks[TimeSpan.FromSeconds(30)]();
        }
        Tick();
        Assert.Equal((1, 1), (polls, saves));
        try
        {
            using var render = await gate.TryAcquireAsync(() => Task.CompletedTask);
            Tick();
            Assert.Equal((1, 1), (polls, saves));
            if (fail) throw new IOException();
        }
        catch (IOException) when (fail) { }
        Tick();
        Assert.Equal((2, 2), (polls, saves));
        clocks.Dispose();
        Tick();
        Assert.Equal((2, 2), (polls, saves));
    }

    [Fact]
    public void P1_FailedTickIsReportedOnceAndClocksKeepRunning()
    {
        var timers = new Timers();
        var failures = new List<string>();
        int polls = 0, saves = 0;
        Exception? fault = new IOException();
        void Poll() { polls++; if (fault is not null) throw fault; }
        using var clocks = new TransportClocks(timers, () => false, Poll,
            () => { saves++; throw new InvalidOperationException(); },
            ex => failures.Add(ex.GetType().Name));
        var service = timers.Ticks[TimeSpan.FromMilliseconds(33)];

        service();   // must not reach the UI timer, which would stop for good (#1410)
        service();
        Assert.Equal(["IOException"], failures);
        fault = new InvalidDataException();
        service();
        Assert.Equal(["IOException", "InvalidDataException"], failures);
        fault = null;
        service();
        Assert.Equal(4, polls);

        fault = new InvalidDataException();   // the same failure returning after a good tick
        service();
        Assert.Equal(["IOException", "InvalidDataException", "InvalidDataException"], failures);

        timers.Ticks[TimeSpan.FromSeconds(30)]();
        Assert.Equal(1, saves);
        Assert.Equal("InvalidOperationException", failures[^1]);
    }

    [Fact]
    public void P2_DeferUntilPanelClosesOnceAndRestoreClockAfterFailure()
    {
        var device = new AudioDeviceChanges();
        device.RecordRate(96000, true, 0);
        Assert.Equal(96000, device.RefusedSampleRate);
        device.Defer();
        device.Defer();
        Assert.Equal(0, device.RefusedSampleRate);
        Assert.False(device.TakePending(true));
        Assert.True(device.TakePending(false));
        Assert.False(device.TakePending(false));
        Assert.Throws<IOException>(() => device.Apply(() => throw new IOException()));
        Assert.False(device.Applying);
        device.Apply(() => Assert.True(device.Applying));
        Assert.False(device.Applying);
        device.RecordRate(48000, true, 48000);
        Assert.Equal(0, device.RefusedSampleRate);
    }
}
