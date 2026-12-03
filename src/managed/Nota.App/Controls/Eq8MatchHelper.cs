// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Offline / message-thread EQ Match solver for Nota EQ-8: fits up to 8 Bell / LowShelf / HighShelf
// bands from a measured spectrum delta (captured snapshot or external sidechain vs current signal).

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

/// <summary>Session-wide shared reference spectrum bank for cross-track EQ Match.</summary>
internal static class Eq8MatchBank
{
    public static float[]? SharedRefSpec { get; set; }
    public static string? SharedRefLabel { get; set; }
    public static double AmountFraction { get; set; } = 0.75;
    public static bool AdaptivePeakMode { get; set; }
    public static bool PreviewRef { get; set; } = true;
}

internal sealed class Eq8MatchState
{
    public float[]? SourceSpec { get; set; }
    public float[]? LocalRefSpec { get; set; }
    public float[]? RefSpec => LocalRefSpec ?? Eq8MatchBank.SharedRefSpec;
    public bool IsCapturingSource { get; set; }
    public bool IsCapturingRef { get; set; }
}

internal static class Eq8MatchHelper
{
    private const int SpecN = Eq8.kSpec;

    /// <summary>Synthesize an ideal pink −4.5 dB/oct target spectrum anchored around 1 kHz level of `srcSpec`.</summary>
    public static float[] BuildPinkTarget(float[]? srcSpec)
    {
        var dst = new float[SpecN];
        double anchorDb = -36.0;
        if (srcSpec is not null)
        {
            int cnt = 0;
            double sum = 0;
            for (int i = SpecN / 3; i < (SpecN * 2) / 3 && i < srcSpec.Length; i++)
            {
                if (srcSpec[i] <= -95f) continue;
                sum += srcSpec[i];
                cnt++;
            }
            if (cnt > 0) anchorDb = sum / cnt;
        }
        for (int i = 0; i < SpecN; i++)
        {
            double f = EqMath.NToFreq(i / (double)(SpecN - 1));
            dst[i] = (float)Math.Clamp(anchorDb - 4.5 * Math.Log2(f / 1000.0), -110.0, 6.0);
        }
        return dst;
    }

    /// <summary>Compute 8 balanced or peak-adaptive EQ bands matching `refSpec - srcSpec` and apply atomically in one Undo group.</summary>
    public static void ApplyMatch(
        IAudioEngine engine,
        int track,
        int device,
        float[] srcSpec,
        float[] refSpec,
        double amountFraction = 0.75,
        bool adaptivePeak = false)
    {
        if (srcSpec.Length < SpecN || refSpec.Length < SpecN) return;

        double[] centers = { 45, 110, 260, 620, 1500, 3600, 8200, 14000 };
        var deltaCurve = new double[SpecN];
        var validBin = new bool[SpecN];
        for (int i = 0; i < SpecN; i++)
        {
            validBin[i] = srcSpec[i] > -95f && refSpec[i] > -95f;
            if (validBin[i]) deltaCurve[i] = refSpec[i] - srcSpec[i];
        }

        // Smooth delta over ±3 neighbors (~1/2 octave) for adaptive peak/dip tracking.
        var smoothDelta = new double[SpecN];
        for (int i = 0; i < SpecN; i++)
        {
            double s = 0; int c = 0;
            for (int j = Math.Max(0, i - 3); j <= Math.Min(SpecN - 1, i + 3); j++)
                if (validBin[j]) { s += deltaCurve[j]; c++; }
            smoothDelta[i] = c > 0 ? s / c : 0;
        }

        var bands = new (int Type, double Freq, double Gain, double Q)[EqMath.Bands];
        double gainCap = Math.Clamp(Math.Max(12.0, 18.0 * amountFraction), 6.0, 24.0);

        for (int b = 0; b < EqMath.Bands; b++)
        {
            double lo = b == 0 ? 25.0 : Math.Sqrt(centers[b - 1] * centers[b]);
            double hi = b == EqMath.Bands - 1 ? 18000.0 : Math.Sqrt(centers[b] * centers[b + 1]);
            int i0 = Math.Clamp((int)Math.Round(EqMath.FreqToN(lo) * (SpecN - 1)), 0, SpecN - 1);
            int i1 = Math.Clamp((int)Math.Round(EqMath.FreqToN(hi) * (SpecN - 1)), i0, SpecN - 1);

            double avg = 0; int cnt = 0;
            int peakIdx = (i0 + i1) / 2;
            double bestAbs = -1.0;
            for (int i = i0; i <= i1; i++)
            {
                if (!validBin[i]) continue;
                avg += deltaCurve[i];
                cnt++;
                double ad = Math.Abs(smoothDelta[i]);
                if (ad > bestAbs) { bestAbs = ad; peakIdx = i; }
            }

            double freq = centers[b];
            double rawDelta = cnt > 0 ? avg / cnt : 0.0;
            double q = b is 0 or 7 ? 0.71 : 1.15;

            if (adaptivePeak && cnt > 0 && b is > 0 and < EqMath.Bands - 1)
            {
                freq = Math.Clamp(EqMath.NToFreq(peakIdx / (double)(SpecN - 1)), lo * 1.05, hi * 0.95);
                rawDelta = 0.65 * smoothDelta[peakIdx] + 0.35 * rawDelta;
                double prominence = Math.Abs(smoothDelta[peakIdx] - (avg / cnt));
                q = Math.Clamp(1.15 + prominence * 0.18, 1.0, 2.8);
            }

            double delta = cnt > 0 ? Math.Clamp(rawDelta * amountFraction, -gainCap, gainCap) : 0.0;
            int ty = b == 0 ? EqMath.LowShelf : b == EqMath.Bands - 1 ? EqMath.HighShelf : EqMath.Bell;
            bands[b] = (ty, freq, delta, q);
        }

        engine.BeginUndoGroup();
        try
        {
            for (int b = 0; b < EqMath.Bands; b++)
            {
                EqActions.WriteParam(engine, track, device, Eq8.P(b, Eq8.On), Math.Abs(bands[b].Gain) > 0.25 ? 1f : 0f);
                EqActions.WriteParam(engine, track, device, Eq8.P(b, Eq8.TypeF), bands[b].Type);
                EqActions.WriteParam(engine, track, device, Eq8.P(b, Eq8.FreqF), (float)bands[b].Freq);
                EqActions.WriteParam(engine, track, device, Eq8.P(b, Eq8.GainF), (float)bands[b].Gain);
                EqActions.WriteParam(engine, track, device, Eq8.P(b, Eq8.QF), (float)bands[b].Q);
                EqActions.WriteParam(engine, track, device, Eq8.SlopeBase + b, 0f);
                EqActions.WriteParam(engine, track, device, Eq8.ChannelBase + b, EqMath.St);
            }
        }
        finally { engine.EndUndoGroup(); }
    }

