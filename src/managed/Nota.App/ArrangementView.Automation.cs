// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

using Nota.Engine;

public sealed partial class ArrangementView
{
    // --- parameter automation (M9-A3) --------------------------------------
    internal AutomationContextMenu? AutomationMenu { private get; set; }

    private DeviceChain? AutomationDevices(TrackVM row) => _engine?.Tracks.FindById(row.Id)?.Devices;

    private string AutoLabelFor(TrackVM t) => t.AutoChain >= 0 ? Short(NestedParam(t).Name) : t.AutoTarget switch
    {
        AutomationTarget.Volume => Loc.T("arrangement.vol"),
        AutomationTarget.Pan => Loc.T("common.pan"),
        AutomationTarget.Tempo => Loc.T("tempo.target"),
        AutomationTarget.Send => Loc.F("arrangement.send", SendLetter(t.AutoDeviceIndex), Short(SendBusName(t.AutoDeviceIndex))),
        AutomationTarget.MidiController => Short(MidiController.ShortName(t.AutoParamIndex)),
        AutomationTarget.PluginParameter => AutomationDevices(t) is { } devices
            ? Short(devices.GetPluginParameterName(t.AutoDeviceIndex, ResolvePluginParamIndex(t))) : Loc.T("arrangement.automation.param"),
        AutomationTarget.MidiEffectParameter => AutomationDevices(t) is { } devices
            ? Short(devices.GetMidiEffectParameterName(t.AutoDeviceIndex, t.AutoParamIndex)) : Loc.T("arrangement.automation.param"),
        AutomationTarget.ModulatorParameter => Short(ModulatorText.Field(ModulatorKindOf(t), t.AutoParamIndex)),
        _ => AutomationDevices(t) is { } devices ? Short(devices.GetAudioEffectParameterName(t.AutoDeviceIndex, t.AutoParamIndex)) : Loc.T("arrangement.automation.param"),
    };
    private static string Short(string s) => s.Length <= 10 ? s : s.Substring(0, 10);

    /// <summary>Value range of a track's current automation target (plugin params are 0..1).</summary>
    internal (float min, float max) AutoRange(TrackVM t)
    {
        if (t.AutoChain >= 0)
        {
            var parameter = NestedParam(t);
            return (parameter.Min, parameter.Max);
        }

        return t.AutoTarget switch
        {
            AutomationTarget.Volume => (0f, 2f),
            AutomationTarget.Pan => (-1f, 1f),
            AutomationTarget.Tempo => ((float)TempoLaneMin, (float)TempoLaneMax),
            AutomationTarget.Send => (0f, 1f),
            AutomationTarget.MidiController => MidiController.Range(t.AutoParamIndex),   // the wheel −1..1, others 0..1
            AutomationTarget.PluginParameter => (0f, 1f),   // normalized
            AutomationTarget.ModulatorParameter => ModulatorFields.TryGet(ModulatorKindOf(t), t.AutoParamIndex, out var f) ? (f.Min, f.Max) : (0f, 1f),
            AutomationTarget.MidiEffectParameter => AutomationDevices(t) is { } devices
                ? (devices.GetMidiEffectParameterMin(t.AutoDeviceIndex, t.AutoParamIndex),
                   devices.GetMidiEffectParameterMax(t.AutoDeviceIndex, t.AutoParamIndex))
                : (0f, 1f),
            _ => AutomationDevices(t) is { } devices
                ? (devices.GetAudioEffectParameterMin(t.AutoDeviceIndex, t.AutoParamIndex),
                   devices.GetAudioEffectParameterMax(t.AutoDeviceIndex, t.AutoParamIndex))
                : (0f, 1f),
        };
    }

    /// <summary>How many levels the target takes (specs/100): 0 for a continuous param, n ≥ 2 for a
    /// stepped instrument param (a Rhythm bank, a Twin pattern) whose values are k / (n − 1).
    /// A pedal (CC64–69, specs/020) is off or on.</summary>
    internal int AutoSteps(TrackVM t) => t.AutoChain >= 0 ? 0 : t.AutoTarget switch
    {
        AutomationTarget.PluginParameter when AutomationDevices(t) is { } devices => devices.GetPluginParameterSteps(t.AutoDeviceIndex, ResolvePluginParamIndex(t)),
        AutomationTarget.MidiController when MidiController.IsSwitch(t.AutoParamIndex) => 2,
        AutomationTarget.ModulatorParameter when ModulatorFields.TryGet(ModulatorKindOf(t), t.AutoParamIndex, out var f) => f.Levels,
        _ => 0,
    };
    /// <summary>The name of a stepped target's level <paramref name="k"/> ("A"), or "".</summary>
    internal string AutoStepText(TrackVM t, int k) => t.AutoTarget == AutomationTarget.MidiController
        ? (k == 0 ? Loc.T("common.off") : Loc.T("common.on"))
        : t.AutoTarget == AutomationTarget.ModulatorParameter ? ModulatorText.Level(ModulatorKindOf(t), k)
        : AutomationDevices(t) is { } devices ? devices.GetPluginParameterStepText(t.AutoDeviceIndex, ResolvePluginParamIndex(t), k) : "";

    /// <summary>Current live value of the target (baseline when the lane has no points).</summary>
    internal float AutoCurrent(TrackVM t) => t.AutoChain >= 0 ? NestedParam(t).Value : t.AutoTarget switch
    {
        AutomationTarget.Volume => t.Volume,
        AutomationTarget.Pan => t.Pan,
        AutomationTarget.Tempo => _engine is { } engine ? (float)engine.Transport.TempoAt(Math.Max(0, _playheadBeats)) : 120f,
        AutomationTarget.Send => _engine?.Tracks.FindById(t.Id)?.GetSend(t.AutoDeviceIndex) ?? 0f,
        AutomationTarget.MidiController => _engine is { } ec && ec.Midi.GetDeliveredController(t.Id, t.AutoParamIndex) is var dv
            && !float.IsNaN(dv) ? dv : 0f,   // what the instrument has; rest until anything was sent
        AutomationTarget.PluginParameter => AutomationDevices(t) is { } devices ? devices.GetPluginParameter(t.AutoDeviceIndex, ResolvePluginParamIndex(t)) : 0f,
        AutomationTarget.ModulatorParameter => _engine?.Tracks.FindById(t.Id)?.Modulation.ReadFieldById(t.AutoDeviceIndex, t.AutoParamIndex) ?? 0f,
        AutomationTarget.MidiEffectParameter => AutomationDevices(t) is { } devices ? devices.GetMidiEffectParameter(t.AutoDeviceIndex, t.AutoParamIndex) : 0f,
        _ => AutomationDevices(t) is { } devices ? devices.GetAudioEffectParameter(t.AutoDeviceIndex, t.AutoParamIndex) : 0f,
    };

    private ModulatorKind ModulatorKindOf(TrackVM t) => _engine?.Tracks.FindById(t.Id)?.Modulation.GetKindById(t.AutoDeviceIndex) ?? (ModulatorKind)(-1);

    /// <summary>The row draws an automation lane: its track shows one, or it is a lane of Modular's.</summary>
    private bool ShowsLane(TrackVM t) => t.OwnLane || AutoShown.Shows(t.Id);

    // The node a row's lane drove was deleted: the row goes back to Volume, as for a removed device.
    private void ResyncModulatorTarget(TrackVM t)
    {
        if (ModulatorFields.TryGet(ModulatorKindOf(t), t.AutoParamIndex, out _)) return;
        (t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex) = (AutomationTarget.Volume, -1, -1);
        _autoTargets[t.Id] = (AutomationTarget.Volume, -1, -1, "", -1, -1, -1);
    }

    // Plugin params are addressed by stable id; resolve the current index on demand.
    private int ResolvePluginParamIndex(TrackVM t)
    {
        if (AutomationDevices(t) is not { } devices || t.AutoParamId.Length == 0) return -1;
        int n = devices.GetPluginParameterCount(t.AutoDeviceIndex);
        for (int i = 0; i < n; i++)
            if (devices.GetPluginParameterId(t.AutoDeviceIndex, i) == t.AutoParamId) return i;
        return -1;
    }

