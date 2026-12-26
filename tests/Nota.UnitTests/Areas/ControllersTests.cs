// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Controllers;
using Xunit;

namespace Nota.UnitTests.Areas;

// A hardware button reaches its target once on the way down and once on the way up (#1247, 050).
public sealed class ControllersTests
{
    private readonly List<string> _log = [];
    private readonly HeldButtons<int, string> _held;

    public ControllersTests() => _held = new((target, velocity) => _log.Add($"{target} down {velocity:0.0}".Replace(',', '.')), target => _log.Add($"{target} up"));

    [Fact]
    public void ASweepPressesAndReleasesOnce()
    {
        Assert.True(_held.Set(1, "clip", true, 0.5f));
        Assert.False(_held.Set(1, "clip", true, 0.9f));
        Assert.False(_held.Set(1, "clip", false));
        Assert.False(_held.Set(1, "clip", false));
        Assert.Equal(["clip down 0.5", "clip up"], _log);
    }

    [Fact]
    public void AReleaseGoesToWhatWasPressed()
    {
        _held.Set(1, "first", true);
        _held.Set(1, "second", false);
        Assert.Equal(["first down 1.0", "first up"], _log);
    }

    [Fact]
    public void AButtonThatWentAwayIsReleasedOnceAndCanPressAgain()
    {
        _held.Set(1, "a", true);
        _held.Set(2, "b", true);
        _held.LetGo(b => b == 1);
        _held.Set(1, "a", false);
        Assert.True(_held.Set(1, "a", true));
        Assert.Equal(["a down 1.0", "b down 1.0", "a up", "a down 1.0"], _log);
    }

    [Fact]
    public void TheReleaseFollowsATargetThatMoved()
    {
        _held.Set(1, "row 1", true);
        _held.Move(t => t == "row 1" ? "row 2" : t);
        _held.Set(1, "row 1", false);
        _held.Set(1, "row 1", true);
        Assert.Equal(["row 1 down 1.0", "row 2 up", "row 1 down 1.0"], _log);
    }

    [Fact]
    public void AnotherProjectsTargetsAreNotReleased()
    {
        _held.Set(1, "a", true);
        _held.Forget();
        _held.Set(1, "a", false);
        Assert.Equal(["a down 1.0"], _log);
    }

    [Fact]
    public void OnlyTheControlsWhosePinChangedAreNamed()
    {
        static ControlPin Pin(string control, int track) => new("p", control, control, new StoredTarget(1, track));
        var changes = new PinChanges();
        Assert.Equal(2, changes.Read([Pin("a", 1), Pin("b", 1)]).Count);
        Assert.Empty(changes.Read([Pin("a", 1), Pin("b", 1), Pin("b", 2)]));   // the first pin of a control counts
        Assert.Equal([("p", "b")], changes.Read([Pin("a", 1), Pin("b", 2)]));
        Assert.Equal([("p", "a")], changes.Read([Pin("b", 2)]));
    }
}
