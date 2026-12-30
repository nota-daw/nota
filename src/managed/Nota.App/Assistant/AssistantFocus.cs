// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the user has open in an editor, for the Assistant (specs/127 FR-005a, research R21): the
// script in the Scripts panel, or the custom device whose editor window is in front. The Assistant's
// request gets one line naming it, the tools to read and draft it are offered, and
// read_user_tool without an id reads it — so "fix this" or "add a parameter" has a target.

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Nota.Scripting;
using Nota.Application.Scripts;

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

    /// <summary>The custom device whose editor was last in front; null when none is open.
    /// It wins over the Scripts panel: the user is looking at it.</summary>
    public static (int Track, int Device)? Device { get; set; }

    /// <summary>The tools offered with every request while something is open.</summary>
    public static IReadOnlyList<string>? PinnedTools =>
        Device is not null ? ["read_custom_device", "draft_custom_device", "list_dsp_library"]
        : _script is null ? null : ["read_user_tool", "draft_user_tool", "list_user_tools"];

    private const string DeviceLine = "The user has the script editor of a custom audio effect open (track {0}, device {1}). "
        + "When they say \"this\", \"it\" or \"the device\" they mean it: read it with read_custom_device and change it with "
        + "draft_custom_device for that track and device; the draft appears in their editor for review and never runs until they apply it.";

    /// <summary>The line for the Assistant's instructions, or null when nothing is open.</summary>
    public static string? Describe()
    {
        // Instructions for the language model, never shown (the model replies in the user's language).
        var inv = CultureInfo.InvariantCulture;
        if (Device is { } d)
            return string.Format(inv, DeviceLine, d.Track, d.Device);
        if (_script is not { } item) return null;
        string what = item.Tool is { } t
            ? string.Format(inv, "the user tool \"{0}\" ({1})", item.Name, t.ToolName)
            : string.Format(inv, "the script \"{0}\"", item.Name);
        string draft = item.Draft is null ? "" : " It has a pending draft the user has not allowed yet.";
        return string.Format(inv, "The user has {0} open in the Scripts panel (id {1}).{2} When they say \"this\", \"it\" or \"the script\" they mean it: read it with read_user_tool (no id needed) and change it with draft_user_tool and this id; the draft appears in their editor for review.", what, item.Id, draft);
    }
}
