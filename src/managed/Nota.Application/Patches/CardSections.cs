// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A custom device's card layout (specs/127 T131, contracts/patch-format.md § card): sections,
// each with a title and the parameters whose knobs it holds, in order. A patch carries it as
// its `card`; a script declares the same structure in device({ card: { … } }) (Nota.Scripting
// reads that). The card puts every parameter no section names after the sections.

using System.Text.Json.Nodes;

namespace Nota.Application.Patches;

public static class CardSections
{
    /// <summary>The sections a card holds; null when it has none.</summary>
    public static IReadOnlyList<CustomCardSection>? Read(JsonNode? card)
    {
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
}
