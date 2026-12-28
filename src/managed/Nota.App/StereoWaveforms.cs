// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Media;
using Nota.Application;
using Nota.Engine;

namespace Nota.App;

/// <summary>
/// Height-adaptive dual-channel (L on top, R on bottom) waveform support for Arrangement clips (#440).
/// Keeps per-channel peak arrays lazily allocated so mono clips and compact/standard-height rows
/// pay nothing extra.
/// </summary>
internal static class StereoWaveforms
{
    /// <summary>Minimum clip content height (below the label/band) that triggers stacked L/R waves (~78-80 DIP track height).</summary>
    internal const double MinContentHeight = 56;
    internal const double ChannelGap = 2;
    private const byte DividerAlpha = 0x38;

    internal static bool IsStereo(bool haveSample, int channels) => haveSample && channels >= 2;

    internal static bool ShouldSplit(ArrangementView.ClipVM clip, double contentHeight)
        => clip.IsStereo && !clip.RetainedWarpTiming && contentHeight >= MinContentHeight;

    internal static (double MidL, double MidR, double Amp) SplitGeometry(Rect r)
    {
        double halfH = (r.Height - ChannelGap) * 0.5;
        double amp = Math.Max(0, halfH * 0.5 - 1);
        return (r.Y + halfH * 0.5, r.Y + halfH + ChannelGap + halfH * 0.5, amp);
    }

    internal static (Rect Top, Rect Bottom) SplitRects(Rect r)
    {
        double halfH = Math.Max(0, (r.Height - ChannelGap) * 0.5);
        return (new Rect(r.X, r.Y, r.Width, halfH), new Rect(r.X, r.Y + halfH + ChannelGap, r.Width, halfH));
    }

    internal static void DrawDivider(DrawingContext ctx, Rect r, IBrush ink)
    {
        if (ink is not SolidColorBrush s) return;
        double y = r.Y + (r.Height - ChannelGap) * 0.5 + ChannelGap * 0.5 - 0.5;
        ctx.FillRectangle(NotaPalette.Wash(s, DividerAlpha), new Rect(r.X, y, r.Width, 1));
    }

    internal static bool EnsureOverview(Engine.Engine? engine, ArrangementView.ClipVM c, int trackId)
    {
        if (c.PeaksL is not null && c.PeaksR is not null && c.PeakCountLR > 0) return true;
        if (engine is null || trackId <= 0 || engine.Tracks.FindById(trackId)?.Clips is not { } clips) return false;
        const int buckets = 2048;
        var pL = c.PeaksL is { Length: >= buckets * 2 } oldL ? oldL : new float[buckets * 2];
        var pR = c.PeaksR is { Length: >= buckets * 2 } oldR ? oldR : new float[buckets * 2];
        var rL = c.RmsL is { Length: >= buckets } rl ? rl : new float[buckets];
        var rR = c.RmsR is { Length: >= buckets } rr ? rr : new float[buckets];
        int nL = clips.ReadPeaks(c.ClipIndex, pL, buckets, rL, useOverview: true, PeakChannel.Left);
        int nR = clips.ReadPeaks(c.ClipIndex, pR, buckets, rR, useOverview: true, PeakChannel.Right);
        int n = Math.Min(nL, nR);
        if (n <= 0) return false;
        (c.PeaksL, c.PeaksR, c.RmsL, c.RmsR, c.PeakCountLR) = (pL, pR, rL, rR, n);
        return true;
    }

