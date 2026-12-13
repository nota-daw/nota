// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests;

public sealed class PianoRowMapTests
{
    [Fact]
    public void FoldKeepsUsedPitch()
    {
        // The scale contains only C. A recorded C sharp must still be editable.
        var rows = PianoRowMap.Folded(60, 62, pads: null, scaleMask: 1, root: 0, usedPitches: [61]);
        Assert.Equal(2, rows.Count);
        Assert.Equal(0, rows.RowOf(61));
        Assert.Equal(PianoRowMark.OutOfScale, rows.Mark(0));
        Assert.Equal(60, rows.PitchAt(1));
        Assert.Equal(-1, rows.RowOf(62));
    }

    [Fact]
    public void TiePrefersHigherPitch()
    {
        var rows = PianoRowMap.Folded(60, 62, pads: null, scaleMask: null, root: 0, usedPitches: [60, 62]);
        int pitch = rows.PitchAt(rows.NearestRow(61));
        Assert.Equal(62, pitch);
    }
}
