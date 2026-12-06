// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What each MCP tool does to the project (specs/124 R5, contracts/tools.md § Safety attribute).
// Every [McpServerTool] carries one: Read changes nothing; Change edits the project or the app
// and is undone by Undo; Destroy removes content, overwrites or deletes files, exports or
// switches versions — the Assistant asks before it (FR-016). The MCP server publishes it as the
// tools' readOnlyHint / destructiveHint, so other clients see the same classification.

global using Safety = Nota.Application.Assistant.Safety;

using System.Reflection;
using ModelContextProtocol.Server;

namespace Nota.Mcp;

[AttributeUsage(AttributeTargets.Method)]
public sealed class ToolSafetyAttribute(Safety safety) : Attribute
{
    public Safety Safety { get; } = safety;
}

public static class ToolSafety
{
    private static Dictionary<string, Safety>? _byName;

    /// <summary>Every MCP tool of this assembly by name, with its safety (null when undeclared).</summary>
    public static IReadOnlyDictionary<string, Safety> ByName => _byName ??= Methods()
        .Where(m => m.Safety is not null)
        .ToDictionary(m => m.Name, m => m.Safety!.Value, StringComparer.Ordinal);

    /// <summary>The tool methods of this assembly: name, method and declared safety.</summary>
    public static IEnumerable<(string Name, MethodInfo Method, Safety? Safety)> Methods() =>
        typeof(ToolSafety).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Tool is not null)
            .Select(x => (x.Tool!.Name ?? x.Method.Name, x.Method, x.Method.GetCustomAttribute<ToolSafetyAttribute>()?.Safety));

    /// <summary>The safety of a tool; an undeclared one counts as Destroy (asks first).</summary>
    public static Safety Of(string tool) => ByName.TryGetValue(tool, out var s) ? s : Safety.Destroy;
}
