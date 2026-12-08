// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Checks a tool call's arguments against the tool's input schema before it runs (specs/124
// contracts/tools.md), so a small model's slip comes back to it as one short, fixable message —
// "<path> <problem>" — instead of a binding exception. Covers what AIFunctionFactory emits:
// type (and nullable unions), properties, required, enum, items, minimum / maximum. A property
// the schema doesn't have is an error too.

using System.Text.Json;

namespace Nota.Mcp.Assistant;

public static class SchemaValidator
{
    /// <summary>Null when <paramref name="value"/> fits <paramref name="schema"/>, else the first
    /// problem as "&lt;path&gt; &lt;problem&gt;".</summary>
    public static string? Check(JsonElement schema, JsonElement value) => Check(schema, value, "$");

    private static string? Check(JsonElement schema, JsonElement value, string path)
    {
        if (schema.ValueKind != JsonValueKind.Object) return null;    // true / {} : anything

        if (schema.TryGetProperty("type", out var type) && !TypeFits(type, value))
            return $"{path} should be {Describe(type)}, not {Kind(value)}";

        if (schema.TryGetProperty("enum", out var en) && en.ValueKind == JsonValueKind.Array
            && !en.EnumerateArray().Any(e => JsonElement.DeepEquals(e, value)))
            return $"{path} should be one of {string.Join(", ", en.EnumerateArray().Select(e => e.GetRawText()))}";

        if (value.ValueKind == JsonValueKind.Number)
        {
            double v = value.GetDouble();
            if (schema.TryGetProperty("minimum", out var min) && min.ValueKind == JsonValueKind.Number && v < min.GetDouble())
                return $"{path} should be at least {min.GetRawText()}";
            if (schema.TryGetProperty("maximum", out var max) && max.ValueKind == JsonValueKind.Number && v > max.GetDouble())
                return $"{path} should be at most {max.GetRawText()}";
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            schema.TryGetProperty("properties", out var props);
            bool hasProps = props.ValueKind == JsonValueKind.Object;
            if (schema.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.Array)
                foreach (var r in req.EnumerateArray())
                    if (r.GetString() is { } name && !value.TryGetProperty(name, out _))
                        return $"{path}.{name} is required";
            foreach (var p in value.EnumerateObject())
            {
                if (hasProps && props.TryGetProperty(p.Name, out var ps))
                {
                    if (Check(ps, p.Value, $"{path}.{p.Name}") is { } problem) return problem;
                }
                else if (hasProps || !AllowsMore(schema))
                    return $"{path}.{p.Name} is not a parameter of this tool";
            }
        }

        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            int i = 0;
            foreach (var item in value.EnumerateArray())
            {
                if (Check(items, item, $"{path}[{i}]") is { } problem) return problem;
                i++;
            }
        }
        return null;
    }

    private static bool AllowsMore(JsonElement schema) =>
        !schema.TryGetProperty("additionalProperties", out var a) || a.ValueKind != JsonValueKind.False;

    private static bool TypeFits(JsonElement type, JsonElement value) => type.ValueKind switch
    {
        JsonValueKind.String => Fits(type.GetString()!, value),
        JsonValueKind.Array => type.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && Fits(t.GetString()!, value)),
        _ => true,
    };

    private static bool Fits(string type, JsonElement v) => type switch
    {
        "object" => v.ValueKind == JsonValueKind.Object,
        "array" => v.ValueKind == JsonValueKind.Array,
        "string" => v.ValueKind == JsonValueKind.String,
        "boolean" => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => v.ValueKind == JsonValueKind.Null,
        "number" => v.ValueKind == JsonValueKind.Number,
        "integer" => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out _),
        _ => true,
    };

    private static string Describe(JsonElement type) => type.ValueKind == JsonValueKind.Array
        ? string.Join(" or ", type.EnumerateArray().Select(t => Article(t.GetString() ?? "")))
        : Article(type.GetString() ?? "");

    private static string Article(string t) => t switch
    {
        "null" => "null",
        "integer" or "object" or "array" => "an " + t,
        _ => "a " + t,
    };

    private static string Kind(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.TryGetInt64(out _) ? "an integer" : "a number",
        JsonValueKind.String => "a string",
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        _ => "null",
    };
}
