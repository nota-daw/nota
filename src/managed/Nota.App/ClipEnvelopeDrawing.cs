// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How a clip envelope is drawn (specs/145, specs/146): the line, its points, what is selected,
// the dashed line a drag started from, the frame of a selection in the making and the read-out.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

/// <summary>Where an envelope is drawn: its beat axis, and a value axis from Top (Max) to Bottom (Min).</summary>
internal readonly record struct EnvelopeFrame(Func<double, double> X, Func<double, double> Beat, double Top, double Bottom,
    double Min, double Max, double ClipBeats)
{
    public double Y(double value) => Top + (Max - Math.Clamp(value, Min, Max)) / (Max - Min) * Math.Max(1, Bottom - Top);
    public double Value(double y) => Min + Math.Clamp((Bottom - y) / Math.Max(1, Bottom - Top), 0, 1) * (Max - Min);
    public Point At(AutomationPoint p) => new(X(p.Beat), Y(p.Value));
    public EnvelopeBounds Bounds => new(ClipBeats, Min, Max);
    /// <summary>A way across the canvas in beats and value, past the edges too.</summary>
    public (double Beats, double Value) Travel(Vector by)
        => (by.X * ClipBeats / Math.Max(1e-9, X(ClipBeats) - X(0)), -by.Y / Math.Max(1, Bottom - Top) * (Max - Min));

    /// <summary>The nearest point within <paramref name="reach"/> px both ways, −1 when there is none.</summary>
    public int Nearest(IReadOnlyList<EnvelopeItem> items, Point p, double reach)
    {
        var (best, nearest) = (-1, double.MaxValue);
        for (int i = 0; i < items.Count; i++)
        {
            var d = At(items[i].Point) - p;
            double far = d.X * d.X + d.Y * d.Y;
            if (!Bounds.Shows(items[i].Point) || Math.Abs(d.X) > reach || Math.Abs(d.Y) > reach || far >= nearest) continue;
            (best, nearest) = (i, far);
        }
        return best;
    }

    /// <summary>How far a place is from a straight line between two others.</summary>
    public static double SegmentDistance(Point q, Point a, Point b)
    {
        var d = b - a;
        double squared = d.X * d.X + d.Y * d.Y;
        double t = squared <= 1e-12 ? 0 : Math.Clamp(((q.X - a.X) * d.X + (q.Y - a.Y) * d.Y) / squared, 0, 1);
        var off = a + d * t - q;
        return Math.Sqrt(off.X * off.X + off.Y * off.Y);
    }
}

internal static class ClipEnvelopeDrawing
{
    private static readonly IBrush NodeFill = NotaPalette.TextSecondary;
    private static readonly IBrush NodeHot = NotaPalette.Accent;
    private static readonly IPen NodeRing = new Pen(NotaPalette.BgSunken, 2);
    private static readonly IPen SelectedRing = new Pen(NotaPalette.TextPrimary, 1.4);
    private static readonly IPen SelectedLine = new Pen(NotaPalette.Accent, 2.2);
    private static readonly IPen GhostLine = new Pen(NotaPalette.TextDisabled, 1.2) { DashStyle = new DashStyle([3, 3], 0) };
    private static readonly IPen DefaultLine = new Pen(NotaPalette.TextDisabled, 1.4);
    private static readonly IBrush MarqueeFill = NotaPalette.Wash(NotaPalette.AccentBright, 0x28);
    private static readonly IPen MarqueeEdge = new Pen(NotaPalette.Wash(NotaPalette.AccentBright, 0xA0), 1);
    // The same teal as a selected time on an automation lane.
    private static readonly IBrush RangeFill = NotaPalette.Wash(NotaPalette.Ink("#4CC2B0"), 0x30);
    private static readonly IPen RangeEdge = new Pen(NotaPalette.Wash(NotaPalette.Ink("#4CC2B0"), 0xC0), 1);
    private static readonly IPen ChipEdge = new Pen(NotaPalette.BorderBrass, 1);

    /// <summary>The line, level from <paramref name="left"/> to the first point and from the last
    /// to <paramref name="right"/>.</summary>
    public static void Line(DrawingContext ctx, EnvelopeFrame f, IReadOnlyList<EnvelopeItem> items, IPen pen, double left, double right)
    {
        if (items.Count == 0) return;
        var line = new StreamGeometry();   // one figure, so a dash runs on through the bends
        using (var to = line.Open())
        {
            var first = f.At(items[0].Point);
            to.BeginFigure(new Point(left, first.Y), isFilled: false);
            to.LineTo(first);
            for (int i = 1; i < items.Count; i++) Segment(to, f, items[i - 1].Point, items[i].Point);
            to.LineTo(new Point(right, f.At(items[^1].Point).Y));
            to.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, line);
    }

    public static void Ghost(DrawingContext ctx, EnvelopeFrame f, IReadOnlyList<EnvelopeItem> items)
        => Line(ctx, f, items, GhostLine, f.X(0), f.X(f.ClipBeats));