    private static int FindAutoLane(TrackVM t, AutomationLanes lanes)
    {
        if (t.AutoChain >= 0 && NestedLaneStill(lanes, t, t.AutoLane)) return t.AutoLane;
        int n = lanes.Count;
        for (int i = 0; i < n; i++)
        {
            if (!lanes.TryGetInfo(i, out var info) || info.Target != t.AutoTarget
                || LanePath(lanes, i) != (t.AutoChain, t.AutoSlot)) continue;
            if (t.AutoChain >= 0)   // a lane into a rack: its param index is resolved (specs/044)
            {
                if (info.DeviceIndex == t.AutoDeviceIndex && info.ParameterIndex == t.AutoParamIndex) return i;
                continue;
            }
            bool match = t.AutoTarget switch
            {
                AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter =>
                    info.DeviceIndex == t.AutoDeviceIndex && info.ParameterIndex == t.AutoParamIndex,
                AutomationTarget.PluginParameter => info.DeviceIndex == t.AutoDeviceIndex
                                                && lanes.GetParameterId(i) == t.AutoParamId,
                AutomationTarget.Send => info.DeviceIndex == t.AutoDeviceIndex,   // one lane per bus
                AutomationTarget.MidiController => info.ParameterIndex == t.AutoParamIndex,   // one lane per controller
                _ => true,
            };
            if (match) return i;
        }
        return -1;
    }

    private void LoadAutoPoints(TrackVM t)
    {
        t.AutoPoints.Clear();
        if (_engine is not { } engine) return;
        if (IsMasterVolume(t))   // the master's volume is a graph-level lane (M9 follow-up)
        {
            foreach (var p in engine.Mixer.GetMasterVolumeAutomation())
                t.AutoPoints.Add(new AutoPt { Beat = p.Beat, Value = p.Value, Curve = p.Curve });
            return;
        }
        if (engine.Tracks.FindById(t.Id)?.Automation is not { } lanes) return;
        int lane = FindAutoLane(t, lanes);
        if (lane < 0) return;
        foreach (var p in lanes.GetPoints(lane))
            t.AutoPoints.Add(new AutoPt { Beat = p.Beat, Value = p.Value, Curve = p.Curve });
    }

    // Any control's gesture-begin (knob/fader/plugin control) — while in automation mode,
    // follow the touched param so its envelope is what the track's lane shows.
    private void OnAutomationWriteStarted(Track track, AutomationTarget target, int dev, int param, string paramId)
    {
        if (AutomationRow(track.Id) is not { } t || !AutoShown.Shows(t.Id)) return;
        if (IsMaster(t) && target is AutomationTarget.MidiEffectParameter or AutomationTarget.Send) return;
        // Already showing this exact target? leave it be (don't reload/redraw mid-gesture).
        bool same = t.AutoTarget == target && target switch
        {
            AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter => t.AutoDeviceIndex == dev && t.AutoParamIndex == param,
            AutomationTarget.PluginParameter => t.AutoDeviceIndex == dev && t.AutoParamId == (paramId ?? ""),
            AutomationTarget.Send => t.AutoDeviceIndex == dev,
            AutomationTarget.MidiController => t.AutoParamIndex == param,
            _ => true,
        };
        if (same) return;
        if (target == AutomationTarget.PluginParameter) SetAutoPluginTarget(t, dev, paramId ?? "");
        else SetAutoTarget(t, target, dev, param);
    }

    /// <summary>The row of a track, return or the master (specs/099), by engine id.</summary>
    internal TrackVM? AutomationRow(int trackId) => _tracks.FirstOrDefault(x => x.Id == trackId) ?? _returns.FirstOrDefault(x => x.Id == trackId)
        ?? (_engine is { } engine && trackId == engine.MasterTrackId ? _masterVm : null);

    internal void SetAutoTarget(TrackVM t, AutomationTarget target, int dev, int param)
    {
        if (t.Picked is { } picked) { picked(new(t.Id, target, dev, param, "")); return; }
        t.AutoTarget = target;
        t.AutoDeviceIndex = target is AutomationTarget.DeviceParameter or AutomationTarget.PluginParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter or AutomationTarget.Send ? dev : -1;
        t.AutoParamIndex = target is AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter or AutomationTarget.MidiController ? param : -1;
        t.AutoParamId = "";
        t.AutoChain = t.AutoSlot = t.AutoLane = -1;
        _autoTargets[t.Id] = (t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex, t.AutoParamId, -1, -1, -1);
        NoteSendTarget(t);
        t.AutoLabel = AutoLabelFor(t);
        if (ReferenceEquals(_autoSelTrack, t)) _autoSelTrack = null;   // selection was for the old lane
        LoadAutoPoints(t);
        Redraw();
    }

    /// <summary>The first lane on a track that carries points — the top entry of the target
    /// menu's quick-access section — or null when the track has no automation yet.</summary>
    private static (AutomationTarget target, int dev, int param, string paramId, int chain, int slot, int lane)? FirstAutomatedTarget(AutomationLanes? lanes)
    {
        if (lanes is null) return null;
        int n = lanes.Count;
        for (int i = 0; i < n; i++)
        {
            if (!lanes.TryGetInfo(i, out var info) || info.PointCount <= 0) continue;
            var (chain, slot) = LanePath(lanes, i);
            if (chain >= 0) return (info.Target, info.DeviceIndex, info.ParameterIndex, lanes.GetParameterId(i), chain, slot, i);
            return info.Target switch
            {
                AutomationTarget.Volume or AutomationTarget.Pan => (info.Target, -1, -1, "", -1, -1, -1),
                AutomationTarget.PluginParameter => (info.Target, info.DeviceIndex, -1, lanes.GetParameterId(i), -1, -1, -1),
                _ => (info.Target, info.DeviceIndex, info.ParameterIndex, "", -1, -1, -1),
            };
        }
        return null;
    }

    /// <summary>Forget every track's chosen lane target (a project was opened / created), so
    /// the next automation-mode visit picks each track's first automated param again.</summary>
    public void ForgetAutoTargets() { _autoTargets.Clear(); _autoSendReturn.Clear(); }

    /// <summary>The device chain reordered / removed effects (midi=false) or MIDI effects on a
    /// track: keep its shown automation target on the same device (the engine moves the lanes
    /// the same way). map: old chain index → new, -1 when the device is gone (→ Volume).</summary>
    internal void RemapAutoTargets(int trackId, bool midi, Func<int, int> map)
    {
        ModularLanes?.Remap(trackId, midi, map);
        if (!_autoTargets.TryGetValue(trackId, out var sel)) return;
        if (sel.chain >= 0)   // a lane into a rack follows the rack (specs/044)
        {
            bool midiRack = sel.dev <= -1000;
            if (sel.dev == -1 || midiRack != midi) return;
            int nh = map(midiRack ? -1000 - sel.dev : sel.dev);
            _autoTargets[trackId] = nh >= 0 ? sel with { dev = midiRack ? -1000 - nh : nh } : (AutomationTarget.Volume, -1, -1, "", -1, -1, -1);
            return;
        }
        bool onChain = midi ? sel.target == AutomationTarget.MidiEffectParameter
                            : sel.target == AutomationTarget.DeviceParameter
                              || (sel.target == AutomationTarget.PluginParameter && sel.dev >= 0);
        if (!onChain) return;
        int ni = map(sel.dev);
        _autoTargets[trackId] = ni >= 0 ? sel with { dev = ni } : (AutomationTarget.Volume, -1, -1, "", -1, -1, -1);
        // Refresh() (raised by the chain's Changed) rebuilds the lanes from _autoTargets.
    }

    /// <summary>Select a hosted-plugin parameter (by stable id) as the lane target (M9-B3).</summary>
    internal void SetAutoPluginTarget(TrackVM t, int deviceIndex, string paramId)
    {
        if (t.Picked is { } picked) { picked(new(t.Id, AutomationTarget.PluginParameter, deviceIndex, -1, paramId)); return; }
        t.AutoTarget = AutomationTarget.PluginParameter;
        t.AutoDeviceIndex = deviceIndex;
        t.AutoParamIndex = -1;
        t.AutoParamId = paramId;
        t.AutoChain = t.AutoSlot = t.AutoLane = -1;
        _autoTargets[t.Id] = (t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex, t.AutoParamId, -1, -1, -1);
        t.AutoLabel = AutoLabelFor(t);
        if (ReferenceEquals(_autoSelTrack, t)) _autoSelTrack = null;   // selection was for the old lane
        LoadAutoPoints(t);
        Redraw();
    }

