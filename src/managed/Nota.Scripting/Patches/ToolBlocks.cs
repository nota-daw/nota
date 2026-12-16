// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The boxes a tool patch is made of (specs/127 T070, contracts/patch-format.md § Kinds): events
// (event.*), every operation in the catalogue (op.<name>, its schema's properties as inputs),
// the user's tools (user.<slug>), logic (logic.*), values (value.*) and lists (list.*). Ports are
// `event` (control flow, drawn dashed) or `value` (data, solid), and a value port carries a
// type so the editor can refuse a wire that cannot work (FR-017). Built per catalogue: the
// operations and user tools change as the app and the user's library do.

using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Mcp;
using Nota.Mcp.Assistant;

namespace Nota.Scripting.Patches;

public enum PortKind { Event, Value }

/// <summary>What a value port holds; Any meets everything, Number and Int meet each other.</summary>
public enum ValueType { Any, Number, Int, Bool, Text, List }

public enum BlockFamily { Event, Operation, Logic, Value }

public sealed record PortDef(
    string Name,
    string Label,
    PortKind Kind,
    ValueType Type = ValueType.Any,
    JsonNode? Default = null,
    bool Required = false,
    bool InlineOnly = false,
    string? Description = null,
    IReadOnlyList<string>? Choices = null,
    string? Signal = null);   // a device patch port's kind, said in its tooltip: audio, control, note

public sealed record BlockDef(
    string Type,
    string Title,
    string Group,
    BlockFamily Family,
    string Description,
    IReadOnlyList<PortDef> Inputs,
    IReadOnlyList<PortDef> Outputs,
    Safety Safety = Safety.Read,
    string? Tool = null,
    string? Event = null)
{
    public PortDef? Input(string name) => Inputs.FirstOrDefault(p => p.Name == name);
    public PortDef? Output(string name) => Outputs.FirstOrDefault(p => p.Name == name);
}

public sealed class ToolBlocks
{
    public const string Events = "Events", Operations = "Operations", YourTools = "Your tools", Logic = "Logic and values";

    private readonly Dictionary<string, BlockDef> _byType;

    public IReadOnlyList<BlockDef> All { get; }

    public BlockDef? Find(string type) => _byType.GetValueOrDefault(type);

