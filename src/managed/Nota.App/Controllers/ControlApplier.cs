// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The one place a hardware control's value lands on a Nota target, shared by MIDI Learn and
// controller profiles (specs/051) so the two cannot drift: a move is a latching automation
// gesture and one undo step per movement ended by a 1 s pause (specs/009, specs/016), exactly
// as MIDI Learn has always applied it; a button triggers. Values are normalized 0..1 over the
// target's on-screen travel.

using System;
using System.Collections.Generic;
using Nota.Application.Controllers;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App.Controllers;

public sealed class ControlApplier(Nota.Engine.Engine engine)
{
    public const float VolumeMax = 1.5f;   // track/master fader travel (matches VFader.Max)
    public const float RackGainMax = 2.0f; // rack out / chain gain travel (matches the rack faders)

    private static readonly TimeSpan MixPause = TimeSpan.FromSeconds(1);
    private readonly Dictionary<MixGestureTarget, MixMovement> _mixUndo = new();
    private long _projectGeneration = engine.ProjectGeneration;

    /// <summary>Bar length for Rewind / Forward (the arrangement's, set by the main window).</summary>
    public Func<double> BeatsPerBar { get; set; } = () => 4.0;

    /// <summary>Loop on / off the way the transport bar's button does it (its region, or the
    /// selection, or the first four bars). Set by the main window; the fallback toggles the
    /// engine's region with the same four-bar default.</summary>
    public Action? ToggleLoop { get; set; }
    /// <summary>Run a user tool (specs/127 T039): null runs it with its defaults, a value 0..1
    /// goes into its first number parameter. Set by the main window.</summary>
    public Action<MidiTarget, double?>? RunUserTool { get; set; }

    /// <summary>A Select button asked for this track (the main window selects it like a header click).</summary>
    public event Action<int>? TrackSelectRequested;

    /// <summary>Ends controller movements after their pause; call on every UI tick.</summary>
    public void Poll(long nowMs)
    {
        RefreshProject();
        // A fader held by its touch sensor is one movement however long it rests: its release ends it.
        foreach (var (key, m) in _mixUndo)
            if (!_touchedMix.Contains(key)) m.Poll(nowMs);
    }

    private void MixTouch(MixGestureTarget target, Action set) => Movement(target).Touch(set, Environment.TickCount64);

    private MixMovement Movement(MixGestureTarget target)
    {
        if (!_mixUndo.TryGetValue(target, out var m)) _mixUndo[target] = m = new MixMovement(engine.Mixer, target, MixPause);
        return m;
    }

    // Before an automation write starts: the lane it makes and the level are then one undo step.
    private void OpenMovement(MidiTarget t)
    {
        if (MixKey(t) is { } k) Movement(k).Begin(Environment.TickCount64);
    }

    // Motor faders held by their touch sensor (FR-024): the touch is the movement — automation
    // writes while held (not latching) and the undo step ends on release.
    private readonly HashSet<MidiTarget> _touched = new();
    private readonly HashSet<MixGestureTarget> _touchedMix = new();

    /// <summary>A touch-sensitive fader was touched: its movement starts now.</summary>
    public void TouchBegin(MidiTarget t)
    {
        RefreshProject();
        if (!_touched.Add(t)) return;
        if (MixKey(t) is { } k) _touchedMix.Add(k);
        OpenMovement(t);
        if (Lane(t) is { } lane && engine.Tracks.FindById(t.TrackId) is { } track)
            engine.Automation.BeginWrite(track, lane, LaneDevice(t), -1, "", latch: false);
    }

    /// <summary>The fader was let go: the automation write and the undo step end now.</summary>
    public void TouchEnd(MidiTarget t)
    {
        RefreshProject();
        if (!_touched.Remove(t)) return;
        if (Lane(t) is { } lane && engine.Tracks.FindById(t.TrackId) is { } track)
            engine.Automation.EndWrite(track, lane, LaneDevice(t), -1, "");
        if (MixKey(t) is { } k)
        {
            _touchedMix.Remove(k);
            if (_mixUndo.TryGetValue(k, out var m)) m.End();
        }
    }

    private static MixGestureTarget? MixKey(MidiTarget t) => t.Kind switch
    {
        MidiTargetKind.TrackVolume => MixGestureTarget.Volume(t.TrackId),
        MidiTargetKind.TrackPan => MixGestureTarget.Pan(t.TrackId),
        MidiTargetKind.TrackSend => MixGestureTarget.Send(t.TrackId, t.ParamIndex),
        MidiTargetKind.MasterVolume => MixGestureTarget.Master,
        _ => null,
    };

