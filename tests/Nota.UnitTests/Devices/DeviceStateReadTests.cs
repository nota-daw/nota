// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Devices;

public sealed class DeviceStateReadTests
{
    // Keep the engine's interop private. A real plug-in cannot reliably change
    // its state between the size query and the copy on demand.
    private delegate byte[] ReadState(Func<byte[]?, int, int> read, bool requireExactSize = false);
    private static readonly ReadState Read = typeof(DeviceChain)
        .GetMethod("ReadBlob", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<ReadState>();

    [Theory]
    [InlineData(3, 3, 2)]
    [InlineData(1, 3, 3)]
    [InlineData(5, 3, 2)]
    [InlineData(3, 0, 2)]
    [InlineData(0, 0, 1)]
    public void ReturnsOnlyTheBytesCopied(int probe, int actual, int expectedCalls)
    {
        int calls = 0;
        byte[] bytes = [1, 0, 255];
        var result = Read((buffer, capacity) =>
        {
            calls++;
            if (buffer is null) return probe;
            if (actual <= capacity) bytes.AsSpan(0, actual).CopyTo(buffer);
            return actual;
        });
        Assert.Equal(bytes[..actual], result);
        Assert.Equal(expectedCalls, calls);
    }

    [Fact]
    public void AStateThatKeepsGrowingFailsTheSave()
    {
        int calls = 0;
        Assert.Throws<InvalidOperationException>(() => Read((_, capacity) =>
        {
            Assert.True(++calls <= 3);
            return capacity + 1;
        }));
        Assert.Equal(3, calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void NativeErrorsAbortTheSave(int failAt)
    {
        int calls = 0;
        Assert.Throws<InvalidOperationException>(() =>
            Read((_, capacity) => ++calls == failAt ? -1 : capacity + 1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AChangedPreviewIsDiscardedWithoutRetry(int actual)
    {
        int calls = 0;
        Assert.Empty(Read((_, _) => ++calls == 1 ? 2 : actual, requireExactSize: true));
        Assert.Equal(2, calls);
    }
}