    // --- automation range selection + clipboard (Phase 2) ------------------
    // A selection is one track's current lane between two beats; the range clipboard
    // holds that lane's points made relative to the range start, plus its length. All
    // point-level (no engine round-trip): edits go through the live AutoPoints + CommitAuto.
    internal TrackVM? _autoSelTrack;
    internal double _autoSelStart, _autoSelEnd;   // beats, kept normalized (start <= end)
    private readonly List<AutoPt> _autoClip = new();
    private double _autoClipLen;
    internal bool HasAutoSelection => _autoSelTrack is not null && ShowsLane(_autoSelTrack) && _autoSelEnd - _autoSelStart > 1e-6;
    internal bool HasAutoClip => _autoClip.Count > 0 && _autoClipLen > 1e-6;

    /// <summary>Marks (or extends) the time-range selection on a track's lane.</summary>
    internal void SetAutoSelection(TrackVM t, double a, double b)
    {
        (_autoSelTrack, _autoSelStart, _autoSelEnd) = (t, Math.Max(0, Math.Min(a, b)), Math.Max(a, b));
        Redraw();
    }

    internal void ClearAutoSelection()
    {
        if (_autoSelTrack is null) return;
        _autoSelTrack = null;
        Redraw();
    }

    // Drop every live point of a track's lane in [s,e] (Cut/Delete, and the pre-clear
    // before a paste re-lands its points). Caller commits.
    private static void ClearAutoRange(TrackVM t, double s, double e)
        => t.AutoPoints.RemoveAll(p => p.Beat >= s - 1e-6 && p.Beat <= e + 1e-6);

    /// <summary>Copies the selected lane's points in range into the range clipboard
    /// (beats relative to the range start). False when there is no range selected.</summary>
    public bool CopyAutoSelection()
    {
        if (!HasAutoSelection) return false;
        var t = _autoSelTrack!;
        double s = _autoSelStart, e = _autoSelEnd;
        ClipTransfer.TookAutomation();
        _autoClip.Clear();
        foreach (var p in t.AutoPoints.Where(p => p.Beat >= s - 1e-6 && p.Beat <= e + 1e-6).OrderBy(p => p.Beat))
            _autoClip.Add(new AutoPt { Beat = p.Beat - s, Value = p.Value, Curve = p.Curve });
        _autoClipLen = e - s;
        return true;
    }

    /// <summary>Copies the selection, then clears it from the lane.</summary>
    public bool CutAutoSelection()
    {
        if (!CopyAutoSelection()) return false;
        ClearAutoRange(_autoSelTrack!, _autoSelStart, _autoSelEnd);
        CommitAuto(_autoSelTrack!);
        Redraw();
        return true;
    }

    /// <summary>Clears the selected range from the lane (no clipboard change).</summary>
    public bool DeleteAutoSelection()
    {
        if (!HasAutoSelection) return false;
        ClearAutoRange(_autoSelTrack!, _autoSelStart, _autoSelEnd);
        CommitAuto(_autoSelTrack!);
        Redraw();
        return true;
    }

    /// <summary>Pastes the range clipboard onto a track's current lane at <paramref name="atBeat"/>
    /// (clearing that span first), then selects what was pasted. False if the clipboard is empty.</summary>
    internal bool PasteAutoAt(TrackVM t, double atBeat)
    {
        if (!HasAutoClip) return false;
        double s = Math.Max(0, atBeat), e = s + _autoClipLen;
        PasteRange(t, s, _autoClipLen, _autoClip);
        CommitAuto(t);
        SetAutoSelection(t, s, e);   // land the selection on the paste so it's visible/re-pasteable
        return true;
    }

    // Lays a set of relative points (beats from 0) onto the lane starting at `at`, spanning
    // `len`. Clears that span but keeps a point sitting exactly at `at` — the boundary the
    // incoming automation continues from — and skips a source point at relative 0 so it never
    // overwrites that boundary. That avoids the redundant flat point you'd otherwise get when
    // pasting/duplicating right after an existing point.
    private static void PasteRange(TrackVM t, double at, double len, IReadOnlyList<AutoPt> rel)
    {
        t.AutoPoints.RemoveAll(p => p.Beat > at + 1e-6 && p.Beat <= at + len + 1e-6);
        bool boundary = t.AutoPoints.Any(p => Math.Abs(p.Beat - at) <= 1e-6);
        foreach (var p in rel)
        {
            if (boundary && p.Beat <= 1e-6) continue;   // don't clobber the existing boundary point
            t.AutoPoints.Add(new AutoPt { Beat = at + p.Beat, Value = p.Value, Curve = p.Curve });
        }
    }

    /// <summary>Keyboard paste: onto the selected track's lane (fallback: first visible automation lane) at the edit cursor or playhead.</summary>
    public bool PasteAuto()
    {
        var t = HasAutoSelection ? _autoSelTrack : ModularLanes?.PasteRow ?? _tracks.FirstOrDefault(row => AutoShown.Shows(row.Id));
        return ClipTransfer.AutomationLast && t is not null && PasteAutoAt(t, EditCursor.Beat ?? Snap(EditCursor.At));
    }

    /// <summary>Cmd/Ctrl+D: duplicate the selected automation range immediately after itself
    /// (independent of the clipboard), then move the selection onto the copy so repeats chain.
    /// False when there's no range selected. </summary>
    public bool DuplicateAutoSelection()
    {
        if (!HasAutoSelection) return false;
        var t = _autoSelTrack!;
        double s = _autoSelStart, e = _autoSelEnd, len = e - s;
        var src = t.AutoPoints
            .Where(p => p.Beat >= s - 1e-6 && p.Beat <= e + 1e-6)
            .OrderBy(p => p.Beat)
            .Select(p => new AutoPt { Beat = p.Beat - s, Value = p.Value, Curve = p.Curve })
            .ToList();
        if (src.Count == 0) return false;
        PasteRange(t, e, len, src);
        CommitAuto(t);
        SetAutoSelection(t, e, e + len);
        Redraw();
        return true;
    }

    // --- master automation (specs/099) ----------------------------------------
    // The pinned footer master row is an automation row like a return's: the shared editor,
    // with the track target picker plus Tempo. Volume is the graph-level master-volume lane
    // (M9 follow-up); every other target is a lane on the master track. Tempo drives the
    // project's tempo map: its lane shows BPM between a range the user sets (view state).
    internal readonly TrackVM _masterVm = new();
    internal bool IsMaster(TrackVM t) => ReferenceEquals(t, _masterVm) || t.OwnLane && t.Id == _engine?.MasterTrackId;
    private bool IsMasterVolume(TrackVM t) => IsMaster(t) && t.AutoTarget == AutomationTarget.Volume;
    internal const double TempoMin = 20, TempoMax = 300;
    private double _tempoLaneMin = double.NaN, _tempoLaneMax = double.NaN;

    /// <summary>The Tempo lane's shown range (FR-003a). NaN until set: the first look at the lane
    /// picks the project tempo ±40, widened to cover its points. Saved with the project.</summary>
    public (double Min, double Max)? TempoLaneRange
    {
        get => double.IsNaN(_tempoLaneMin) ? null : (_tempoLaneMin, _tempoLaneMax);
        set
        {
            if (value is { } r && r.Min >= TempoMin && r.Max <= TempoMax && r.Max > r.Min) (_tempoLaneMin, _tempoLaneMax) = r;
            else _tempoLaneMin = _tempoLaneMax = double.NaN;
        }
    }
    private double TempoLaneMin { get { EnsureTempoRange(); return _tempoLaneMin; } }
    private double TempoLaneMax { get { EnsureTempoRange(); return _tempoLaneMax; } }

    private void EnsureTempoRange()
    {
        if (!double.IsNaN(_tempoLaneMin)) return;
        double bpm = _engine?.Transport.TempoAt(0) ?? 120;
        double lo = bpm - 40, hi = bpm + 40;
        foreach (var p in _masterVm.AutoTarget == AutomationTarget.Tempo ? _masterVm.AutoPoints : new List<AutoPt>())
        { lo = Math.Min(lo, p.Value); hi = Math.Max(hi, p.Value); }
        _tempoLaneMin = Math.Clamp(Math.Floor(lo), TempoMin, TempoMax - 1);
        _tempoLaneMax = Math.Clamp(Math.Ceiling(hi), _tempoLaneMin + 1, TempoMax);
    }

    /// <summary>Set the Tempo lane's shown range; values are kept within 20–300 and min below max.</summary>
    internal void SetTempoLaneRange(double min, double max)
    {
        min = Math.Clamp(Math.Round(min), TempoMin, TempoMax - 1);
        max = Math.Clamp(Math.Round(max), min + 1, TempoMax);
        (_tempoLaneMin, _tempoLaneMax) = (min, max);
        Redraw();
        SessionChanged?.Invoke();   // view state the project saves
    }