    private static AutomationTarget? Lane(MidiTarget t) => t.Kind switch
    {
        MidiTargetKind.TrackVolume => AutomationTarget.Volume,
        MidiTargetKind.TrackPan => AutomationTarget.Pan,
        MidiTargetKind.TrackSend => AutomationTarget.Send,
        _ => null,
    };

    // A send's lane is named by its bus.
    private static int LaneDevice(MidiTarget t) => t.Kind == MidiTargetKind.TrackSend ? t.ParamIndex : -1;

    /// <summary>Drive a continuous target to <paramref name="norm"/> (0..1 of its travel).</summary>
    public void SetNormalized(MidiTarget t, double norm)
    {
        RefreshProject();
        double outv = Math.Clamp(norm, 0, 1);
        if (t.Kind == MidiTargetKind.MasterVolume)
        {
            MixTouch(MixGestureTarget.Master, () => engine.Mixer.SetMasterVolume((float)(outv * VolumeMax)));
            return;
        }
        if (t.Kind == MidiTargetKind.CueVolume)
        {
            engine.Mixer.SetCueVolume((float)(outv * VolumeMax));
            return;
        }
        if (engine.Tracks.FindById(t.TrackId) is not { } track) return;
        var devices = track.Devices;
        OpenMovement(t);
        if (!_touched.Contains(t)) BeginLatchWrite(track, t);   // a hardware move is a latching automation gesture

        switch (t.Kind)
        {
            // Device parameters, volume and pan: one undo step per movement, ended by a 1 s
            // pause (specs/009, specs/016).
            case MidiTargetKind.DeviceParam:
            {
                float min = devices.GetAudioEffectParameterMin(t.DeviceIndex, t.ParamIndex);
                float max = devices.GetAudioEffectParameterMax(t.DeviceIndex, t.ParamIndex);
                MixTouch(MixGestureTarget.DeviceParameter(t.TrackId, t.DeviceIndex, t.ParamIndex),
                    () => devices.SetAudioEffectParameter(t.DeviceIndex, t.ParamIndex, (float)(min + outv * (max - min))));
                break;
            }
            case MidiTargetKind.PluginParam:
                MixTouch(MixGestureTarget.PluginParameter(t.TrackId, t.DeviceIndex, t.ParamIndex),
                    () => devices.SetPluginParameter(t.DeviceIndex, t.ParamIndex, (float)outv));
                break;
            case MidiTargetKind.MidiDeviceParam:
            {
                float min = devices.GetMidiEffectParameterMin(t.DeviceIndex, t.ParamIndex);
                float max = devices.GetMidiEffectParameterMax(t.DeviceIndex, t.ParamIndex);
                MixTouch(MixGestureTarget.MidiDeviceParameter(t.TrackId, t.DeviceIndex, t.ParamIndex),
                    () => devices.SetMidiEffectParameter(t.DeviceIndex, t.ParamIndex, (float)(min + outv * (max - min))));
                break;
            }
            case MidiTargetKind.ModulatorParam when ModulatorFields.TryGet(track.Modulation.GetKindById(t.DeviceIndex), t.ParamIndex, out var f):
                MixTouch(MixGestureTarget.ModulatorParameter(t.TrackId, t.DeviceIndex, t.ParamIndex),
                    () => track.Modulation.SetFieldById(t.DeviceIndex, t.ParamIndex, (float)(f.Min + outv * (f.Max - f.Min))));
                break;
            case MidiTargetKind.TrackVolume:
                MixTouch(MixGestureTarget.Volume(t.TrackId), () => track.SetVolume((float)(outv * VolumeMax)));
                break;
            case MidiTargetKind.TrackPan:
                MixTouch(MixGestureTarget.Pan(t.TrackId), () => track.SetPan((float)(outv * 2.0 - 1.0)));
                break;
            // A send level: one undo step per movement and its own lane (specs/072).
            case MidiTargetKind.TrackSend:
                MixTouch(MixGestureTarget.Send(t.TrackId, t.ParamIndex), () => track.SetSend(t.ParamIndex, (float)outv));
                break;
            // Inside a rack (specs/051 R10): set as the rack card's own knobs do — they keep no
            // value undo of their own and have no automation lane.
            case MidiTargetKind.RackChainDeviceParam or MidiTargetKind.RackChainInstrumentParam
                or MidiTargetKind.NestedRackDeviceParam or MidiTargetKind.RhythmVoiceDeviceParam or MidiTargetKind.NestedRackInstrumentParam:
            {
                if (ChainParameterTarget(track, t) is not { } target) break;
                var (min, max) = target.GetParameterRange(t.ParamIndex);
                target.TrySetParameter(t.ParamIndex, (float)(min + outv * (max - min)));
                break;
            }
            case MidiTargetKind.RackVolume or MidiTargetKind.RackChainGain when t.DeviceIndex <= MidiEffectRack.AddressBase:
                break; // a MIDI Effect Rack has no audio level
            case MidiTargetKind.RackVolume:
                if (t.DeviceIndex < 0) track.Rack.Volume = (float)(outv * RackGainMax);
                else track.Devices.EffectRackAt(t.DeviceIndex).Volume = (float)(outv * RackGainMax);
                break;
            case MidiTargetKind.RackChainGain:
                if (t.DeviceIndex < 0) track.Rack.SetChainGain(t.ParamIndex, (float)(outv * RackGainMax));
                else track.Devices.EffectRackAt(t.DeviceIndex).SetChainGain(t.ParamIndex, (float)(outv * RackGainMax));
                break;
        }
    }

