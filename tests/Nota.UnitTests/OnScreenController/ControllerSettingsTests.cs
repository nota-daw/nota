// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Nota.Application;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class ControllerSettingsTests
{
    [Fact]
    public void DefaultsApplyToSettingsSavedBeforeTheController()
    {
        var s = JsonSerializer.Deserialize<Settings>("{}")!;
        Assert.Equal((false, false, 390.0, 980.0, 420.0), (s.ControllerShown, s.ControllerFloating, s.ControllerHeight, s.ControllerWindowWidth, s.ControllerWindowHeight));
        Assert.Equal(("", "keys", true, true), (s.ControllerTab, s.ControllerMode, s.ControllerKeyLetters, s.ControllerFollow));
        Assert.Null(s.ControllerWindowX ?? s.ControllerWindowY);
    }

    [Fact]
    public void ValuesOutsideTheRulesAreMended()
    {
        var s = JsonSerializer.Deserialize<Settings>("""{"ControllerHeight":20,"ControllerWindowWidth":1,"ControllerWindowHeight":1,"ControllerMode":"drums"}""")!;
        Assert.Equal((190.0, 340.0, 190.0, "keys"), (s.ControllerHeight, s.ControllerWindowWidth, s.ControllerWindowHeight, s.ControllerMode));
        s.ControllerMode = "chords";
        Assert.Equal("chords", JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s))!.ControllerMode);
    }
}
