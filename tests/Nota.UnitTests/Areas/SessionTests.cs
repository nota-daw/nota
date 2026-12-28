// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>The Session clips a held key or pointer launched, and what launching a slot does (#1247, 047).</summary>
public sealed class SessionTests
{
    private static (bool Held, string Tracks, int Scene) LetGo(HeldLaunches<string> held, string button)
        => (held.LetGo(button, out int[] tracks, out int scene), string.Join(",", tracks), scene);

    [Fact]
    public void EachButtonLetsGoOfItsOwnLaunchOnce()
    {
        var held = new HeldLaunches<string>();
        held.Press("key", [1, 2], 0);
        held.Press("pointer", [3], 4);
        Assert.Equal((true, "3", 4), LetGo(held, "pointer"));
        Assert.False(LetGo(held, "pointer").Held);
        Assert.Equal((true, "1,2", 0), LetGo(held, "key"));
        Assert.False(LetGo(held, "other").Held);
    }

    [Fact]
    public void AHeldLaunchFollowsItsScene()
    {
        var held = new HeldLaunches<string>();
        held.Press("key", [1], 2);
        held.RowsMoved(scene => scene >= 1 ? scene + 1 : scene);
        held.RowsMoved(scene => scene == 3 ? 0 : scene + 1);
        Assert.Equal((true, "1", 0), LetGo(held, "key"));
    }

    [Fact]
    public void ALaunchWhoseSceneWasDeletedReleasesNothingButStaysHeld()
    {
        var held = new HeldLaunches<string>();
        held.Press("key", [1], 2);
        held.RowsMoved(scene => scene == 2 ? -1 : scene);
        held.RowsMoved(scene => scene + 1);
        Assert.Equal((true, ""), (LetGo(held, "key") is var l ? (l.Held, l.Tracks) : default));
    }

    [Theory]
    [InlineData(true, false, false, SlotLaunchAction.Launch)]
    [InlineData(true, true, false, SlotLaunchAction.Launch)]
    [InlineData(false, true, false, SlotLaunchAction.Record)]
    [InlineData(false, false, false, SlotLaunchAction.Launch)]
    [InlineData(false, true, true, SlotLaunchAction.StopRecording)]
    public void OnlyAnArmedEmptySlotRecordsAndARecordingOneStops(bool filled, bool armed, bool recording, SlotLaunchAction want)
        => Assert.Equal(want, SessionLaunchKey.Resolve(filled, armed, recording));
}