    /// <summary>Move a continuous target by <paramref name="delta"/> of its travel (relative encoders).</summary>
    public void Nudge(MidiTarget t, double delta)
    {
        if (CurrentNormalized(t) is { } v) SetNormalized(t, v + delta);
    }

    /// <summary>The target's value as 0..1 of the travel <see cref="SetNormalized"/> uses; null
    /// for buttons and targets with no readable value.</summary>
    public double? CurrentNormalized(MidiTarget t)
    {
        static double Span(float v, float min, float max) => max > min ? Math.Clamp((v - min) / (max - min), 0, 1) : 0;
        if (t.Kind == MidiTargetKind.MasterVolume) return Math.Clamp(engine.Mixer.MasterVolume / VolumeMax, 0, 1);
        if (t.Kind == MidiTargetKind.CueVolume) return Math.Clamp(engine.Mixer.CueVolume / VolumeMax, 0, 1);
        if (engine.Tracks.FindById(t.TrackId) is not { } track) return null;
        var devices = track.Devices;
        switch (t.Kind)
        {
            case MidiTargetKind.DeviceParam:
                return Span(devices.GetAudioEffectParameter(t.DeviceIndex, t.ParamIndex),
                    devices.GetAudioEffectParameterMin(t.DeviceIndex, t.ParamIndex), devices.GetAudioEffectParameterMax(t.DeviceIndex, t.ParamIndex));
            case MidiTargetKind.PluginParam:
                return Math.Clamp(devices.GetPluginParameter(t.DeviceIndex, t.ParamIndex), 0, 1);
            case MidiTargetKind.MidiDeviceParam:
                return Span(devices.GetMidiEffectParameter(t.DeviceIndex, t.ParamIndex),
                    devices.GetMidiEffectParameterMin(t.DeviceIndex, t.ParamIndex), devices.GetMidiEffectParameterMax(t.DeviceIndex, t.ParamIndex));
            case MidiTargetKind.TrackVolume:
                return track.TryGetSnapshot(out var vi) ? Math.Clamp(vi.Volume / VolumeMax, 0, 1) : null;
            case MidiTargetKind.TrackPan:
                return track.TryGetSnapshot(out var pi) ? Math.Clamp((pi.Pan + 1) / 2, 0, 1) : null;
            case MidiTargetKind.TrackSend:
                return Math.Clamp(track.GetSend(t.ParamIndex), 0, 1);
            case MidiTargetKind.RackChainDeviceParam or MidiTargetKind.RackChainInstrumentParam
                or MidiTargetKind.NestedRackDeviceParam or MidiTargetKind.RhythmVoiceDeviceParam or MidiTargetKind.NestedRackInstrumentParam:
            {
                var target = ChainParameterTarget(track, t);
                if (target is null || !target.TryGetParameter(t.ParamIndex, out float value)) return null;
                var (min, max) = target.GetParameterRange(t.ParamIndex);
                return Span(value, min, max);
            }
            case MidiTargetKind.RackVolume when t.DeviceIndex > MidiEffectRack.AddressBase:
                return Math.Clamp((t.DeviceIndex < 0 ? track.Rack.Volume : track.Devices.EffectRackAt(t.DeviceIndex).Volume) / RackGainMax, 0, 1);
            case MidiTargetKind.RackChainGain when t.DeviceIndex > MidiEffectRack.AddressBase:
                return Math.Clamp((t.DeviceIndex < 0 ? track.Rack.GetChainGain(t.ParamIndex)
                    : track.Devices.EffectRackAt(t.DeviceIndex).GetChainGain(t.ParamIndex)) / RackGainMax, 0, 1);
            default:
                return ModulatorNormalized(track, t);
        }
    }

