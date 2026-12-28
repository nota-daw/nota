// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>How the timeline turns beats into distance.</summary>
public interface ITimelineAxis
{
    /// <summary>The tempo changes, so distance follows seconds and not beats.</summary>
    bool IsMapped { get; }
    double Seconds(double beat);
    double Beat(double seconds);
}

/// <summary>Zoom and scroll of a timeline. It knows no tracks, clips or selection.</summary>
public sealed class TimelineViewport(ITimelineAxis axis)
{
    public const double MinPixelsPerBeat = 4, MaxPixelsPerBeat = 524_288;

    public double PixelsPerBeat { get; private set; } = 28;

    /// <summary>The scale of a mapped axis, which is laid out as if at 120 BPM.</summary>
    public double PixelsPerSecond => PixelsPerBeat * 2;

    /// <summary>The beat at the left edge.</summary>
    public double ScrollBeats { get; private set; }

    /// <summary>The last beat the left edge can reach, as of the last <see cref="Fit"/>.</summary>
    public double MaxScroll { get; private set; }

    public static double ClampZoom(double pixelsPerBeat) => Math.Clamp(pixelsPerBeat, MinPixelsPerBeat, MaxPixelsPerBeat);

    /// <summary>Zooms with <paramref name="anchor"/> kept where it is on screen. False at the limit.</summary>
    public bool ZoomAt(double factor, double anchor)
    {
        double old = PixelsPerBeat;
        PixelsPerBeat = ClampZoom(old * factor);
        if (Math.Abs(PixelsPerBeat - old) < 1e-9) return false;
        double ratio = old / PixelsPerBeat;
        ScrollBeats = Math.Max(0, axis.IsMapped
            ? axis.Beat(axis.Seconds(anchor) - (axis.Seconds(anchor) - axis.Seconds(ScrollBeats)) * ratio)
            : anchor - (anchor - ScrollBeats) * ratio);
        return true;
    }

    /// <summary>Sets zoom and scroll together. The scroll is limited by the next <see cref="Fit"/>.</summary>
    public void Show(double pixelsPerBeat, double startBeat)
    {
        PixelsPerBeat = ClampZoom(pixelsPerBeat);
        ScrollBeats = Math.Max(0, startBeat);
    }

    /// <summary>Takes over a mapped scale as it is, also outside the zoom limits, so nothing on
    /// screen moves when a fixed tempo becomes a mapped one.</summary>
    public void KeepScale(double pixelsPerSecond, double startBeat)
    {
        PixelsPerBeat = pixelsPerSecond / 2;
        StartAt(startBeat);
    }

    /// <summary>Puts <paramref name="beat"/> at the left edge, before any limit.</summary>
    public void StartAt(double beat) => ScrollBeats = Math.Max(0, beat);

    /// <summary>Scrolls by any distance, however small, within the limits.</summary>
    public void ScrollBy(double beats) => ScrollBeats = Math.Clamp(ScrollBeats + beats, 0, MaxScroll);

    /// <summary>Scrolls within the limits. False when it stays where it was.</summary>
    public bool ScrollTo(double beat)
    {
        double target = Math.Clamp(beat, 0, MaxScroll);
        if (Math.Abs(target - ScrollBeats) < 1e-6) return false;
        ScrollBeats = target;
        return true;
    }

    /// <summary>The scroll that shows <paramref name="beat"/> at <paramref name="x"/>.</summary>
    public double ScrollFor(double beat, double x, double? pixelsPerBeat = null)
    {
        double zoom = pixelsPerBeat ?? PixelsPerBeat;
        return Math.Max(0, axis.IsMapped ? axis.Beat(axis.Seconds(beat) - x / (zoom * 2)) : beat - x / zoom);
    }

    /// <summary>The beat <paramref name="width"/> to the right of <paramref name="beat"/>.</summary>
    public double BeatAfter(double beat, double width)
        => axis.IsMapped ? axis.Beat(axis.Seconds(beat) + width / PixelsPerSecond) : beat + width / PixelsPerBeat;

    /// <summary>Limits the scroll to a project of <paramref name="totalBeats"/> in a view of
    /// <paramref name="width"/>. True when the scroll had to move. A mapped view spans fixed
    /// seconds but a different number of beats at each place, so its limit is measured back from
    /// the project's end.</summary>
    public bool Fit(double totalBeats, double width)
    {
        MaxScroll = width <= 0 ? 0 : Math.Max(0, axis.IsMapped
            ? axis.Beat(Math.Max(0, axis.Seconds(totalBeats) - width / PixelsPerSecond))
            : totalBeats - width / PixelsPerBeat);
        if (ScrollBeats <= MaxScroll) return false;
        ScrollBeats = MaxScroll;
        return true;
    }
}
