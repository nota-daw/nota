// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>
/// Per-channel (L on top, R on bottom) waveform cache and header toggle for the audio clip editor (#462).
/// Keeps per-channel peak arrays lazily allocated so mono clips and the default combined view pay nothing extra.
/// </summary>
internal sealed class ClipStereoWave
{
    public bool IsStereo;
    public float[]? PeaksL, PeaksR, RmsL, RmsR;
    public int Count;
    public float[]? DetailL, DetailR, DetailRmsL, DetailRmsR;
    public int DetailCount;
    public double DetailF0, DetailF1;

    public bool ShouldSplit => IsStereo && ClipPanelPrefs.AudioSplitChannels;
    public bool HasOverview => PeaksL is not null && PeaksR is not null && Count > 0;

    public void Clear()
    {
        PeaksL = PeaksR = RmsL = RmsR = null;
        Count = 0;
        ClearDetail();
    }

    public void ClearDetail()
    {
        DetailL = DetailR = DetailRmsL = DetailRmsR = null;
        DetailCount = 0;
    }

    public void SetOverview(float[] pL, float[] pR, float[] rL, float[] rR, int count)
    {
        (PeaksL, PeaksR, RmsL, RmsR, Count) = (pL, pR, rL, rR, count);
        ClearDetail();
    }

    public void SetDetail(float[] pL, float[] pR, float[] rL, float[] rR, int count, double f0, double f1)
        => (DetailL, DetailR, DetailRmsL, DetailRmsR, DetailCount, DetailF0, DetailF1) = (pL, pR, rL, rR, count, f0, f1);

    public bool DetailCovers(double f0, double f1, double zoom, double w, double scale, double detailPx)
    {
        if (DetailL is null || DetailR is null || DetailCount <= 0 || DetailF0 > f0 + 1e-12 || DetailF1 < f1 - 1e-12)
            return false;
        double px = (DetailF1 - DetailF0) * zoom * w * scale / DetailCount;
        return px <= detailPx * 1.01 && px >= 0.25;
    }

    public bool CanUseDetail(bool coarse, double c0, double c1)
        => coarse && DetailL is not null && DetailR is not null && DetailCount > 0 && Count > 0
           && (DetailF1 - DetailF0) / DetailCount < 1.0 / Count && DetailF1 > c0 && DetailF0 < c1;

    public static (float[] pL, float[] pR, float[] rL, float[] rR, int count) ReadOverview(
        ClipCollection clips, int clipIndex, bool warped)
    {
        const int buckets = 1024;
        var pL = new float[buckets * 2];
        var pR = new float[buckets * 2];
        var rL = new float[buckets];
        var rR = new float[buckets];
        int nL = warped
            ? clips.ReadWarpFullPeaks(clipIndex, pL, buckets, rL, useOverview: true, PeakChannel.Left)
            : clips.ReadSourcePeaks(clipIndex, pL, buckets, rL, useOverview: true, PeakChannel.Left);
        int nR = warped
            ? clips.ReadWarpFullPeaks(clipIndex, pR, buckets, rR, useOverview: true, PeakChannel.Right)
            : clips.ReadSourcePeaks(clipIndex, pR, buckets, rR, useOverview: true, PeakChannel.Right);
        return (pL, pR, rL, rR, Math.Min(nL, nR));
    }

    public static (float[] peaks, float[]? rms, int count) ReadMonoDetail(
        ClipCollection clips, int clipIndex, bool warped, long srcFrames, double f0, double f1, int n)
    {
        var pk = new float[n * 2];
        var rms = new float[n];
        int got = 0;
        if (warped)
        {
            if (clips.TryGetAudioClipInfo(clipIndex, out var wi) && wi.WarpBeats > 0)
                got = clips.ReadWarpPeaksRange(clipIndex, f0 * wi.WarpBeats, f1 * wi.WarpBeats, pk, n, rms, useOverview: true);
        }
        else if (srcFrames > 0)
            got = clips.ReadSourcePeaksRange(clipIndex, f0 * srcFrames, f1 * srcFrames, pk, n, rms, useOverview: true);
        return (pk, rms, got);
    }

