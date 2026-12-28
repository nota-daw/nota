// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A script or user tool (specs/127 data-model.md § ScriptItem). The id is stable for the item's
// life (rename, export, import) and keys shortcuts, MIDI maps and trust history.

using System.Text.Json.Serialization;

namespace Nota.Scripting.Model;

public enum ScriptKind { Script, ToolPatch }

public enum ScriptOrigin { Library, Project }

/// <summary>Untrusted → Allow → Allowed ⇄ Disabled (data-model.md § States).</summary>
public enum ScriptTrustState { Untrusted, Allowed, Disabled }

public sealed class ScriptItem : Nota.Application.ISharedTool
{
    public const int MaxNameLength = 48;

    public Guid Id { get; set; } = Guid.NewGuid();
    public ScriptKind Kind { get; set; } = ScriptKind.Script;
    public string Name { get; set; } = "New script";
    public string Source { get; set; } = "";
    public ScriptOrigin Origin { get; set; } = ScriptOrigin.Library;
    public int Version { get; set; } = 1;
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Off by the user (Disabled). Trust is separate: see <see cref="ScriptTrustState"/>.</summary>
    public bool Enabled { get; set; } = true;
    public Draft? Draft { get; set; }

    /// <summary>The tool this script declares, read when it was saved; null for a plain script.</summary>
    [JsonIgnore] public ToolDeclaration? Tool { get; set; }
    /// <summary>What it listens to with on(...), read when it was saved (step 2).</summary>
    [JsonIgnore] public IReadOnlyList<Nota.Scripting.Events.ListenerSpec> Listens { get; set; } = [];
    /// <summary>Why the declaration could not be read, when it could not.</summary>
    [JsonIgnore] public string? DeclarationError { get; set; }

    public static string? CheckName(string name) =>
        string.IsNullOrWhiteSpace(name) ? "A name is needed"
        : name.Trim().Length > MaxNameLength ? $"A name is at most {MaxNameLength} characters"
        : null;
}

/// <summary>A pending AI change (FR-011a): not callable, not listening, until the user allows it.</summary>
public sealed record Draft(string Source, string By, string Request, DateTimeOffset CreatedAt);
