// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Reads and checks a tool({...}) declaration (contracts/script-api.md § tool, data-model.md §
// ToolDeclaration): name 1–48 chars, description ≤ 400 chars, can read | change | destroy,
// ≤ 16 parameters made with the helpers, and a run function.

using System.Text.Json.Nodes;
using Jint;
using Jint.Native;
using Jint.Native.Json;
using JsJson = Jint.Native.Json.JsonSerializer;
using NetJson = System.Text.Json.JsonSerializer;
using Jint.Native.Object;
using Nota.Scripting.Model;

namespace Nota.Scripting.Tools;

public static class UserToolDeclaration
{
    public static (ToolDeclaration? Tool, string? Error) Read(Jint.Engine js, ObjectInstance d)
    {
        string name = Str(d, "name")?.Trim() ?? "";
        if (ScriptItem.CheckName(name) is { } bad) return (null, bad);
        string description = Str(d, "description")?.Trim() ?? "";
        if (description.Length > ToolDeclaration.MaxDescription)
            return (null, $"The description is at most {ToolDeclaration.MaxDescription} characters");
        Safety can;
        switch (Str(d, "can") ?? "change")
        {
            case "read": can = Safety.Read; break;
            case "change": can = Safety.Change; break;
            case "destroy": can = Safety.Destroy; break;
            case var other: return (null, $"can is read, change or destroy, not \"{other}\"");
        }
        if (d.Get("run") is not Jint.Native.Function.Function) return (null, "tool({...}) needs a run function");

        var list = new List<ToolParam>();
        if (d.Get("params") is ObjectInstance ps)
        {
            foreach (var key in ps.GetOwnPropertyKeys())
            {
                string pname = key.ToString();
                if (ps.Get(key) is not ObjectInstance p) return (null, $"Parameter {pname}: make it with a helper such as number() or yesNo()");
                var (param, problem) = Param(js, pname, p);
                if (problem is not null) return (null, $"Parameter {pname}: {problem}");
                list.Add(param!);
            }
        }
        if (list.Count > ToolDeclaration.MaxParams) return (null, $"A tool has at most {ToolDeclaration.MaxParams} parameters");
        return (new ToolDeclaration(name, description, can, list), null);
    }

    private static (ToolParam?, string?) Param(Jint.Engine js, string name, ObjectInstance p)
    {
        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_') || !name.All(c => char.IsLetterOrDigit(c) || c == '_'))
            return (null, "the name must be an identifier");
        ParamType type;
        switch (Str(p, "type"))
        {
            case "number": type = ParamType.Number; break;
            case "int": type = ParamType.Int; break;
            case "bool": type = ParamType.Bool; break;
            case "text": type = ParamType.Text; break;
            case "choice": type = ParamType.Choice; break;
            case "track": type = ParamType.Track; break;
            case "clip": type = ParamType.Clip; break;
            case "device": type = ParamType.Device; break;
            default: return (null, "make it with a helper such as number() or yesNo()");
        }
        double? min = Num(p, "min"), max = Num(p, "max");
        if (min is { } lo && max is { } hi && hi < lo) return (null, "max is below min");
        IReadOnlyList<string>? options = null;
        if (type == ParamType.Choice)
        {
            if (p.Get("options") is not ObjectInstance arr) return (null, "choice() needs a list of options");
            options = arr.GetOwnPropertyKeys().Where(k => k.IsString() && int.TryParse(k.ToString(), out _))
                .Select(k => arr.Get(k).ToString()).ToList();
            if (options.Count == 0) return (null, "choice() needs at least one option");
        }
        var def = p.Get("default");
        JsonNode? defNode = def.IsUndefined() ? null : JsonNode.Parse(new JsJson(js).Serialize(def).ToString());
        return (new ToolParam(name, type, defNode, min, max, Str(p, "unit"), options, Str(p, "description")), null);
    }

    private static string? Str(ObjectInstance o, string key) => o.Get(key) is { } v && !v.IsUndefined() && !v.IsNull() ? v.ToString() : null;

    private static double? Num(ObjectInstance o, string key) => o.Get(key) is { } v && v.IsNumber() ? v.AsNumber() : null;
}