    public ToolBlocks(ToolCatalog? catalog)
    {
        var all = new List<BlockDef>();
        all.AddRange(EventBlocks());
        if (catalog is not null)
        {
            foreach (var t in catalog.All.OrderBy(t => t.Name, StringComparer.Ordinal))
                all.Add(Operation("op." + t.Name, Human(t.Name), Operations, t.Description, t.SchemaJson, t.Safety, t.Name));
            foreach (var t in catalog.User.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                string slug = t.Name.StartsWith("user_", StringComparison.Ordinal) ? t.Name[5..] : t.Name;
                all.Add(Operation("user." + slug, Human(slug), YourTools, t.Description, t.SchemaJson, t.Safety, t.Name));
            }
        }
        all.AddRange(LogicBlocks());
        All = all;
        _byType = all.GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>Can an output of this kind and type feed that input?  Null when it can; the
    /// reason when it cannot (shown as the editor's refusal).</summary>
    public static string? Refuse(PortDef from, PortDef to)
    {
        if (to.InlineOnly) return $"{to.Label} is set on the box, not by a wire";
        if (from.Kind != to.Kind)
            return from.Kind == PortKind.Event
                ? $"{from.Label} is an event: it can only start a box (a Run input), not give it a value"
                : $"{to.Label} starts the box: wire an event to it, not a value";
        if (from.Kind == PortKind.Event) return null;
        if (from.Type == ValueType.Any || to.Type == ValueType.Any || from.Type == to.Type) return null;
        if (from.Type is ValueType.Number or ValueType.Int && to.Type is ValueType.Number or ValueType.Int) return null;
        if (from.Type == ValueType.Bool && to.Type is ValueType.Number or ValueType.Int) return null;
        return $"{to.Label} takes {Word(to.Type)}, {from.Label} gives {Word(from.Type)}";
    }

    /// <summary>An operation's box title: set_track_mute → "Set track mute".</summary>
    public static string Human(string name)
    {
        string s = name.Replace('_', ' ').Trim();
        return s.Length == 0 ? name : char.ToUpperInvariant(s[0]) + s[1..];
    }

    public static string Word(ValueType t) => t switch
    {
        ValueType.Number => "a number",
        ValueType.Int => "a whole number",
        ValueType.Bool => "yes or no",
        ValueType.Text => "text",
        ValueType.List => "a list",
        _ => "anything",
    };

    // ---- events ---------------------------------------------------------------------------------

    private static readonly PortDef Fired = new("fired", "Fired", PortKind.Event);
    private static readonly PortDef Run = new("run", "Run", PortKind.Event);
    private static readonly PortDef Done = new("done", "Done", PortKind.Event);

    private static PortDef V(string name, string label, ValueType type = ValueType.Any) => new(name, label, PortKind.Value, type);

    private static PortDef In(string name, string label, ValueType type, JsonNode? def = null, bool required = false) =>
        new(name, label, PortKind.Value, type, def, required);

    private static PortDef Filter(string name, string label, ValueType type) =>
        new(name, label, PortKind.Value, type, InlineOnly: true, Description: "Only when it is this (empty: any)");

    private static readonly PortDef OnStop = new("onStop", "On stop", PortKind.Value, ValueType.Text, "restore", InlineOnly: true,
        Description: "Restore puts back what this listener moved when playback stops; Keep leaves it", Choices: ["restore", "keep"]);

    private static BlockDef Ev(string ev, string title, string description, PortDef[] filters, params PortDef[] values) =>
        new("event." + ev, title, Events, BlockFamily.Event, description, [.. filters, OnStop], [Fired, .. values], Event: ev);

    private static IEnumerable<BlockDef> EventBlocks()
    {
        yield return new BlockDef("event.run", "On run", Events, BlockFamily.Event,
            "When the tool is run: from the palette, a key, MIDI, a script or the Assistant", [], [Fired]);
        yield return Ev("transportStart", "On transport start", "When playback starts", [], V("beat", "Beat", ValueType.Number));
        yield return Ev("transportStop", "On transport stop", "When playback stops", [], V("beat", "Beat", ValueType.Number));
        yield return Ev("bar", "On bar start", "At the start of every bar while playing", [],
            V("bar", "Bar", ValueType.Int), V("beat", "Beat", ValueType.Int));
        yield return Ev("beat", "On beat", "On every beat while playing", [], V("bar", "Bar", ValueType.Int), V("beat", "Beat", ValueType.Int));
        yield return Ev("section", "On section start", "When playback enters or leaves a section",
            [Filter("section", "Section", ValueType.Text)],
            V("name", "Name", ValueType.Text), V("index", "Index", ValueType.Int), V("entering", "Entering", ValueType.Bool));
        yield return Ev("tempo", "On tempo change", "When the tempo changes", [], V("bpm", "BPM", ValueType.Number));
        yield return Ev("macro", "On macro change", "When a rack macro moves",
            [Filter("track", "Track", ValueType.Int), Filter("param", "Macro", ValueType.Int)],
            V("track", "Track", ValueType.Int), V("param", "Macro", ValueType.Int), V("value", "Value", ValueType.Number));
        yield return Ev("param", "On parameter change", "When a device parameter moves",
            [Filter("track", "Track", ValueType.Int), Filter("device", "Device", ValueType.Int), Filter("param", "Parameter", ValueType.Int)],
            V("track", "Track", ValueType.Int), V("device", "Device", ValueType.Int), V("param", "Parameter", ValueType.Int),
            V("value", "Value", ValueType.Number));
        yield return Ev("midiNote", "On note in", "When a MIDI note comes in", [Filter("pitch", "Pitch", ValueType.Int)],
            V("pitch", "Pitch", ValueType.Int), V("velocity", "Velocity", ValueType.Int), V("channel", "Channel", ValueType.Int),
            V("on", "On", ValueType.Bool), V("track", "Track", ValueType.Int));
        yield return Ev("midiCc", "On CC in", "When a MIDI CC comes in", [Filter("cc", "CC", ValueType.Int)],
            V("cc", "CC", ValueType.Int), V("value", "Value", ValueType.Int), V("channel", "Channel", ValueType.Int), V("track", "Track", ValueType.Int));
        yield return Ev("selection", "On selection change", "When the selected tracks or clips change", [],
            V("tracks", "Tracks", ValueType.List), V("clips", "Clips", ValueType.List));
        yield return Ev("clipLaunch", "On clip launch", "When a Session clip is launched", [],
            V("track", "Track", ValueType.Int), V("scene", "Scene", ValueType.Int));
        yield return Ev("sceneLaunch", "On scene launch", "When a Session scene is launched", [], V("scene", "Scene", ValueType.Int));
    }

    // ---- operations -------------------------------------------------------------------------------

    private static BlockDef Operation(string type, string title, string group, string description, string schemaJson, Safety safety, string tool)
    {
        var inputs = new List<PortDef> { Run };
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            var required = doc.RootElement.TryGetProperty("required", out var r) && r.ValueKind == JsonValueKind.Array
                ? r.EnumerateArray().Select(e => e.GetString()).ToHashSet() : [];
            if (doc.RootElement.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
                foreach (var p in props.EnumerateObject())
                {
                    var t = TypeOf(p.Value);
                    JsonNode? def = p.Value.TryGetProperty("default", out var d) ? JsonNode.Parse(d.GetRawText()) : null;
                    string? desc = p.Value.TryGetProperty("description", out var ds) && ds.ValueKind == JsonValueKind.String ? ds.GetString() : null;
                    List<string>? choices = p.Value.TryGetProperty("enum", out var en) && en.ValueKind == JsonValueKind.Array
                        ? en.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList() : null;
                    inputs.Add(new PortDef(p.Name, Label(p.Name), PortKind.Value, t, def, required.Contains(p.Name), false, desc, choices));
                }
        }
        catch (JsonException) { }
        return new BlockDef(type, title, group, BlockFamily.Operation, description, inputs,
            [Done, V("result", "Result")], safety, tool);
    }

    private static ValueType TypeOf(JsonElement schema)
    {
        if (!schema.TryGetProperty("type", out var t)) return ValueType.Any;
        string? word = t.ValueKind == JsonValueKind.String ? t.GetString()
            : t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(e => e.GetString()).FirstOrDefault(s => s != "null") : null;
        return word switch
        {
            "number" => ValueType.Number,
            "integer" => ValueType.Int,
            "boolean" => ValueType.Bool,
            "string" => ValueType.Text,
            "array" => ValueType.List,
            _ => ValueType.Any,
        };
    }

    /// <summary>"trackId" → "Track id", "returnBus" → "Return bus".</summary>
    public static string Label(string name)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in name)
        {
            if (char.IsUpper(c) && sb.Length > 0) sb.Append(' ').Append(char.ToLowerInvariant(c));
            else if (c == '_') sb.Append(' ');
            else sb.Append(sb.Length == 0 ? char.ToUpperInvariant(c) : c);
        }
        return sb.ToString();
    }

    // ---- logic, values and lists ------------------------------------------------------------------

    public static readonly IReadOnlyList<string> MathOps = ["+", "−", "×", "÷", "mod", "min", "max", "power"];
    public static readonly IReadOnlyList<string> CompareOps = ["=", "≠", "<", "≤", ">", "≥"];
    public static readonly IReadOnlyList<string> IfOps = ["is yes", "=", "≠", "<", "≤", ">", "≥"];

    private static PortDef Op(IReadOnlyList<string> ops, string def) =>
        new("op", "Op", PortKind.Value, ValueType.Text, def, InlineOnly: true, Choices: ops);

    private static IEnumerable<BlockDef> LogicBlocks()
    {
        BlockDef L(string type, string title, string desc, PortDef[] ins, PortDef[] outs) =>
            new(type, title, Logic, BlockFamily.Logic, desc, ins, outs);
        BlockDef Val(string type, string title, string desc, PortDef[] ins, PortDef[] outs) =>
            new(type, title, Logic, BlockFamily.Value, desc, ins, outs);

        yield return L("logic.if", "If", "Go on through Yes or No by a test of the value",
            [Run, In("value", "Value", ValueType.Any), Op(IfOps, "is yes"), In("than", "Than", ValueType.Any, 0)],
            [new("yes", "Yes", PortKind.Event), new("no", "No", PortKind.Event)]);
        yield return L("logic.forEach", "For each", "Run Each once for every item of a list, then Done",
            [Run, In("list", "List", ValueType.List, required: true)],
            [new("each", "Each", PortKind.Event), V("item", "Item"), V("index", "Index", ValueType.Int), Done]);
        yield return L("logic.repeat", "Repeat", "Run Each a number of times, then Done",
            [Run, In("times", "Times", ValueType.Int, 4)],
            [new("each", "Each", PortKind.Event), V("index", "Index", ValueType.Int), Done]);
        yield return L("logic.print", "Print", "Write the value to the console",
            [Run, In("value", "Value", ValueType.Any, "")], [Done]);
        yield return L("logic.math", "Math", "Two numbers into one",
            [In("a", "A", ValueType.Number, 0), Op(MathOps, "+"), In("b", "B", ValueType.Number, 0)], [V("out", "Out", ValueType.Number)]);
        yield return L("logic.compare", "Compare", "Yes when the test holds",
            [In("a", "A", ValueType.Any, 0), Op(CompareOps, "="), In("b", "B", ValueType.Any, 0)], [V("out", "Out", ValueType.Bool)]);
        yield return L("logic.and", "And", "Yes when both are", [In("a", "A", ValueType.Bool, false), In("b", "B", ValueType.Bool, false)],
            [V("out", "Out", ValueType.Bool)]);
        yield return L("logic.or", "Or", "Yes when either is", [In("a", "A", ValueType.Bool, false), In("b", "B", ValueType.Bool, false)],
            [V("out", "Out", ValueType.Bool)]);
        yield return L("logic.not", "Not", "Yes when it is not", [In("a", "A", ValueType.Bool, false)], [V("out", "Out", ValueType.Bool)]);

        yield return Val("value.number", "Number", "A number", [new("value", "Value", PortKind.Value, ValueType.Number, 0, InlineOnly: true)],
            [V("out", "Out", ValueType.Number)]);
        yield return Val("value.text", "Text", "A piece of text", [new("value", "Value", PortKind.Value, ValueType.Text, "", InlineOnly: true)],
            [V("out", "Out", ValueType.Text)]);
        yield return Val("value.yesNo", "Yes or no", "On or off", [new("value", "Value", PortKind.Value, ValueType.Bool, true, InlineOnly: true)],
            [V("out", "Out", ValueType.Bool)]);
        yield return Val("value.track", "Track", "A track, by its id", [new("value", "Track", PortKind.Value, ValueType.Int, 1, InlineOnly: true)],
            [V("out", "Out", ValueType.Int)]);
        yield return Val("value.random", "Random", "A random number between Min and Max, new each time it is read",
            [In("min", "Min", ValueType.Number, 0), In("max", "Max", ValueType.Number, 1)], [V("out", "Out", ValueType.Number)]);
        yield return Val("value.param", "Tool parameter", "A parameter of the tool, set in the palette's form when it runs",
        [
            new("name", "Name", PortKind.Value, ValueType.Text, "amount", InlineOnly: true),
            new("kind", "Kind", PortKind.Value, ValueType.Text, "number", InlineOnly: true, Choices: ["number", "int", "yesNo", "text", "track"]),
            new("min", "Min", PortKind.Value, ValueType.Number, 0, InlineOnly: true),
            new("max", "Max", PortKind.Value, ValueType.Number, 1, InlineOnly: true),
            new("default", "Default", PortKind.Value, ValueType.Any, 0, InlineOnly: true),
        ], [V("out", "Out")]);
        yield return Val("value.get", "Get field", "A field of a result: \"tracks\", \"tracks.0.id\"",
            [In("from", "From", ValueType.Any, required: true), new("path", "Path", PortKind.Value, ValueType.Text, "", InlineOnly: true)],
            [V("out", "Out")]);
        yield return Val("list.make", "List", "A list of up to four values",
            [In("a", "A", ValueType.Any), In("b", "B", ValueType.Any), In("c", "C", ValueType.Any), In("d", "D", ValueType.Any)],
            [V("out", "Out", ValueType.List)]);
        yield return Val("list.range", "Range", "The numbers 0, 1, … up to Count − 1", [In("count", "Count", ValueType.Int, 4)],
            [V("out", "Out", ValueType.List)]);
        yield return Val("list.length", "Length", "How many items a list has", [In("list", "List", ValueType.List, required: true)],
            [V("out", "Out", ValueType.Int)]);
        yield return Val("list.get", "Item", "The item at an index (from 0)",
            [In("list", "List", ValueType.List, required: true), In("index", "Index", ValueType.Int, 0)], [V("out", "Out")]);
    }
}
