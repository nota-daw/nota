// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The frame around two or more selected envelope points and its handles (specs/146, #116): the
// sides stretch time, the top and bottom scale values, the top corners tilt. The far side is the
// anchor. The panel's Time, Tilt and Values do the same around the anchor picked there.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal enum EnvelopeHandle { None, Left, Right, Top, Bottom, TiltLeft, TiltRight }

/// <summary>What the panel sets by an amount.</summary>
internal enum EnvelopeAmount { Time, Tilt, Values }

/// <summary>What stays put, and how a volume scales. The panel sets it, the canvas follows.</summary>
internal sealed class EnvelopeTransformOptions
{
    public TimeAnchor Time { get; set; } = TimeAnchor.Centre;
    public ValueAnchor Values { get; set; } = ValueAnchor.Middle;
    public bool Decibels { get; set; } = true;
    /// <summary>The beat of an anchor set by hand.</summary>
    public double Set { get; set; }
}

/// <summary>A selection being transformed: its points, what the read-out says, and what stays put.</summary>
internal readonly record struct EnvelopeChange(EnvelopeMove Move, string Says, double? AnchorBeat = null, double? AnchorValue = null);

internal static class EnvelopeHandles
{
    private const double Pad = 10, Inset = 5, GrabPx = 8;

    private static readonly EnvelopeHandle[] All =
        [EnvelopeHandle.TiltLeft, EnvelopeHandle.TiltRight, EnvelopeHandle.Left, EnvelopeHandle.Right, EnvelopeHandle.Top, EnvelopeHandle.Bottom];
    private static readonly IPen Edge = new Pen(NotaPalette.TextTertiary, 1) { DashStyle = new DashStyle([4, 3], 0) };
    private static readonly IPen Ring = new Pen(NotaPalette.BgSunken, 1);
    private static readonly IPen AnchorLine = new Pen(NotaPalette.TextSecondary, 1) { DashStyle = new DashStyle([2, 3], 0) };

    /// <summary>The frame, or null with less than two points selected. At the edges of the view it
    /// stays inside, so every handle can be reached.</summary>
    public static Rect? Frame(EnvelopeFrame f, IReadOnlyList<EnvelopeItem> items, Rect area)
    {
        if (items.Span() is not { Count: > 1 } s) return null;
        double left = f.X(s.First), right = f.X(s.Last);
        double x0 = left >= area.Left - 1 ? Math.Max(left - Pad, area.Left + Inset) : left - Pad;
        double x1 = right <= area.Right + 1 ? Math.Min(right + Pad, area.Right - Inset) : right + Pad;
        return new Rect(new Point(x0, Math.Max(f.Y(s.High) - Pad, area.Top + Inset)), new Point(x1, Math.Min(f.Y(s.Low) + Pad, area.Bottom - Inset)));
    }

    // Top and bottom sit in the middle of what is in view.
    public static Point At(EnvelopeHandle handle, Rect r, Rect area)
    {
        double middle = (Math.Max(r.Left, area.Left) + Math.Min(r.Right, area.Right)) / 2;
        return handle switch
        {
            EnvelopeHandle.Left => new(r.Left, r.Center.Y),
            EnvelopeHandle.Right => new(r.Right, r.Center.Y),
            EnvelopeHandle.Top => new(middle, r.Top),
            EnvelopeHandle.Bottom => new(middle, r.Bottom),
            EnvelopeHandle.TiltLeft => r.TopLeft,
            _ => r.TopRight,
        };
    }

    public static EnvelopeHandle Hit(Point p, Rect? frame, Rect area)
        => frame is not { } r ? EnvelopeHandle.None
         : All.FirstOrDefault(h => At(h, r, area) - p is var d && Math.Abs(d.X) <= GrabPx && Math.Abs(d.Y) <= GrabPx);

    /// <summary>The points after a handle went this far. <paramref name="snap"/> puts a dragged side on the grid.</summary>
    public static EnvelopeChange Drag(EnvelopeHandle handle, IReadOnlyList<EnvelopeItem> items, double beats, double value,
        Func<double, double> snap, bool decibels, EnvelopeBounds bounds)
    {
        var s = items.Span()!.Value;
        return handle switch
        {
            EnvelopeHandle.Left => Stretch(items, s.Last, EnvelopeTransform.Factor(s.Last, s.First, snap(s.First + beats)), bounds),
            EnvelopeHandle.Right => Stretch(items, s.First, EnvelopeTransform.Factor(s.First, s.Last, snap(s.Last + beats)), bounds),
            EnvelopeHandle.Top => Scale(items, s.Low, EnvelopeTransform.Factor(s.Low, s.High, s.High + value, decibels), decibels, bounds),
            EnvelopeHandle.Bottom => Scale(items, s.High, EnvelopeTransform.Factor(s.High, s.Low, s.Low + value, decibels), decibels, bounds),
            EnvelopeHandle.TiltLeft => Tilt(items, s.Last, -value, bounds, says: -1),
            _ => Tilt(items, s.First, value, bounds),
        };
    }

