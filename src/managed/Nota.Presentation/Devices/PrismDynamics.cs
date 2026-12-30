// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Devices;

/// <summary>Prism's normalized values and shared gestures. Band 0 is Low in saved projects
/// even though High is drawn first. The card size keeps its old slot at 52.</summary>
public static class PrismDynamics
{
    public const int Amount = 0, Output = 1, BandsP = 2, XoverLow = 3, XoverHigh = 4, Detect = 5,
        Lookahead = 6, AutoMakeup = 7, SoftClip = 8, ScListen = 9, Solo = 10, PeakHold = 11, Mix = 12,
        TimeScale = 53, Upward = 54, Downward = 55, InputTrim = 56, LowOn = 57, MidOn = 58, HighOn = 59,
        StereoLink = 60, MidSide = 61, LowSideSuppress = 62, Feedback = 63, Delta = 64, DepthScale = 65;
    public const int AboveThresh = 0, AboveRatio = 1, Attack = 2, Release = 3, Gain = 4,
        BelowOn = 5, BelowThresh = 6, BelowRatio = 7, BelowAttack = 8, BelowRelease = 9,
        Floor = 10, Knee = 11, AutoRelease = 12;
    /// <summary>Pseudo-field returned by <see cref="Hit"/> when clicking the open middle window
    /// between BelowThresh and AboveThresh so dragging shifts both thresholds together.</summary>
    public const int BothThresh = 99;
    public static int BP(int band, int field) => 13 + band * 13 + field;
    public static int BandOn(int band) => LowOn + band;
    public static bool IsActive(int band, int count) => band == 1 || (band == 0 && count >= 2) || (band == 2 && count == 3);

    public static double ThrA(double v) => -60 + 60 * v;
    public static double ThrB(double v) => -80 + 80 * v;
    public static double RatioB(double v) => Math.Pow(4, 2 * v - 1);
    public static double BelowPosition(double ratio, bool expand)
        => .5 + (expand ? .5 : -.5) * Math.Log(Math.Clamp(ratio, 1, 4), 4);
    public static double BelowSlope(double v, double depth, double lift)
        => (RatioB(v) - 1) * depth * (v < .5 ? lift : 1);
    public static double Position(int field, double v) => field == AboveThresh ? .25 + .75 * v : v;

    public const double HandleHalf = 3.5;

    /// <summary>Visual and hit-test centers for the Below (left) and Above (right) threshold
    /// grips. Bookend placement keeps both grips separate even when thresholds touch or meet
    /// at the plot edges.</summary>
    public static (double Left, double Right) HandleCenters(double left, double right, double width)
    {
        double w = Math.Max(HandleHalf * 4, width);
        if (left <= right)
        {
            double lo = Math.Clamp(left - HandleHalf, HandleHalf, w - HandleHalf * 3);
            double hi = Math.Clamp(right + HandleHalf, HandleHalf * 3, w - HandleHalf);
            if (hi - lo < HandleHalf * 2)
            {
                double mid = Math.Clamp((left + right) * 0.5, HandleHalf * 2, w - HandleHalf * 2);
                lo = mid - HandleHalf;
                hi = mid + HandleHalf;
            }
            return (lo, hi);
        }
        return (Math.Clamp(left, HandleHalf, w - HandleHalf), Math.Clamp(right, HandleHalf, w - HandleHalf));
    }

    // Threshold grips take priority over region interiors and use the same non-overlapping
    // centers as the drawn bookend handles.
    public static int Hit(double x, double left, double right, double width = 300)
    {
        var (loC, hiC) = HandleCenters(left, right, width);
        double dl = Math.Abs(x - loC), dr = Math.Abs(x - hiC);
        if (Math.Min(dl, dr) <= 6.5)
        {
            if (left <= right && Math.Abs(dl - dr) < 1e-6)
                return x <= (loC + hiC) * 0.5 ? BelowThresh : AboveThresh;
            return dl <= dr ? BelowThresh : AboveThresh;
        }
        if (x < left && x > right) return Math.Abs(x - left) < Math.Abs(x - right) ? BelowRatio : AboveRatio;
        if (x < left) return BelowRatio;
        if (x > right) return AboveRatio;
        return BothThresh;
    }

