// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How a parameter on a controller surface is read, written and printed (specs/014, specs/151), for
// Nota Remote's knobs and the app's own. Engine-only (no Avalonia). A move is a hardware-style
// gesture: it latches automation while Record is on and overrides an automated lane otherwise —
// the same rule MIDI Learn applies to a knob.

using System.Globalization;
using Nota.Engine;

namespace Nota.Application.Controllers;

/// <summary>One parameter a surface control drives.</summary>
public sealed record ControlParam(ControlParamKind Kind, int TrackId, int DeviceIndex, int ParamIndex, string Name, string Device);

public enum ControlParamKind
{
    /// <summary>A built-in effect's parameter, in its own min..max units.</summary>
    DeviceParam,
    /// <summary>A plug-in or built-in instrument parameter, normalized 0..1 (device −1 = the instrument).</summary>
    PluginParam,
    /// <summary>An Instrument / Drum Rack macro (device −1) or an Effect Rack's (device ≥ 0).</summary>
    RackMacro,
    /// <summary>A built-in MIDI effect's parameter, in its own min..max units (specs/114).</summary>
    MidiParam,

    // The track itself (specs/163). A send's bus is its ParamIndex.
    TrackVolume,
    TrackPan,
    TrackSend,

    // A Drum Rack pad (specs/163): the chain is its DeviceIndex.
    PadVolume,
    PadPan,
    PadTune,
    PadDecay,
    /// <summary>A parameter of the pad's instrument, normalized 0..1.</summary>
    PadInstrument,
}