    internal static bool EnsureDetail(Engine.Engine? engine, ArrangementView.ClipVM c, int trackId,
                                      double f0, double f1, int n, double widthPx, bool tempoAxis,
                                      Func<double, double> audioPeakSeconds)
    {
        n = Math.Clamp(n, 1, 8192);
        if (DetailMatches(c, f0, f1, n, widthPx, tempoAxis, audioPeakSeconds)) return true;
        if (engine is null || trackId <= 0 || engine.Tracks.FindById(trackId)?.Clips is not { } clips
            || !clips.TryGetAudioClipInfo(c.ClipIndex, out var ai)) return false;
        var bufL = EnsureBuf(c.DetailPeaksL, n * 2);
        var bufR = EnsureBuf(c.DetailPeaksR, n * 2);
        var rmsL = EnsureBuf(c.DetailRmsL, n);
        var rmsR = EnsureBuf(c.DetailRmsR, n);
        int got = ReadDetailRange(engine, clips, c.ClipIndex, ai, f0, f1, n, bufL, bufR, rmsL, rmsR);
        if (got <= 0) return false;
        (c.DetailPeaksL, c.DetailPeaksR, c.DetailRmsL, c.DetailRmsR, c.DetailCountLR, c.DetailF0LR, c.DetailF1LR)
            = (bufL, bufR, rmsL, rmsR, got, f0, f1);
        return true;
    }

    private static float[] EnsureBuf(float[]? existing, int minLength)
        => existing is not null && existing.Length >= minLength ? existing : new float[minLength];

    private static bool DetailMatches(ArrangementView.ClipVM c, double f0, double f1, int n,
                                      double widthPx, bool tempoAxis, Func<double, double> audioPeakSeconds)
    {
        if (c.DetailPeaksL is null || c.DetailPeaksR is null || c.DetailCountLR != n) return false;
        return PixelDistance(c, c.DetailF0LR, f0, widthPx, tempoAxis, audioPeakSeconds) < 0.5
            && PixelDistance(c, c.DetailF1LR, f1, widthPx, tempoAxis, audioPeakSeconds) < 0.5;
    }

    private static double PixelDistance(ArrangementView.ClipVM c, double a, double b, double widthPx,
                                        bool tempoAxis, Func<double, double> audioPeakSeconds)
    {
        if (!c.Warped || c.RetainedWarpTiming || !tempoAxis) return Math.Abs(a - b) * widthPx;
        double start = audioPeakSeconds(c.StartBeat), end = audioPeakSeconds(c.StartBeat + c.LengthBeats);
        return Math.Abs(audioPeakSeconds(c.StartBeat + a * c.LengthBeats)
            - audioPeakSeconds(c.StartBeat + b * c.LengthBeats)) / (end - start) * widthPx;
    }

    private static int ReadDetailRange(Engine.Engine engine, ClipCollection clips, int clipIndex, AudioClipInfo ai,
                                       double f0, double f1, int n, float[] bufL, float[] bufR, float[] rmsL, float[] rmsR)
    {
        bool rev = ai.Reversed;
        double a = rev ? 1 - f1 : f0, b = rev ? 1 - f0 : f1;
        int gotL, gotR;
        if (ai.WarpEnabled && ai.WarpBeats > 0)
        {
            double ps = ai.WarpPlayStart, pe = ai.WarpPlayEnd > 0 ? ai.WarpPlayEnd : ai.WarpBeats;
            gotL = clips.ReadWarpPeaksRange(clipIndex, ps + a * (pe - ps), ps + b * (pe - ps), bufL, n, rmsL, useOverview: true, PeakChannel.Left);
            gotR = clips.ReadWarpPeaksRange(clipIndex, ps + a * (pe - ps), ps + b * (pe - ps), bufR, n, rmsR, useOverview: true, PeakChannel.Right);
        }
        else
        {
            double len = ai.LengthFrames;
            if (len <= 0 && engine.Audio.TryGetSampleInfo(ai.SampleId, out var si)) len = si.Frames - ai.SourceOffsetFrames;
            if (len <= 0) return 0;
            gotL = clips.ReadSourcePeaksRange(clipIndex, ai.SourceOffsetFrames + a * len, ai.SourceOffsetFrames + b * len, bufL, n, rmsL, useOverview: true, PeakChannel.Left);
            gotR = clips.ReadSourcePeaksRange(clipIndex, ai.SourceOffsetFrames + a * len, ai.SourceOffsetFrames + b * len, bufR, n, rmsR, useOverview: true, PeakChannel.Right);
        }
        int got = Math.Min(gotL, gotR);
        if (got > 0 && rev)
        {
            Reverse(bufL, rmsL, got);
            Reverse(bufR, rmsR, got);
        }
        return got;
    }