    internal void LoadMasterAuto()
    {
        if (_engine is not { } engine) return;
        _masterVm.Id = engine.MasterTrackId;
        _masterVm.Volume = engine.Mixer.MasterVolume;
        _masterVm.Pan = engine.Mixer.MasterPan;
        if (AutoShown.Shows(_masterVm.Id) && !_autoTargets.ContainsKey(_masterVm.Id) && FirstAutomatedTarget(engine.MasterTrack.Automation) is { } first)
            _autoTargets[_masterVm.Id] = first;
        if (_autoTargets.TryGetValue(_masterVm.Id, out var sel))
            (_masterVm.AutoTarget, _masterVm.AutoDeviceIndex, _masterVm.AutoParamIndex, _masterVm.AutoParamId,
             _masterVm.AutoChain, _masterVm.AutoSlot, _masterVm.AutoLane) = sel;
        _masterVm.AutoLabel = AutoLabelFor(_masterVm);
        if (!_footerLanes.IsEditingPoint) LoadAutoPoints(_masterVm);
    }

    // While a Tempo point is dragged the lane is committed live (heard at once), but the axis
    // keeps the drag-start mapping so the point stays under the pointer: a beat↔seconds table
    // sampled before the drag stands in for the engine until the gesture ends.
    private double[]? _frozenAxisSeconds;   // seconds at beat i * FrozenAxisStep
    private const double FrozenAxisStep = 0.125;

    private void FreezeTempoAxis()
    {
        if (_frozenAxisSeconds is not null || _engine?.Transport is not { } transport) return;
        double end = Math.Max(TotalBeatsForAxis(), _viewport.ScrollBeats + 4096);
        int n = (int)Math.Ceiling(end / FrozenAxisStep) + 2;
        var table = new double[n];
        for (int i = 0; i < n; i++) table[i] = transport.BeatToSeconds(i * FrozenAxisStep);
        _frozenAxisSeconds = table;
    }

    /// <summary>A point / curve drag is about to write its first value: a Tempo drag freezes
    /// the axis now, so the point stays under the pointer from the first move to release.</summary>
    internal void BeginAutoDrag(TrackVM t)
    {
        if (IsMaster(t) && t.AutoTarget == AutomationTarget.Tempo) FreezeTempoAxis();
    }

    internal void ThawTempoAxis()
    {
        if (_frozenAxisSeconds is null) return;
        _frozenAxisSeconds = null;
        ReloadTempo();
        BuildTempoWarpCaches();
        Refresh();
        SessionChanged?.Invoke();
    }

    private double TotalBeatsForAxis() => _totalBeats;

    /// <summary>Push a track's edited envelope back to the engine (creates/reuses the lane).</summary>
    internal void CommitAuto(TrackVM t) { CommitAutoImpl(t, live: false); SyncLane(t); }

    /// <summary>Live commit while dragging a point (no undo checkpoint): the engine lane — and
    /// thus the device, via read-mode automation at the playhead — follows in real time. The
    /// drag checkpoints once at its start via CommitAuto; the release does a final live commit.</summary>
    internal void CommitAutoLive(TrackVM t) { CommitAutoImpl(t, live: true); SyncLane(t); }

    // The same lane can be on screen twice, in the Arrangement and in Modular's timeline
    // (specs/164): an edit in one is read back by the other.
    private void SyncLane(TrackVM edited)
    {
        if (ModularLanes is not { } modular) return;
        if (!edited.OwnLane) { modular.LaneEdited(edited.AutoAddress); return; }
        if (AutomationRow(edited.Id) is not { } row || !AutoShown.Shows(row.Id) || LaneKey(row.AutoAddress) != LaneKey(edited.AutoAddress)) return;
        LoadAutoPoints(row);
        _lanes.InvalidateVisual();
        _footerLanes.InvalidateVisual();
    }

    private void CommitAutoImpl(TrackVM t, bool live)
    {
        if (_engine is not { } engine) return;
        if (IsMasterVolume(t))   // graph-level lane: a drag's first write checkpoints, the rest follow live
        {
            var mv = t.AutoPoints.OrderBy(p => p.Beat).Select(p => new AutomationPoint(p.Beat, p.Value, p.Curve)).ToArray();
            engine.Mixer.SetMasterVolumeAutomation(mv, live);
            return;
        }
        if (engine.Tracks.FindById(t.Id)?.Automation is not { } lanes) return;
        bool tempo = IsMaster(t) && t.AutoTarget == AutomationTarget.Tempo;
        if (tempo && live) FreezeTempoAxis();   // normally already frozen by BeginAutoDrag
        int lane = t.AutoChain >= 0 && NestedLaneStill(lanes, t, t.AutoLane) ? t.AutoLane   // the lane itself, wherever its device moved
            : t.AutoChain >= 0   // a lane into a rack (specs/044): reused, never a new track-level one
            ? lanes.AddNested(t.AutoTarget, t.AutoDeviceIndex, t.AutoChain, t.AutoSlot, t.AutoParamIndex,
                                        t.AutoParamId.Length > 0 ? t.AutoParamId : null)
            : t.AutoTarget == AutomationTarget.PluginParameter
            ? lanes.AddPluginLane(t.AutoDeviceIndex, t.AutoParamId)
            : lanes.Add(t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex);
        if (lane < 0) return;
        var pts = t.AutoPoints
            .OrderBy(p => p.Beat)
            .Select(p => new AutomationPoint(p.Beat, p.Value, p.Curve))
            .ToArray();
        if (tempo) engine.Tracks.SetDeferWarpBuild(true);   // warped clips re-stretch off this thread
        try
        {
            lanes.SetPoints(lane, pts, live);
        }
        finally { if (tempo) engine.Tracks.SetDeferWarpBuild(false); }
        if (tempo && !live && _frozenAxisSeconds is null)
        {
            ReloadTempo();
            BuildTempoWarpCaches();
            Refresh();
        }
    }

