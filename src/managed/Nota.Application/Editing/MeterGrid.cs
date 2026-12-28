// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Application.Editing;

public sealed class MeterGrid
{
    public readonly record struct Region(MeterMarker Marker, double StartBeat)
    {
        public double BarLength => 4.0 * Marker.Numerator / Marker.Denominator;
        public double BeatLength => 4.0 / Marker.Denominator;
    }

    private readonly Region[] _regions;
    public IReadOnlyList<Region> Regions => _regions;

    public MeterGrid(IReadOnlyList<MeterMarker> markers)
    {
        _regions = new Region[markers.Count];
        double beat = 0;
        for (int i = 0; i < markers.Count; i++)
        {
            if (i > 0)
            {
                var previous = _regions[i - 1];
                beat += (markers[i].Bar - previous.Marker.Bar) * previous.BarLength;
            }
            _regions[i] = new Region(markers[i], beat);
        }
    }

    public Region AtBeat(double beat) => _regions[RegionIndex(beat)];

    private int RegionIndex(double beat)
    {
        int low = 0, high = _regions.Length;
        while (low + 1 < high)
        {
            int mid = low + (high - low) / 2;
            if (_regions[mid].StartBeat <= beat) low = mid;
            else high = mid;
        }
        return low;
    }

    public int BarAtBeat(double beat, bool nearest = false)
    {
        var region = AtBeat(beat);
        double offset = Math.Max(0, beat - region.StartBeat) / region.BarLength;
        double bar = region.Marker.Bar + (nearest ? Math.Round(offset, MidpointRounding.AwayFromZero) : Math.Floor(offset + 1e-9));
        return (int)Math.Min(int.MaxValue - 1, bar);
    }

    public double BeatAtBar(int bar)
    {
        int i = _regions.Length - 1;
        while (i > 0 && _regions[i].Marker.Bar > bar) i--;
        var region = _regions[i];
        return region.StartBeat + (bar - region.Marker.Bar) * region.BarLength;
    }

    public double Snap(double beat, GridStep step)
    {
        int i = RegionIndex(beat);
        var region = _regions[i];
        double snapped = region.StartBeat +
            SnapGrid.SnapBeat(beat - region.StartBeat, step.Beats(region.BarLength), region.BarLength);
        if (i + 1 == _regions.Length) return snapped;
        double end = _regions[i + 1].StartBeat;
        return snapped >= end || end - beat < Math.Abs(snapped - beat) ? end : snapped;
    }

    public IEnumerable<double> AccentLines(double from, double to, double pixelsPerBeat)
    {
        for (int i = RegionIndex(from); i < _regions.Length; i++)
        {
            var region = _regions[i];
            if (region.StartBeat > to) yield break;
            var marker = region.Marker;
            if (marker.GridCount == 0 || marker.GridAccents == 0) continue;
            double step = region.BarLength / marker.GridCount;
            if (step * pixelsPerBeat < 3) continue;
            double end = i + 1 < _regions.Length ? _regions[i + 1].StartBeat : double.PositiveInfinity;
            foreach (double local in SnapGrid.GridLines(Math.Max(0, from - region.StartBeat),
                Math.Min(end, to) - region.StartBeat, step, region.BarLength))
            {
                double beat = region.StartBeat + local;
                int subdivision = (int)(Math.Round(local / step) % marker.GridCount);
                if (beat < end - 1e-9 && (marker.GridAccents & (1u << subdivision)) != 0)
                    yield return beat;
            }
        }
    }

    public IEnumerable<double> Lines(double from, double to, Func<Region, double> step)
    {
        for (int i = 0; i < _regions.Length; i++)
        {
            var region = _regions[i];
            double end = i + 1 < _regions.Length ? _regions[i + 1].StartBeat : double.PositiveInfinity;
            if (end <= from) continue;
            if (region.StartBeat > to) yield break;
            foreach (double local in SnapGrid.GridLines(Math.Max(0, from - region.StartBeat),
                Math.Min(end, to) - region.StartBeat, step(region), region.BarLength))
            {
                double beat = region.StartBeat + local;
                if (beat < end - 1e-9) yield return beat;
            }
        }
    }
}
