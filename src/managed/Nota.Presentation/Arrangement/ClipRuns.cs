// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>Which clips head a run. Clips that touch or overlap are one run, and only its first
/// clip carries a name.</summary>
public static class ClipRuns
{
    /// <summary>For each clip, in the given order, whether nothing before it reaches its start.</summary>
    public static bool[] Heads(IReadOnlyList<(double Start, double Length)> clips)
    {
        var heads = new bool[clips.Count];
        double end = double.NegativeInfinity;
        foreach (int i in Enumerable.Range(0, clips.Count).OrderBy(i => clips[i].Start))
        {
            heads[i] = clips[i].Start > end + 1e-6;
            end = Math.Max(end, clips[i].Start + clips[i].Length);
        }
        return heads;
    }
}