    internal static Rect ClipContentRect(Rect clipRect, bool solid, double nameMinH, double labelH, double bandH)
    {
        if (solid) return new Rect(clipRect.X, clipRect.Y + bandH, clipRect.Width, Math.Max(0, clipRect.Height - bandH));
        double top = clipRect.Height > nameMinH ? labelH : bandH;
        return new Rect(clipRect.X + 1, clipRect.Y + top, Math.Max(0, clipRect.Width - 2), Math.Max(0, clipRect.Height - top - 3));
    }

    internal static void DrawRecBoxMask(DrawingContext ctx, IBrush laneBg, IBrush? selWash,
                                        double rx0, double rx1, double ry, double rh, double viewWidth)
    {
        double mx0 = Math.Max(0, rx0), mx1 = Math.Min(viewWidth, Math.Max(rx0 + 2, rx1));
        if (mx1 <= mx0 || rh <= 2) return;
        var mask = new Rect(mx0, ry + 1, mx1 - mx0, rh - 2);
        ctx.FillRectangle(laneBg, mask);
        if (selWash is not null) ctx.FillRectangle(selWash, mask);
    }

    internal static bool TryDrawSplitRecPeaks(DrawingContext ctx, Recorder recorder, Rect contentRect, Track track,
                                              double px0, int want, double b0, double b1, IBrush brush,
                                              ref float[] bufL, ref float[]? bufR)
    {
        if (contentRect.Height < MinContentHeight || recorder.GetAudioRecordChannels(track) < 2) return false;
        bufR = EnsureBuf(bufR, want * 2);
        int nL = recorder.ReadAudioRecordPeaksRange(track, bufL, want, b0, b1, PeakChannel.Left);
        int nR = recorder.ReadAudioRecordPeaksRange(track, bufR, want, b0, b1, PeakChannel.Right);
        int n = Math.Min(nL, nR);
        if (n <= 0) return true;
        var (midL, midR, halfAmp) = SplitGeometry(contentRect);
        var (topRect, botRect) = SplitRects(contentRect);
        using (ctx.PushClip(contentRect)) DrawDivider(ctx, contentRect, brush);
        using (ctx.PushClip(topRect)) WaveformPainter.FillSteps(ctx, bufL, n, px0, midL, halfAmp, brush);
        using (ctx.PushClip(botRect)) WaveformPainter.FillSteps(ctx, bufR, n, px0, midR, halfAmp, brush);
        return true;
    }

    internal static void DrawSplitChannelPass(DrawingContext ctx, Rect r, IBrush brush,
                                              Action<Rect, double, double, bool> drawChannel)
    {
        var (midL, midR, halfAmp) = SplitGeometry(r);
        var (topRect, botRect) = SplitRects(r);
        DrawDivider(ctx, r, brush);
        drawChannel(topRect, midL, halfAmp, true);
        drawChannel(botRect, midR, halfAmp, false);
    }

