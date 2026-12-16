// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Mcp.Tools;

// Profiles describe host-visible controls only. A saved index is never an identity.
internal sealed record PluginProfile(Func<string, bool> Matches, PluginControl[] Controls)
{
    public PluginControl? Find(string id, string name) =>
        Array.Find(Controls, c => c.Id == id && c.Name == name);

    public int Resolve(string name, int count, Func<int, string> idAt, Func<int, string> nameAt)
    {
        var control = Controls.SingleOrDefault(c => c.Name == name)
            ?? throw new ArgumentException("Unknown control for this plug-in profile.");
        var indices = IndexParameters(count, idAt);
        if (!indices.TryGetValue(control.Id, out int index))
            throw new InvalidOperationException("Plug-in control is missing.");
        if (index < 0 || nameAt(index) != control.Name)
            throw new InvalidOperationException("Ambiguous or changed plug-in control.");
        return index;
    }

    // A duplicate anywhere in the live list makes the ID ambiguous, even under a different label.
    public static Dictionary<string, int> IndexParameters(int count, Func<int, string> idAt)
    {
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string id = idAt(i);
            if (!indices.TryAdd(id, i)) indices[id] = -1;
        }
        return indices;
    }
}

internal sealed record PluginControl(string Id, string Name, string Category);

internal static class PluginProfiles
{
    private static readonly PluginProfile[] Profiles = [SerumInstrument()];

    public static PluginProfile? Match(string id) => Profiles.SingleOrDefault(p => p.Matches(id));

    // Instrument class and named mappings from the Serum 2.1.5 checks in Nota PR #1168.
    private static PluginProfile SerumInstrument()
    {
        const string prefix = "VST3-Serum 2-", suffix = "-c441d38e";
        static bool Matches(string id) =>
            id.Length > prefix.Length + suffix.Length && id.Length <= prefix.Length + 8 + suffix.Length &&
            id.StartsWith(prefix, StringComparison.Ordinal) && id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
            id[prefix.Length..^suffix.Length].All(Uri.IsHexDigit);

        List<PluginControl> controls = [];
        foreach (var (osc, offset) in new[] { ("A", 1000000), ("B", 1001000), ("C", 1002000) })
        {
            controls.Add(new($"{offset}", $"{osc} Enable", "oscillators"));
            controls.Add(new($"{offset + 1}", $"{osc} Level", "oscillators"));
            controls.Add(new($"{offset + 39}", $"{osc} WT Pos", "oscillators"));
        }
        controls.AddRange([
            new("1004000", "Sub Enable", "oscillators"), new("1004001", "Sub Level", "oscillators"),
            new("1004033", "Sub Shape", "oscillators"),
            new("2000003", "Filter 1 Freq", "filters"), new("2001003", "Filter 2 Freq", "filters"),
            new("3000000", "Env 1 Attack", "envelopes"), new("3000002", "Env 1 Decay", "envelopes"),
            new("3000003", "Env 1 Sustain", "envelopes"), new("3000004", "Env 1 Release", "envelopes"),
            new("4000000", "LFO 1 Rate", "lfos"),
            new("3", "Porta Time", "global"), new("10", "Mono Toggle", "global"), new("11", "Legato", "global")
        ]);
        for (int i = 0; i < 8; i++)
            controls.Add(new($"{7000000 + 1000 * i}", $"Macro {i + 1}", "macros"));
        return new(Matches, controls.ToArray());
    }
}
