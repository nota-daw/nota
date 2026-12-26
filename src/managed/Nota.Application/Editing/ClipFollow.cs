// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing;

/// <summary>What a clip looked like: its place and a hash of what is in it.</summary>
public readonly record struct ClipFace(double Start, double Length, int Content);

/// <summary>
/// Where a track's clips went in an edit nobody described (a script, an MCP client). Clips have no lasting
/// id, only an index that shifts when one before them goes, so each is recognised by what it looked like.
/// Copies that look the same keep their order.
/// </summary>
public static class ClipFollow
{
    /// <summary>For each clip of <paramref name="before"/>, its index in <paramref name="after"/>, or null
    /// when it is gone or cannot be told from another.</summary>
    public static int?[] Map(IReadOnlyList<ClipFace> before, IReadOnlyList<ClipFace> after)
    {
        var to = new int?[before.Count];
        var taken = new bool[after.Count];
        void Pass(Func<int, int, bool> same)
        {
            for (int b = 0; b < before.Count; b++)
                for (int a = 0; a < after.Count && to[b] is null; a++)
                    if (!taken[a] && same(b, a)) { to[b] = a; taken[a] = true; }
        }
        bool SameContent(int b, int a) => before[b].Content == after[a].Content && Near(before[b].Length, after[a].Length);

        Pass((b, a) => SameContent(b, a) && Near(before[b].Start, after[a].Start));   // untouched
        Pass((b, a) => b == a && SameContent(b, a));                                 // moved, in its place in the list
        Pass(SameContent);                                                           // moved, others went
        if (before.Count == after.Count) Pass((b, a) => b == a);                     // edited
        Pass((b, a) => Near(before[b].Start, after[a].Start));                       // edited, others went
        return to;
    }

    public static bool IsIdentity(IReadOnlyList<int?> map) => map.Select((a, b) => a == b).All(same => same);

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
}
