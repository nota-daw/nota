// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

// A template inserts after its anchor. Only drops that act on a track should light up that row.
internal sealed class TrackDropFeedback
{
    internal int Row { get; private set; } = -1;
    internal int Gap { get; private set; } = -1;

    internal bool Update(ArrangementView view, IReadOnlyList<ArrangementView.TrackVM> rows,
        Border ring, Border line, int index, bool template)
    {
        int row = template ? -1 : index;
        int gap = template ? InsertionGap(rows, index) : -1;
        if (Row == row && Gap == gap) return false;
        Row = row;
        Gap = gap;
        ring.IsVisible = row >= 0 && row < rows.Count;
        if (ring.IsVisible)
        {
            Canvas.SetTop(ring, view.RowTop(row));
            ring.Height = view.RowHeightAt(row);
        }
        line.IsVisible = gap >= 0;
        if (gap >= 0) Canvas.SetTop(line, Math.Max(0, view.RowTop(gap) - 1));
        return true;
    }

    // Match TemplateRestore.Position using the visible, depth-first rows. Folded children
    // have no height, and dropping below the last track appends at the top level.
    private static int InsertionGap(IReadOnlyList<ArrangementView.TrackVM> rows, int index)
    {
        if (index < 0 || index >= rows.Count) return rows.Count;
        int gap = index + 1;
        while (gap < rows.Count && rows[gap].Depth > rows[index].Depth) gap++;
        return gap;
    }

    internal void DrawEdge(DrawingContext context, ArrangementView view, double width, int count, IPen pen)
    {
        if (Gap >= 0)
        {
            double y = Math.Max(1, view.RowTop(Gap));
            context.DrawLine(pen, new Point(0, y), new Point(width, y));
        }
        else if (Row >= 0 && Row < count)
            context.DrawRectangle(null, pen, new Rect(1, view.RowTop(Row) + 1, width - 2, view.ClipAreaHeightAt(Row) - 2));
    }
}