    public static Control BuildMatchPanel(
        IAudioEngine engine,
        int track,
        int device,
        Eq8MatchState state,
        Func<float[]?> getLivePre,
        Func<(bool Valid, float[] Spec)> getSidechain,
        Action<float[]?> setOverlay,
        Action onSidechainPicked,
        Action onApplied,
        out Action syncStatus,
        bool compact = false)
    {
        var status = new TextBlock { FontSize = 8.5, Foreground = TextSecondary, TextWrapping = TextWrapping.Wrap };
        static string TrackTag(IAudioEngine e, int tr)
        {
            for (int i = 0; i < e.TrackCount; i++)
                if (e.TryGetTrackInfo(i, out var ti) && ti.Id == tr) return TrackNames.Of(e, ti);
            return Loc.T("device.eq.match.ready");
        }

        float[]? shownOverlay = null;
        bool overlayInit = false;
        void SyncOverlay()
        {
            var next = Eq8MatchBank.PreviewRef ? state.RefSpec : null;
            if (overlayInit && ReferenceEquals(shownOverlay, next)) return;
            overlayInit = true;
            shownOverlay = next;
            setOverlay(next);
        }

        var capSrcBtn = new Button { FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        var capRefBtn = new Button { FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        var pinkBtn = new Button { Content = Loc.T("device.eq.match.pink_target"), FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        var clearBtn = new Button { Content = Loc.T("device.eq.match.reset"), FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        var matchScBtn = new Button { Content = Loc.T("device.eq.match.apply_sidechain"), FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        var applyBtn = new Button { Content = Loc.T("device.eq.match.apply_fit"), FontSize = 8.5, Height = 20, Padding = new Thickness(6, 0) };
        Action? scSync = null;

        void UpdateStatus()
        {
            var livePre = getLivePre();
            bool hasSrc = state.SourceSpec is not null;
            var sc = getSidechain();
            scSync?.Invoke();
            string srcTxt = state.IsCapturingSource ? Loc.T("device.eq.match.capturing")
                : hasSrc ? Loc.T("device.eq.match.ready") : Loc.T("device.eq.match.none");
            string refTxt = state.IsCapturingRef ? Loc.T("device.eq.match.capturing")
                : state.LocalRefSpec is not null ? Loc.T("device.eq.match.ready")
                : Eq8MatchBank.SharedRefSpec is not null ? (Eq8MatchBank.SharedRefLabel ?? Loc.T("device.eq.match.ready"))
                : sc.Valid ? Loc.T("device.eq.match.sidechain_name") : Loc.T("device.eq.match.none");
            string nextStatus = Loc.F("device.eq.match.status", srcTxt, refTxt);
            if (status.Text != nextStatus) status.Text = nextStatus;
            bool canApplySrc = hasSrc || livePre is not null;
            matchScBtn.IsEnabled = canApplySrc && sc.Valid;
            applyBtn.IsEnabled = canApplySrc && (state.RefSpec is not null || sc.Valid);
            SyncOverlay();
        }

        DispatcherTimer? capTimer = null;
        void StopCapture()
        {
            capTimer?.Stop();
            capTimer = null;
            state.IsCapturingSource = false;
            state.IsCapturingRef = false;
            capSrcBtn.Content = Loc.T("device.eq.match.capture_current");
            capRefBtn.Content = Loc.T("device.eq.match.capture_reference");
            UpdateStatus();
        }

        void StartAccumulate(bool isRef)
        {
            if ((isRef && state.IsCapturingRef) || (!isRef && state.IsCapturingSource)) { StopCapture(); return; }
            StopCapture();
            var acc = new double[SpecN];
            int count = 0;
            void AddFrame(float[]? frame)
            {
                if (frame is null || frame.Length < SpecN) return;
                bool any = false;
                for (int i = 0; i < SpecN; i++) if (frame[i] > -130f) { any = true; break; }
                if (!any) return;
                for (int i = 0; i < SpecN; i++) acc[i] += Math.Pow(10.0, Math.Clamp(frame[i], -140f, 12f) / 10.0);
                count++;
                var avg = new float[SpecN];
                for (int i = 0; i < SpecN; i++)
                    avg[i] = count > 0 ? (float)Math.Max(-140.0, 10.0 * Math.Log10(Math.Max(1e-14, acc[i] / count))) : frame[i];
                if (isRef)
                {
                    state.LocalRefSpec = avg;
                    Eq8MatchBank.SharedRefSpec = (float[])avg.Clone();
                    Eq8MatchBank.SharedRefLabel = TrackTag(engine, track);
                }
                else
                {
                    state.SourceSpec = avg;
                }
            }

            AddFrame(getLivePre());
            if (isRef) state.IsCapturingRef = true;
            else state.IsCapturingSource = true;
            capSrcBtn.Content = state.IsCapturingSource ? Loc.T("device.eq.match.capturing") : Loc.T("device.eq.match.capture_current");
            capRefBtn.Content = state.IsCapturingRef ? Loc.T("device.eq.match.capturing") : Loc.T("device.eq.match.capture_reference");
            UpdateStatus();

            int ticks = 0;
            capTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            capTimer.Tick += (_, _) =>
            {
                AddFrame(getLivePre());
                UpdateStatus();
                if (++ticks >= 44) StopCapture(); // ~2 s accumulation window
            };
            capTimer.Start();
        }

        capSrcBtn.Content = Loc.T("device.eq.match.capture_current");
        capRefBtn.Content = Loc.T("device.eq.match.capture_reference");
        capSrcBtn.Click += (_, _) => StartAccumulate(isRef: false);
        capRefBtn.Click += (_, _) => StartAccumulate(isRef: true);
        pinkBtn.Click += (_, _) =>
        {
            StopCapture();
            var pink = BuildPinkTarget(state.SourceSpec ?? getLivePre());
            state.LocalRefSpec = pink;
            Eq8MatchBank.SharedRefSpec = (float[])pink.Clone();
            Eq8MatchBank.SharedRefLabel = Loc.T("device.eq.match.pink_target");
            UpdateStatus();
        };
        clearBtn.Click += (_, _) =>
        {
            StopCapture();
            state.SourceSpec = null;
            state.LocalRefSpec = null;
            Eq8MatchBank.SharedRefSpec = null;
            Eq8MatchBank.SharedRefLabel = null;
            UpdateStatus();
        };

        var scPickBtn = EqActions.BuildSidechainDropdown(engine, track, device, () => { UpdateStatus(); onSidechainPicked(); }, out scSync);

        // Amount slider (0..200%, default 75%)
        var amtVal = new TextBlock { FontSize = 8, Foreground = TextPrimary, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        amtVal.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        amtVal.Text = NotaNum.F($"{Eq8MatchBank.AmountFraction * 100:0}\u2009%");
        SliderTrack? amtTrk = null;
        amtTrk = new SliderTrack
        {
            Norm = Math.Clamp(Eq8MatchBank.AmountFraction / 2.0, 0, 1), Ink = AccentBright,
            Reset = () =>
            {
                Eq8MatchBank.AmountFraction = 0.75;
                amtTrk!.Norm = 0.75 / 2.0;
                amtVal.Text = NotaNum.F($"75\u2009%");
            },
        };
        amtTrk.Changed += v =>
        {
            Eq8MatchBank.AmountFraction = Math.Clamp(v * 2.0, 0, 2.0);
            amtVal.Text = NotaNum.F($"{Eq8MatchBank.AmountFraction * 100:0}\u2009%");
        };
        ToolTip.SetTip(amtTrk, Loc.T("device.eq.match.amount_tip"));
        var amtRow = new Grid { ColumnDefinitions = new ColumnDefinitions("44,*,34"), ColumnSpacing = 4, Height = 14 };
        var amtLbl = new TextBlock { Text = NotaText.Label(Loc.T("device.eq.match.amount")), FontSize = NotaType.KnobLabel, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        amtRow.Children.Add(amtLbl);
        Grid.SetColumn(amtTrk, 1); amtRow.Children.Add(amtTrk);
        Grid.SetColumn(amtVal, 2); amtRow.Children.Add(amtVal);

        // Mode toggle (Balanced / Adaptive) + Ref curve preview toggle
        var modeSeg = Segments(
            new[] { Loc.T("device.eq.match.mode_balanced"), Loc.T("device.eq.match.mode_peak") },
            () => Eq8MatchBank.AdaptivePeakMode ? 1 : 0,
            i => Eq8MatchBank.AdaptivePeakMode = i == 1,
            out var modeSync, padX: 4);
        ToolTip.SetTip(modeSeg, Loc.T("device.eq.match.mode_tip"));
        var prevSw = Switch(Loc.T("device.eq.match.preview"), () => Eq8MatchBank.PreviewRef,
            () => { Eq8MatchBank.PreviewRef = !Eq8MatchBank.PreviewRef; SyncOverlay(); onApplied(); }, out var prevSync);
        modeSync(); prevSync();

        matchScBtn.Click += (_, _) =>
        {
            StopCapture();
            var sc = getSidechain();
            var src = state.SourceSpec ?? getLivePre();
            if (!sc.Valid || src is null) { UpdateStatus(); return; }
            state.LocalRefSpec = (float[])sc.Spec.Clone();
            Eq8MatchBank.SharedRefSpec = (float[])sc.Spec.Clone();
            Eq8MatchBank.SharedRefLabel = TrackTag(engine, engine.DeviceSidechainSource(track, device));
            ApplyMatch(engine, track, device, src, sc.Spec, Eq8MatchBank.AmountFraction, Eq8MatchBank.AdaptivePeakMode);
            UpdateStatus();
            onApplied();
        };
        applyBtn.Click += (_, _) =>
        {
            StopCapture();
            var src = state.SourceSpec ?? getLivePre();
            var rf = state.RefSpec ?? (getSidechain().Valid ? getSidechain().Spec : null);
            if (src is null || rf is null) { UpdateStatus(); return; }
            ApplyMatch(engine, track, device, src, rf, Eq8MatchBank.AmountFraction, Eq8MatchBank.AdaptivePeakMode);
            UpdateStatus();
            onApplied();
        };

        UpdateStatus();
        syncStatus = UpdateStatus;
        var panel = new StackPanel
        {
            Spacing = compact ? 3 : 4,
            Children =
            {
                status,
                scPickBtn,
                new UniformGrid { Columns = 2, ColumnSpacing = 4, Children = { capSrcBtn, capRefBtn } },
                new UniformGrid { Columns = 2, ColumnSpacing = 4, Children = { pinkBtn, clearBtn } },
                amtRow,
                new DockPanel { Children = { prevSw, modeSeg } },
                new UniformGrid { Columns = 2, ColumnSpacing = 4, Children = { matchScBtn, applyBtn } },
            },
        };
        DockPanel.SetDock(prevSw, Dock.Right);
        panel.DetachedFromVisualTree += (_, _) => capTimer?.Stop();
        return panel;
    }

    public static void ShowMatchFlyout(
        Control anchor,
        IAudioEngine engine,
        int track,
        int device,
        Eq8MatchState state,
        Func<float[]?> getLivePre,
        Func<(bool Valid, float[] Spec)> getSidechain,
        Action<float[]?> setOverlay,
        Action onSidechainPicked,
        Action onApplied)
    {
        var content = BuildMatchPanel(engine, track, device, state, getLivePre, getSidechain, setOverlay, onSidechainPicked, onApplied, out var syncStatus);
        var liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        liveTimer.Tick += (_, _) => syncStatus();
        var fly = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new StackPanel
            {
                Width = 236, Spacing = 5, Margin = new Thickness(2),
                Children =
                {
                    new TextBlock { Text = NotaText.Label(Loc.T("device.eq.match.title")), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = TextPrimary },
                    content,
                },
            },
        };
        fly.Closed += (_, _) => liveTimer.Stop();
        content.DetachedFromVisualTree += (_, _) => liveTimer.Stop();
        liveTimer.Start();
        fly.ShowAt(anchor);
    }
}
