// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Nota.Application.Controllers;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App.Controllers;

/// <summary>One MiniLab's main MIDI output. MCU transport input stays on its separate port.</summary>
internal sealed class MiniLabFeedback(MidiIo midi, string output, string profileName)
{
    private readonly MiniLabLights _lights = new();
    private readonly MiniLabDisplay _display = new();
    private (ControlDecl Control, MidiTarget Target)? _movement;
    private ControllerFocusSummary? _summary;

    private bool Send(byte[] bytes) => midi.TrySend(output, bytes);

    public void Moved(ControlDecl control, MidiTarget target) => _movement = (control, target);

    public void Update(Transport transport, Recorder recorder, TrackCollection tracks, ControlApplier applier,
        ControllerFocusSummary? summary, FocusedDevice? focused, ControllerState state)
    {
        long now = Environment.TickCount64;
        if (_summary is null || _summary != summary)
        {
            _summary = summary;
            string track = summary is { TrackId: > 0 } ? TrackNames.Of(tracks, summary.TrackId) : profileName;
            string device = summary?.Device ?? "";
            if (summary is { TrackId: > 0 } && track == device)
                track = Loc.F("common.track_n", summary.TrackId);
            _display.Focus(track, device.Length > 0 ? device : Loc.T("common.nota"));
        }

        if (_movement is { } movement)
        {
            _movement = null;
            var (control, target) = movement;
            // Read back after pickup, clamping and any parameter quantization.
            if (applier.CurrentNormalized(target) is { } value)
            {
                if (target.Kind is MidiTargetKind.TrackVolume or MidiTargetKind.TrackPan or MidiTargetKind.TrackSend)
                {
                    string label = target.Kind switch
                    {
                        MidiTargetKind.TrackVolume => Loc.T("common.volume"),
                        MidiTargetKind.TrackPan => Loc.T("common.pan"),
                        _ => ControllerService.ModeLabel(state.KnobMode)
                    };
                    _display.ShowValue(TrackNames.Of(tracks, target.TrackId), label, value, now);
                }
                else
                {
                    string label = ControllerService.ControlLabel(control);
                    if (focused is not null)
                    {
                        int page = Math.Clamp(state.Page, 0, Math.Max(0, focused.PageCount - 1));
                        foreach (var knob in focused.Knobs(page))
                            if (knob.Target is { } t && ControllerService.ToMidiTarget(t) == target)
                            {
                                label = knob.Name;
                                break;
                            }
                    }
                    _display.ShowValue(label, "", value, now);
                }
            }
        }
        _display.Update(now, Send);
        _lights.Update(transport.IsPlaying, recorder.IsRecording, transport.LoopEnabled, now, Send);
    }

    public void Release()
    {
        _lights.Release(Send);
        _display.Release(Send);
    }
}
