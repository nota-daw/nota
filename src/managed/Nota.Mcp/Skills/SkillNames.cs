// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The device names a device skill uses (specs/143 SC-004): every backticked token shaped like a
// profile name — `centerHz`, a part `band[3]` or `band[3].gainDb`, a readout or an action — must
// resolve against the device's profile. Tokens of any other shape (tool names with underscores,
// raw parameter names with capitals or spaces, quoted strings, numbers) are not checked.

using System.Text.RegularExpressions;
using Nota.Mcp.Devices;

namespace Nota.Mcp.Skills;

public static partial class SkillNames
{
    [GeneratedRegex("`([^`\n]+)`")]
    private static partial Regex Backticked();

    [GeneratedRegex(@"^(?<name>[a-z][A-Za-z0-9]*)(\[(?<index>[^\]\s]+)\](\.(?<value>[a-z][A-Za-z0-9]*))?)?$")]
    private static partial Regex Shape();

    // Words that have the shape of a name but are JSON or prose, never device names.
    private static readonly HashSet<string> Literals = new(StringComparer.Ordinal) { "true", "false", "null" };

    // The device tools' own argument names, which any device skill may use.
    private static readonly string[] Arguments = ["values", "part", "partIndex", "raw", "options", "text", "action", "intArg", "id", "group"];

    /// <summary>The profile the device skill targets, or null (no profile for that family and kind).</summary>
    public static DeviceProfile? ProfileOf(Skill skill) => skill.Targets.Device is { } d ? ProfileOf(d) : null;

    public static DeviceProfile? ProfileOf(DeviceTarget target)
    {
        var family = target.Family switch { "midi" => ProfileFamily.Midi, "instrument" => ProfileFamily.Instrument, _ => ProfileFamily.Audio };
        return DeviceProfiles.Find(family, target.Kind);
    }

    /// <summary>The backticked names in <paramref name="markdown"/> that have a profile name's shape.</summary>
    public static IEnumerable<string> Tokens(string markdown) =>
        Backticked().Matches(markdown).Select(m => m.Groups[1].Value).Where(t => !Literals.Contains(t) && Shape().IsMatch(t)).Distinct();

    /// <summary>The names in the skill's text that the profile does not have, in order of first use.</summary>
    public static List<string> Unresolved(string markdown, DeviceProfile profile)
    {
        var simple = new HashSet<string>(profile.Values.Select(v => v.Name)
            .Concat(profile.ReadOptions.Select(v => v.Name))
            .Concat(profile.Readouts.Select(r => r.Name))
            .Concat(profile.ActionSpecs.Select(a => a.Name))
            .Concat(Arguments), StringComparer.Ordinal);
        var parts = profile.PartSpecs.ToDictionary(p => p.Name, p => p.Values.Select(v => v.Name).ToHashSet(StringComparer.Ordinal));
        // A part's value named on its own ("the band's `q`") is a name the profile has.
        simple.UnionWith(parts.Values.SelectMany(v => v));
        var missing = new List<string>();
        foreach (var token in Tokens(markdown))
        {
            var m = Shape().Match(token);
            string name = m.Groups["name"].Value;
            bool ok = m.Groups["index"].Success
                ? parts.TryGetValue(name, out var values) && (!m.Groups["value"].Success || values.Contains(m.Groups["value"].Value))
                : simple.Contains(name) || parts.ContainsKey(name);
            if (!ok) missing.Add(token);
        }
        return missing;
    }
}
