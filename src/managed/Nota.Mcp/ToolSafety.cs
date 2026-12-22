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

/// <summary>The tool asks the musician itself, in Nota's own prompt (specs/143 IInstallApproval), so
/// the Assistant does not add its confirmation card in front of it.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AsksMusicianAttribute : Attribute;

/// <summary>The tools of this class belong to an experimental feature (Settings › Experimental,
/// specs/127 FR-040): with it off for the run they are not published to the MCP server or the
/// Assistant.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class FeatureGateAttribute(string feature) : Attribute
{
    public string Feature { get; } = feature;
}

public static class ToolSafety
{
    /// <summary>Whether a tool class is offered in this run (its feature, if any, is on).</summary>
    public static bool Offered(Type toolClass) =>
        Nota.Application.Features.FeatureFlags.IsOn(toolClass.GetCustomAttribute<FeatureGateAttribute>()?.Feature);

    /// <summary>The names of the tools held back in this run (their feature is off).</summary>
    public static IReadOnlySet<string> HeldBack() =>
        AllMethods().Where(m => !Offered(m.Method.DeclaringType!)).Select(m => m.Name).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string>? _asksMusician;

    /// <summary>Whether the tool asks the musician itself (<see cref="AsksMusicianAttribute"/>).</summary>
    public static bool AsksMusician(string tool) => (_asksMusician ??= AllMethods()
        .Where(m => m.Method.GetCustomAttribute<AsksMusicianAttribute>() is not null)
        .Select(m => m.Name).ToHashSet(StringComparer.Ordinal)).Contains(tool);

    private static Dictionary<string, Safety>? _byName;

    /// <summary>Every MCP tool of this assembly by name, with its safety (null when undeclared).</summary>
    public static IReadOnlyDictionary<string, Safety> ByName => _byName ??= Methods()
        .Where(m => m.Safety is not null)
        .ToDictionary(m => m.Name, m => m.Safety!.Value, StringComparer.Ordinal);

    /// <summary>The tool methods of this assembly: name, method and declared safety.</summary>
    public static IEnumerable<(string Name, MethodInfo Method, Safety? Safety)> Methods() =>
        AllMethods().Where(m => Offered(m.Method.DeclaringType!));

    private static IEnumerable<(string Name, MethodInfo Method, Safety? Safety)> AllMethods() =>
        typeof(ToolSafety).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Tool is not null)
            .Select(x => (x.Tool!.Name ?? x.Method.Name, x.Method, x.Method.GetCustomAttribute<ToolSafetyAttribute>()?.Safety));

    /// <summary>The safety of a tool; an undeclared one counts as Destroy (asks first).</summary>
    public static Safety Of(string tool) => ByName.TryGetValue(tool, out var s) ? s : Safety.Destroy;
}