public static class ControlParams
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Built-in instrument names, by the engine's instrument kind.</summary>
    public static string InstrumentName(Track track)
    {
        int kind = track.Devices.InstrumentKind;
        string name = kind switch
        {
            0 => "Nota Synth", 1 => "Sampler", 2 => "Nota Physical", 3 => "Instrument Rack", 4 => "Drum Rack",
            5 => "Nota Aurora", 6 => "Nota Volt", 7 => "Nota Bass", 8 => "Nota Pendulum", 9 => "Nota Operator",
            10 => "Nota Grain", 11 => "Nota Flux", 12 => "Nota Rhythm", 13 => "Nota Monolith", 14 => "Nota Pentad",
            15 => "Nota Consort", 16 => "Nota Keys", 17 => "Nota Mosaic", 18 => "Nota Twin", _ => "",
        };
        if (name.Length > 0) return name;
        string id = track.Devices.InstrumentPluginId;
        return PluginDisplayName(id) ?? "Instrument";
    }

    // A JUCE identifier reads "<format>-<name>-<hash>-<uid>": the name is the useful part.
    private static string? PluginDisplayName(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var parts = id.Split('-');
        return parts.Length >= 2 && parts[1].Length > 0 ? parts[1] : id;
    }

    /// <summary>An audio effect's name, or its plug-in's.</summary>
    public static string DeviceName(DeviceChain devices, int deviceIndex)
    {
        string n = devices.GetAudioEffectName(deviceIndex);
        return n.Length > 0 ? n : PluginDisplayName(devices.GetAudioEffectPluginId(deviceIndex)) ?? $"Device {deviceIndex + 1}";
    }

    public static double Get(Track? track, ControlParam p)
    {
        if (track is null) return 0;
        var devices = track.Devices;
        if (OfTrack(p) || OfPad(p)) return Math.Clamp(GetMix(track, p), 0, 1);
        return p.Kind switch
        {
            ControlParamKind.DeviceParam => Normalize(Range(devices, p), devices.GetAudioEffectParameter(p.DeviceIndex, p.ParamIndex)),
            ControlParamKind.MidiParam => Normalize(Range(devices, p), devices.GetMidiEffectParameter(p.DeviceIndex, p.ParamIndex)),
            ControlParamKind.PluginParam => Math.Clamp(devices.GetPluginParameter(p.DeviceIndex, p.ParamIndex), 0, 1),
            _ => Math.Clamp(p.DeviceIndex < 0
                ? track.Rack.GetMacro(p.ParamIndex)
                : devices.AudioEffectAt(p.DeviceIndex)?.AsRack()?.GetMacro(p.ParamIndex) ?? 0, 0, 1),
        };
    }

    private static (float Min, float Max) Range(DeviceChain devices, ControlParam p) =>
        p.Kind == ControlParamKind.MidiParam
            ? (devices.GetMidiEffectParameterMin(p.DeviceIndex, p.ParamIndex), devices.GetMidiEffectParameterMax(p.DeviceIndex, p.ParamIndex))
            : (devices.GetAudioEffectParameterMin(p.DeviceIndex, p.ParamIndex), devices.GetAudioEffectParameterMax(p.DeviceIndex, p.ParamIndex));

    private static double Normalize((float Min, float Max) range, float value) =>
        range.Max > range.Min ? Math.Clamp((value - range.Min) / (range.Max - range.Min), 0, 1) : 0;

    /// <summary>The undo target for a parameter. Rack macros are outside value undo.</summary>
    public static MixGestureTarget? UndoTarget(ControlParam p) => p.Kind switch
    {
        ControlParamKind.DeviceParam => MixGestureTarget.DeviceParameter(p.TrackId, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.PluginParam => MixGestureTarget.PluginParameter(p.TrackId, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.MidiParam => MixGestureTarget.MidiDeviceParameter(p.TrackId, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.TrackVolume => MixGestureTarget.Volume(p.TrackId),
        ControlParamKind.TrackPan => MixGestureTarget.Pan(p.TrackId),
        ControlParamKind.TrackSend => MixGestureTarget.Send(p.TrackId, p.ParamIndex),
        ControlParamKind.PadVolume => MixGestureTarget.Pad(p.TrackId, p.DeviceIndex, PadControl.Gain),
        ControlParamKind.PadPan => MixGestureTarget.Pad(p.TrackId, p.DeviceIndex, PadControl.Pan),
        ControlParamKind.PadTune => MixGestureTarget.Pad(p.TrackId, p.DeviceIndex, PadControl.Tune),
        ControlParamKind.PadDecay => MixGestureTarget.Pad(p.TrackId, p.DeviceIndex, PadControl.Decay),
        ControlParamKind.PadInstrument => MixGestureTarget.PadInstrumentParameter(p.TrackId, p.DeviceIndex, p.ParamIndex),
        _ => null,
    };

    /// <summary>The track's own volume, pan or send.</summary>
    public static bool OfTrack(ControlParam p) => p.Kind is ControlParamKind.TrackVolume or ControlParamKind.TrackPan or ControlParamKind.TrackSend;

    /// <summary>A control of one Drum Rack pad.</summary>
    public static bool OfPad(ControlParam p) => p.Kind is ControlParamKind.PadVolume or ControlParamKind.PadPan
        or ControlParamKind.PadTune or ControlParamKind.PadDecay or ControlParamKind.PadInstrument;

    // The scales of the Mixer's fader (specs/152) and of the Drum Rack's card.
    private const double VolumeMax = 1.5;
    private const int PadTuneRange = 48;
    private static double PadGain(double norm) => norm <= 0 ? 0 : Math.Pow(10, (-60 + norm * 66) / 20);

    /// <summary>Where a double-click puts the knobs of a track and of a pad.</summary>
    public static double MixDefault(ControlParamKind kind) => kind switch
    {
        ControlParamKind.TrackVolume => Math.Cbrt(1 / VolumeMax),
        ControlParamKind.PadVolume => 60.0 / 66,
        ControlParamKind.TrackPan or ControlParamKind.PadPan or ControlParamKind.PadTune => 0.5,
        ControlParamKind.PadDecay => 1,
        ControlParamKind.TrackSend => 0,
        _ => double.NaN,
    };

    private static double GetMix(Track track, ControlParam p)
    {
        int c = p.DeviceIndex;
        switch (p.Kind)
        {
            case ControlParamKind.TrackVolume: return track.TryGetSnapshot(out var v) ? Math.Cbrt(Math.Max(0, v.Volume) / VolumeMax) : 0;
            case ControlParamKind.TrackPan: return track.TryGetSnapshot(out var s) ? (s.Pan + 1) / 2 : 0.5;
            case ControlParamKind.TrackSend: return track.GetSend(p.ParamIndex);
            case ControlParamKind.PadVolume: return track.Rack.GetChainGain(c) is > 0.001f and var g ? (20 * Math.Log10(g) + 60) / 66 : 0;
            case ControlParamKind.PadPan: return (track.Rack.GetChainPan(c) + 1) / 2;
            case ControlParamKind.PadTune: return (track.Rack.GetChainTune(c) + PadTuneRange) / (2.0 * PadTuneRange);
            case ControlParamKind.PadDecay: return track.Rack.GetChainDecay(c);
            default: return track.Rack.GetChainInstrumentParameter(c, p.ParamIndex);
        }
    }

    private static void SetMix(AutomationController automation, Track track, ControlParam p, double norm)
    {
        int c = p.DeviceIndex;
        switch (p.Kind)
        {
            case ControlParamKind.TrackVolume:
                automation.BeginWrite(track, AutomationTarget.Volume, -1, -1, "", latch: true);
                track.SetVolume((float)(norm * norm * norm * VolumeMax));
                break;
            case ControlParamKind.TrackPan:
                automation.BeginWrite(track, AutomationTarget.Pan, -1, -1, "", latch: true);
                track.SetPan((float)(norm * 2 - 1));
                break;
            case ControlParamKind.TrackSend:
                automation.BeginWrite(track, AutomationTarget.Send, p.ParamIndex, -1, "", latch: true);
                track.SetSend(p.ParamIndex, (float)norm);
                break;
            case ControlParamKind.PadVolume: track.Rack.SetChainGain(c, (float)PadGain(norm)); break;
            case ControlParamKind.PadPan: track.Rack.SetChainPan(c, (float)(norm * 2 - 1)); break;
            case ControlParamKind.PadTune: track.Rack.SetChainTune(c, (int)Math.Round(norm * 2 * PadTuneRange - PadTuneRange)); break;
            case ControlParamKind.PadDecay: track.Rack.SetChainDecay(c, (float)norm); break;
            default: track.Rack.SetChainInstrumentParameter(c, p.ParamIndex, (float)norm); break;
        }
    }

    private static string MixText(Track track, ControlParam p, double norm) => p.Kind switch
    {
        ControlParamKind.TrackVolume => Units.Db(norm <= 0 ? double.NegativeInfinity : 20 * Math.Log10(norm * norm * norm * VolumeMax)),
        ControlParamKind.TrackPan => Units.Pan(norm, 100),
        ControlParamKind.PadVolume => Units.Db(norm <= 0 ? double.NegativeInfinity : 20 * Math.Log10(PadGain(norm))),
        ControlParamKind.PadPan => Units.Pan(norm, 50),
        ControlParamKind.PadTune => Units.Signed(Math.Round(norm * 2 * PadTuneRange - PadTuneRange), "0", "st"),
        ControlParamKind.PadDecay => norm >= 0.999 ? "hold" : Units.Time(0.02 * Math.Pow(100, norm)),
        ControlParamKind.PadInstrument => InstrumentUnits.Text(track.Rack.GetChainInstrumentKind(p.DeviceIndex),
            track.Rack.GetChainInstrumentParameterId(p.DeviceIndex, p.ParamIndex), norm) ?? Pct(norm),
        _ => Pct(norm),
    };

    /// <summary>Move a parameter as a hardware control would, latching automation while recording.</summary>
    public static void Set(AutomationController automation, Track track, ControlParam p, double norm)
    {
        norm = Math.Clamp(norm, 0, 1);
        if (OfTrack(p) || OfPad(p)) { SetMix(automation, track, p, norm); return; }
        var devices = track.Devices;
        switch (p.Kind)
        {
            case ControlParamKind.DeviceParam:
            {
                automation.BeginWrite(track, AutomationTarget.DeviceParameter, p.DeviceIndex, p.ParamIndex, "", latch: true);
                var (min, max) = Range(devices, p);
                devices.SetAudioEffectParameter(p.DeviceIndex, p.ParamIndex, (float)(min + norm * (max - min)));
                break;
            }
            case ControlParamKind.PluginParam:
                automation.BeginWrite(track, AutomationTarget.PluginParameter, p.DeviceIndex, -1,
                    devices.GetPluginParameterId(p.DeviceIndex, p.ParamIndex), latch: true);
                devices.SetPluginParameter(p.DeviceIndex, p.ParamIndex, (float)norm);
                break;
            case ControlParamKind.MidiParam:
            {
                automation.BeginWrite(track, AutomationTarget.MidiEffectParameter, p.DeviceIndex, p.ParamIndex, "", latch: true);
                var (min, max) = Range(devices, p);
                devices.SetMidiEffectParameter(p.DeviceIndex, p.ParamIndex, (float)(min + norm * (max - min)));
                break;
            }
            default:
                if (p.DeviceIndex < 0) track.Rack.SetMacro(p.ParamIndex, (float)norm);
                else devices.AudioEffectAt(p.DeviceIndex)?.AsRack()?.SetMacro(p.ParamIndex, (float)norm);
                break;
        }
    }

    /// <summary>Whether the parameter has an automation lane with points (the brass dot).</summary>
    public static bool Automated(Track? track, ControlParam p)
    {
        if (track is null || p.Kind == ControlParamKind.RackMacro || OfPad(p)) return false;
        int n = track.Automation.Count;
        string pid = p.Kind == ControlParamKind.PluginParam ? track.Devices.GetPluginParameterId(p.DeviceIndex, p.ParamIndex) : "";
        for (int i = 0; i < n; i++)
        {
            if (!track.Automation.TryGetInfo(i, out var li) || li.PointCount == 0) continue;
            if (p.Kind == ControlParamKind.TrackVolume && li.Target == AutomationTarget.Volume) return true;
            if (p.Kind == ControlParamKind.TrackPan && li.Target == AutomationTarget.Pan) return true;
            if (p.Kind == ControlParamKind.TrackSend && li.Target == AutomationTarget.Send && li.DeviceIndex == p.ParamIndex) return true;
            if (li.DeviceIndex != p.DeviceIndex) continue;
            if (p.Kind == ControlParamKind.DeviceParam && li.Target == AutomationTarget.DeviceParameter && li.ParameterIndex == p.ParamIndex) return true;
            if (p.Kind == ControlParamKind.MidiParam && li.Target == AutomationTarget.MidiEffectParameter && li.ParameterIndex == p.ParamIndex) return true;
            if (p.Kind == ControlParamKind.PluginParam && li.Target == AutomationTarget.PluginParameter && track.Automation.GetParameterId(i) == pid) return true;
        }
        return false;
    }

    /// <summary>The value in the parameter's own units, as Nota prints it ("1.2 kHz", "42 %").</summary>
    public static string Text(Track? track, ControlParam p, double norm)
    {
        if (track is null || p.Kind == ControlParamKind.RackMacro) return Pct(norm);
        if (OfTrack(p) || OfPad(p)) return MixText(track, p, norm);
        if (p.Kind == ControlParamKind.PluginParam)
        {
            // A built-in instrument in its card's units (specs/163); a plug-in prints its own.
            if (p.DeviceIndex < 0 && InstrumentUnits.Text(track, p.ParamIndex, norm) is { } own) return own;
            string t = track.Devices.GetPluginParameterText(p.DeviceIndex, p.ParamIndex);
            return string.IsNullOrWhiteSpace(t) ? Pct(norm) : t.Trim();
        }
        var reading = p.Kind == ControlParamKind.MidiParam
            ? EffectUnits.ReadMidi(track.Devices, p.DeviceIndex, p.ParamIndex, norm)
            : EffectUnits.Read(track.Devices, p.DeviceIndex, p.ParamIndex, norm);
        if (reading is { } r) return r.Text;
        var (min, max) = Range(track.Devices, p);
        double v = min + norm * (max - min);
        if (min >= 0 && max <= 1.0001) return Pct(norm);
        if (max - min >= 20 && Math.Abs(v - Math.Round(v)) < 1e-3) return Math.Round(v).ToString(Inv);
        return v.ToString("0.00", Inv);
    }

    private static string Pct(double norm) => Math.Round(norm * 100).ToString(Inv) + " %";
}