    public static void DrawWithDetail(DrawingContext ctx, float[] peaks, float[]? rms, int count,
                                      float[]? dPeaks, float[]? dRms, int dCount, double dF0, double dF1,
                                      double w, double top, double wh, double mid, Func<double, double> fracToX,
                                      Action<float[], float[]?, int, double, double, double, double> drawPeaks)
    {
        if (dPeaks is null) { drawPeaks(peaks, rms, count, 0, 1, mid, wh); return; }
        double xa = fracToX(dF0), xb = fracToX(dF1);
        if (xa > xb) (xa, xb) = (xb, xa);
        if (xa > 0) using (ctx.PushClip(new Rect(0, top, xa, wh))) drawPeaks(peaks, rms, count, 0, 1, mid, wh);
        if (xb < w) using (ctx.PushClip(new Rect(xb, top, w - xb, wh))) drawPeaks(peaks, rms, count, 0, 1, mid, wh);
        using (ctx.PushClip(new Rect(Math.Max(0, xa), top, Math.Max(0, Math.Min(w, xb) - Math.Max(0, xa)), wh)))
            drawPeaks(dPeaks, dRms, dCount, dF0, dF1, mid, wh);
    }

    public void DrawArea(DrawingContext ctx, float[]? peaks, float[]? rms, int count,
                         float[]? dPeaks, float[]? dRms, int dCount, double dF0, double dF1,
                         double w, double top, double wh, double zoom, double scale, double detailPx,
                         double c0, double c1, IPen midPen, IBrush dividerInk,
                         Func<double, double, bool> monoDetailCovers, Action requestDetail, Func<double, double> fracToX,
                         Action<float[], float[]?, int, double, double, double, double> drawPeaks)
    {
        if (ShouldSplit && HasOverview && wh > 8)
        {
            DrawSplitArea(ctx, w, top, wh, zoom, scale, detailPx, c0, c1, midPen, dividerInk, requestDetail, fracToX, drawPeaks);
            return;
        }
        double mid = top + wh / 2;
        ctx.DrawLine(midPen, new Point(0, mid), new Point(w, mid));
        if (peaks is null || count <= 0 || wh <= 4) return;
        bool coarse = zoom * w * scale / count > detailPx;
        if (coarse && !monoDetailCovers(c0, c1)) requestDetail();
        bool useDetail = coarse && dPeaks is not null && dCount > 0
                         && (dF1 - dF0) / dCount < 1.0 / count && dF1 > c0 && dF0 < c1;
        DrawWithDetail(ctx, peaks, rms, count, useDetail ? dPeaks : null, dRms, dCount, dF0, dF1, w, top, wh, mid, fracToX, drawPeaks);
    }

    public static void SyncEditor(ToggleButton chip, bool stereo, bool trackAvailable, ClipCollection clips, int clipIndex,
                                  bool warped, Action<bool> setStereo, Func<bool> hasOverview,
                                  Action<(float[], float[], float[], float[], int)> setPeaks, Action clearPeaks, bool forceReload)
    {
        chip.IsVisible = stereo;
        setStereo(stereo);
        if (stereo && ClipPanelPrefs.AudioSplitChannels)
        {
            if ((forceReload || !hasOverview()) && trackAvailable) setPeaks(ReadOverview(clips, clipIndex, warped));
        }
        else if (forceReload) clearPeaks();
    }

