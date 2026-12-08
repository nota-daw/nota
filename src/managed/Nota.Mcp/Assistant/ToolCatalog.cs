// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota's MCP tools for the Assistant, in process (specs/124 R3). The same [McpServerToolType]
// classes the MCP server publishes, over the same service registrations: each tool's name,
// description and input schema are what the server lists (made by the same McpServerTool.Create),
// and the call goes through an AIFunction over the same method, with the instance built from the
// services like the server does. Nothing here opens a port.

using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Nota.Mcp.Assistant;

/// <summary>One tool: what the model is told about it, what it does to the project and how
/// to run it. <see cref="Group"/> is its class without "Tools" (Track, Mixer, Midi…).</summary>
public sealed record ToolDescriptor(
    string Name,
    string Description,
    string Group,
    string SchemaJson,
    Safety Safety,
    IReadOnlyList<string> ParameterDescriptions,
    AIFunction? Function)
{
    public JsonElement Schema { get; } = JsonDocument.Parse(SchemaJson).RootElement.Clone();
}

public sealed class ToolCatalog
{
    private readonly Dictionary<string, ToolDescriptor> _byName;

    public IReadOnlyList<ToolDescriptor> All { get; }
    public IServiceProvider Services { get; }

    private ToolCatalog(IReadOnlyList<ToolDescriptor> all, IServiceProvider services)
    {
        All = all;
        Services = services;
        _byName = all.ToDictionary(t => t.Name, StringComparer.Ordinal);
    }

    public ToolDescriptor? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>Every [McpServerTool] of Nota.Mcp over <paramref name="services"/> — the
    /// registrations the MCP server gets (engine, dispatch, refresh and the app's singletons).</summary>
    public static ToolCatalog Build(IServiceProvider services)
    {
        var list = new List<ToolDescriptor>();
        foreach (var (name, method, safety) in ToolSafety.Methods())
        {
            var type = method.DeclaringType!;
            var mcp = McpServerTool.Create(method, r => ActivatorUtilities.CreateInstance(r.Services ?? services, type),
                new McpServerToolCreateOptions { Name = name, Services = services });
            var pt = mcp.ProtocolTool;
            var fn = AIFunctionFactory.Create(method, args => ActivatorUtilities.CreateInstance(args.Services ?? services, type),
                new AIFunctionFactoryOptions { Name = pt.Name, Description = pt.Description, SerializerOptions = McpJsonUtilities.DefaultOptions });
            string group = type.Name.EndsWith("Tools", StringComparison.Ordinal) ? type.Name[..^5] : type.Name;
            list.Add(new ToolDescriptor(pt.Name, pt.Description ?? "", group, pt.InputSchema.GetRawText(),
                safety ?? Safety.Destroy, ParameterDescriptions(pt.InputSchema), fn));
        }
        return new ToolCatalog(list, services);
    }

    private static IReadOnlyList<string> ParameterDescriptions(JsonElement schema)
    {
        var result = new List<string>();
        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
            foreach (var p in props.EnumerateObject())
            {
                result.Add(p.Name);
                if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String)
                    result.Add(d.GetString()!);
            }
        return result;
    }
}
