// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What the user has open in an editor, for the Assistant (specs/127 FR-005a, research R21): the
// script in the Scripts panel (later, the custom device in its editor window). The Assistant's
// request gets one line naming it, the tools to read and draft it are offered, and
// read_user_tool without an id reads it — so "fix this" or "add a parameter" has a target.

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Nota.Scripting;
using Nota.Scripting.Model;

namespace Nota.App;

internal static class AssistantFocus
{
    private static ScriptItem? _script;

    /// <summary>The script open in the Scripts panel; null when the panel is closed or empty.</summary>
    public static ScriptItem? Script
    {
        get => _script;
        set
        {
            _script = value;
            if (App.Services?.GetService<ScriptingService>() is { } svc) svc.Tools.Focused = value?.Id;
        }
    }

    /// <summary>The tools offered with every request while something is open.</summary>
    public static IReadOnlyList<string>? PinnedTools =>
        _script is null ? null : ["read_user_tool", "draft_user_tool", "list_user_tools"];

    /// <summary>The line for the Assistant's instructions, or null when nothing is open.</summary>
    public static string? Describe()
    {
        if (_script is not { } item) return null;
        // Instructions for the language model, never shown (the model replies in the user's language).
        var inv = CultureInfo.InvariantCulture;
        string what = item.Tool is { } t
            ? string.Format(inv, "the user tool \"{0}\" ({1})", item.Name, t.ToolName)
            : string.Format(inv, "the script \"{0}\"", item.Name);
        string draft = item.Draft is null ? "" : " It has a pending draft the user has not allowed yet.";
        return string.Format(inv, "The user has {0} open in the Scripts panel (id {1}).{2} When they say \"this\", \"it\" or \"the script\" they mean it: read it with read_user_tool (no id needed) and change it with draft_user_tool and this id; the draft appears in their editor for review.", what, item.Id, draft);
    }
}