    /// <summary>What would be put in, over a dashed line at what is there.</summary>
    public static void Preview(DrawingContext ctx, EnvelopeFrame f, IReadOnlyList<EnvelopeItem> now, EnvelopeKind kind, IReadOnlyList<EnvelopeItem> then, IPen pen, double left, double right)
    {
        Ghost(ctx, f, now.Count > 0 ? now : [new(new(0, (float)kind.Default))]);
        Line(ctx, f, then, pen, left, right);
        Points(ctx, f, then.Select(i => i with { Selected = false }).ToList(), -1);
    }

    private static void Segment(StreamGeometryContext to, EnvelopeFrame f, AutomationPoint a, AutomationPoint b)
    {
        double x0 = f.X(a.Beat), x1 = f.X(b.Beat);
        int steps = a.Curve == 0 ? 1 : AutomationCurve.DrawSteps(x1 - x0);
        for (int s = 1; s <= steps; s++)
        {
            double t = s / (double)steps;
            to.LineTo(new Point(x0 + (x1 - x0) * t, f.Y(AutomationCurve.Lerp(a.Value, b.Value, t, a.Curve))));
        }
    }

    // The segments between selected neighbours.
    private static void Selected(DrawingContext ctx, EnvelopeFrame f, IReadOnlyList<EnvelopeItem> items)
    {
        var line = new StreamGeometry();
        using (var to = line.Open())
            for (int i = 1; i < items.Count; i++)
            {
                if (!items[i - 1].Selected || !items[i].Selected) continue;
                to.BeginFigure(f.At(items[i - 1].Point), isFilled: false);
                Segment(to, f, items[i - 1].Point, items[i].Point);
                to.EndFigure(false);
            }
        ctx.DrawGeometry(null, SelectedLine, line);
    }

    /// <summary>The points of the clip. Selected ones are orange with a light ring; from two up the
    /// segments between neighbours show the group.</summary>
    public static void Points(DrawingContext ctx, EnvelopeFrame f, IReadOnlyList<EnvelopeItem> items, int hot)
    {
        if (items.Count(i => i.Selected) > 1) Selected(ctx, f, items);
        double r = items.Count > 30 ? 3.5 : 4.5;
        for (int i = 0; i < items.Count; i++)
        {
            var (p, on) = items[i];
            if (f.Bounds.Shows(p)) ctx.DrawEllipse(on || i == hot ? NodeHot : NodeFill, on ? SelectedRing : NodeRing, f.At(p), r, r);
        }
    }

    /// <summary>The frame of a selection being made.</summary>
    public static void Marquee(DrawingContext ctx, Rect r) => ctx.DrawRectangle(MarqueeFill, MarqueeEdge, r);

    /// <summary>The selected time: a wash over the full height between two edges.</summary>
    public static void Range(DrawingContext ctx, EnvelopeFrame f, EnvelopeRange range, Rect area)
    {
        double x0 = f.X(range.Start), x1 = f.X(range.End);
        if (Math.Min(area.Right, x1) <= Math.Max(area.Left, x0)) return;
        ctx.FillRectangle(RangeFill, new Rect(new Point(Math.Max(area.Left, x0), area.Top), new Point(Math.Min(area.Right, x1), area.Bottom)));
        if (x0 >= area.Left) ctx.DrawLine(RangeEdge, new Point(x0, area.Top), new Point(x0, area.Bottom));
        if (x1 <= area.Right) ctx.DrawLine(RangeEdge, new Point(x1, area.Top), new Point(x1, area.Bottom));
    }

    /// <summary>An envelope without points: a faint line at what plays, and one line that says it.</summary>
    public static void Empty(DrawingContext ctx, EnvelopeFrame f, EnvelopeKind kind, Rect area)
    {
        double y = f.Y(kind.Default);
        ctx.DrawLine(DefaultLine, new Point(Math.Max(area.Left, f.X(0)), y), new Point(Math.Min(area.Right, f.X(f.ClipBeats)), y));
        var ft = Text(kind.Empty, NotaType.Body, NotaPalette.TextSecondary);
        // Pan's line runs through the middle, so the words sit under it.
        double top = area.Center.Y - ft.Height / 2;
        ctx.DrawText(ft, new Point(area.Center.X - ft.Width / 2, Math.Abs(y - area.Center.Y) < ft.Height ? y + 10 : top));
    }

    /// <summary>What a drag is setting, beside its point.</summary>
    public static void Readout(DrawingContext ctx, string text, Point at, Rect area)
    {
        var ft = Text(text, 9, NotaPalette.AccentBright);
        double w = ft.Width + 12;
        double x = at.X + 10 + w <= area.Right ? at.X + 10 : at.X - 10 - w;
        double y = Math.Clamp(at.Y - 22, area.Top + 2, Math.Max(area.Top + 2, area.Bottom - 18));
        ctx.DrawRectangle(NotaPalette.AccentSubtle, ChipEdge, new Rect(x, y, w, 16).Deflate(0.5), NotaRadius.SwitchValue, NotaRadius.SwitchValue);
        ctx.DrawText(ft, new Point(x + 6, y + (16 - ft.Height) / 2));
    }

    private static NotaFormattedText Text(string text, double size, IBrush ink)
        => new NotaFormattedText(text, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, size, ink);
}