    internal static void DrawWaveSeries(DrawingContext ctx, ArrangementView.ClipVM c, float[] pk, float[]? rms, int count,
                                        double fa, double fb, Rect r, IBrush brush, double mid, double amp,
                                        double vx0, double vx1, Func<double, double> fractionAt, Func<double, double> xAt,
                                        WaveformStyle style, double scale, WaveformPainter painter,
                                        Action<double, double, double, Action<double, double, double>> forEachColumn,
                                        Action<StreamGeometryContext, double, double, double, float, float> addColumn)
    {
        double span = fb - fa;
        var loudness = c.Loudness(c.LengthBeats);
        float LevelAt(double fraction) => c.Gain * (float)loudness.At(fraction * c.LengthBeats, fraction * c.LengthBeats);
        if (style == WaveformStyle.Smooth)
        {
            double bf = span / count;
            int i0 = Math.Max(0, (int)Math.Floor((fractionAt(vx0) - fa) / bf) - 1);
            int i1 = Math.Min(count, (int)Math.Ceiling((fractionAt(vx1) - fa) / bf) + 1);
            painter.Begin(scale);
            for (int i = i0; i < i1; i++)
            {
                double fraction = fa + i * bf;
                float g = LevelAt(fraction + bf / 2);
                painter.Add(xAt(fraction), xAt(fraction + bf), Math.Clamp(pk[i * 2] * g, -1f, 1f),
                            Math.Clamp(pk[i * 2 + 1] * g, -1f, 1f), rms is null ? -1f : Math.Min(1f, rms[i] * g));
            }
            using (ctx.PushClip(new Rect(vx0, r.Y, vx1 - vx0, r.Height)))
                painter.Fill(ctx, mid, amp, WaveformPainter.PeakInk(brush), brush);
            return;
        }
        var geo = new StreamGeometry();
        using (var gc = geo.Open())
            forEachColumn(r.X, vx0, vx1, (cx0, cx1, x) =>
            {
                int b0 = Math.Clamp((int)((fractionAt(cx0) - fa) / span * count), 0, count - 1);
                int b1 = Math.Clamp((int)Math.Ceiling((fractionAt(cx1) - fa) / span * count), b0 + 1, count);
                float min = 1f, max = -1f;
                for (int b = b0; b < b1; b++) { min = Math.Min(min, pk[b * 2]); max = Math.Max(max, pk[b * 2 + 1]); }
                if (min > max) return;
                float g = LevelAt(fractionAt(x + 0.5));
                addColumn(gc, x, mid, amp, Math.Clamp(min * g, -1f, 1f), Math.Clamp(max * g, -1f, 1f));
            });
        ctx.DrawGeometry(brush, null, geo);
    }

    internal static void DrawResizeSeries(DrawingContext ctx, float[] pk, float[]? rms, int count, double m0, double m1,
                                          double mTotal, double s0, double span, Rect r, IBrush brush, double mid, double amp,
                                          Func<double, float> levelAt, double vx0, double vx1, Func<double, double> fractionAt,
                                          Func<double, double> xAt, WaveformStyle style, double scale, WaveformPainter painter,
                                          Action<double, double, double, Action<double, double, double>> forEachColumn,
                                          Action<StreamGeometryContext, double, double, double, float, float> addColumn)
    {
        double MaterialAt(double px) => s0 + fractionAt(px) * span;
        if (style == WaveformStyle.Smooth)
        {
            double bm = (m1 - m0) / count;
            int i0 = Math.Max(0, (int)Math.Floor((MaterialAt(vx0) - m0) / bm) - 1);
            int i1 = Math.Min(count, (int)Math.Ceiling((MaterialAt(vx1) - m0) / bm) + 1);
            painter.Begin(scale);
            for (int i = i0; i < i1; i++)
            {
                double ma = m0 + i * bm, mb = ma + bm;
                if (mb <= 0 || ma >= mTotal) continue;
                float gain = levelAt(((ma + mb) / 2 - s0) / span);
                painter.Add(xAt((ma - s0) / span), xAt((mb - s0) / span), Math.Clamp(pk[i * 2] * gain, -1f, 1f),
                            Math.Clamp(pk[i * 2 + 1] * gain, -1f, 1f), rms is null ? -1f : Math.Min(1f, rms[i] * gain));
            }
            using (ctx.PushClip(new Rect(vx0, r.Y, Math.Max(0, vx1 - vx0), r.Height)))
                painter.Fill(ctx, mid, amp, WaveformPainter.PeakInk(brush), brush);
            return;
        }
        var geo = new StreamGeometry();
        using (var g = geo.Open())
            forEachColumn(r.X, vx0, vx1, (cx0, cx1, x) =>
            {
                double a = MaterialAt(cx0), b = MaterialAt(cx1);
                if (b <= 0 || a >= mTotal) return;
                double f0 = Math.Clamp((a - m0) / (m1 - m0), 0, 1), f1 = Math.Clamp((b - m0) / (m1 - m0), 0, 1);
                int b0 = Math.Clamp((int)(f0 * count), 0, count - 1);
                int b1 = Math.Clamp((int)Math.Ceiling(f1 * count), b0 + 1, count);
                float min = 1f, max = -1f;
                for (int k = b0; k < b1; k++) { min = Math.Min(min, pk[k * 2]); max = Math.Max(max, pk[k * 2 + 1]); }
                if (min > max) return;
                float gain = levelAt(fractionAt(x + 0.5));
                addColumn(g, x, mid, amp, Math.Clamp(min * gain, -1f, 1f), Math.Clamp(max * gain, -1f, 1f));
            });
        ctx.DrawGeometry(brush, null, geo);
    }

