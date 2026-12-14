// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Nota.Application.Controllers;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App.Controllers;

/// <summary>One MiniLab's main MIDI output. MCU transport input stays on its separate port.</summary>
internal sealed class MiniLabFeedback(Func<byte[], bool> send, string profileName)
{
    private readonly MiniLabLights _lights = new();
    private readonly MiniLabDisplay _display = new();
    private (string Label, MidiTarget Target)? _movement;
    private (int Track, string? Name, string Device) _lastFocus = (-1, null, "");

    public void Moved(ControlDecl control, MidiTarget target) => _movement = (ControllerService.ControlLabel(control), target);

    public void Learned(MidiMapping mapping) => _movement = (mapping.DisplayName, mapping.Target);

    public void Update(Transport transport, Recorder recorder, TrackCollection tracks, ControlApplier applier,
        int selectedTrack, FocusedDevice? focused, ControllerState state, long now)
    {
        int trackId = selectedTrack > 0 ? selectedTrack : focused?.Address.TrackId ?? 0;
        string device = focused?.Address.TrackId == trackId ? focused.DeviceName : "";
        var focus = (trackId, trackId > 0 ? tracks.FindById(trackId)?.Name : null, device);
        if (focus != _lastFocus)
        {
            _lastFocus = focus;
            string track = trackId > 0 ? TrackNames.Of(tracks, trackId) : profileName;
            if (trackId > 0 && track == device) track = Loc.F("common.track_n", trackId);
            _display.Focus(track, device.Length > 0 ? device : Loc.T("common.nota"));
        }

        if (_movement is { } movement)
        {
            _movement = null;
            var (name, target) = movement;
            // Read back after pickup, clamping and any parameter quantization.
            if (applier.CurrentNormalized(target) is { } value)
            {
                if (target.Kind is MidiTargetKind.TrackVolume or MidiTargetKind.TrackPan or MidiTargetKind.TrackSend)
                {
                    string label = target.Kind switch
                    {
                        MidiTargetKind.TrackVolume => Loc.T("common.volume"),
                        MidiTargetKind.TrackPan => Loc.T("common.pan"),
                        _ => ControllerService.ModeLabel(new KnobMode(KnobModeKind.Send, target.ParamIndex))
                    };
                    _display.ShowValue(TrackNames.Of(tracks, target.TrackId), label, value, now);
                }
                else
                {
                    string label = name;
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
        _display.Update(now, send);
        _lights.Update(transport.IsPlaying, recorder.IsRecording, transport.LoopEnabled, now, send);
    }

    public void Release()
    {
        _lights.Release(send);
        _display.Release(send);
    }
}
