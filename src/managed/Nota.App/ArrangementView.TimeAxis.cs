// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// The Arrangement's horizontal axis under a changing tempo (specs/086, kept by specs/099):
// time-linear, so bars widen where the tempo is slower and unwarped audio keeps its physical
// length. The tempo itself is the master track's Tempo automation lane; these only convert.

using System;
using System.Threading.Tasks;
using Nota.Presentation.Arrangement;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private bool _hasTempoMap;
    private bool TempoAxis => _hasTempoMap || _frozenAxisSeconds is not null || _mappingHandle != 0;
    private double TempoSeconds(double beat)
    {
        double preview = MappingConvert(beat, false);
        return double.IsFinite(preview) ? preview
            : _frozenAxisSeconds is { } f ? FrozenSeconds(f, beat) : _engine?.Transport.BeatToSeconds(beat) ?? beat * .5;
    }
    private double TempoBeat(double seconds)
    {
        double preview = MappingConvert(seconds, true);
        return double.IsFinite(preview) ? preview
            : _frozenAxisSeconds is { } f ? FrozenBeat(f, seconds) : _engine?.Transport.SecondsToBeat(seconds) ?? seconds * 2;
    }

    private double AudioPeakSeconds(double beat) => _mappingEngine?.Transport.BeatToSeconds(beat) ?? TempoSeconds(beat);
    private double AudioPeakBeat(double seconds) => _mappingEngine?.Transport.SecondsToBeat(seconds) ?? TempoBeat(seconds);

    // The drag-start axis (see FreezeTempoAxis): linear between samples, extended past the ends.
    private static double FrozenSeconds(double[] f, double beat)
    {
        double x = beat / FrozenAxisStep;
        int i = (int)Math.Clamp(Math.Floor(x), 0, f.Length - 2);
        return f[i] + (f[i + 1] - f[i]) * (x - i);
    }
    private static double FrozenBeat(double[] f, double seconds)
    {
        int lo = 0, hi = f.Length - 1;
        if (seconds <= f[0]) hi = 1;
        else if (seconds >= f[^1]) lo = f.Length - 2;
        else while (hi - lo > 1) { int m = (lo + hi) / 2; if (f[m] <= seconds) lo = m; else hi = m; }
        hi = lo + 1;
        double span = f[hi] - f[lo];
        return (lo + (span > 0 ? (seconds - f[lo]) / span : 0)) * FrozenAxisStep;
    }
    private double AxisOriginSeconds => _mappingHandle != 0 ? _mappingOrigin : TempoSeconds(_viewport.ScrollBeats);
    private double SecondsToX(double seconds) => (seconds - AxisOriginSeconds) * (_mappingHandle != 0 ? _mappingScale : _viewport.PixelsPerSecond);
    private double XToSeconds(double x) => AxisOriginSeconds + x / (_mappingHandle != 0 ? _mappingScale : _viewport.PixelsPerSecond);
    private double XToBeat(double x) => TempoAxis ? TempoBeat(XToSeconds(x)) : _viewport.ScrollBeats + x / _viewport.PixelsPerBeat;
    internal double ScrollBeatForX(double beat, double x, double? pixelsPerBeat = null) => _viewport.ScrollFor(beat, x, pixelsPerBeat);

    private sealed class Axis(ArrangementView view) : ITimelineAxis
    {
        public bool IsMapped => view.TempoAxis;
        public double Seconds(double beat) => view.TempoSeconds(beat);
        public double Beat(double seconds) => view.TempoBeat(seconds);
    }

    public int TimeSignatureDenominator { get; set; } = 4;
    private double TempoBarLength => _beatsPerBar * 4.0 / Math.Max(1, TimeSignatureDenominator);
    private double GridBarLength => _meterGrid?.AtBeat(PlayheadBeats).BarLength ?? (TempoAxis ? TempoBarLength : _beatsPerBar);

    // Whether the tempo is automated (the axis maps through it). Read on every refresh.
    private void ReloadTempo() => _hasTempoMap = _engine?.Transport.IsTempoAutomated ?? false;

    private (double start, double end) ClipScreenEdges(ClipVM clip)
        => !clip.IsMidi && _mappingEngine is { } engine
            ? (SecondsToX(engine.Transport.BeatToSeconds(clip.StartBeat)), SecondsToX(engine.Transport.BeatToSeconds(clip.StartBeat + clip.LengthBeats)))
            : (BeatToX(clip.StartBeat), BeatToX(clip.StartBeat + clip.LengthBeats));

    // Warped clips re-stretch to a new tempo map off the UI thread (deferred build): poll it
    // through so they play the new timing as soon as they are ready.
    private async void BuildTempoWarpCaches()
    {
        if (_engine is not { } engine) return;
        long generation = engine.ProjectGeneration;
        while (ReferenceEquals(engine, _engine) && !engine.IsDisposed
               && engine.ProjectGeneration == generation && engine.Tracks.WarpBuildPoll() > 0)
            await Task.Delay(15);
    }

    // Rest and trim share the same conversion. Unwarped audio spans elapsed seconds,
    // while warped material follows the tempo map between the two content edges.
    internal readonly struct WaveformAxis
    {
        private readonly ArrangementView _view;
        private readonly double _start, _length, _left, _width, _seconds, _duration;
        private readonly bool _mapped;

        internal WaveformAxis(ArrangementView view, ClipVM clip, double start, double length, double left, double width)
        {
            _view = view;
            (_start, _length, _left, _width) = (start, length, left, width);
            _mapped = clip.Warped && !clip.RetainedWarpTiming && view.TempoAxis && length > 0;
            _seconds = _mapped ? view.AudioPeakSeconds(start) : 0;
            _duration = _mapped ? view.AudioPeakSeconds(start + length) - _seconds : 1;
        }

        internal static WaveformAxis ForTrim(ArrangementView view, ClipVM clip, double start, double length)
        {
            double left = view.BeatToX(start);
            double width = view.BeatToX(start + length) - left;
            // At extreme zoom-out there may be no room for the two border pixels.
            double inset = view.ClipStyle == Nota.Application.ClipStyle.Solid || width <= 2 ? 0 : 1;
            return new(view, clip, start, length, left + inset, width > 0 ? width - 2 * inset : 1);
        }

        internal double FractionAt(double x)
        {
            double f = (x - _left) / _width;
            return _mapped ? (_view.AudioPeakBeat(_seconds + f * _duration) - _start) / _length : f;
        }

        internal double XAt(double f) => _left + _width * (_mapped
            ? (_view.AudioPeakSeconds(_start + f * _length) - _seconds) / _duration : f);
    }
}