    /// <summary>The points after the panel set an amount: 1 is no change, for Tilt 0.</summary>
    public static EnvelopeChange Set(EnvelopeAmount what, double amount, IReadOnlyList<EnvelopeItem> items,
        EnvelopeTransformOptions options, bool decibels, EnvelopeBounds bounds)
    {
        var s = items.Span()!.Value;
        return what switch
        {
            EnvelopeAmount.Time => Stretch(items, s.Beat(options.Time, options.Set), amount, bounds),
            EnvelopeAmount.Tilt => Tilt(items, s.Beat(options.Time, options.Set), amount * (bounds.Max - bounds.Min), bounds),
            _ => Scale(items, s.Value(options.Values), amount, decibels, bounds),
        };
    }

    private static EnvelopeChange Stretch(IReadOnlyList<EnvelopeItem> items, double anchor, double factor, EnvelopeBounds bounds)
    {
        var move = items.Stretch(anchor, factor, bounds);
        double done = 1 + (Math.Max(EnvelopeTransform.LeastTime, factor) - 1) * move.Share;
        return new(move, Loc.F("clip_envelope.time_says", NotaNum.Pct(done)), AnchorBeat: anchor);
    }

    private static EnvelopeChange Scale(IReadOnlyList<EnvelopeItem> items, double anchor, double factor, bool decibels, EnvelopeBounds bounds)
    {
        var move = items.Scale(anchor, factor, decibels, bounds);
        return new(move, Loc.F("clip_envelope.values_says", NotaNum.Pct(1 + (factor - 1) * move.Share)), AnchorValue: anchor);
    }

    private static EnvelopeChange Tilt(IReadOnlyList<EnvelopeItem> items, double anchor, double rise, EnvelopeBounds bounds, int says = 1)
    {
        var move = items.Tilt(anchor, rise, bounds);
        return new(move, Loc.F("clip_envelope.tilt_says", Signed(says * rise * move.Share / (bounds.Max - bounds.Min))), AnchorBeat: anchor);
    }

    /// <summary>A percentage with its sign: "+30 %", "0 %".</summary>
    public static string Signed(double part)
    {
        double whole = Math.Round(part, 2);
        return whole == 0 ? NotaNum.Pct(0) : (whole > 0 ? "+" : "") + NotaNum.Pct(whole);
    }

    // ---- drawing ----

    public static void Draw(DrawingContext ctx, Rect frame, Rect area, EnvelopeHandle hot, bool handles)
    {
        ctx.DrawRectangle(null, Edge, frame);
        if (!handles) return;
        foreach (var handle in All)
        {
            var p = At(handle, frame, area);
            var square = new Rect(p.X - 4, p.Y - 4, 8, 8);
            IBrush fill = handle == hot ? NotaPalette.Accent : NotaPalette.TextPrimary;
            if (handle is not (EnvelopeHandle.TiltLeft or EnvelopeHandle.TiltRight)) ctx.DrawRectangle(fill, Ring, square);
            else
                using (ctx.PushTransform(Matrix.CreateTranslation(-p.X, -p.Y) * Matrix.CreateRotation(Math.PI / 4) * Matrix.CreateTranslation(p.X, p.Y)))
                    ctx.DrawRectangle(fill, Ring, square);
        }
    }

    /// <summary>The time or the value that stays put.</summary>
    public static void Anchor(DrawingContext ctx, EnvelopeFrame f, double? beat, double? value, Rect area)
    {
        if (beat is { } b)
        {
            double x = f.X(b);
            ctx.DrawLine(AnchorLine, new Point(x, area.Top), new Point(x, area.Bottom));
            var ft = Label();
            ctx.DrawText(ft, new Point(x + 4 + ft.Width <= area.Right ? x + 4 : x - 4 - ft.Width, area.Bottom - ft.Height - 2));
        }
        if (value is not { } v) return;
        double y = f.Y(v);
        ctx.DrawLine(AnchorLine, new Point(area.Left, y), new Point(area.Right, y));
        var text = Label();
        ctx.DrawText(text, new Point(area.Left + 6, y - 2 - text.Height >= area.Top ? y - 2 - text.Height : y + 2));
    }

    private static NotaFormattedText Label()
        => new NotaFormattedText(Loc.T("clip_envelope.anchor"), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, 9, NotaPalette.TextSecondary);
}
