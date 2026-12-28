// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The patch document (specs/127 T069, contracts/patch-format.md): format "nota.patch", version
// 1, blocks, wires and layout. The JSON is kept as read, so keys this version does not know (a
// device patch's card, a later version's fields) survive a round-trip; the typed members read
// and write through it. A tool patch is an item's source text (ScriptItem.Kind = ToolPatch).

using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application.Localization;

namespace Nota.Application.Patches;

public sealed record PatchBlock(string Id, string Type, JsonObject Params)
{
    // Device patches (contracts/patch-format.md): a formula box's inlets, outlets and text, and
    // the source a script box holds. Empty on every other block.
    public IReadOnlyList<string> Inputs { get; init; } = [];
    public IReadOnlyList<string> Outputs { get; init; } = [];
    public string Formula { get; init; } = "";
    public string Source { get; init; } = "";
}

/// <summary>A device patch's parameter (contracts/patch-format.md § params).</summary>
public sealed record PatchParam(string Id, string Name, double Min, double Max, double Default, string Unit, string Curve,
    IReadOnlyList<string> Choices);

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

    public PatchDocument(string kind = "tool", string? name = null)
    {
        name ??= Loc.T("patch.new_name");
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
        catch (JsonException e) { return (null, Loc.F("patch.error.not_json", e.Message)); }
        if (node is not JsonObject root || (string?)root["format"] != Format) return (null, Loc.T("patch.error.not_patch"));
        int version = root["formatVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;
        if (version < 1 || version > FormatVersion) return (null, Loc.F("patch.error.version", version, FormatVersion));
        // Wrong shapes are refused here, with a reason, rather than failing later in a cast.
        foreach (var (key, list) in new[] { ("blocks", true), ("wires", true), ("params", true), ("layout", false), ("meta", false), ("card", false) })
            if (root[key] is { } part && (list ? part is not JsonArray : part is not JsonObject))
                return (null, list ? Loc.F("patch.error.not_list", key) : Loc.F("patch.error.not_object", key));
        root["blocks"] ??= new JsonArray();
        root["wires"] ??= new JsonArray();
        root["layout"] ??= new JsonObject();
        root["meta"] ??= new JsonObject();
        return (new PatchDocument(root), null);
    }

    public static bool Looks(string text) => text.TrimStart().StartsWith('{') && text.Contains("\"nota.patch\"", StringComparison.Ordinal);

    public string Kind => (string?)_root["kind"] ?? "tool";

    /// <summary>An instrument patch's voice count, when it sets one.</summary>
    public int? Voices
    {
        get => _root["voices"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : null;
        set
        {
            if (value is null) _root.Remove("voices");
            else _root["voices"] = value.Value;
        }
    }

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
        .Select(b => new PatchBlock((string?)b["id"] ?? "", (string?)b["type"] ?? "", b["params"] as JsonObject ?? [])
        {
            Inputs = Names(b["inputs"]),
            Outputs = Names(b["outputs"]),
            Formula = (string?)b["formula"] ?? "",
            Source = (string?)b["source"] ?? "",
        })
        .ToList();

    private static IReadOnlyList<string> Names(JsonNode? node) =>
        node is JsonArray a ? a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "").ToList() : [];

    /// <summary>A device patch's parameters, in order.</summary>
    public IReadOnlyList<PatchParam> Params => _root["params"] is JsonArray ps
        ? ps.OfType<JsonObject>().Select(p => new PatchParam((string?)p["id"] ?? "", (string?)p["name"] ?? (string?)p["id"] ?? "",
            Num(p["min"], 0), Num(p["max"], 1), Num(p["default"], 0), (string?)p["unit"] ?? "", (string?)p["curve"] ?? "linear",
            Names(p["choices"]))).ToList()
        : [];

    private static double Num(JsonNode? n, double fallback) =>
        n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : fallback;

    /// <summary>Replace the device parameters.</summary>
    public void SetParams(IEnumerable<PatchParam> ps)
    {
        var a = new JsonArray();
        foreach (var p in ps)
        {
            var o = new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["min"] = p.Min, ["max"] = p.Max, ["default"] = p.Default };
            if (p.Unit.Length > 0) o["unit"] = p.Unit;
            if (p.Curve != "linear") o["curve"] = p.Curve;
            if (p.Choices.Count > 0) o["choices"] = new JsonArray(p.Choices.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray());
            a.Add(o);
        }
        _root["params"] = a;
    }

    /// <summary>Set a formula box's inlets, outlets and text, or a script box's source.</summary>
    public void SetFormula(string blockId, IEnumerable<string> inputs, IEnumerable<string> outputs, string formula)
    {
        if (Find(blockId) is not { } b) return;
        b["inputs"] = new JsonArray(inputs.Select(n => (JsonNode)JsonValue.Create(n)!).ToArray());
        b["outputs"] = new JsonArray(outputs.Select(n => (JsonNode)JsonValue.Create(n)!).ToArray());
        b["formula"] = formula;
    }

    public void SetSource(string blockId, string source)
    {
        if (Find(blockId) is { } b) b["source"] = source;
    }

    /// <summary>The card layout a device patch carries (the same structure as a script's card), or null.</summary>
    public JsonObject? Card
    {
        get => _root["card"] as JsonObject;
        set
        {
            if (value is null) _root.Remove("card");
            else _root["card"] = value.DeepClone();
        }
    }

    private JsonObject? Find(string id) => BlocksJson.OfType<JsonObject>().FirstOrDefault(b => (string?)b["id"] == id);

    public IReadOnlyList<PatchWire> Wires => WiresJson.OfType<JsonObject>()
        .Select(w => PatchWire.Parse((string?)w["from"] ?? "", (string?)w["to"] ?? ""))
        .OfType<PatchWire>()
        .ToList();

    public PatchBlock? Block(string id) => Blocks.FirstOrDefault(b => b.Id == id);

    /// <summary>How many wires the patch has, without reading them.</summary>
    public int WireCount => WiresJson.Count;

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
