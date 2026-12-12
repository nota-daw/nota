// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The patch document (specs/127 T069, contracts/patch-format.md): format "nota.patch", version
// 1, blocks, wires and layout. The JSON is kept as read, so keys this version does not know (a
// device patch's card, a later version's fields) survive a round-trip; the typed members read
// and write through it. A tool patch is an item's source text (ScriptItem.Kind = ToolPatch).

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nota.Scripting.Patches;

public sealed record PatchBlock(string Id, string Type, JsonObject Params);

public sealed record PatchWire(string FromBlock, string FromPort, string ToBlock, string ToPort)
{
    public string From => FromBlock + "." + FromPort;
    public string To => ToBlock + "." + ToPort;

    public static PatchWire? Parse(string from, string to)
    {
        int a = from.LastIndexOf('.'), b = to.LastIndexOf('.');
        if (a <= 0 || b <= 0 || a == from.Length - 1 || b == to.Length - 1) return null;
        return new PatchWire(from[..a], from[(a + 1)..], to[..b], to[(b + 1)..]);
    }
}

public sealed class PatchDocument
{
    public const string Format = "nota.patch";
    public const int FormatVersion = 1;
    public const int MaxBlocks = 512, MaxWires = 2048;   // research R12

    private readonly JsonObject _root;

    public PatchDocument(string kind = "tool", string name = "New patch")
    {
        _root = new JsonObject
        {
            ["format"] = Format,
            ["formatVersion"] = FormatVersion,
            ["kind"] = kind,
            ["meta"] = new JsonObject { ["name"] = name, ["description"] = "" },
            ["blocks"] = new JsonArray(),
            ["wires"] = new JsonArray(),
            ["layout"] = new JsonObject(),
        };
    }

    private PatchDocument(JsonObject root) => _root = root;

    /// <summary>Read a document; null and a reason when it is not one.</summary>
    public static (PatchDocument? Doc, string? Error) Parse(string json)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(json); }
        catch (JsonException e) { return (null, "The patch is not JSON: " + e.Message); }
        if (node is not JsonObject root || (string?)root["format"] != Format) return (null, "Not a patch (format \"nota.patch\")");
        int version = root["formatVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;
        if (version < 1 || version > FormatVersion) return (null, $"Patch format version {version} is not supported (this Nota reads 1–{FormatVersion})");
        root["blocks"] ??= new JsonArray();
        root["wires"] ??= new JsonArray();
        root["layout"] ??= new JsonObject();
        root["meta"] ??= new JsonObject();
        return (new PatchDocument(root), null);
    }

    public static bool Looks(string text) => text.TrimStart().StartsWith('{') && text.Contains("\"nota.patch\"", StringComparison.Ordinal);

    public string Kind => (string?)_root["kind"] ?? "tool";

    public string Name
    {
        get => (string?)_root["meta"]?["name"] ?? "";
        set => Meta["name"] = value;
    }

    public string Description
    {
        get => (string?)_root["meta"]?["description"] ?? "";
        set => Meta["description"] = value;
    }

    private JsonObject Meta => (JsonObject)_root["meta"]!;
    private JsonArray BlocksJson => (JsonArray)_root["blocks"]!;
    private JsonArray WiresJson => (JsonArray)_root["wires"]!;
    private JsonObject LayoutJson => (JsonObject)_root["layout"]!;

    public IReadOnlyList<PatchBlock> Blocks => BlocksJson.OfType<JsonObject>()
        .Select(b => new PatchBlock((string?)b["id"] ?? "", (string?)b["type"] ?? "", b["params"] as JsonObject ?? []))
        .ToList();

    public IReadOnlyList<PatchWire> Wires => WiresJson.OfType<JsonObject>()
        .Select(w => PatchWire.Parse((string?)w["from"] ?? "", (string?)w["to"] ?? ""))
        .OfType<PatchWire>()
        .ToList();

    public PatchBlock? Block(string id) => Blocks.FirstOrDefault(b => b.Id == id);

    /// <summary>A fresh block id: the type's last word and a number ("mute2").</summary>
    public string NewId(string type)
    {
        string stem = new string(type[(type.LastIndexOf('.') + 1)..].Where(char.IsLetterOrDigit).ToArray());
        if (stem.Length == 0) stem = "b";
        var used = Blocks.Select(b => b.Id).ToHashSet();
        for (int i = 1; ; i++)
            if (!used.Contains(stem + i)) return stem + i;
    }

    public PatchBlock AddBlock(string type, double x, double y, JsonObject? parameters = null, string? id = null)
    {
        id ??= NewId(type);
        var json = new JsonObject { ["id"] = id, ["type"] = type };
        if (parameters is { Count: > 0 }) json["params"] = parameters.DeepClone();
        BlocksJson.Add(json);
        SetPosition(id, x, y);
        return new PatchBlock(id, type, parameters ?? []);
    }

    /// <summary>Remove a block, its wires and its place.</summary>
    public void RemoveBlock(string id)
    {
        foreach (var b in BlocksJson.OfType<JsonObject>().Where(b => (string?)b["id"] == id).ToList()) BlocksJson.Remove(b);
        foreach (var w in WiresJson.OfType<JsonObject>().Where(w => Ends(w, id)).ToList()) WiresJson.Remove(w);
        LayoutJson.Remove(id);
    }

    private static bool Ends(JsonObject w, string id) =>
        ((string?)w["from"])?.StartsWith(id + ".", StringComparison.Ordinal) == true
        || ((string?)w["to"])?.StartsWith(id + ".", StringComparison.Ordinal) == true;

    public void SetParam(string blockId, string name, JsonNode? value)
    {
        var b = BlocksJson.OfType<JsonObject>().FirstOrDefault(b => (string?)b["id"] == blockId);
        if (b is null) return;
        var ps = b["params"] as JsonObject;
        if (ps is null) b["params"] = ps = new JsonObject();
        if (value is null) ps.Remove(name);
        else ps[name] = value.DeepClone();
    }

    public void AddWire(PatchWire w) => WiresJson.Add(new JsonObject { ["from"] = w.From, ["to"] = w.To });

    public void RemoveWire(PatchWire w)
    {
        foreach (var j in WiresJson.OfType<JsonObject>().Where(j => (string?)j["from"] == w.From && (string?)j["to"] == w.To).ToList())
            WiresJson.Remove(j);
    }

    public (double X, double Y) Position(string id) =>
        LayoutJson[id] is JsonArray { Count: >= 2 } a && a[0] is JsonValue x && a[1] is JsonValue y
            ? (x.GetValue<double>(), y.GetValue<double>()) : (0, 0);

    public void SetPosition(string id, double x, double y) => LayoutJson[id] = new JsonArray(Math.Round(x), Math.Round(y));

    public string ToJson() => _root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    public PatchDocument Clone() => new((JsonObject)_root.DeepClone());
}
