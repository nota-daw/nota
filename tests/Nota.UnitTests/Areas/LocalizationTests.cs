// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Input;
using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Areas;

public class LocalizationTests
{
    [Fact]
    public void RestartUsesTheInstalledChoice()
    {
        var settings = new Settings { Language = " FR " };
        string stored = LanguageSelection.Stored(settings.Language);
        Assert.Equal("fr", stored);
        Assert.False(LanguageSelection.RequiresRestart(stored, "en", false, false));
        Assert.True(LanguageSelection.RequiresRestart(stored, "en", true, false));
        Assert.False(LanguageSelection.RequiresRestart(stored, "fr", true, false));
        Assert.True(LanguageSelection.RequiresRestart(stored, "fr", true, true));
    }

    [Fact]
    public void ReturnLeavesConflictsForExplicitResolution()
    {
        var settings = new Settings();
        int saves = 0;
        KeyBindings Open() => new(KeyActionCatalog.Create(true), settings, () => saves++, KeyPlatform.Mac);
        var bindings = Open();
        var original = bindings.Current("edit.split");
        var conflict = bindings.Current("edit.copy");
        Assert.NotNull(conflict);
        Assert.False(ShortcutConfirmation.TryConfirm(bindings, "edit.split", KeySlot.Primary,
            conflict, Shortcut.None("Return"), false, () => Assert.Fail()));
        Assert.Equal(original, Open().Current("edit.split"));
        Assert.Equal(conflict, Open().Current("edit.copy"));
        Assert.Equal(0, saves);

        var free = new Shortcut(ShortcutModifiers.Primary | ShortcutModifiers.Alt | ShortcutModifiers.Shift, "J");
        bool ended = false;
        Assert.True(ShortcutConfirmation.TryConfirm(bindings, "edit.split", KeySlot.Primary,
            free, Shortcut.None("Return"), false, () => ended = true));
        Assert.True(ended);
        Assert.Equal(1, saves);
        Assert.Equal(free, Open().Current("edit.split"));
    }
}
