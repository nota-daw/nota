// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Nota.Application.Palette;
using Nota.App.Input;
using Nota.Presentation;

namespace Nota.App;

/// <summary>The palette's list of commands. A rebound key shows in its hints at once
/// (specs/096), and Split is named after the place it cuts at (specs/158).</summary>
internal sealed class PaletteActions(PaletteIndex index, CommandRegistry commands, ArrangementEditCursor cursor, NativeMenuItem? split)
{
    public void Refresh()
    {
        cursor.Name(commands.Get("edit.split"), split);
        index.Set("actions", new ActionPaletteProvider(commands).Build());
    }

    public void Listen(Action changed)
    {
        Keys.Bindings.Changed += changed;
        cursor.Toggled += changed;
    }

    public void Unlisten(Action changed)
    {
        Keys.Bindings.Changed -= changed;
        cursor.Toggled -= changed;
    }
}