    /// <summary>Target picker: Volume / Pan / built-in device params, plus a
    /// filterable param picker + "Learn" for each hosted plugin (M9-B3).</summary>
    internal void ShowAutoTargetMenu(Control anchor, TrackVM t)
    {
        // The master (specs/099) shares this menu: Volume is its graph-level lane, Tempo and Pan
        // are master lanes, then its devices; it has no instrument, MIDI effects or sends.
        bool master = IsMaster(t);
        var flyout = new MenuFlyout();
        AutomationMenu?.AddLaneItems(flyout, t.AutoAddress);   // Re-enable / Delete (specs/138)

        // Params that already carry automation (lane with points): pinned (automation glyph)
        // quick-access section at the top, and their keys flag the same params in the tree.
        var automated = new HashSet<string>();
        if (_engine is { } engine && engine.Tracks.FindById(t.Id) is { } owner)
        {
            var lanes = owner.Automation;
            var top = new List<(string label, Action apply)>();
            if (master && engine.Mixer.GetMasterVolumeAutomation().Length > 0 && automated.Add("V"))
                top.Add((Loc.T("common.volume"), () => SetAutoTarget(t, AutomationTarget.Volume, -1, -1)));
            for (int i = 0, laneN = lanes.Count; i < laneN; i++)
            {
                if (!lanes.TryGetInfo(i, out var info) || info.PointCount <= 0) continue;
                var path = LanePath(lanes, i);
                string key; Action apply;
                switch (info.Target)
                {
                    case var _ when path.Chain >= 0:   // a lane into a rack (specs/044)
                    { var tg = info.Target; int dv = info.DeviceIndex, pr = info.ParameterIndex; string pid = lanes.GetParameterId(i);
                      int ln = i;
                      key = $"N:{dv}:{path.Chain}:{path.Slot}:{(int)tg}:{pr}"; apply = () => SetAutoNestedTarget(t, tg, dv, path.Chain, path.Slot, pr, pid, ln); break; }
                    case AutomationTarget.Volume:
                        key = "V"; apply = () => SetAutoTarget(t, AutomationTarget.Volume, -1, -1); break;
                    case AutomationTarget.Pan:
                        key = "PAN"; apply = () => SetAutoTarget(t, AutomationTarget.Pan, -1, -1); break;
                    case AutomationTarget.Tempo:
                        key = "TEMPO"; apply = () => SetAutoTarget(t, AutomationTarget.Tempo, -1, -1); break;
                    case AutomationTarget.Send:
                        continue;   // sends are not an automation target (specs/069)
                    case AutomationTarget.MidiController:
                    { int ctl = info.ParameterIndex;
                      key = $"C:{ctl}"; apply = () => SetAutoTarget(t, AutomationTarget.MidiController, -1, ctl); break; }
                    case AutomationTarget.PluginParameter:
                    { string pid = lanes.GetParameterId(i); int dv = info.DeviceIndex;
                      key = $"P:{dv}:{pid}"; apply = () => SetAutoPluginTarget(t, dv, pid); break; }
                    case AutomationTarget.MidiEffectParameter:
                    { int dv = info.DeviceIndex, pr = info.ParameterIndex;
                      key = $"M:{dv}:{pr}"; apply = () => SetAutoTarget(t, AutomationTarget.MidiEffectParameter, dv, pr); break; }
                    case AutomationTarget.ModulatorParameter:
                    { int node = info.DeviceIndex, field = info.ParameterIndex;
                      key = $"CV:{node}:{field}"; apply = () => SetAutoTarget(t, AutomationTarget.ModulatorParameter, node, field); break; }
                    default:   // DeviceParam
                    { int dv = info.DeviceIndex, pr = info.ParameterIndex;
                      key = $"D:{dv}:{pr}"; apply = () => SetAutoTarget(t, AutomationTarget.DeviceParameter, dv, pr); break; }
                }
                if (!automated.Add(key)) continue;   // one quick-access entry per param
                string label = path.Chain >= 0
                    ? NestedLaneLabel(owner, info, path.Chain, path.Slot)
                    : info.Target == AutomationTarget.ModulatorParameter ? ModulatorLaneLabel(owner, info)
                    : AutoLaneLabelTop(owner.Devices, info, lanes, i);
                top.Add((label, apply));
            }
            foreach (var (label, apply) in top)
            {
                var it = new MenuItem { Header = label, Icon = MenuKit.Icon(GlyphKind.Automation) };
                it.Click += (_, _) => apply();
                flyout.Items.Add(it);
            }
            if (top.Count > 0) flyout.Items.Add(new Separator());
        }

        flyout.Items.Add(Leaf(Loc.T("common.volume"), "V", () => SetAutoTarget(t, AutomationTarget.Volume, -1, -1), automated));
        if (master)
            flyout.Items.Add(Leaf(Loc.T("tempo.target"), "TEMPO", () => SetAutoTarget(t, AutomationTarget.Tempo, -1, -1), automated));
        flyout.Items.Add(Leaf(Loc.T("common.pan"), "PAN", () => SetAutoTarget(t, AutomationTarget.Pan, -1, -1), automated));
        if (AutomationDevices(t) is { } devices)
        {
            // An instrument (deviceIndex -1) exposing params — the built-in Nota Synth
            // or a hosted plugin.
            if (t.IsInstrument && devices.GetPluginParameterCount(-1) > 0)
            {
                flyout.Items.Add(new Separator());
                // Built-in instrument (kind >= 0): list its params directly, grouped by
                // section — one click sets a valid target. Hosted plugins keep the
                // filterable picker + Learn.
                flyout.Items.Add(devices.InstrumentKind >= 0
                    ? BuildBuiltinInstrumentAutoMenu(devices, t, automated)
                    : BuildPluginTargetMenu(t, -1, Loc.T("common.instrument")));
            }
            if (t.IsInstrument && !master) flyout.Items.Add(BuildMidiControllerAutoMenu(t, automated));
            int devCount = devices.AudioEffectCount;
            bool sepAdded = false;
            for (int d = 0; d < devCount; d++)
            {
                string dn = devices.GetAudioEffectName(d);
                int builtinPc = devices.GetAudioEffectParameterCount(d);
                if (builtinPc > 0)   // built-in device: plain submenu
                {
                    if (!sepAdded) { flyout.Items.Add(new Separator()); sepAdded = true; }
                    var devMenu = new MenuItem { Header = dn };
                    // Nota Chamber (45 params) groups by its section prefix ("IR", "Algo", "EQ" …),
                    // Nota Prism (52) by band ("Low", "Mid", "High", "Crossover") and Nota Lens (37) by
                    // view ("Spectrum", "Scope", "Waterfall", "Cursor"), the Compressor its key
                    // ("SC HP", "SC Gain" …), the Auto Filter its sources ("Env", "LFO", "Mod"), Nota
                    // Vintage its tone and wow ("Tone Low", "Wow Rate" …), Nota Valve its mic ("Mic Distance" …),
                    // Nota Utility its mono, phase and true-peak params ("Mono Freq", "Invert L", "TP Ceiling" …),
                    // Nota Shutter its detector ("Det HP", "Det LP", "Det Filter") and its pattern ("Pattern Rate",
                    // "Step 5" …), Nota Auto Shift its
                    // scale notes, detector and MIDI target ("Note C#", "Det Low", "MIDI Glide" …) and Nota
                    // Beat Repeat its repeat filter ("Filter Freq", "Filter Type", "Filter Narrow" …), and
                    // Nota EQ-8 and Nota Dynamic EQ-8 their eight bands ("3 Freq", "3 Slope" … under "Band 3"),
                    // Nota Forge its three stages ("S2 Drive", "S2 Tone" … under "Stage 2") and its LFO:
                    // a word shared by two or more params becomes a submenu.
                    int bkind = devices.GetAudioEffectBuiltinKind(d);
                    bool grouped = bkind is 0 or 1 or 4 or 6 or 7 or 8 or 10 or 11 or 13 or 17 or 19 or 20 or 21 or 22;
                    var names = new string[builtinPc];
                    for (int p = 0; p < builtinPc; p++) names[p] = devices.GetAudioEffectParameterName(d, p);
                    static string Head(string n) { int sp = n.IndexOf(' '); return sp > 0 ? n[..sp] : ""; }
                    var groups = new System.Collections.Generic.Dictionary<string, MenuItem>();
                    for (int p = 0; p < builtinPc; p++)
                    {
                        // Nota Shutter: Pattern Out is the pattern's read-only output (a CV source) and
                        // Complexity only steers the dice — neither is a sound parameter to automate.
                        if (bkind == 19 && names[p] is "Pattern Out" or "Pattern Complexity") continue;
                        const DeviceParamFlags excluded = DeviceParamFlags.EditorView | DeviceParamFlags.Config;
                        if (((DeviceParamFlags)devices.GetAudioEffectParameterFlags(d, p) & excluded) != 0) continue;
                        int dd = d, pp = p;
                        string head = grouped ? Head(names[p]) : "";
                        bool sub = head.Length > 0 && names.Count(n => Head(n) == head) >= 2;
                        var leaf = Leaf(sub ? names[p][(head.Length + 1)..] : names[p], $"D:{dd}:{pp}",
                            () => SetAutoTarget(t, AutomationTarget.DeviceParameter, dd, pp), automated);
                        if (!sub) { devMenu.Items.Add(leaf); continue; }
                        if (!groups.TryGetValue(head, out var g))
                        {
                            g = new MenuItem
                            {
                                Header = bkind is 0 or 13 && int.TryParse(head, out _) ? Loc.F("arrangement.automation.band", head)
                                    : bkind == 17 && head.Length == 2 && head[0] == 'S' && char.IsDigit(head[1]) ? Loc.F("arrangement.automation.stage", head[1])
                                    : head,
                            };
                            groups[head] = g; devMenu.Items.Add(g);
                        }
                        g.Items.Add(leaf);
                    }
                    flyout.Items.Add(devMenu);
                }
                else if (devices.GetPluginParameterCount(d) > 0)   // hosted plugin: picker + Learn
                {
                    if (!sepAdded) { flyout.Items.Add(new Separator()); sepAdded = true; }
                    flyout.Items.Add(BuildPluginTargetMenu(t, d, dn));
                }
            }

            // MIDI effects (before the instrument): a submenu of params per effect.
            int midiCount = devices.MidiEffectCount;
            if (midiCount > 0) flyout.Items.Add(new Separator());
            for (int m = 0; m < midiCount; m++)
            {
                int mpc = devices.GetMidiEffectParameterCount(m);
                if (mpc <= 0) continue;
                var mMenu = new MenuItem { Header = devices.GetMidiEffectName(m) };
                MenuItem MLeaf(int mm, int pp, string? label = null) => Leaf(label ?? devices.GetMidiEffectParameterName(mm, pp), $"M:{mm}:{pp}",
                    () => SetAutoTarget(t, AutomationTarget.MidiEffectParameter, mm, pp), automated);
                if (devices.GetMidiEffectKind(m) == 0 && mpc > ArpGrid.PView)
                {
                    // Nota Arp: its globals by name, then Groove ▸ lane ▸ step 1–16 (the View
                    // size toggle is editor state, not a sound parameter).
                    (int p, string label)[] globals =
                    {
                        (ArpGrid.GRate, "Rate"), (ArpGrid.GSync, "Sync"), (ArpGrid.GFreeRate, "Free Rate"), (ArpGrid.GOrder, "Order"),
                        (ArpGrid.GGate, "Gate"), (ArpGrid.GSwing, "Swing"), (ArpGrid.PVelAmt, "Vel Amt"), (ArpGrid.GOctaves, "Octaves"),
                        (ArpGrid.GOctaveMode, "Octave Mode"), (ArpGrid.GRetrig, "Retrig"), (ArpGrid.GHold, "Hold"),
                        (ArpGrid.GTranspose, "Transpose"), (ArpGrid.GLoop, "Steps"), (ArpGrid.GLoopMode, "Loop Mode"),
                    };
                    foreach (var (p, label) in globals) mMenu.Items.Add(MLeaf(m, p, label));
                    var groove = new MenuItem { Header = "Groove" };
                    (string name, int b)[] grooveLanes =
                    {
                        ("Velocity", ArpGrid.LVel), ("Length", ArpGrid.LLen), ("Chance", ArpGrid.LChance), ("Ratchet", ArpGrid.LRatchet),
                        ("Transpose", ArpGrid.LTransp), ("Step On", ArpGrid.LOn), ("CC", ArpGrid.LCC),
                    };
                    foreach (var (name, b) in grooveLanes)
                    {
                        var lm = new MenuItem { Header = name };
                        for (int st = 0; st < ArpGrid.Steps; st++) lm.Items.Add(MLeaf(m, b + st, $"Step {st + 1}"));
                        groove.Items.Add(lm);
                    }
                    mMenu.Items.Add(new Separator());
                    mMenu.Items.Add(groove);
                }
                else if (devices.GetMidiEffectKind(m) == 1 && mpc > ChordMidiBody.PView)
                {
                    // Nota Chord: the globals, then Shifts ▸ Shift N ▸ semitones / on / velocity
                    // (View, the card size, is editor state).
                    (int p, string label)[] globals =
                    {
                        (ChordMidiBody.Strum, "Strum"), (ChordMidiBody.Spread, "Spread"), (ChordMidiBody.KeepRoot, "Keep Root"),
                        (ChordMidiBody.Fold, "Fold in Scale"), (ChordMidiBody.FoldKey, "Fold Key"), (ChordMidiBody.FoldMode, "Fold Mode"),
                    };
                    foreach (var (p, label) in globals) mMenu.Items.Add(MLeaf(m, p, label));
                    var shifts = new MenuItem { Header = "Shifts" };
                    for (int s = 0; s < ChordMidiBody.Slots; s++)
                    {
                        var sm = new MenuItem { Header = $"Shift {s + 1}" };
                        sm.Items.Add(MLeaf(m, ChordMidiBody.Voice1 + s, "Semitones"));
                        sm.Items.Add(MLeaf(m, ChordMidiBody.On1 + s, "On"));
                        sm.Items.Add(MLeaf(m, ChordMidiBody.Vel1 + s, "Velocity"));
                        shifts.Items.Add(sm);
                    }
                    mMenu.Items.Add(new Separator());
                    mMenu.Items.Add(shifts);
                }
                else if (devices.GetMidiEffectKind(m) == 2 && mpc > ScaleMidiBody.PView)
                {
                    // Nota Scale: the key, fold and range by name, then Notes ▸ each scale degree of
                    // the Custom mask. View (the card size) is editor state.
                    (int p, string label)[] ps =
                    {
                        (ScaleMidiBody.PRoot, "Root"), (ScaleMidiBody.PScale, "Scale"), (ScaleMidiBody.PFold, "Fold"),
                        (ScaleMidiBody.PTranspose, "Transpose"), (ScaleMidiBody.PRangeLo, "Range Low"), (ScaleMidiBody.PRangeHi, "Range High"),
                        (ScaleMidiBody.PFollowKey, "Follow Key"), (ScaleMidiBody.PLearn, "Learn"),
                    };
                    foreach (var (p, label) in ps) mMenu.Items.Add(MLeaf(m, p, label));
                    var notes = new MenuItem { Header = "Custom notes" };
                    string[] degrees = { "Root", "♭2", "2", "♭3", "3", "4", "♭5", "5", "♭6", "6", "♭7", "7" };
                    for (int d = 0; d < 12; d++) notes.Items.Add(MLeaf(m, ScaleMidiBody.PMask0 + d, degrees[d]));
                    mMenu.Items.Add(new Separator());
                    mMenu.Items.Add(notes);
                }
                else if (devices.GetMidiEffectKind(m) == 3 && mpc > LengthMidiBody.PView)
                {
                    // Nota Length: its sound params by name. Rate / Gate (pre-Division sync) and
                    // View (the card size) are not offered.
                    (int p, string label)[] ps =
                    {
                        (LengthMidiBody.PMode, "Mode"), (LengthMidiBody.PDivision, "Division (Sync)"), (LengthMidiBody.PMs, "Length (ms)"),
                        (LengthMidiBody.PPercent, "Length (Gate %)"), (LengthMidiBody.PTrigger, "Start From"),
                        (LengthMidiBody.PVelToLen, "Vel → Len"), (LengthMidiBody.PKeyToLen, "Key → Len"), (LengthMidiBody.PRandom, "Random"),
                        (LengthMidiBody.PLegato, "Legato"), (LengthMidiBody.PClipLimit, "Clip Length Limit"),
                    };
                    foreach (var (p, label) in ps) mMenu.Items.Add(MLeaf(m, p, label));
                }
                else if (devices.GetMidiEffectKind(m) == 4 && mpc > VelocityModel.PView)
                {
                    // Nota Velocity: MODE, then OUT RANGE / RANDOM. View (the card size) is editor state.
                    (int p, string label)[] ps =
                    {
                        (VelocityModel.PMode, "Mode"), (VelocityModel.PDrive, "Drive"), (VelocityModel.PFixed, "Value (Fixed)"),
                    };
                    foreach (var (p, label) in ps) mMenu.Items.Add(MLeaf(m, p, label));
                    mMenu.Items.Add(new Separator());
                    (int p, string label)[] outs =
                    {
                        (VelocityModel.POutLo, "Out Low"), (VelocityModel.POutHi, "Out High"),
                        (VelocityModel.PRandomOn, "Random On"), (VelocityModel.PRandom, "Random"), (VelocityModel.PRandomDir, "Random Direction"),
                    };
                    foreach (var (p, label) in outs) mMenu.Items.Add(MLeaf(m, p, label));
                }
                else if (devices.GetMidiEffectKind(m) == 5 && mpc > RandomModel.PLockBar)
                {
                    // Nota Random: WHAT VARIES, then DICE. View (the card size) and Lock Bar (set by
                    // the Lock button) are not offered.
                    (int p, string label)[] ps =
                    {
                        (RandomModel.PNoteRange, "Note"), (RandomModel.PVelAmt, "Velocity"), (RandomModel.PTimeAmt, "Timing"),
                        (RandomModel.PSkip, Loc.T("device.random.drop")), (RandomModel.POctAmt, "Octave"),
                    };
                    foreach (var (p, label) in ps) mMenu.Items.Add(MLeaf(m, p, label));
                    mMenu.Items.Add(new Separator());
                    (int p, string label)[] dice =
                    {
                        (RandomModel.PChance, "Chance"), (RandomModel.PDist, "Distribution"), (RandomModel.PRate, "Rate"),
                        (RandomModel.PSeed, "Seed"), (RandomModel.PLocked, "Lock"), (RandomModel.PStayInScale, "Stay In Scale"),
                    };
                    foreach (var (p, label) in dice) mMenu.Items.Add(MLeaf(m, p, label));
                }
                else
                {
                    int shown = Math.Min(mpc, 16);   // globals (+ a few lanes); per-step lanes are edited in the grid
                    for (int p = 0; p < shown; p++) mMenu.Items.Add(MLeaf(m, p));
                }
                flyout.Items.Add(mMenu);
            }
        }
        AddModulatorTargets(flyout.Items, t, automated);
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    // The track's CV nodes, a submenu of fields each (specs/164).
    private void AddModulatorTargets(ItemCollection items, TrackVM t, HashSet<string> automated)
    {
        if (_engine?.Tracks.FindById(t.Id)?.Modulation is not { } nodes) return;
        bool first = true;
        for (int i = 0; i < nodes.Count; i++)
        {
            int id = nodes.GetIdAt(i);
            var kind = nodes.GetKindById(id);
            if (ModulatorFields.Of(kind) is not { Count: > 0 } fields) continue;
            if (first) { items.Add(new Separator()); first = false; }
            var menu = new MenuItem { Header = ModulatorText.Node(kind, id) };
            foreach (var f in fields)
                menu.Items.Add(Leaf(ModulatorText.Field(kind, f.Id), $"CV:{id}:{f.Id}",
                    () => SetAutoTarget(t, AutomationTarget.ModulatorParameter, id, f.Id), automated));
            items.Add(menu);
        }
    }

    private static string ModulatorLaneLabel(Track track, AutomationLaneInfo info)
    {
        var kind = track.Modulation.GetKindById(info.DeviceIndex);
        return $"{ModulatorText.Node(kind, info.DeviceIndex)} · {ModulatorText.Field(kind, info.ParameterIndex)}";
    }

    // A small dot dropped into a MenuItem.Icon slot to flag an already-automated param. Not the
    // accent: the hovered item fills with it, and the dot must stay visible there.
    // A leaf target item, flagged with the automation glyph when its param already carries automation.
    private MenuItem Leaf(string header, string key, Action apply, HashSet<string> automated)
    {
        var it = new MenuItem { Header = header };
        if (automated.Contains(key)) { it.Icon = MenuKit.Icon(GlyphKind.Automation); }
        it.Click += (_, _) => apply();
        return it;
    }

    // Human-readable "Device · Param" label for an existing lane (used in the quick-access section).
    private string AutoLaneLabelTop(DeviceChain devices, AutomationLaneInfo info, AutomationLanes lanes, int laneIndex) => info.Target switch
    {
        AutomationTarget.Volume => Loc.T("common.volume"),
        AutomationTarget.Pan => Loc.T("common.pan"),
        AutomationTarget.Tempo => Loc.T("tempo.target"),
        AutomationTarget.Send => Loc.F("arrangement.send", SendLetter(info.DeviceIndex), SendBusName(info.DeviceIndex)),
        AutomationTarget.MidiController => MidiController.Label(info.ParameterIndex),
        AutomationTarget.MidiEffectParameter => $"{devices.GetMidiEffectName(info.DeviceIndex)} · {devices.GetMidiEffectParameterName(info.DeviceIndex, info.ParameterIndex)}",
        AutomationTarget.PluginParameter => $"{devices.GetAudioEffectName(info.DeviceIndex)} · {PluginParamNameById(devices, info.DeviceIndex, lanes.GetParameterId(laneIndex))}",
        _ => $"{devices.GetAudioEffectName(info.DeviceIndex)} · {devices.GetAudioEffectParameterName(info.DeviceIndex, info.ParameterIndex)}",
    };

    // ---- lanes on devices grouped into a rack (specs/044) ------------------------
    // AutoDeviceIndex is the rack's address on the track (>= 0 effect, -1 instrument, -1000 - i
    // MIDI effect); (AutoChain, AutoSlot) the child: slot >= 0 a device, -1 the chain
    // instrument (plug-in surface, 0..1), -1000 - i the chain's i-th MIDI effect.
    private static (string Name, float Min, float Max, float Value) NestedParam(Track track, int host, int chain, int slot, int param)
    {
        if (slot >= 0)
        {
            var rack = track.Devices.EffectRackAt(host);
            return (rack.GetChainDeviceParameterName(chain, slot, param), rack.GetChainDeviceParameterMin(chain, slot, param),
                rack.GetChainDeviceParameterMax(chain, slot, param), rack.GetChainDeviceParameter(chain, slot, param));
        }
        if (slot == -1)
        {
            var rack = track.Devices.EffectRackAt(host);
            return (rack.GetChainInstrumentParameterName(chain, param), 0f, 1f, rack.GetChainInstrumentParameter(chain, param));
        }

        int index = RackMapping.MidiDeviceIndex(slot);
        if (host == -1)
        {
            var rack = track.Rack;
            return (rack.GetChainMidiParameterName(chain, index, param), rack.GetChainMidiParameterMin(chain, index, param),
                rack.GetChainMidiParameterMax(chain, index, param), rack.GetChainMidiParameter(chain, index, param));
        }
        if (host is > InstrumentRack.NestedRackBase and <= MidiEffectRack.AddressBase)
        {
            var rack = track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(host));
            return (rack.GetChainDeviceParameterName(chain, index, param), rack.GetChainDeviceParameterMin(chain, index, param),
                rack.GetChainDeviceParameterMax(chain, index, param), rack.GetChainDeviceParameter(chain, index, param));
        }
        return ("", 0f, 1f, 0f);
    }