    private static double? ModulatorNormalized(Track track, MidiTarget t)
        => t.Kind == MidiTargetKind.ModulatorParam && ModulatorFields.TryGet(track.Modulation.GetKindById(t.DeviceIndex), t.ParamIndex, out var f)
            ? Math.Clamp((track.Modulation.ReadFieldById(t.DeviceIndex, t.ParamIndex) - f.Min) / (f.Max - f.Min), 0, 1) : null;

    // Moving a hardware control (knob, fader, stick, trigger) is a latching automation
    // gesture: while the transport is recording it writes this parameter's lane and keeps
    // writing past the release until the transport stops — a physical control has no
    // "release", so Live's Latch is the behaviour that fits. With record off, the engine
    // turns this into an override of an already-automated lane, and ignores it otherwise.
    // Targets with no automation lane of their own (master volume, rack chains) are skipped.
    private void BeginLatchWrite(Track track, MidiTarget t)
    {
        switch (t.Kind)
        {
            case MidiTargetKind.DeviceParam:
                engine.Automation.BeginWrite(track, AutomationTarget.DeviceParameter, t.DeviceIndex, t.ParamIndex, "", latch: true);
                break;
            case MidiTargetKind.MidiDeviceParam:
                engine.Automation.BeginWrite(track, AutomationTarget.MidiEffectParameter, t.DeviceIndex, t.ParamIndex, "", latch: true);
                break;
            case MidiTargetKind.PluginParam:
                engine.Automation.BeginWrite(track, AutomationTarget.PluginParameter, t.DeviceIndex, -1,
                    track.Devices.GetPluginParameterId(t.DeviceIndex, t.ParamIndex), latch: true);
                break;
            case MidiTargetKind.ModulatorParam:
                engine.Automation.BeginWrite(track, AutomationTarget.ModulatorParameter, t.DeviceIndex, t.ParamIndex, "", latch: true);
                break;
            case MidiTargetKind.TrackVolume:
                engine.Automation.BeginWrite(track, AutomationTarget.Volume, -1, -1, "", latch: true);
                break;
            case MidiTargetKind.TrackPan:
                engine.Automation.BeginWrite(track, AutomationTarget.Pan, -1, -1, "", latch: true);
                break;
            case MidiTargetKind.TrackSend:
                engine.Automation.BeginWrite(track, AutomationTarget.Send, t.ParamIndex, -1, "", latch: true);
                break;
        }
    }

