// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Arrangement's rubber-band: armed by a press on empty space (or a ⇧-press on a clip), live
// once the pointer crosses the drag threshold. It either draws a clip marquee or, with ⇧ held at
// the press, authors a time range, which the view keeps itself.

using System;
using Avalonia;
using Avalonia.Media;

namespace Nota.App;

internal sealed class RubberBand(Action changed)
{
    internal const double DragThreshold = 4;
    internal static readonly IBrush Fill = NotaPalette.Wash(NotaPalette.Marker, 0x28);
    internal static readonly IPen Edge = new Pen(NotaPalette.Wash(NotaPalette.Marker, 0xC0), 1);

    /// <summary>Pressed; may still turn out to be a click.</summary>
    internal bool Armed { get; private set; }
    /// <summary>The drag crossed the threshold.</summary>
    internal bool Live { get; private set; }
    /// <summary>The band authors a time range, not a clip marquee.</summary>
    internal bool TimeMode { get; private set; }
    internal Point Press { get; private set; }
    /// <summary>The clip marquee (null unless one is being dragged).</summary>
    internal Rect? Marquee { get; private set; }

    internal void Arm(Point press, bool timeMode)
    {
        End();
        Armed = true;
        Press = press;
        TimeMode = timeMode;
    }

    /// <summary>Follows the pointer; false while the press is still a click.</summary>
    internal bool DragTo(Point pos)
    {
        Live |= Math.Abs(pos.X - Press.X) >= DragThreshold || Math.Abs(pos.Y - Press.Y) >= DragThreshold;
        if (Live && !TimeMode)
        {
            Marquee = new Rect(Press, pos).Normalize();   // the drag can go up / left
            changed();
        }
        return Live;
    }

    internal void End()
    {
        Armed = Live = false;
        Marquee = null;
        changed();
    }

    /// <summary>Paints the marquee, cut at the lanes' sides but not at their bottom: it can reach
    /// into the empty area below the tracks (#1452).</summary>
    internal void Draw(DrawingContext ctx, double width)
    {
        if (Marquee is not { } box) return;
        using (ctx.PushClip(new Rect(0, 0, width, box.Bottom + 1)))
            ctx.DrawRectangle(Fill, Edge, box);
    }
}
