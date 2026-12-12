// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation;

namespace Nota.UnitTests;

internal static class PianoRowMapTests
{
    public static void FoldKeepsUsedPitch()
    {
        // The scale contains only C. A recorded C sharp must still be editable.
        var rows = PianoRowMap.Folded(60, 62, pads: null, scaleMask: 1, root: 0, usedPitches: [61]);
        if (rows.Count != 2 || rows.RowOf(61) != 0 || rows.Mark(0) != PianoRowMark.OutOfScale
            || rows.PitchAt(1) != 60 || rows.RowOf(62) != -1)
            throw new InvalidOperationException("Expected used C sharp above C and unused D hidden.");
    }

    public static void TiePrefersHigherPitch()
    {
        var rows = PianoRowMap.Folded(60, 62, pads: null, scaleMask: null, root: 0, usedPitches: [60, 62]);
        int pitch = rows.PitchAt(rows.NearestRow(61));
        if (pitch != 62)
            throw new InvalidOperationException($"Expected pitch 62 on a tie, got {pitch}.");
    }
}