    /// <summary>Fire a button target once (toggle, transport step, select, launch). <paramref name="velocity"/>
    /// (0..1, a pad's) only reaches a Session clip launch.</summary>
    public void Trigger(MidiTarget t, float velocity = 1f)
    {
        var track = engine.Tracks.FindById(t.TrackId);
        switch (t.Kind)
        {
            case MidiTargetKind.TransportPlay: engine.Transport.Play(); break;
            case MidiTargetKind.TransportStop: engine.Transport.Stop(); break;
            case MidiTargetKind.TransportRecord:
                if (engine.Recorder.IsRecording) engine.Recorder.Stop();
                else engine.Recorder.Start();
                break;
            case MidiTargetKind.TransportLoop:
                if (ToggleLoop is { } toggle) toggle();
                else
                {
                    double s = engine.Transport.LoopStart, e = engine.Transport.LoopEnd;
                    if (e <= s) { s = 0; e = 4 * BeatsPerBar(); }
                    engine.Transport.SetLoop(!engine.Transport.LoopEnabled, s, e);
                }
                break;
            case MidiTargetKind.TransportRewind or MidiTargetKind.TransportForward:
            {
                // One bar: back to the start of this bar (or the previous one when already there),
                // forward to the next bar line.
                double bar = Math.Max(0.25, BeatsPerBar());
                double pos = engine.Transport.PositionBeats;
                double barIndex = Math.Floor(pos / bar + 1e-9);
                double to = t.Kind == MidiTargetKind.TransportForward
                    ? (barIndex + 1) * bar
                    : (pos - barIndex * bar > 1e-6 ? barIndex * bar : (barIndex - 1) * bar);
                engine.Transport.Seek(Math.Max(0, to));
                break;
            }
            case MidiTargetKind.TrackMute when track is not null && track.TryGetSnapshot(out var muted):
                track.SetMute(!muted.IsMuted);
                break;
            case MidiTargetKind.TrackSolo when track is not null && track.TryGetSnapshot(out var soloed):
                track.SetSolo(!soloed.IsSoloed);
                break;
            case MidiTargetKind.TrackCue when track is not null:
                track.SetCue(!track.IsCued);
                CueKey.NotifyChanged();
                break;
            case MidiTargetKind.TrackArm when track is not null && track.TryGetSnapshot(out var armed):
                track.SetArmed(!armed.IsArmed);
                break;
            case MidiTargetKind.TrackSelect: TrackSelectRequested?.Invoke(t.TrackId); break;
            // A Session launch button (#601): what a click on it does, the Session view showing or not.
            case MidiTargetKind.SessionSlotLaunch: SessionLaunch.Press(engine.Session, engine.Tracks, engine.Recorder, t.TrackId, t.ParamIndex, velocity); break;
            case MidiTargetKind.SessionSceneLaunch: SessionLaunch.Scene(engine.Session, t.ParamIndex); break;
            case MidiTargetKind.RackChainMute when track is not null && t.DeviceIndex <= MidiEffectRack.AddressBase:
            {
                var rack = track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(t.DeviceIndex));
                rack.SetChainMute(t.ParamIndex, !rack.IsChainMuted(t.ParamIndex));
                break;
            }
            case MidiTargetKind.RackChainSolo when track is not null && t.DeviceIndex <= MidiEffectRack.AddressBase:
            {
                var rack = track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(t.DeviceIndex));
                rack.SetChainSolo(t.ParamIndex, !rack.IsChainSoloed(t.ParamIndex));
                break;
            }
            case MidiTargetKind.RackChainMute when track is not null:
                if (t.DeviceIndex < 0) track.Rack.SetChainMute(t.ParamIndex, !track.Rack.IsChainMuted(t.ParamIndex));
                else
                {
                    var rack = track.Devices.EffectRackAt(t.DeviceIndex);
                    rack.SetChainMute(t.ParamIndex, !rack.IsChainMuted(t.ParamIndex));
                }
                break;
            case MidiTargetKind.RackChainSolo when track is not null:
                if (t.DeviceIndex < 0) track.Rack.SetChainSolo(t.ParamIndex, !track.Rack.IsChainSoloed(t.ParamIndex));
                else
                {
                    var rack = track.Devices.EffectRackAt(t.DeviceIndex);
                    rack.SetChainSolo(t.ParamIndex, !rack.IsChainSoloed(t.ParamIndex));
                }
                break;
        }
    }

    /// <summary>A button target was let go. Only a Session clip launch answers: a Gate / Repeat clip
    /// stops, as when its on-screen button is released (#601).</summary>
    public void Release(MidiTarget t)
    {
        if (t.Kind == MidiTargetKind.SessionSlotLaunch) SessionLaunch.Release(engine.Session, engine.Tracks, t.TrackId, t.ParamIndex);
    }

    private static DeviceEditTarget? ChainParameterTarget(Track track, MidiTarget target)
    {
        if (target.Sub < 0 || target.ParamIndex < 0) return null;
        int address = target.DeviceIndex;
        var (chain, slot) = target.ChainSlot;
        return target.Kind switch
        {
            MidiTargetKind.RhythmVoiceDeviceParam => track.Rhythm.GetVoiceDeviceTarget(address, target.Sub),
            MidiTargetKind.NestedRackDeviceParam when address >= 0 => track.Rack.GetNestedDrumRack(address)?.GetChainDeviceTarget(chain, slot),
            MidiTargetKind.NestedRackInstrumentParam when address >= 0 => track.Rack.GetNestedDrumRack(address)?.GetChainInstrumentTarget(target.Sub),
            MidiTargetKind.RackChainInstrumentParam when address < 0 => track.Rack.GetChainInstrumentTarget(target.Sub),
            MidiTargetKind.RackChainInstrumentParam => track.Devices.EffectRackAt(address).GetChainInstrumentTarget(target.Sub),
            MidiTargetKind.RackChainDeviceParam when address <= MidiEffectRack.AddressBase =>
                track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(address)).GetChainDeviceTarget(chain, slot),
            MidiTargetKind.RackChainDeviceParam when address < 0 => track.Rack.GetChainDeviceTarget(chain, slot),
            MidiTargetKind.RackChainDeviceParam => track.Devices.EffectRackAt(address).GetChainDeviceTarget(chain, slot),
            _ => null,
        };
    }

    private void RefreshProject()
    {
        long generation = engine.ProjectGeneration;
        if (_projectGeneration == generation) return;
        _projectGeneration = generation;
        _mixUndo.Clear();
        _touched.Clear();
        _touchedMix.Clear();
    }
}