    /// <summary>Shifts both thresholds together by the same dB delta while preserving their gap
    /// and staying within Below (−80..0 dB) and Above (−60..0 dB) bounds.</summary>
    public static (double Lo, double Hi) DragBothThresholds(double startLo, double startHi, double dxFrac)
    {
        double loDb = ThrB(startLo), hiDb = ThrA(startHi);
        double minDelta = Math.Max(-80.0 - loDb, -60.0 - hiDb);
        double maxDelta = Math.Min(0.0 - loDb, 0.0 - hiDb);
        double dDb = Math.Clamp(dxFrac * 80.0, minDelta, maxDelta);
        return (Math.Clamp((loDb + dDb + 80.0) / 80.0, 0, 1), Math.Clamp((hiDb + dDb + 60.0) / 60.0, 0, 1));
    }

    /// <summary>Push-through threshold drag: crossing the partner threshold smoothly pushes it
    /// along instead of hitting a wall, keeping BelowThresh &lt;= AboveThresh within bounds.</summary>
    public static (double Lo, double Hi) PushThreshold(int field, double rawValue, double otherNorm)
    {
        double v = Math.Clamp(rawValue, 0, 1);
        if (field == BelowThresh)
        {
            double loDb = ThrB(v), hiDb = ThrA(otherNorm);
            double nextHi = loDb > hiDb ? Math.Clamp((loDb + 60.0) / 60.0, 0, 1) : otherNorm;
            return (v, nextHi);
        }
        double aDb = ThrA(v), bDb = ThrB(otherNorm);
        double nextLo = aDb < bDb ? Math.Clamp((aDb + 80.0) / 80.0, 0, 1) : otherNorm;
        return (nextLo, v);
    }

    /// <summary>When both thresholds start touching (within 0.5 dB), dragging in the blocked
    /// direction automatically switches to the threshold that can move that way so the pair
    /// never gets stuck.</summary>
    public static int ResolveThresholdTarget(int initialField, double dxPx, double loNorm, double hiNorm)
    {
        if (Math.Abs(ThrA(hiNorm) - ThrB(loNorm)) > 0.5) return initialField;
        if (initialField == BelowThresh && dxPx > 2 && hiNorm < 0.999) return AboveThresh;
        if (initialField == AboveThresh && dxPx < -2 && loNorm > 0.001) return BelowThresh;
        return initialField;
    }

    /// <summary>Horizontal motion moves thresholds along −80…0 dB. Vertical motion matches
    /// rotary knobs: dragging up increases Below lift (down expands) and increases Above
    /// compression ratio (1:1 → ∞:1).</summary>
    public static double Drag(int field, double start, double dx, double dy)
    {
        double delta = field switch
        {
            BelowThresh => dx,
            AboveThresh => dx * 80 / 60,
            AboveRatio => -dy / 140,
            _ => dy / 140
        };
        return Math.Clamp(start + delta, 0, 1);
    }

    public static double XHz(double value) => 20 * Math.Pow(1000, value);
    private static double SplitPosition(double hz) => Math.Log(hz / 20, 1000);
    public static readonly double SplitGap = Math.Log(1.26, 1000);
    public static double LimitSplit(bool high, double value, double other, int count)
    {
        // Match the native crossover limits. A hidden split cannot constrain two-band editing.
        if (high)
            return Math.Clamp(value, Math.Max(SplitPosition(40), Math.Min(other, SplitPosition(12000)) + SplitGap), SplitPosition(16000));
        double max = count == 3 ? Math.Min(SplitPosition(12000), Math.Max(other, SplitPosition(40)) - SplitGap) : SplitPosition(12000);
        return Math.Clamp(value, SplitPosition(30), max);
    }
}
