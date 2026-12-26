// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.Application.Palette;

/// <summary>A user tool offered as a command. <paramref name="Title"/> is the user's own name for it,
/// <paramref name="ToolName"/> the name a model calls it by.</summary>
public sealed record UserToolCommand(Guid Id, string Title, string ToolName, string Description);

/// <summary>The user tools that can run now, for the command palette and Shortcuts.</summary>
public interface IUserToolCommandSource
{
    /// <summary>Raised on any thread.</summary>
    event Action? Changed;
    IReadOnlyList<UserToolCommand> Commands { get; }
}
