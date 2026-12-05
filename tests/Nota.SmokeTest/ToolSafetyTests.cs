// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Every MCP tool says what it does to the project (specs/124 T029, contracts/tools.md): a
// [ToolSafety] on each, the name rules hold (get_/list_/find_/search_ read; delete_/remove_/
// clear_/export_/switch_version/overwrite destroy) except where this file says why, and the MCP
// server publishes the classification as readOnlyHint / destructiveHint.

using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using Nota.Application.Assistant;
using Nota.Mcp;

namespace Nota.SmokeTest;

internal static class ToolSafetyTests
{
    // Tools a name rule would misjudge, with the reason.
    private static readonly Dictionary<string, (Safety Safety, string Why)> Exceptions = new()
    {
        ["clear_midi_activity"] = (Safety.Change, "clears the MIDI activity display only, no project content"),
    };

    private static readonly Regex ReadNames = new("^(get|list|find|search)_");
    private static readonly Regex DestroyNames = new("^(delete|remove|clear|export)_|^switch_version$|overwrite");

    public static IEnumerable<(bool, string)> Run()
    {
        var tools = ToolSafety.Methods().ToList();
        var missing = tools.Where(t => t.Safety is null).Select(t => t.Name).ToList();
        yield return (tools.Count > 300 && missing.Count == 0,
            missing.Count == 0 ? $"tool-safety: all {tools.Count} MCP tools declare [ToolSafety]"
                               : $"tool-safety: no [ToolSafety] on {string.Join(", ", missing.Take(10))}");

        var wrong = new List<string>();
        foreach (var (name, _, safety) in tools)
        {
            if (safety is null) continue;
            if (Exceptions.TryGetValue(name, out var ex)) { if (ex.Safety != safety) wrong.Add($"{name} (listed as {ex.Safety})"); continue; }
            if (ReadNames.IsMatch(name) && safety != Safety.Read) wrong.Add($"{name} should be Read");
            if (DestroyNames.IsMatch(name) && safety != Safety.Destroy) wrong.Add($"{name} should be Destroy");
        }
        yield return (wrong.Count == 0, wrong.Count == 0 ? "tool-safety: the name rules hold (with the listed exceptions)"
                                                         : "tool-safety: " + string.Join(", ", wrong.Take(10)));
        yield return (Exceptions.Keys.All(k => tools.Any(t => t.Name == k)), "tool-safety: every exception names a real tool");
        yield return (ToolSafety.Of("remove_track") == Safety.Destroy && ToolSafety.Of("get_overview") == Safety.Read
                      && ToolSafety.Of("add_audio_track") == Safety.Change && ToolSafety.Of("no_such_tool") == Safety.Destroy,
            "tool-safety: lookups by name; an unknown tool counts as Destroy");

        // The server's hints.
        var made = tools.Where(t => t.Name is "get_overview" or "remove_track" or "add_audio_track")
            .Select(t => McpServerTool.Create(t.Method, _ => null!, new McpServerToolCreateOptions { Name = t.Name })).ToList();
        NotaMcpServer.PublishSafety(made);
        var hints = made.ToDictionary(t => t.ProtocolTool.Name, t => t.ProtocolTool.Annotations);
        yield return (hints["get_overview"] is { ReadOnlyHint: true, DestructiveHint: false }
                      && hints["remove_track"] is { ReadOnlyHint: false, DestructiveHint: true }
                      && hints["add_audio_track"] is { ReadOnlyHint: false, DestructiveHint: false },
            "tool-safety: the MCP server publishes readOnlyHint / destructiveHint from it");
    }
}
