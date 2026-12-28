// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Session · the waveform a slot shows of its audio clip, in the grid and in the inspector.

using System;
using Avalonia;
using Avalonia.Media;

namespace Nota.App;

internal static class SessionSlotPreview
{
    // Waveform preview: one bar per peak bucket, centred, scaled to the loudest bucket.
    public static void DrawPeaks(DrawingContext ctx, Rect area, float[]? peaks, int count, IBrush ink)
    {
        if (peaks is null || count <= 0) return;
        float max = 1e-6f;
        for (int i = 0; i < count; i++) max = Math.Max(max, Math.Max(Math.Abs(peaks[i * 2]), Math.Abs(peaks[i * 2 + 1])));
        double step = area.Width / count, bw = Math.Max(1, step * 0.62);
        for (int i = 0; i < count; i++)
        {
            double a = Math.Max(Math.Abs(peaks[i * 2]), Math.Abs(peaks[i * 2 + 1])) / max;
            double h = Math.Max(1, a * area.Height);
            ctx.DrawRectangle(ink, null, new Rect(area.X + i * step, area.Y + (area.Height - h) / 2, bw, h), NotaSkin.MapRadius(0.5), NotaSkin.MapRadius(0.5));
        }
    }
}
