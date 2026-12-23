// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A skill (specs/143 part B): Markdown reference material with a front-matter header, built in
// (the device skills, embedded next to their profiles) or installed from the skill registry.

namespace Nota.Mcp.Skills;

public enum SkillOrigin { Builtin, Installed }

/// <summary>A built-in device a skill is written for: its family (audio, midi, instrument), kind
/// and the profile version its names were checked against.</summary>
public sealed record DeviceTarget(string Family, int Kind, int Version);

/// <summary>A hosted plug-in a skill is written for, matched like an adapter profile.</summary>
public sealed record PluginTarget(string Format, string Name, string? Uid, string? Versions)
{
    /// <summary>Where the plug-in is bought or downloaded, for a plug-in Nota's store does not have (specs/143 US4 scenario 5).</summary>
    public string? VendorUrl { get; init; }
}

public sealed record SkillTargets(DeviceTarget? Device = null, PluginTarget? Plugin = null, string? Genre = null);

public sealed record SkillRequires(string[] Plugins, string[] Packs);

public sealed record SkillFile(string Name, long Size);

/// <summary>A skill as listed: everything but its text.</summary>
public sealed record SkillEntry(string Id, string Kind, string Title, string Summary, string[] Tags, string Version,
    string Origin, SkillTargets Targets);

public sealed class Skill
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Version { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string Author { get; init; }
    public required string License { get; init; }
    public string[] Tags { get; init; } = [];
    public SkillTargets Targets { get; init; } = new();
    public SkillRequires Requires { get; init; } = new([], []);
    public string? Nota { get; init; }
    public SkillOrigin Origin { get; init; }
    public SkillFile[] Files { get; init; } = [];
    /// <summary>SKILL.md without its front matter.</summary>
    public required string Body { get; init; }

    /// <summary>Reads one of the skill's files (SKILL.md whole, front matter included); null when it has no such file.</summary>
    internal Func<string, string?> ReadFile { get; init; } = _ => null;

    public SkillEntry Entry => new(Id, Kind, Title, Summary, Tags, Version, Origin == SkillOrigin.Builtin ? "builtin" : "installed", Targets);
}
