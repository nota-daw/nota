// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>Where each row of a list sits: rows have their own heights, so every step between a
/// row number and a y goes through one table. A rebuild replaces the whole table, so no row of
/// the old list can be found in it.</summary>
/// <param name="extraHeight">The height a row past the last one is taken to have.</param>
public sealed class RowLayout(double extraHeight)
{
    private double[] _tops = [0];

    public int Count => _tops.Length - 1;

    /// <summary>Combined height of every row.</summary>
    public double Total => _tops[^1];

    public void Rebuild(int count, Func<int, double> heightOf)
    {
        var tops = new double[count + 1];
        for (int i = 0; i < count; i++) tops[i + 1] = tops[i] + heightOf(i);
        _tops = tops;
    }

    /// <summary>Top edge of a row. Past the last one it goes on by the extra height, so the gap
    /// after the end still has a y.</summary>
    public double Top(int row) => row <= 0 ? 0 : row <= Count ? _tops[row] : Total + (row - Count) * extraHeight;

    public double Height(int row) => row >= 0 && row < Count ? _tops[row + 1] - _tops[row] : extraHeight;

    /// <summary>The row containing <paramref name="y"/>, or -1 outside the rows.</summary>
    public int At(double y)
    {
        if (y < 0) return -1;
        for (int i = 0; i < Count; i++)
            if (y < _tops[i + 1]) return i;
        return -1;
    }

    /// <summary>Like <see cref="At"/>, but the first or last row outside them. -1 only without rows.</summary>
    public int AtClamped(double y) => Count == 0 ? -1 : y < 0 ? 0 : At(y) is >= 0 and var row ? row : Count - 1;

    /// <summary>The gap nearest <paramref name="y"/>, 0 to <see cref="Count"/>.</summary>
    public int GapAt(double y)
    {
        for (int i = 0; i < Count; i++)
            if (y < (_tops[i] + _tops[i + 1]) / 2) return i;
        return Count;
    }

    /// <summary>The row whose bottom edge is within <paramref name="reach"/> of <paramref name="y"/>, or -1.</summary>
    public int SeamAt(double y, double reach)
    {
        for (int i = 0; i < Count; i++)
            if (Math.Abs(y - _tops[i + 1]) <= reach) return i;
        return -1;
    }
}
