// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia.Threading;
using Nota.App.Input;
using Nota.Application.Input;
using Nota.Application.Localization;
using Nota.Application.Palette;

namespace Nota.App.Scripting;

/// <summary>A user tool picked in the command palette.</summary>
internal sealed record UserToolPick(Guid Id);

/// <summary>The allowed, enabled user tools as palette actions and key actions under "Your tools",
/// kept current while the window listens.</summary>
internal sealed class UserToolCommands(IUserToolCommandSource tools, PaletteIndex palette)
{
    private bool _listening;

    public void Listen(Action changed) { _listening = true; tools.Changed += changed; }
    public void Unlisten(Action changed) { _listening = false; tools.Changed -= changed; }

    /// <summary>The registry changed, on any thread.</summary>
    public void Changed() => Dispatcher.UIThread.Post(() => { if (_listening) Fill(); });

    public void Fill()
    {
        var commands = tools.Commands;
        palette.Set("usertools", commands.Select(c => new PaletteItem
        {
            Kind = PaletteKind.Action, Id = "u:" + c.Id, Name = c.Title,
            Sub = c.Description.Replace(" (User tool)", "", StringComparison.Ordinal).TrimEnd('.'),
            Tag = Loc.T("scripts.palette.your_tools"), Aliases = ["tool", "script", c.ToolName], Payload = new UserToolPick(c.Id),
        }).ToList());
        // Each published tool is a key action under "Your tools" in Settings › Shortcuts (T038),
        // keyed by the item's stable id so a rename keeps the user's key.
        Keys.Bindings.SetDynamic(commands.Select(c => new KeyAction
        {
            Id = KeyBindings.DynamicPrefix + c.Id.ToString("N"), Title = c.Title,
            Category = Loc.T("scripts.palette.your_tools"), Scope = KeyScope.Global, Aliases = ["tool", "script"],
        }).ToList());
    }
}
