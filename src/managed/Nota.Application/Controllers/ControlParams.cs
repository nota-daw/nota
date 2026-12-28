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
            15 => "Nota Consort", 16 => "Nota Keys", 17 => "Nota Mosaic", 18 => "Nota Twin", 21 => "Nota Fossil", _ => "",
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
        _ => null,
    };

    /// <summary>Move a parameter as a hardware control would, latching automation while recording.</summary>
    public static void Set(AutomationController automation, Track track, ControlParam p, double norm)
    {
        norm = Math.Clamp(norm, 0, 1);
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
        if (track is null || p.Kind == ControlParamKind.RackMacro) return false;
        int n = track.Automation.Count;
        string pid = p.Kind == ControlParamKind.PluginParam ? track.Devices.GetPluginParameterId(p.DeviceIndex, p.ParamIndex) : "";
        for (int i = 0; i < n; i++)
        {
            if (!track.Automation.TryGetInfo(i, out var li) || li.PointCount == 0 || li.DeviceIndex != p.DeviceIndex) continue;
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
        if (p.Kind == ControlParamKind.PluginParam)
        {
            string t = track.Devices.GetPluginParameterText(p.DeviceIndex, p.ParamIndex);
            if (!string.IsNullOrWhiteSpace(t)) return t.Trim();
            return Pct(norm);
        }
        string name = p.Name.ToLowerInvariant();
        var (min, max) = Range(track.Devices, p);
        double v = min + norm * (max - min);
        bool unit = min >= 0 && max <= 1.0001;
        bool isFreq = name.Contains("cutoff") || name.Contains("freq") || name.EndsWith(" hz") || name.Contains("hp") || name.Contains("lp");
        if (isFreq)
        {
            // A 0..1 frequency is the engine's log sweep (Auto Filter: 30 Hz · 600^v).
            double hz = unit ? 30 * Math.Pow(600, norm) : v;
            return hz >= 1000 ? (hz / 1000).ToString("0.0", Inv) + " kHz" : Math.Round(hz).ToString(Inv) + " Hz";
        }
        if (name.Contains("db") || name.Contains("gain") && !unit) return v.ToString("0.0", Inv) + " dB";
        if (unit) return Pct(norm);
        if (max - min >= 20 && Math.Abs(v - Math.Round(v)) < 1e-3) return Math.Round(v).ToString(Inv);
        return v.ToString("0.00", Inv);
    }

    private static string Pct(double norm) => Math.Round(norm * 100).ToString(Inv) + " %";
}
