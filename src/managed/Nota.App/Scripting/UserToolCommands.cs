// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia.Threading;
using Nota.App.Input;
using Nota.Application.Input;
using Nota.Application.Localization;
using Nota.Application.Palette;
using Nota.Scripting.Tools;

namespace Nota.App.Scripting;

/// <summary>A user tool picked in the command palette.</summary>
internal sealed record UserToolPick(Guid Id);

/// <summary>The allowed, enabled user tools as palette actions and key actions under "Your tools",
/// kept current while the window listens.</summary>
internal sealed class UserToolCommands(UserToolRegistry tools, PaletteIndex palette)
{
    private bool _listening;

    public void Listen(Action changed) { _listening = true; tools.Changed += changed; }
    public void Unlisten(Action changed) { _listening = false; tools.Changed -= changed; }

    /// <summary>The registry changed, on any thread.</summary>
    public void Changed() => Dispatcher.UIThread.Post(() => { if (_listening) Fill(); });

    public void Fill()
    {
        palette.Set("usertools", tools.Tools
            .Select(t => tools.ItemOf(t.Name) is { } item ? new PaletteItem
            {
                Kind = PaletteKind.Action, Id = "u:" + item.Id, Name = item.Name, Sub = t.Description.Replace(" (User tool)", "", StringComparison.Ordinal).TrimEnd('.'),
                Tag = Loc.T("scripts.palette.your_tools"), Aliases = ["tool", "script", t.Name], Payload = new UserToolPick(item.Id),
            } : null)
            .OfType<PaletteItem>().ToList());
        // Each published tool is a key action under "Your tools" in Settings › Shortcuts (T038),
        // keyed by the item's stable id so a rename keeps the user's key.
        Keys.Bindings.SetDynamic(tools.Tools
            .Select(t => tools.ItemOf(t.Name))
            .OfType<Nota.Scripting.Model.ScriptItem>()
            .Select(item => new KeyAction
            {
                Id = KeyBindings.DynamicPrefix + item.Id.ToString("N"), Title = item.Name,
                Category = Loc.T("scripts.palette.your_tools"), Scope = KeyScope.Global, Aliases = ["tool", "script"],
            }).ToList());
    }
}