    private static void Reverse(float[] buf, float[] rms, int count)
    {
        for (int i = 0, j = count - 1; i < j; i++, j--)
        {
            (buf[i * 2], buf[j * 2]) = (buf[j * 2], buf[i * 2]);
            (buf[i * 2 + 1], buf[j * 2 + 1]) = (buf[j * 2 + 1], buf[i * 2 + 1]);
            (rms[i], rms[j]) = (rms[j], rms[i]);
        }
    }

    /// <summary>Lazy per-channel full-material peak cache for live clip edge trim/resize.</summary>
    internal sealed class ResizeCache
    {
        public float[]? PeaksL, PeaksR, RmsL, RmsR;
        public int Count;
        public float[]? DetailL, DetailR, DetailRmsL, DetailRmsR;
        public int DetailCount;
        public double DetailM0, DetailM1;

        public void Reset()
        {
            Count = 0;
            DetailCount = 0;
            DetailM0 = DetailM1 = 0;
        }

        public bool EnsureOverview(Engine.Engine? engine, int trackId, int clipIndex, bool warped)
        {
            if (Count > 0 && PeaksL is not null && PeaksR is not null) return true;
            if (engine?.Tracks.FindById(trackId)?.Clips is not { } clips) return false;
            const int buckets = 2048;
            PeaksL ??= new float[buckets * 2];
            PeaksR ??= new float[buckets * 2];
            RmsL ??= new float[buckets];
            RmsR ??= new float[buckets];
            int nL = warped
                ? clips.ReadWarpFullPeaks(clipIndex, PeaksL, buckets, RmsL, useOverview: true, PeakChannel.Left)
                : clips.ReadSourcePeaks(clipIndex, PeaksL, buckets, RmsL, useOverview: true, PeakChannel.Left);
            int nR = warped
                ? clips.ReadWarpFullPeaks(clipIndex, PeaksR, buckets, RmsR, useOverview: true, PeakChannel.Right)
                : clips.ReadSourcePeaks(clipIndex, PeaksR, buckets, RmsR, useOverview: true, PeakChannel.Right);
            Count = Math.Min(nL, nR);
            return Count > 0;
        }

        public bool EnsureDetail(ClipCollection clips, int clipIndex, bool warped, double lm0, double lm1, int n)
        {
            if (DetailL is not null && DetailR is not null && DetailCount > 0 && DetailM0 == lm0 && DetailM1 == lm1)
                return true;
            DetailL ??= new float[8192 * 2];
            DetailR ??= new float[8192 * 2];
            DetailRmsL ??= new float[8192];
            DetailRmsR ??= new float[8192];
            int nL = warped
                ? clips.ReadWarpPeaksRange(clipIndex, lm0, lm1, DetailL, n, DetailRmsL, useOverview: true, PeakChannel.Left)
                : clips.ReadSourcePeaksRange(clipIndex, lm0, lm1, DetailL, n, DetailRmsL, useOverview: true, PeakChannel.Left);
            int nR = warped
                ? clips.ReadWarpPeaksRange(clipIndex, lm0, lm1, DetailR, n, DetailRmsR, useOverview: true, PeakChannel.Right)
                : clips.ReadSourcePeaksRange(clipIndex, lm0, lm1, DetailR, n, DetailRmsR, useOverview: true, PeakChannel.Right);
            DetailCount = Math.Min(nL, nR);
            (DetailM0, DetailM1) = (lm0, lm1);
            return DetailCount > 0;
        }
    }
}
