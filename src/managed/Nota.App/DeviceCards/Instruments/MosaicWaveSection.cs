// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Presentation;
using Nota.Presentation.Devices;

namespace Nota.App;

internal sealed class MosaicWaveSection
{
    private readonly DeviceCardContext _context;
    private readonly InstrumentCardEditing _edit;
    private readonly MosaicInstrumentCard.UiState _ui;
    private readonly Func<MosaicZone?> _selected;
    private readonly Func<bool> _loading;
    private readonly Func<int, string> _fileName;
    private readonly Action _commit;
    private readonly MosaicSampleSelection _selection;
    private float[] _raw = Array.Empty<float>();
    private int _channels = 1;
    private long _frames;
    private double _sampleRate;

    internal SamplerWaveView View { get; } = new();

    internal MosaicWaveSection(DeviceCardContext context, InstrumentCardEditing edit, MosaicInstrumentCard.UiState ui,
        Func<MosaicZone?> selected, Func<bool> loading, Func<int, string> fileName, Action commit, Action refresh)
    {
        _context = context;
        _edit = edit;
        _ui = ui;
        _selected = selected;
        _loading = loading;
        _fileName = fileName;
        _commit = commit;
        _selection = new MosaicSampleSelection(LoadWave);
        View.SetEmpty(Loc.T("device.mosaic.select_a_zone"));
        View.Moved += (h, f) =>
        {
            if (_selected() is not { } z || _frames <= 1) return;
            switch (SamplerWaveView.HandleId(h))
            {
                case "start": z.Start = ToFrames(Math.Min(f, ZoneWindow(z).E - 0.001)); break;
                case "end": z.End = ToFrames(Math.Max(f, ZoneWindow(z).S + 0.001)); break;
                case "loopstart": z.LoopStart = ToFrames(f); break;
                case "loopend": z.LoopEnd = ToFrames(f); break;
            }
            refresh();
        };
        View.DragEnd += _ => _commit();
        View.ResetHandle += h =>
        {
            if (_selected() is not { } z) return;
            switch (SamplerWaveView.HandleId(h)) { case "start": z.Start = 0; break; case "end": z.End = -1; break; case "loopstart": z.LoopStart = -1; break; case "loopend": z.LoopEnd = -1; break; }
            _commit(); refresh();
        };
    }

    internal bool HasFrames() => _frames > 1;
    internal void Invalidate() => _selection.Invalidate();

    private void LoadWave(long sid)
    {
        _raw = Array.Empty<float>(); _frames = 0;
        if (sid != 0 && _context.Audio is { } audio && audio.TryGetSampleInfo(sid, out var si))
        {
            _raw = audio.ReadSample(sid); _channels = Math.Max(1, si.Channels); _frames = si.Frames; _sampleRate = si.SampleRate;
            View.SetPeaks(SamplerModel.Peaks(_raw, _channels, 1200), _sampleRate > 0 ? _frames / _sampleRate : 0);
        }
        else View.SetEmpty(_loading() ? "Loading…" : _selected() is null ? Loc.T("device.mosaic.select_a_zone") : Loc.T("device.mosaic.sample_not_loaded"));
    }

    private double FrameNorm(double frames, double def) => _frames > 1 ? (frames < 0 ? def : Math.Clamp(frames / _frames, 0, 1)) : def;

    private double ToFrames(double norm) => Math.Round(Math.Clamp(norm, 0, 1) * _frames);

    private (double S, double E, double LS, double LE) ZoneWindow(MosaicZone z)
        => (FrameNorm(z.Start, 0), FrameNorm(z.End, 1), FrameNorm(z.LoopStart, FrameNorm(z.Start, 0)), FrameNorm(z.LoopEnd, FrameNorm(z.End, 1)));

    internal void Update()
    {
        _selection.Update(_ui.Zone, _ui.Zone >= 0 ? _edit.MosaicSampleId(_ui.Zone) : 0);
        if (_selected() is { } z)
        {
            var (s, e, ls, le) = ZoneWindow(z);
            double dur = _sampleRate > 0 ? _frames / _sampleRate : 0;
            View.Set(s, e, ls, le, z.LoopMode, z.Crossfade,
                _frames > 1 ? $"{_fileName(z.File)} · {NotaNum.Unit(_sampleRate / 1000, "0.#", "k")} · {NotaNum.Unit(dur, "0.00", "s")} · root {MosaicNames.NoteName(z.Root)}" : _fileName(z.File),
                z.LoopMode == 0 ? Loc.T("device.mosaic.no_loop") : $"{MosaicModel.LoopNames[z.LoopMode].ToLowerInvariant()} {NotaNum.Str(ls * dur, "0.00")} – {NotaNum.Unit(le * dur, "0.00", "s")}");
        }
    }

    internal void SnapAll()
    {
        if (_selected() is not { } z || _frames <= 1) return;
        var (s, e, ls, le) = ZoneWindow(z);
        z.Start = ToFrames(SamplerModel.SnapZero(_raw, _channels, _frames, s));
        if (z.End >= 0) z.End = ToFrames(SamplerModel.SnapZero(_raw, _channels, _frames, e));
        if (z.LoopStart >= 0) z.LoopStart = ToFrames(SamplerModel.SnapZero(_raw, _channels, _frames, ls));
        if (z.LoopEnd >= 0) z.LoopEnd = ToFrames(SamplerModel.SnapZero(_raw, _channels, _frames, le));
        _commit();
    }

    internal void Trim()
    {
        if (_selected() is not { } z || _frames <= 1 || SamplerModel.TrimSilence(_raw, _channels, _frames) is not { } t) return;
        z.Start = ToFrames(t.Start); z.End = ToFrames(t.End);
        _commit();
    }
}
