// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a user tool declares with tool({...}) (specs/127 data-model.md § ToolDeclaration): its
// name, description (published to MCP, ≤ 400 chars), safety ceiling and ≤ 16 parameters, which
// become a JSON Schema for MCP and the Assistant and a form in the palette.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application.Assistant;

namespace Nota.Application.Scripts;

public enum ParamType { Number, Int, Bool, Text, Choice, Track, Clip, Device }

public sealed record ToolParam(
    string Name,
    ParamType Type,
    JsonNode? Default,
    double? Min = null,
    double? Max = null,
    string? Unit = null,
    IReadOnlyList<string>? Options = null,
    string? Description = null);

public sealed record ToolDeclaration(string Name, string Description, Safety Can, IReadOnlyList<ToolParam> Params)
{
    public const int MaxDescription = 400;
    public const int MaxParams = 16;
    public const string Prefix = "user_";

    /// <summary>The name in lower case with runs of anything but a–z and 0–9 as one underscore.</summary>
    public string Slug => SlugOf(Name);

    /// <summary>The MCP / catalogue name: user_&lt;slug&gt;.</summary>
    public string ToolName => Prefix + Slug;

    public static string SlugOf(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        return sb.ToString().Trim('_') is { Length: > 0 } s ? s : "tool";
    }

    /// <summary>The input schema MCP lists (contracts/user-tools-mcp.md § Listing).</summary>
    public string SchemaJson()
    {
        var props = new JsonObject();
        foreach (var p in Params)
        {
            var o = new JsonObject();
            switch (p.Type)
            {
                case ParamType.Number: o["type"] = "number"; break;
                case ParamType.Int or ParamType.Track or ParamType.Clip or ParamType.Device: o["type"] = "integer"; break;
                case ParamType.Bool: o["type"] = "boolean"; break;
                case ParamType.Text: o["type"] = "string"; break;
                case ParamType.Choice:
                    o["type"] = "string";
                    o["enum"] = new JsonArray((p.Options ?? []).Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
                    break;
            }
            if (p.Min is { } min) o["minimum"] = min;
            if (p.Max is { } max) o["maximum"] = max;
            if (p.Default is not null) o["default"] = p.Default.DeepClone();
            string? d = p.Description ?? p.Type switch
            {
                ParamType.Track => "Track id",
                ParamType.Clip => "Clip index",
                ParamType.Device => "Device index",
                _ => p.Unit switch { "%" => "Percent", "ms" => "Milliseconds", null or "" => null, var u => u },
            };
            if (d is not null) o["description"] = d;
            props[p.Name] = o;
        }
        return new JsonObject { ["type"] = "object", ["properties"] = props }.ToJsonString();
    }

    public string PublishedDescription => (Description.Length > 0 ? Description.TrimEnd('.') + ". " : "") + "(User tool)";
}