    public void DrawSplitArea(DrawingContext ctx, double w, double top, double wh, double zoom, double scale,
                              double detailPx, double c0, double c1, IPen midPen, IBrush dividerInk,
                              Action requestDetail, Func<double, double> fracToX,
                              Action<float[], float[]?, int, double, double, double, double> drawPeaks)
    {
        bool coarse = zoom * w * scale / Count > detailPx;
        if (coarse && !DetailCovers(c0, c1, zoom, w, scale, detailPx)) requestDetail();
        bool useDetail = CanUseDetail(coarse, c0, c1);
        DrawSplit(ctx, w, top, wh, midPen, dividerInk, (hr, mid, isLeft) =>
            DrawWithDetail(ctx, isLeft ? PeaksL! : PeaksR!, isLeft ? RmsL : RmsR, Count,
                useDetail ? (isLeft ? DetailL : DetailR) : null, isLeft ? DetailRmsL : DetailRmsR,
                DetailCount, DetailF0, DetailF1, w, hr.Y, hr.Height, mid, fracToX, drawPeaks));
    }

    public static (float[] pL, float[] pR, float[] rL, float[] rR, int count) ReadDetail(
        ClipCollection clips, int clipIndex, bool warped, long srcFrames, double f0, double f1, int n)
    {
        var pL = new float[n * 2];
        var pR = new float[n * 2];
        var rL = new float[n];
        var rR = new float[n];
        int nL = 0, nR = 0;
        if (warped)
        {
            if (clips.TryGetAudioClipInfo(clipIndex, out var wi) && wi.WarpBeats > 0)
            {
                nL = clips.ReadWarpPeaksRange(clipIndex, f0 * wi.WarpBeats, f1 * wi.WarpBeats, pL, n, rL, useOverview: true, PeakChannel.Left);
                nR = clips.ReadWarpPeaksRange(clipIndex, f0 * wi.WarpBeats, f1 * wi.WarpBeats, pR, n, rR, useOverview: true, PeakChannel.Right);
            }
        }
        else if (srcFrames > 0)
        {
            nL = clips.ReadSourcePeaksRange(clipIndex, f0 * srcFrames, f1 * srcFrames, pL, n, rL, useOverview: true, PeakChannel.Left);
            nR = clips.ReadSourcePeaksRange(clipIndex, f0 * srcFrames, f1 * srcFrames, pR, n, rR, useOverview: true, PeakChannel.Right);
        }
        return (pL, pR, rL, rR, Math.Min(nL, nR));
    }

    public static void DrawSplit(DrawingContext ctx, double w, double top, double wh, IPen midPen, IBrush dividerInk,
                                 Action<Rect, double, bool> drawHalf)
    {
        var area = new Rect(0, top, w, wh);
        var (midL, midR, _) = StereoWaveforms.SplitGeometry(area);
        var (topRect, botRect) = StereoWaveforms.SplitRects(area);
        ctx.DrawLine(midPen, new Point(0, midL), new Point(w, midL));
        ctx.DrawLine(midPen, new Point(0, midR), new Point(w, midR));
        StereoWaveforms.DrawDivider(ctx, area, dividerInk);
        using (ctx.PushClip(topRect)) drawHalf(topRect, midL, true);
        using (ctx.PushClip(botRect)) drawHalf(botRect, midR, false);
    }

    public static ToggleButton CreateToggle()
    {
        var b = new ToggleButton
        {
            Content = "L/R",
            Padding = new Thickness(7, 0),
            Classes = { "chip", "flat" },
            IsVisible = false,
        };
        ToolTip.SetTip(b, Loc.T("audio_clip_editor.split_channels_tip"));
        void Paint() => b.IsChecked = ClipPanelPrefs.AudioSplitChannels;
        b.Click += (_, _) => ClipPanelPrefs.SetAudioSplitChannels(b.IsChecked == true);
        b.AttachedToVisualTree += (_, _) => { Paint(); ClipPanelPrefs.AudioSplitChannelsChanged += Paint; };
        b.DetachedFromVisualTree += (_, _) => { ClipPanelPrefs.AudioSplitChannelsChanged -= Paint; };
        Paint();
        return b;
    }
}
