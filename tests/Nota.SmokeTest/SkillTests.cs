// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/143 part B: skills. The SKILL.md format check, the device names each built-in skill uses
// (SC-004), the skill tools and the precedence of installed skills over built-in ones.

using Microsoft.Extensions.DependencyInjection;
using Nota.Mcp.Devices;
using Nota.Mcp.Skills;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class SkillTests
{
    private const string Valid = """
        ---
        name: demo-skill
        description: A demo skill for the format check.
        kind: workflow
        version: 1.2.0
        author: Nota contributors
        license: CC0-1.0
        tags: [demo, test]
        ---
        # Demo
        Body text.
        """;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Parser()) yield return r;
        foreach (var r in DeviceNames()) yield return r;
        foreach (var r in DeviceProfileFiles.Run()) yield return r;
        foreach (var r in Tools()) yield return r;
        foreach (var r in Installed()) yield return r;
    }

    private static Skill? Parse(string md, out List<string> errors, IReadOnlyCollection<SkillFile>? files = null) =>
        SkillParser.Parse(md, SkillOrigin.Installed, files ?? [new("SKILL.md", md.Length)], _ => md, out errors);

    private static IEnumerable<(bool, string)> Parser()
    {
        var ok = Parse(Valid, out var errors);
        yield return (ok is { Id: "demo-skill", Kind: "workflow", Version: "1.2.0", Title: "Demo" } && errors.Count == 0
            && ok.Tags.SequenceEqual(["demo", "test"]) && ok.Body.Contains("Body text."),
            $"skill format: a valid SKILL.md parses ({string.Join("; ", errors)})");

        foreach (var (key, label) in new[] { ("name", "name"), ("kind", "kind"), ("license", "license") })
        {
            string md = string.Join('\n', Valid.Split('\n').Where(l => !l.StartsWith(key + ":")));
            yield return (Parse(md, out var errs) is null && errs.Any(e => e.Contains(label)), $"skill format: missing {label} is refused");
        }
        yield return (Parse(Valid.Replace("name: demo-skill", "name: Demo_Skill"), out var badId) is null && badId.Count > 0,
            "skill format: an id outside [a-z0-9-] is refused");
        yield return (Parse(Valid.Replace("license: CC0-1.0", "license: MIT"), out var badLicense) is null && badLicense.Count > 0,
            "skill format: a license other than CC-BY-4.0 / CC0-1.0 is refused");
        yield return (Parse(Valid, out var exe, [new("SKILL.md", Valid.Length), new("run.exe", 10)]) is null && exe.Any(e => e.Contains("run.exe")),
            "skill format: a file type other than .md / .json / .txt is refused");
        yield return (Parse(Valid, out var big, [new("SKILL.md", Valid.Length), new("notes.md", SkillParser.MaxFileBytes + 1)]) is null
            && big.Count > 0, "skill format: a file over 256 KB is refused");
        yield return (Parse(Valid, out var hidden, [new("SKILL.md", Valid.Length), new(".secret.md", 10)]) is null && hidden.Count > 0,
            "skill format: hidden files are refused");
        yield return (Parse(Valid, out var noMd, [new("notes.md", 10)]) is null && noMd.Count > 0,
            "skill format: a skill without SKILL.md is refused");
        yield return (Parse(Valid.Replace("tags: [demo, test]", "tags: [demo, test]\ntargets:\n  device: { family: audio, kind: 0, version: 1 }"),
            out var wrongTarget) is null && wrongTarget.Count > 0, "skill format: a workflow skill with a device target is refused");
        string device = Valid.Replace("kind: workflow", "kind: device");
        yield return (Parse(device, out var noTarget) is null && noTarget.Count > 0, "skill format: a device skill needs a device target");
        var dev = Parse(device.Replace("tags: [demo, test]", "tags: [demo]\ntargets:\n  device: { family: midi, kind: 2, version: 1 }"), out var devErr);
        yield return (dev?.Targets.Device is { Family: "midi", Kind: 2, Version: 1 }, $"skill format: a device target parses ({string.Join("; ", devErr)})");
        var plugin = Parse(Valid.Replace("kind: workflow", "kind: plugin").Replace("tags: [demo, test]",
            "tags: [demo]\ntargets:\n  plugin: { format: VST3, name: Serum 2, uid: c441d38e }"), out var plugErr);
        yield return (plugin?.Targets.Plugin is { Format: "VST3", Name: "Serum 2" } p
            && SkillLibrary.PluginMatches(p, "VST3-Serum 2-1a2b3c4d-c441d38e") && !SkillLibrary.PluginMatches(p, "VST3-Serum-1a2b3c4d-c441d38e"),
            $"skill format: a plug-in target parses and matches its catalog id ({string.Join("; ", plugErr)})");
        var noUid = new PluginTarget("VST3", "Foo", null, null);
        yield return (SkillLibrary.PluginMatches(noUid, "VST3-Foo-abcdef01-deadbeef") && !SkillLibrary.PluginMatches(noUid, "VST3-Foo-Bar-abcdef01-deadbeef")
            && !SkillLibrary.PluginMatches(noUid, "VST3-Foo-xyz-deadbeef"), "skill format: a plug-in target without uid matches the whole name");

        foreach (var v in new[] { "1.0.0", "0.1.0-alpha.1", "1.2.0+build.1", "1.0.0-rc.1+sha.5114f85", "10.20.30" })
            yield return (Parse(Valid.Replace("version: 1.2.0", "version: " + v), out _) is not null, $"skill format: version {v} is accepted");
        foreach (var v in new[] { "01.2.0", "1.02.0", "1.2", "1.2.0-a..b", "1.2.0-01", "1.2.0+", "v1.2.0" })
            yield return (Parse(Valid.Replace("version: 1.2.0", "version: " + v), out _) is null, $"skill format: version {v} is refused");
    }

    // SC-004: every name a built-in device skill puts in backticks is one its device profile has.
    private static IEnumerable<(bool, string)> DeviceNames()
    {
        var all = SkillLibrary.BuiltInSkills;
        var skills = all.Where(s => s.Kind == "device").ToList();
        yield return (SkillLibrary.BuiltIn.Problems.Count == 0 && all.All(s => s.Origin == SkillOrigin.Builtin)
            && all.Count(s => s.Kind == "genre") >= 100 && all.Count(s => s.Kind == "workflow") >= 5 && all.Select(s => s.Id).Distinct().Count() == all.Count,
            $"built-in skills: {skills.Count} device skills of {all.Count}, all parse, ids are unique");
        foreach (var skill in skills)
        {
            if (SkillNames.ProfileOf(skill) is not { } profile) continue;
            var missing = SkillNames.Unresolved(skill.Body, profile);
            yield return (missing.Count == 0, $"device skills: {skill.Id} names only what its profile has ({string.Join(", ", missing)})");
        }
        var lacking = DeviceProfiles.All
            .Where(p => SkillLibrary.BuiltIn.ForDevice(p.Family.ToString().ToLowerInvariant(), p.Kind) is null)
            .Select(p => p.Slug).ToArray();
        yield return (lacking.Length == 0, $"device skills: every device profile has a skill ({string.Join(", ", lacking)})");
        foreach (var (family, kind) in new[] { ("audio", 2), ("audio", 3), ("audio", 20), ("audio", 29) })
            yield return (SkillLibrary.BuiltIn.ForDevice(family, kind) is not null, $"device skills: audio kind {kind} has a skill without a profile");
        yield return (SkillNames.Unresolved("Use `lowDb` and `bogusName` and `band[2].gainDb`.", DeviceProfiles.Find(ProfileFamily.Audio, 16)!)
            is var names && names.Contains("bogusName") && !names.Contains("lowDb"), "device skills: the name check catches an unknown name");
    }

    private static IEnumerable<(bool, string)> Tools()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var tools = new SkillTools(services);
        IReadOnlyList<SkillEntry> Search(string? query = null, string? tag = null, int? deviceKind = null, int limit = 10, string? deviceFamily = null) =>
            tools.SearchSkills(query, tag: tag, deviceKind: deviceKind, limit: limit, deviceFamily: deviceFamily).GetAwaiter().GetResult();
        var all = tools.ListSkills();
        yield return (all.Values.Sum(v => v.Length) == SkillLibrary.BuiltInSkills.Count && tools.ListSkills("genre").Keys.SequenceEqual(["genre"])
            && System.Text.Json.JsonSerializer.Serialize(all).Length < 6000, $"list_skills: {all.Values.Sum(v => v.Length)} ids by kind, short enough for a small context");
        var byKind = Search(deviceKind: 24);
        yield return (byKind.Count > 0 && byKind[0].Id == "nota-phaser", "search_skills: deviceKind finds the device's skill first");
        var eq = Search(deviceKind: 0, deviceFamily: "audio");
        var arp = Search(deviceKind: 0, deviceFamily: "midi");
        yield return (eq.Count == 1 && eq[0].Id == "nota-eq-8" && arp.Count == 1 && arp[0].Id == "nota-arp",
            "search_skills: deviceFamily tells audio kind 0 from MIDI kind 0");
        var mixed = Search("sidechain ducking", deviceKind: 24, deviceFamily: "audio");
        yield return (mixed.Count > 1 && mixed[0].Id == "nota-phaser" && mixed.Any(s => s.Id is "nota-shutter" or "nota-compressor"),
            $"search_skills: a target ranks first and text matches stay ({string.Join(", ", mixed.Take(4).Select(s => s.Id))})");
        var byText = Search("ping-pong echoes");
        yield return (byText.Count > 0 && byText[0].Id == "nota-delay", $"search_skills: free text ranks ({string.Join(", ", byText.Take(3).Select(s => s.Id))})");
        yield return (Search(tag: "midi").All(s => s.Tags.Contains("midi")) && Search(limit: 3).Count == 3,
            "search_skills: tag filter and limit");
        var text = tools.GetSkill("nota-eq-8");
        yield return (text.Text.StartsWith("> " + SkillTools.Notice) && text.Text.Contains("# Nota EQ-8") && text.Origin == "builtin"
            && text.Outdated.Length == 0 && text.Files.Contains("SKILL.md"), "get_skill: marked text, origin, no outdated names");
        bool unknown = false;
        try { tools.GetSkill("no-such-skill"); } catch (ArgumentException) { unknown = true; }
        yield return (unknown, "get_skill: an unknown id is refused");
    }

    // An installed skill replaces the built-in one of the same id only when it targets the same
    // profile version; one written for another version is kept aside as outdated.
    private static IEnumerable<(bool, string)> Installed()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-skill-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            void Write(string id, string md)
            {
                Directory.CreateDirectory(Path.Combine(dir, id));
                File.WriteAllText(Path.Combine(dir, id, "SKILL.md"), md);
            }
            string Device(string id, int kind, int version, string body) => $"""
                ---
                name: {id}
                description: Installed test skill.
                kind: device
                version: 2.0.0
                author: Test
                license: CC-BY-4.0
                targets:
                  device: {"{"} family: audio, kind: {kind}, version: {version} {"}"}
                ---
                # Installed {id}
                {body}
                """;
            Write("nota-phaser", Device("nota-phaser", 24, 1, "Use `stages` and `goneName`."));
            Write("nota-chorus", Device("nota-chorus", 25, 99, "Written for another version."));
            Write("demo-skill", Valid);
            Write("broken", "no front matter");
            Write("wrong-folder", Valid);
            // Another id for Phaser's current version wins over the built-in skill; a workflow skill
            // that takes Delay's id does not remove Delay's built-in skill.
            Write("my-flanger", Device("my-flanger", 23, 1, "My flanger notes."));
            Write("nota-delay", Valid.Replace("name: demo-skill", "name: nota-delay"));
            Write("too-big", Valid.Replace("demo-skill", "too-big"));
            File.WriteAllText(Path.Combine(dir, "too-big", "notes.md"), new string('x', (int)SkillParser.MaxFileBytes + 1));

            using var library = new SkillLibrary(dir);
            var phaser = library.ForDevice("audio", 24);
            yield return (phaser is { Origin: SkillOrigin.Installed, Version: "2.0.0" }, "installed skills: replace the built-in skill of the same version");
            yield return (library.ForDevice("audio", 25) is { Origin: SkillOrigin.Builtin } && library.OutdatedForDevice("audio", 25) is not null,
                "installed skills: one for another profile version is outdated, the built-in stays");
            yield return (library.Find("demo-skill") is { Origin: SkillOrigin.Installed }, "installed skills: a new id joins the list");
            yield return (library.Problems.ContainsKey("broken") && library.Problems.ContainsKey("wrong-folder") && library.Find("broken") is null,
                $"installed skills: bad folders are reported ({string.Join(", ", library.Problems.Keys)})");
            yield return (phaser is not null && SkillTools.OutdatedNames(phaser).SequenceEqual(["goneName"]),
                "installed skills: get_skill lists names the device no longer has");
            yield return (library.ForDevice("audio", 23) is { Id: "my-flanger", Origin: SkillOrigin.Installed },
                "installed skills: one with a new id for the device wins over the built-in skill");
            yield return (library.ForDevice("audio", 3) is { Id: "nota-delay", Origin: SkillOrigin.Builtin } && library.Problems.ContainsKey("nota-delay"),
                "installed skills: a non-device skill with a built-in id is refused, the built-in stays");
            yield return (library.Problems.TryGetValue("too-big", out var big) && big.Any(e => e.Contains("notes.md")) && library.Find("too-big") is null,
                "installed skills: an oversized file is refused before reading");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
