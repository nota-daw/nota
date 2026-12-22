// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation;

/// <summary>Gaps are numbered from zero. The clipboard uses -1 to append without a selection.</summary>
public static class ChainInsertion
{
    public static int GapAfter(int card) => card + 1;

    public static int AfterSelection(DeviceSelection selection, DeviceSection section)
    {
        int last = selection.Indices(section).DefaultIfEmpty(-1).Max();
        return last < 0 ? -1 : GapAfter(last);
    }

    /// <summary>Default leaves the hit to the next card or the trailing gap.</summary>
    public static InsertPlacement Hit(double x, double left, double width)
    {
        if (x < left + width * 0.25) return InsertPlacement.Insert;
        return x <= left + width - width * 0.25 ? InsertPlacement.Replace : InsertPlacement.Default;
    }
}
