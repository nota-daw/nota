// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A custom device's card layout from its source (specs/127 T131): a patch's `card`, or the card
// a script declares in device({ card: { … } }), read as Nota.Application's CardSections.

using System.Text.Json.Nodes;
using Acornima;
using Acornima.Ast;
using Nota.Application;
using Nota.Application.Patches;
using Nota.Scripting.Patches;

namespace Nota.Scripting.Devices;

public static class CustomCardLayout
{
    /// <summary>The sections a device's source lays its card out in; null when it sets none.</summary>
    public static IReadOnlyList<CustomCardSection>? Read(string? source)
    {
        if (source is null) return null;
        return CardSections.Read(Json(source));
    }

    /// <summary>The card a device's source sets, as JSON; null when it sets none.</summary>
    public static JsonNode? Json(string? source) =>
        source is null ? null : (PatchDocument.Looks(source) ? PatchDocument.Parse(source).Doc?.Card : ScriptCard(source)) as JsonObject;   // card: 42 is no card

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
                if (p is Property { Key: Identifier { Name: "card" } or StringLiteral { Value: "card" }, Value: var value }) return Json(value);   // card: or "card":
        }
        return null;
    }

    private static JsonNode? Json(Node node) => node switch
    {
        ObjectExpression o => Object(o),
        ArrayExpression a => new JsonArray(a.Elements.Select(e => e is null ? null : Json(e)).ToArray()),
        StringLiteral s => JsonValue.Create(s.Value),
        NumericLiteral n => JsonValue.Create(n.Value),
        BooleanLiteral b => JsonValue.Create(b.Value),
        UnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral n } => JsonValue.Create(-n.Value),
        _ => null,
    };

    // An object literal: a key written twice keeps its last value, as JavaScript does.
    private static JsonObject Object(ObjectExpression o)
    {
        var obj = new JsonObject();
        foreach (var p in o.Properties.OfType<Property>())
            if ((p.Key switch { Identifier i => i.Name, StringLiteral s => s.Value, _ => null }) is { } key)
                obj[key] = Json(p.Value);
        return obj;
    }
}
