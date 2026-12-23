// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One user tool or script as one file (specs/127 T135, FR-032): .notatool, the tool's
// metadata and source in one JSON object, the counterpart of a .notadevice
// (contracts/device-file.md). Reading never runs anything: an imported item is untrusted.

using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application.Localization;
using Nota.Scripting.Model;

namespace Nota.Scripting.Library;

public static class ScriptExchange
{
    public const string Extension = ".notatool";
    public const int FormatVersion = 1;
    private const string Format = "nota.tool";

    public static string ToJson(ScriptItem item) => new JsonObject
    {
        ["format"] = Format,
        ["formatVersion"] = FormatVersion,
        ["id"] = item.Id.ToString(),
        ["kind"] = item.Kind == ScriptKind.ToolPatch ? "toolPatch" : "script",
        ["name"] = item.Name,
        ["author"] = item.Author,
        ["version"] = item.Version,
        ["description"] = item.Description,
        ["source"] = item.Source,
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    /// <summary>A tool file's item (a library item, off until allowed), or why it is not one.</summary>
    public static (ScriptItem? Item, string? Error) Read(string json)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return (null, Loc.T("library.tool.not_tool")); }
        if (o is null || JsonText.Of(o, "format") != Format) return (null, Loc.T("library.tool.not_tool"));
        int version = o["formatVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;
        if (version < 1 || version > FormatVersion) return (null, Loc.F("library.device.version", version, FormatVersion));
        if (!Guid.TryParse(JsonText.Of(o, "id"), out var id) || id == Guid.Empty) return (null, Loc.T("library.tool.not_tool"));
        var kind = JsonText.Of(o, "kind") switch { "script" => ScriptKind.Script, "toolPatch" => ScriptKind.ToolPatch, _ => (ScriptKind?)null };
        if (kind is null) return (null, Loc.T("library.tool.not_tool"));
        string source = JsonText.Of(o, "source") ?? "";
        if (source.Length == 0) return (null, Loc.T("library.device.no_source"));
        string name = (JsonText.Of(o, "name") ?? "").Trim();
        if (ScriptItem.CheckName(name) is not null) name = name.Length == 0 ? "Imported tool" : name[..ScriptItem.MaxNameLength];
        int itemVersion = o["version"] is JsonValue iv && iv.TryGetValue<int>(out var ivn) ? ivn : 1;
        return (new ScriptItem
        {
            Id = id, Kind = kind.Value, Name = name, Source = source, Version = itemVersion,
            Author = JsonText.Of(o, "author") ?? "", Description = JsonText.Of(o, "description") ?? "",
            Origin = ScriptOrigin.Library,
        }, null);
    }
}
