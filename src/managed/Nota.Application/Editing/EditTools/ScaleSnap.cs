// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Keep drawn notes in the scale (specs/125, US5, FR-021): the nearest in-scale pitch for a
// scale mask (bit n = n semitones above the root, MidiScales.Masks) and a root, ties going
// down; and the next scale degree up or down, for Paint's Up and Down patterns.

using System;

namespace Nota.Application.Editing.EditTools;

public static class ScaleSnap
{
    public static bool InScale(int pitch, ushort mask, int root)
    {
        int pc = ((pitch - root) % 12 + 12) % 12;
        return (mask & (1 << pc)) != 0;
    }

    /// <summary>The in-scale pitch nearest <paramref name="pitch"/> (ties go down), kept in 0–127.
    /// An empty mask leaves the pitch as it is.</summary>
    public static int Nearest(int pitch, ushort mask, int root)
    {
        pitch = Math.Clamp(pitch, 0, 127);
        if ((mask & 0xFFF) == 0) return pitch;
        for (int d = 0; d < 12; d++)
        {
            if (pitch - d >= 0 && InScale(pitch - d, mask, root)) return pitch - d;
            if (pitch + d <= 127 && InScale(pitch + d, mask, root)) return pitch + d;
        }
        return pitch;
    }

    /// <summary>The next in-scale pitch after <paramref name="pitch"/> in <paramref name="direction"/>
    /// (+1 up, −1 down); at the end of the range the pitch stays.</summary>
    public static int Step(int pitch, int direction, ushort mask, int root)
    {
        if ((mask & 0xFFF) == 0) mask = 0xFFF;
        for (int p = pitch + Math.Sign(direction); p >= 0 && p <= 127; p += Math.Sign(direction))
            if (InScale(p, mask, root)) return p;
        return pitch;
    }
}
