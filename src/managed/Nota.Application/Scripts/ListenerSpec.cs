// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a script listens to (specs/127 data-model.md § Listener, contracts/script-api.md § on):
// the event, a filter on its payload and what happens to its edits when the transport stops.
// Read from the script's on(...) calls when it is saved, for the inspector; the live handlers
// are in the script's listener session (Nota.Scripting, ScriptHost.Listeners.cs).

using System.Text.Json.Nodes;

namespace Nota.Application.Scripts;

/// <summary>On transport stop a listener's edits are put back (Restore, the default) or kept.</summary>
public enum StopMode { Restore, Keep }

public sealed record ListenerSpec(string Event, JsonObject? Filter, StopMode OnStop)
{
    /// <summary>The events a script can listen to.</summary>
    public static readonly IReadOnlyList<string> Events =
    [
        "transportStart", "transportStop", "bar", "beat", "section", "tempo", "macro", "param",
        "midiNote", "midiCc", "selection", "clipLaunch", "sceneLaunch",
    ];

    /// <summary>Every key of the filter equals the payload's (a section filter names the section).</summary>
    public static bool Matches(JsonObject? filter, JsonObject payload)
    {
        if (filter is null) return true;
        foreach (var (key, want) in filter)
        {
            string field = key == "section" ? "name" : key;
            if (!payload.TryGetPropertyValue(field, out var got)) return false;
            if (!Same(want, got)) return false;
        }
        return true;
    }

    private static bool Same(JsonNode? a, JsonNode? b)
    {
        if (a is null || b is null) return a is null && b is null;
        if (a is JsonValue va && b is JsonValue vb && va.TryGetValue<double>(out var da) && vb.TryGetValue<double>(out var db))
            return Math.Abs(da - db) < 1e-9;
        return a.ToJsonString() == b.ToJsonString();
    }
}
