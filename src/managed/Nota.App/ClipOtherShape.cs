// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The other shape of an audio clip while one is edited (specs/148): a faint dashed line with its
// name, the ADSR behind Volume and Volume behind the ADSR, because the wave follows both.

using System;
using Avalonia;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

internal static class ClipOtherShape
{
    private static readonly IPen Dashes = new Pen(NotaPalette.TextTertiary, 1.2) { DashStyle = new DashStyle([4, 3], 0) };

    public static void Adsr(DrawingContext ctx, AdsrFrame f, ClipMaterial material, ClipAdsrSettings adsr, Rect area)
    {
        if (adsr.IsIdentity) return;
        AdsrLine(ctx, f, material, adsr, Dashes);
        Name(ctx, "ADSR", f, area, share => adsr.GainAt(material.ClipBeatAt(share, f.Len), f.Len));
    }

    /// <summary>The ADSR over the material: of a looped clip, what its first pass gets.</summary>
    public static void AdsrLine(DrawingContext ctx, AdsrFrame f, ClipMaterial material, ClipAdsrSettings adsr, IPen pen)
    {
        if (material.Loop is null) { ClipAdsrKit.DrawCurve(ctx, f, adsr, pen); return; }
        double width = f.Right - f.Left;
        if (width <= 0) return;
        Point At(double x) => new(x, f.Y(adsr.GainAt(material.ClipBeatAt((x - f.Left) / width, f.Len), f.Len)));
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(At(f.Left), false);
            double step = Math.Max(1, width / 4000);
            for (double x = f.Left + step; x < f.Right; x += step) g.LineTo(At(x));
            g.LineTo(At(f.Right));
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, line);
    }

    public static void Volume(DrawingContext ctx, AdsrFrame f, AutomationPoint[] points, double beats, string name, Rect area)
    {
        if (points.Length == 0) return;
        var frame = new EnvelopeFrame(beat => f.Left + beat / beats * (f.Right - f.Left), x => (x - f.Left) / (f.Right - f.Left) * beats,
            f.Top, f.Bottom, 0, 1, beats);
        ClipEnvelopeDrawing.Line(ctx, frame, Array.ConvertAll(points, p => new EnvelopeItem(p)), Dashes, f.Left, f.Right);
        var level = new ClipLoudness(ClipAdsrSettings.Identity, beats, points);
        Name(ctx, name, f, area, share => level.At(0, share * beats));
    }

    // Under the line, at two thirds of what is on screen.
    private static void Name(DrawingContext ctx, string name, AdsrFrame f, Rect area, Func<double, double> levelAt)
    {
        double left = Math.Max(area.Left, f.Left), right = Math.Min(area.Right, f.Right);
        if (right - left < 60) return;
        double x = left + (right - left) * 0.67;
        var ft = new NotaFormattedText(name, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, 9, NotaPalette.TextSecondary);
        double y = f.Y(levelAt((x - f.Left) / (f.Right - f.Left)));
        ctx.DrawText(ft, new Point(x, y + 4 + ft.Height > area.Bottom ? y - 4 - ft.Height : y + 4));
    }
}
