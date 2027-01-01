// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Presentation;
namespace Nota.App;

using Nota.Engine;

public sealed partial class ArrangementView
{
    private ulong _mappingHandle;
    private Engine? _mappingEngine;
    private long _mappingGeneration;
    private double _mappingOrigin, _mappingScale, _mappingPressX, _mappingStartSeconds;
    private double _mappingScrollBeat, _mappingBar, _mappingSnapStep;
    private bool _mappingSnap;
    private GridStep _mappingGridStep;
    private TempoMappingPreviewInfo _mappingLimits;
    private TempoMappingPreviewInfo? _mappingPreview;
    private AutoPt[]? _mappingPoints;

    private bool IsTempoMappingTarget(TrackVM track) => !track.OwnLane && IsMaster(track) && track.AutoTarget == AutomationTarget.Tempo;

    private double MappingBoundary(double x)
    {
        if (_meterGrid is { } meter)
        {
            double from = Math.Max(0, XToBeat(x - 8)), to = XToBeat(x + 8);
            return meter.Lines(from, to, region => _viewport.PixelsPerBeat >= 30 ? region.BeatLength : region.BarLength)
                .Where(beat => beat > 0 && Math.Abs(BeatToX(beat) - x) <= 8)
                .OrderBy(beat => Math.Abs(BeatToX(beat) - x)).FirstOrDefault();
        }
        double under = XToBeat(x);
        double beat = Math.Round(under / TempoBarLength) * TempoBarLength;
        double whole = Math.Round(under);
        if (_viewport.PixelsPerBeat >= 30 && Math.Abs(BeatToX(whole) - x) < Math.Abs(BeatToX(beat) - x))
            beat = whole;
        return beat > 0 && Math.Abs(BeatToX(beat) - x) <= 8 ? beat : 0;
    }

    private bool BeginTimeMapping(double beat, double x)
    {
        if (_engine is not { } engine || beat <= 0 || _mappingHandle != 0) return false;
        var transport = engine.Transport;
        ulong handle = transport.BeginTempoMapping(beat);
        if (handle == 0) return false;
        _mappingOrigin = transport.BeatToSeconds(_viewport.ScrollBeats);
        _mappingScale = _viewport.PixelsPerBeat * (TempoAxis ? 2 : transport.Bpm / 60.0);
        _mappingPressX = x;
        _mappingStartSeconds = transport.BeatToSeconds(beat);
        if (!transport.TryPreviewTempoMapping(handle, _mappingStartSeconds, out _mappingLimits))
        {
            transport.FinishTempoMapping(handle, false);
            return false;
        }
        var snap = SnapGridState;
        _mappingSnap = snap.SnapOn;
        _mappingGridStep = snap.Snap;
        _mappingSnapStep = _meterGrid?.Regions.Max(region => _mappingGridStep.Beats(region.BarLength))
            ?? SnapStepBeats;
        _mappingBar = GridBarLength;
        _mappingScrollBeat = _viewport.ScrollBeats;
        _mappingEngine = engine;
        _mappingGeneration = engine.ProjectGeneration;
        _mappingHandle = handle;
        return true;
    }

    private bool UpdateTimeMapping(double x, KeyModifiers mods)
    {
        if (_mappingEngine is not { } engine || !MappingIsCurrent(engine)) return false;
        var transport = engine.Transport;
        double desired = _mappingStartSeconds + (x - _mappingPressX) / _mappingScale;
        if (Math.Abs(x - _mappingPressX) < 0.5) desired = _mappingStartSeconds;
        if (_mappingSnap && !mods.HasFlag(KeyModifiers.Alt) && desired != _mappingStartSeconds)
        {
            double edge = transport.SecondsToBeat(Math.Clamp(desired, _mappingLimits.MinimumSeconds, _mappingLimits.MaximumSeconds));
            double best = _mappingStartSeconds, error = Math.Abs(best - desired);
            double from = Math.Max(0, edge - _mappingSnapStep), to = edge + _mappingSnapStep;
            var lines = _meterGrid?.Lines(from, to, region => _mappingGridStep.Beats(region.BarLength))
                ?? SnapGrid.GridLines(from, to, _mappingSnapStep, _mappingBar);
            foreach (double beat in lines)
            {
                double seconds = transport.BeatToSeconds(beat);
                double distance = Math.Abs(seconds - desired);
                if (seconds < _mappingLimits.MinimumSeconds - 1e-9 || seconds > _mappingLimits.MaximumSeconds + 1e-9 ||
                    distance >= error) continue;
                best = seconds;
                error = distance;
            }
            desired = best;
        }
        if (!transport.TryPreviewTempoMapping(_mappingHandle, desired, out var preview))
            return double.IsFinite(transport.ConvertTempoMapping(_mappingHandle, 0, toBeat: false));
        _mappingPreview = preview;
        _mappingPoints = transport.GetTempoMappingPoints(_mappingHandle)
            .Select(point => new AutoPt { Beat = point.Beat, Value = point.Value, Curve = point.Curve }).ToArray();
        Redraw();
        return true;
    }

    private void FinishTimeMapping(bool commit)
    {
        if (_mappingEngine is not { } engine) return;
        ulong handle = _mappingHandle;
        _mappingHandle = 0;
        _mappingEngine = null;
        _mappingPreview = null;
        _mappingPoints = null;
        if (!MappingIsCurrent(engine)) return;
        var transport = engine.Transport;
        bool finished = transport.FinishTempoMapping(handle, commit);
        if (commit && finished && transport.IsTempoAutomated)
        {
            _viewport.KeepScale(_mappingScale, transport.SecondsToBeat(_mappingOrigin));
        }
        else _viewport.StartAt(_mappingScrollBeat);
        ReloadTempo();
        if (commit && finished) BuildTempoWarpCaches();
        Refresh();
    }

    private bool MappingIsCurrent(Engine engine)
        => ReferenceEquals(_engine, engine) && !engine.IsDisposed && engine.ProjectGeneration == _mappingGeneration;

    private double MappingConvert(double value, bool toBeat)
        => _mappingEngine is { } engine && MappingIsCurrent(engine)
            ? engine.Transport.ConvertTempoMapping(_mappingHandle, value, toBeat) : double.NaN;

    private static readonly IPen TimeMappingGuide = new Pen(NotaPalette.Accent, 1);

    private void DrawTimeMappingGuide(DrawingContext ctx, double width, double height, bool label = false)
    {
        if (_mappingPreview is not { } preview) return;
        double x = SecondsToX(preview.Seconds);
        if (x < 0 || x > width) return;
        ctx.DrawLine(TimeMappingGuide, new Point(x + .5, 0), new Point(x + .5, height));
        if (!label) return;
        string position = RulerLabels.Time(preview.Seconds, .001, NotaNum.Culture);
        var text = new NotaFormattedText(Loc.F("tempo.time_mapping_readout", position, preview.BpmBefore, preview.BpmAfter),
            NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Measure, NotaType.Axis, NotaPalette.TextPrimary);
        double left = Math.Max(0, Math.Min(x + 6, width - text.Width - 8));
        ctx.FillRectangle(NotaPalette.SurfaceRaised, new Rect(left, 3, text.Width + 8, text.Height + 4));
        ctx.DrawText(text, new Point(left + 4, 5));
    }
}
