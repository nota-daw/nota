// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation;

/// <summary>Chain indices change on deletion. Resolve a trigger note against the current rack.</summary>
public static class PadLookup
{
    public static int Find(int note, int count, Func<int, int> trigger)
    {
        for (int c = 0; c < count; c++)
            if (trigger(c) == note) return c;
        return -1;
    }

    public static List<int> Loaded(int count, Func<int, int> trigger)
    {
        var pads = new List<int>();
        for (int c = 0; c < count; c++)
            if (trigger(c) >= 0) pads.Add(c);
        pads.Sort((x, y) => trigger(x).CompareTo(trigger(y)));
        return pads;
    }
}
