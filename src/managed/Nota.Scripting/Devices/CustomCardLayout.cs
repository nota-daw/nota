// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A custom device's card layout (specs/127 T131, contracts/patch-format.md § card): sections,
// each with a title and the parameters whose knobs it holds, in order. A patch carries it as
// its `card`; a script declares the same structure in device({ card: { … } }). The card puts
// every parameter no section names after the sections, so none is ever hidden.

using System.Text.Json.Nodes;
using Acornima;
using Acornima.Ast;
using Nota.Application;
using Nota.Scripting.Patches;

namespace Nota.Scripting.Devices;

public static class CustomCardLayout
{
    /// <summary>The sections a device's source lays its card out in; null when it sets none.</summary>
    public static IReadOnlyList<CustomCardSection>? Read(string? source)
    {
        if (source is null) return null;
        JsonNode? card = PatchDocument.Looks(source) ? PatchDocument.Parse(source).Doc?.Card : ScriptCard(source);
        if (card?["sections"] is not JsonArray sections) return null;
        var list = new List<CustomCardSection>();
        foreach (var s in sections.OfType<JsonObject>())
        {
            var ps = (s["controls"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Where(c => (string?)c["type"] is null or "knob")
                .Select(c => (string?)c["param"])
                .OfType<string>()
                .ToList();
            list.Add(new CustomCardSection((string?)s["title"] ?? "", ps));
        }
        return list.Count > 0 ? list : null;
    }

    /// <summary>The card a patch carries for these sections. What the layout does not edit is
    /// kept from <paramref name="previous"/>: the card's other keys, and in the section at the same
    /// place its size and position, its controls other than knobs and a knob's own keys.</summary>
    public static JsonObject Card(IReadOnlyList<CustomCardSection> sections, JsonObject? previous = null)
    {
        var card = (JsonObject?)previous?.DeepClone() ?? new JsonObject();
        var old = card["sections"] as JsonArray ?? [];
        var list = new JsonArray();
        for (int i = 0; i < sections.Count; i++)
        {
            var section = i < old.Count && old[i] is JsonObject o ? (JsonObject)o.DeepClone() : new JsonObject();
            var controls = section["controls"] as JsonArray ?? [];
            var knobs = controls.OfType<JsonObject>()
                .Where(c => (string?)c["type"] is null or "knob" && (string?)c["param"] is not null)
                .GroupBy(c => (string)c["param"]!)
                .ToDictionary(g => g.Key, g => g.First());
            var others = controls.OfType<JsonObject>().Where(c => !((string?)c["type"] is null or "knob")).Select(c => c.DeepClone());
            section["title"] = sections[i].Title;
            section["controls"] = new JsonArray(others.Concat(sections[i].Params.Select(p =>
                knobs.TryGetValue(p, out var k) ? k.DeepClone() : new JsonObject { ["type"] = "knob", ["param"] = p })).ToArray());
            list.Add(section);
        }
        card["sections"] = list;
        return card;
    }

    // A script's card: the literal in device({ card: … }) read as JSON (objects, lists, text,
    // numbers and true/false); anything else in it reads as nothing.
    private static JsonNode? ScriptCard(string source)
    {
        Module module;
        try { module = new Parser(new ParserOptions { Tolerant = true }).ParseModule(source); }
        catch (ParseErrorException) { return null; }
        foreach (var statement in module.Body)
        {
            if (statement is not ExportDefaultDeclaration { Declaration: CallExpression { Arguments: [ObjectExpression device] } }) continue;
            foreach (var p in device.Properties)
                if (p is Property { Key: Identifier { Name: "card" }, Value: var value }) return Json(value);
        }
        return null;
    }

    private static JsonNode? Json(Node node) => node switch
    {
        ObjectExpression o => new JsonObject(o.Properties.OfType<Property>()
            .Select(p => (Key: p.Key switch { Identifier i => i.Name, StringLiteral s => s.Value, _ => null }, p.Value))
            .Where(p => p.Key is not null)
            .Select(p => KeyValuePair.Create(p.Key!, Json(p.Value)))),
        ArrayExpression a => new JsonArray(a.Elements.Select(e => e is null ? null : Json(e)).ToArray()),
        StringLiteral s => JsonValue.Create(s.Value),
        NumericLiteral n => JsonValue.Create(n.Value),
        BooleanLiteral b => JsonValue.Create(b.Value),
        UnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral n } => JsonValue.Create(-n.Value),
        _ => null,
    };
}