    private (string Name, float Min, float Max, float Value) NestedParam(TrackVM row) =>
        _engine?.Tracks.FindById(row.Id) is { } track
            ? NestedParam(track, row.AutoDeviceIndex, row.AutoChain, row.AutoSlot, row.AutoParamIndex)
            : ("", 0f, 1f, 0f);

    // "Audio Effect Rack / Reverb · Mix".
    private static string NestedLaneLabel(Track track, AutomationLaneInfo info, int chain, int slot)
    {
        int host = info.DeviceIndex;
        bool midiRack = host is > InstrumentRack.NestedRackBase and <= MidiEffectRack.AddressBase;
        string rack = InstrumentRack.NestedRackChain(host) is int outerChain ? track.Rack.GetChainInstrumentName(outerChain)
            : midiRack ? track.Devices.GetMidiEffectName(MidiEffectRack.IndexFromAddress(host))
            : track.Devices.GetAudioEffectName(host);
        string child = slot >= 0 ? track.Devices.EffectRackAt(host).GetChainDeviceName(chain, slot)
            : slot == -1 ? track.Devices.EffectRackAt(host).GetChainInstrumentName(chain)
            : host == -1 ? track.Rack.GetChainMidiName(chain, RackMapping.MidiDeviceIndex(slot))
            : midiRack ? track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(host)).GetChainDeviceName(chain, RackMapping.MidiDeviceIndex(slot))
            : "";
        return $"{rack} / {child} · {NestedParam(track, host, chain, slot, info.ParameterIndex).Name}";
    }

    // Whether lane i is still the nested lane t shows: the same kind of target, rack and param.
    private static bool NestedLaneStill(AutomationLanes lanes, TrackVM t, int i)
    {
        return i >= 0 && lanes.TryGetInfo(i, out var info)
            && info.Target == t.AutoTarget && info.DeviceIndex == t.AutoDeviceIndex && info.ParameterIndex == t.AutoParamIndex
            && LanePath(lanes, i).Chain >= 0;
    }

    private static (int Chain, int Slot) LanePath(AutomationLanes lanes, int index) =>
        lanes.TryGetPath(index, out int chain, out int slot) ? (chain, slot) : (-1, -1);

    // A rack edit moves a nested lane's (chain, slot) in the engine; follow the lane, so point edits
    // never write to whichever device now sits at the old slot. A lane that is gone falls back to Volume.
    private void ResyncNestedTarget(TrackVM t)
    {
        if (_engine?.Tracks.FindById(t.Id)?.Automation is not { } lanes) return;
        if (!NestedLaneStill(lanes, t, t.AutoLane))
        {
            t.AutoTarget = AutomationTarget.Volume;
            t.AutoDeviceIndex = t.AutoParamIndex = t.AutoChain = t.AutoSlot = t.AutoLane = -1;
            t.AutoParamId = "";
            _autoTargets[t.Id] = (AutomationTarget.Volume, -1, -1, "", -1, -1, -1);
            return;
        }
        (t.AutoChain, t.AutoSlot) = LanePath(lanes, t.AutoLane);
        _autoTargets[t.Id] = (t.AutoTarget, t.AutoDeviceIndex, t.AutoParamIndex, t.AutoParamId, t.AutoChain, t.AutoSlot, t.AutoLane);
    }

    internal void SetAutoNestedTarget(TrackVM t, AutomationTarget target, int host, int chain, int slot, int param, string paramId, int lane)
    {
        if (t.Picked is { } picked) { picked(new(t.Id, target, host, param, paramId, chain, slot)); return; }
        t.AutoTarget = target;
        t.AutoDeviceIndex = host;
        t.AutoParamIndex = param;
        t.AutoParamId = paramId;
        t.AutoChain = chain;
        t.AutoSlot = slot;
        t.AutoLane = lane;
        _autoTargets[t.Id] = (target, host, param, paramId, chain, slot, lane);
        t.AutoLabel = AutoLabelFor(t);
        if (ReferenceEquals(_autoSelTrack, t)) _autoSelTrack = null;
        LoadAutoPoints(t);
        Redraw();
    }

    private static string PluginParamNameById(DeviceChain devices, int dev, string paramId)
    {
        int n = devices.GetPluginParameterCount(dev);
        for (int i = 0; i < n; i++)
            if (devices.GetPluginParameterId(dev, i) == paramId) return devices.GetPluginParameterName(dev, i);
        return paramId;
    }

    // A built-in instrument's params listed directly, grouped by name section (the part
    // before the last space, e.g. "Filter 1"); single-word params (Attack, Volume…) sit
    // at the top level. A name with " · " nests on that first — Nota Twin's
    // "Lower A · Ladder Cutoff" reads Lower A › Ladder › Cutoff — so ~900 params stay a
    // short menu. Picking one sets a valid PluginParam target (paramId).
    private MenuItem BuildBuiltinInstrumentAutoMenu(DeviceChain devices, TrackVM t, HashSet<string> automated)
    {
        var root = new MenuItem { Header = devices.GetAudioEffectName(-1) };
        var tops = new System.Collections.Generic.Dictionary<string, MenuItem>();
        var groups = new System.Collections.Generic.Dictionary<(string, string), MenuItem>();
        int n = devices.GetPluginParameterCount(-1);
        static (string Top, string Tail) Split(string nm)
        {
            int dot = nm.IndexOf(" · ", StringComparison.Ordinal);
            return dot >= 0 ? (nm[..dot], nm[(dot + 3)..]) : ("", nm);
        }
        // Group by the name's head ("Res1 Decay" → Res1 › Decay); a head only one param has
        // stays a plain entry under its full name ("Note Off", not Note › Off).
        static string Head(string nm) { int sp = nm.LastIndexOf(' '); return sp >= 0 ? nm[..sp] : ""; }
        var sizes = new System.Collections.Generic.Dictionary<(string, string), int>();
        for (int i = 0; i < n; i++)
        {
            var (top, rest) = Split(devices.GetPluginParameterName(-1, i));
            var key = (top, Head(rest));
            sizes[key] = sizes.TryGetValue(key, out var c) ? c + 1 : 1;
        }
        for (int i = 0; i < n; i++)
        {
            string id = devices.GetPluginParameterId(-1, i);
            string nm = devices.GetPluginParameterName(-1, i);
            if (id.Length == 0 || InstrumentView.IsViewParam(id)) continue;   // the card size isn't sound
            var (top, rest) = Split(nm);
            string grp = Head(rest);
            if (grp.Length > 0 && sizes[(top, grp)] < 2) grp = "";
            string leaf = grp.Length > 0 ? rest[(grp.Length + 1)..] : rest;
            string pid = id;
            var item = Leaf(leaf, $"P:-1:{pid}", () => SetAutoPluginTarget(t, -1, pid), automated);
            MenuItem parent = root;
            if (top.Length > 0)
            {
                if (!tops.TryGetValue(top, out var tm)) { tm = new MenuItem { Header = top }; tops[top] = tm; root.Items.Add(tm); }
                parent = tm;
            }
            if (grp.Length == 0) parent.Items.Add(item);
            else
            {
                if (!groups.TryGetValue((top, grp), out var g)) { g = new MenuItem { Header = grp }; groups[(top, grp)] = g; parent.Items.Add(g); }
                g.Items.Add(item);
            }
        }
        return root;
    }

    // MIDI controllers (specs/020) on an instrument track: the common ones, then every other CC in
    // groups of 16, as the piano roll's controller picker lists them. Key "C:{ctl}".
    private MenuItem BuildMidiControllerAutoMenu(TrackVM t, HashSet<string> automated)
    {
        var root = new MenuItem { Header = Loc.T("arrangement.automation.midi_controllers") };
        MenuItem CtlLeaf(int ctl, string header)
            => Leaf(header, $"C:{ctl}", () => SetAutoTarget(t, AutomationTarget.MidiController, -1, ctl), automated);
        foreach (int c in MidiController.Common) root.Items.Add(CtlLeaf(c, MidiController.Label(c)));
        root.Items.Add(new Separator());
        var other = new MenuItem { Header = Loc.T("piano_roll.controllers.other_cc") };
        for (int g = 0; g < 128; g += 16)
        {
            var ctls = Enumerable.Range(g, 16).Where(c => !MidiController.IsReserved(c)).ToList();
            if (ctls.Count == 0) continue;
            var grp = new MenuItem { Header = $"CC {ctls[0]}–{ctls[^1]}" };
            foreach (int c in ctls)
            {
                string n = MidiController.Name(c);
                grp.Items.Add(CtlLeaf(c, n == $"CC {c}" ? n : $"CC {c} — {n}"));
            }
            other.Items.Add(grp);
        }
        root.Items.Add(other);
        return root;
    }

    // A hosted plugin's menu entry: "Choose parameter…" (filterable picker) + "Learn".
    private MenuItem BuildPluginTargetMenu(TrackVM t, int deviceIndex, string name)
    {
        var menu = new MenuItem { Header = name };
        var choose = new MenuItem { Header = Loc.T("arrangement.automation.choose_parameter") };
        choose.Click += (_, _) => ShowPluginParamPicker(t, deviceIndex, name);
        var learn = new MenuItem { Header = Loc.T("arrangement.automation.learn_touch_a_control_in") };
        learn.Click += (_, _) => StartLearn(t, deviceIndex);
        menu.Items.Add(choose);
        menu.Items.Add(learn);
        return menu;
    }

    // Filterable popup listing every plugin parameter; picking one sets the target.
    private void ShowPluginParamPicker(TrackVM t, int deviceIndex, string name)
    {
        if (AutomationDevices(t) is not { } devices) return;
        int n = devices.GetPluginParameterCount(deviceIndex);
        var all = new List<(string id, string label)>(n);
        for (int i = 0; i < n; i++)
            all.Add((devices.GetPluginParameterId(deviceIndex, i), devices.GetPluginParameterName(deviceIndex, i)));

        var filter = new TextBox { Classes = { "field" }, PlaceholderText = Loc.T("arrangement.automation.filter_parameters"), Margin = new Thickness(0, 0, 0, 6) };
        var list = new ListBox { MaxHeight = 260, Width = 260 };
        void Rebuild(string q)
        {
            list.ItemsSource = all
                .Where(p => q.Length == 0 || p.label.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.label).ToList();
        }
        Rebuild("");
        filter.TextChanged += (_, _) => Rebuild(filter.Text ?? "");

        var panel = new StackPanel { Margin = new Thickness(8), MinWidth = 260 };
        panel.Children.Add(new TextBlock { Text = name, FontSize = 10, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(filter);
        panel.Children.Add(list);
        var popup = new Flyout { Content = panel };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not string lbl) return;
            var hit = all.FirstOrDefault(p => p.label == lbl);
            if (hit.id is not null) SetAutoPluginTarget(t, deviceIndex, hit.id);
            popup.Hide();
        };
        popup.ShowAt(_lanes);
    }

    // Learn: poll the plugin for the parameter the user next moves in its GUI.
    private void StartLearn(TrackVM t, int deviceIndex)
    {
        if (_engine?.Tracks.FindById(t.Id) is not { } track) return;
        var devices = track.Devices;
        var effect = deviceIndex >= 0 ? devices.AudioEffectAt(deviceIndex) : null;
        if (deviceIndex >= 0 && effect is null) return;

        devices.OpenPluginEditor(deviceIndex);
        devices.GetPluginLastTouchedParameter(deviceIndex); // discard any gesture before Learn
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        int ticks = 0;
        timer.Tick += (_, _) =>
        {
            int slot = deviceIndex;
            if (!track.IsAvailable || (effect is not null && !effect.TryGetIndex(out slot)))
            {
                timer.Stop();
                return;
            }
            int parameter = devices.GetPluginLastTouchedParameter(slot);
            if (parameter >= 0)
            {
                timer.Stop();
                SetAutoPluginTarget(t, slot, devices.GetPluginParameterId(slot, parameter));
            }
            else if (++ticks > 250) timer.Stop();
        };
        timer.Start();
    }
}
