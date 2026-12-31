// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The device a controller's knobs follow, resolved against the engine (specs/051, FR-016): its
// type key, its pages (edited → catalog → plug-in default) and, for a page, the eight targets
// the knobs drive — addressed as MIDI Learn addresses them, so a knob lands through the same
// ControlApplier and the card's controls are found by their MIDI Learn binding (FR-017). Parameter
// references are looked up by name / id when the focus lands; one that no longer resolves
// leaves its knob empty.
//
// Also the focus rule for a track whose chain the Devices panel is not showing: its instrument,
// else its first device (MIDI effects come first in the chain, then the audio effects).

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Controllers;

public sealed class FocusedDevice
{
    public required DeviceAddress Address { get; init; }
    public required string TypeKey { get; init; }
    public required IReadOnlyList<DevicePage> Pages { get; init; }
    public required string DeviceName { get; init; }
    // Per page: the knobs' targets and parameter names (null = empty knob).
    private readonly List<(ControllerTarget? Target, string Name)[]> _knobs = new();
    // Knobs whose parameter gives way to another while a setting is on (specs/163 FR-026).
    private readonly Dictionary<(int Page, int Knob), (Func<bool> When, ControllerTarget Target, string Name)> _instead = new();

    public int PageCount => Pages.Count;

    /// <summary>Which knobs turn their other parameter now, a bit each: another number means the knobs changed.</summary>
    public ulong Swapped()
    {
        ulong bits = 0;
        int i = 0;
        foreach (var other in _instead.Values) if (other.When()) bits |= 1UL << (i++ & 63); else i++;
        return bits;
    }

    /// <summary>Knob <paramref name="knob"/> (0..7) on <paramref name="page"/>: its target, or null.</summary>
    public ControllerTarget? Target(int page, int knob)
        => page >= 0 && page < _knobs.Count && knob >= 0 && knob < DevicePage.Knobs ? InEffect(page, knob).Target : null;

    public (ControllerTarget? Target, string Name)[] Knobs(int page)
    {
        var knobs = new (ControllerTarget? Target, string Name)[DevicePage.Knobs];
        if (page >= 0 && page < _knobs.Count)
            for (int k = 0; k < knobs.Length; k++) knobs[k] = InEffect(page, k);
        return knobs;
    }

    private (ControllerTarget? Target, string Name) InEffect(int page, int knob)
        => _instead.TryGetValue((page, knob), out var other) && other.When() ? (other.Target, other.Name) : _knobs[page][knob];

    public string PageName(int page) => page >= 0 && page < Pages.Count ? Pages[page].Name ?? "" : "";

    // ---- a rate in Hz or in note values ---------------------------------------------------------

    /// <summary>The parameter that counts in place of <paramref name="name"/> while <c>Sync</c> is on: a free
    /// time or rate does nothing then. Null when the device has no such pair.</summary>
    internal static (string Sync, string Instead)? WhenSynced(string typeKey, string name) => (typeKey, name) switch
    {
        ("builtin:fx:delay", "Time L") => ("Sync", "Div L"),
        ("builtin:fx:delay", "Time R") => ("Sync", "Div R"),
        ("builtin:fx:orbit" or "builtin:fx:flanger" or "builtin:fx:phaser" or "builtin:fx:chorus", "Rate") => ("Sync", "Division"),
        // Their LFO Sync is the note value itself, with "free" first.
        ("builtin:inst:volt" or "builtin:inst:aurora", "LFO1 Rate") => ("LFO1 Sync", "LFO1 Sync"),
        ("builtin:inst:volt" or "builtin:inst:aurora", "LFO2 Rate") => ("LFO2 Sync", "LFO2 Sync"),
        ("builtin:inst:twin", "Lower A · LFO1 Rate" or "Lower A · LFO2 Rate" or "Lower A · LFO3 Rate" or "Lower A · Delay Time")
            => (name[..name.LastIndexOf(' ')] + " Sync", name[..name.LastIndexOf(' ')] + " Division"),
        _ => null,
    };

    // ---- the focus rule ------------------------------------------------------------------------

    /// <summary>A track's device when nothing on it is selected: the instrument, else the first device.</summary>
    public static DeviceAddress? DefaultFor(TrackCollection tracks, int trackId)
    {
        if (trackId <= 0 || tracks.FindById(trackId) is not { } track) return null;
        var devices = track.Devices;
        if (devices.InstrumentKind != -2) return DeviceAddress.Instrument(trackId);
        if (devices.MidiEffectCount > 0) return new DeviceAddress(trackId, FocusSection.Midi, 0);
        if (devices.AudioEffectCount > 0) return new DeviceAddress(trackId, FocusSection.Audio, 0);
        return null;
    }

    // ---- resolving --------------------------------------------------------------------------

    // How to read one device's parameters: count, name, stable id (plug-ins), target.
    private sealed record Access(int Count, Func<int, string> Name, Func<int, string> Id, Func<int, ControllerTarget> Target, Func<int, ControllerTarget>? Macro = null)
    {
        /// <summary>The value as the device holds it: 0 and "off" are the same in every one asked for.</summary>
        public Func<int, float>? Value { get; init; }
    }

    /// <summary>Resolve <paramref name="a"/>; null when it no longer exists.</summary>
    public static FocusedDevice? Build(TrackCollection tracks, DeviceAddress a, IDevicePageSource? edited)
    {
        if (Describe(tracks, a) is not { } d) return null;
        var (key, name, acc) = d;
        var pages = DevicePageCatalog.Resolve(key, edited, () =>
        {
            var ids = new List<string>(acc.Count);
            for (int i = 0; i < acc.Count; i++) ids.Add(acc.Id(i));
            return ids;
        });
        // A device with no catalog entry and no plug-in identity (an unknown kind): its
        // parameters in order, by name.
        if (pages.Count == 0 && acc.Count > 0)
        {
            var list = new List<DevicePage>();
            for (int i = 0; i < acc.Count; i += DevicePage.Knobs)
            {
                var refs = new string?[Math.Min(DevicePage.Knobs, acc.Count - i)];
                for (int k = 0; k < refs.Length; k++) refs[k] = acc.Name(i + k);
                list.Add(new DevicePage(null, refs));
            }
            pages = list;
        }

        var f = new FocusedDevice { Address = a, TypeKey = key, Pages = pages, DeviceName = name };
        Dictionary<string, int>? byName = null, byId = null;
        bool shipped = edited?.PagesFor(key) is not { Count: > 0 };   // an edited page is kept as it is (FR-027)
        foreach (var page in pages)
        {
            var knobs = new (ControllerTarget?, string)[DevicePage.Knobs];
            for (int k = 0; k < DevicePage.Knobs && k < page.Params.Count; k++)
            {
                if (page.Params[k] is not { Length: > 0 } r) continue;
                if (r.StartsWith(DevicePageCatalog.MacroPrefix, StringComparison.Ordinal))
                {
                    if (acc.Macro is { } macro && int.TryParse(r.AsSpan(DevicePageCatalog.MacroPrefix.Length), out int n) && n >= 1 && n <= acc.Count)
                        knobs[k] = (macro(n - 1), acc.Name(n - 1));
                    continue;
                }
                int idx;
                if (r.StartsWith(DevicePageCatalog.IdPrefix, StringComparison.Ordinal))
                {
                    byId ??= Index(acc.Count, acc.Id);
                    if (!byId.TryGetValue(r[DevicePageCatalog.IdPrefix.Length..], out idx)) continue;
                }
                else
                {
                    byName ??= Index(acc.Count, acc.Name);
                    if (!byName.TryGetValue(r, out idx)) continue;
                }
                knobs[k] = (acc.Target(idx), acc.Name(idx));
                if (shipped && acc.Value is { } value && WhenSynced(key, r) is { } pair
                    && (byName ??= Index(acc.Count, acc.Name)) is var all && all.TryGetValue(pair.Sync, out int sync) && all.TryGetValue(pair.Instead, out int other))
                {
                    double on = pair.Sync == pair.Instead ? 1.0 / 14 : 0.5;   // the first of eight choices is "free"
                    f._instead[(f._knobs.Count, k)] = (() => value(sync) >= on, acc.Target(other), acc.Name(other));
                }
            }
            f._knobs.Add(knobs);
        }
        return f;
    }

    /// <summary>The device a parameter target belongs to (not inside a rack), or null.</summary>
    public static DeviceAddress? AddressOf(ControllerTarget t) => t.Kind switch
    {
        ControllerTargetKind.PluginParam => t.Device < 0 ? DeviceAddress.Instrument(t.TrackId) : new DeviceAddress(t.TrackId, FocusSection.Audio, t.Device),
        ControllerTargetKind.DeviceParam => new DeviceAddress(t.TrackId, FocusSection.Audio, t.Device),
        ControllerTargetKind.MidiDeviceParam => new DeviceAddress(t.TrackId, FocusSection.Midi, t.Device),
        _ => null,
    };

    /// <summary>The page reference (name, <c>id:</c> or <c>macro:</c>) of <paramref name="t"/> on the
    /// device at <paramref name="a"/>, or null when it isn't one of its parameters.</summary>
    public static string? RefOf(TrackCollection tracks, DeviceAddress a, ControllerTarget t)
    {
        if (Describe(tracks, a) is not { } d) return null;
        bool plugin = DeviceTypeKey.IsPlugin(d.Key), rack = DeviceTypeKey.IsRack(d.Key);
        for (int i = 0; i < d.Acc.Count; i++)
        {
            var ti = rack && d.Acc.Macro is { } m ? m(i) : d.Acc.Target(i);
            if (ti != t) continue;
            return rack ? DevicePageCatalog.MacroPrefix + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                 : plugin ? DevicePageCatalog.IdPrefix + d.Acc.Id(i) : d.Acc.Name(i);
        }
        return null;
    }

    /// <summary>Pages with <paramref name="paramRef"/> taken off every page (Unbind, FR-032).</summary>
    public static List<DevicePage> WithoutParam(IReadOnlyList<DevicePage> pages, string paramRef)
        => pages.Select(p => new DevicePage(p.Name, p.Params.Select(r => r == paramRef ? null : r).ToList())).ToList();

    /// <summary>Pages with <paramref name="paramRef"/> in knob <paramref name="knob"/>'s slot of
    /// <paramref name="page"/> and off every other slot (Bind to ▸ Knob N, FR-033); the parameter that
    /// held the slot leaves it. A page past the end is added.</summary>
    public static List<DevicePage> WithParamAt(IReadOnlyList<DevicePage> pages, string paramRef, int page, int knob)
    {
        var list = WithoutParam(pages, paramRef);
        while (list.Count <= page) list.Add(new DevicePage(null, new string?[DevicePage.Knobs]));
        var slots = list[page].Params.ToList();
        while (slots.Count < DevicePage.Knobs) slots.Add(null);
        slots[Math.Clamp(knob, 0, DevicePage.Knobs - 1)] = paramRef;
        list[page] = new DevicePage(list[page].Name, slots);
        return list;
    }

    /// <summary>The type key of the device at <paramref name="a"/>, or null when it is gone.</summary>
    public static string? TypeKeyOf(TrackCollection tracks, DeviceAddress a) => Describe(tracks, a)?.Key;

    /// <summary>The type keys of every device in the project — track level and inside racks —
    /// which is what its pages copy keeps.</summary>
    public static IEnumerable<string> TypeKeysIn(TrackCollection tracks)
    {
        for (int i = 0, n = tracks.Count; i < n; i++)
        {
            if (tracks.At(i) is not { } track) continue;
            int t = track.Id;
            if (TypeKeyOf(tracks, DeviceAddress.Instrument(t)) is { } ik)
            {
                yield return ik;
                if (ik == DeviceTypeKey.RackInstrument)
                    for (int c = 0, count = track.Rack.ChainCount; c < count; c++)
                        for (int s = -1, slots = track.Rack.GetChainDeviceCount(c); s < slots; s++)
                            if (TypeKeyOf(tracks, new DeviceAddress(t, FocusSection.Instrument, -1, new RackPath(c, s))) is { } rk) yield return rk;
            }
            var devices = track.Devices;
            for (int m = 0, count = devices.MidiEffectCount; m < count; m++)
                if (TypeKeyOf(tracks, new DeviceAddress(t, FocusSection.Midi, m)) is { } mk)
                {
                    yield return mk;
                    if (mk != DeviceTypeKey.RackMidi) continue;
                    var rack = devices.MidiRackAt(m);
                    for (int c = 0, chains = rack.ChainCount; c < chains; c++)
                        for (int s = 0, slots = rack.GetChainDeviceCount(c); s < slots; s++)
                            if (TypeKeyOf(tracks, new DeviceAddress(t, FocusSection.Midi, m, new RackPath(c, s))) is { } rk) yield return rk;
                }
            for (int d = 0, count = devices.AudioEffectCount; d < count; d++)
                if (TypeKeyOf(tracks, new DeviceAddress(t, FocusSection.Audio, d)) is { } dk)
                {
                    yield return dk;
                    if (dk != DeviceTypeKey.RackAudio || devices.AudioEffectAt(d)?.AsRack() is not { } rack) continue;
                    for (int c = 0, chains = rack.ChainCount; c < chains; c++)
                        for (int s = 0, slots = rack.GetChainDeviceCount(c); s < slots; s++)
                            if (TypeKeyOf(tracks, new DeviceAddress(t, FocusSection.Audio, d, new RackPath(c, s))) is { } rk) yield return rk;
                }
        }
    }

    /// <summary>Every parameter of the device at <paramref name="a"/>: its page reference (name or
    /// <c>id:</c>) and display name — what the page editor offers.</summary>
    public static IReadOnlyList<(string Ref, string Name)> Parameters(TrackCollection tracks, DeviceAddress a)
    {
        if (Describe(tracks, a) is not { } d) return Array.Empty<(string, string)>();
        var list = new List<(string, string)>(d.Acc.Count);
        bool plugin = DeviceTypeKey.IsPlugin(d.Key);
        bool rack = DeviceTypeKey.IsRack(d.Key);
        int n = rack ? Math.Min(8, d.Acc.Count) : d.Acc.Count;
        for (int i = 0; i < n; i++)
        {
            string name = d.Acc.Name(i);
            string r = rack ? DevicePageCatalog.MacroPrefix + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                     : plugin ? DevicePageCatalog.IdPrefix + d.Acc.Id(i) : name;
            list.Add((r, name));
        }
        return list;
    }

    private static Dictionary<string, int> Index(int count, Func<int, string> key)
    {
        var map = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++) map.TryAdd(key(i), i);   // the first of a repeated name wins
        return map;
    }

    /// <summary>A device's type key, display name and parameter access; null when it is gone.</summary>
    private static (string Key, string Name, Access Acc)? Describe(TrackCollection tracks, DeviceAddress a)
    {
        int t = a.TrackId;
        if (tracks.FindById(t) is not { } track) return null;
        return a.Rack is { } rp ? DescribeRackChild(track, a, rp) : DescribeTopLevel(track, a);
    }

    private static (string Key, string Name, Access Acc)? DescribeTopLevel(Track track, DeviceAddress a)
    {
        int t = track.Id;
        var devices = track.Devices;
        switch (a.Section)
        {
            case FocusSection.Track: return null;   // the surfaces' own entry (specs/163), no device
            case FocusSection.Instrument:
            {
                int kind = devices.InstrumentKind;
                if (kind == -2) return null;
                string pid = devices.InstrumentPluginId;
                var acc = new Access(devices.GetPluginParameterCount(-1), i => devices.GetPluginParameterName(-1, i), i => devices.GetPluginParameterId(-1, i),
                    i => ControllerTarget.PluginParam(t, -1, i), i => ControllerTarget.PluginParam(t, -1, i)) { Value = i => devices.GetPluginParameter(-1, i) };
                return (pid.Length > 0 ? DeviceTypeKey.Plugin(pid) : DeviceTypeKey.Builtin(FocusSection.Instrument, kind),
                    BuiltinName(FocusSection.Instrument, kind), acc);
            }
            case FocusSection.Audio:
            {
                int di = a.Index;
                if (di < 0 || di >= devices.AudioEffectCount) return null;
                string pid = devices.GetAudioEffectPluginId(di);
                int kind = devices.GetAudioEffectBuiltinKind(di);
                if (pid.Length > 0 || DevicePageCatalog.RackKey(FocusSection.Audio, kind) is not null)
                {
                    // A hosted plug-in, or an Audio Effect Rack (its macros are its params).
                    var acc = new Access(devices.GetPluginParameterCount(di), i => devices.GetPluginParameterName(di, i), i => devices.GetPluginParameterId(di, i),
                        i => ControllerTarget.PluginParam(t, di, i), i => ControllerTarget.PluginParam(t, di, i));
                    return (pid.Length > 0 ? DeviceTypeKey.Plugin(pid) : DeviceTypeKey.RackAudio, devices.GetAudioEffectName(di), acc);
                }
                var bacc = new Access(devices.GetAudioEffectParameterCount(di), i => devices.GetAudioEffectParameterName(di, i), i => devices.GetAudioEffectParameterName(di, i),
                    i => ControllerTarget.DeviceParam(t, di, i)) { Value = i => devices.GetAudioEffectParameter(di, i) };
                return (DeviceTypeKey.Builtin(FocusSection.Audio, kind), devices.GetAudioEffectName(di), bacc);
            }
            default:
            {
                int mi = a.Index;
                if (mi < 0 || mi >= devices.MidiEffectCount) return null;
                int kind = devices.GetMidiEffectKind(mi);
                var acc = new Access(devices.GetMidiEffectParameterCount(mi), i => devices.GetMidiEffectParameterName(mi, i), i => devices.GetMidiEffectParameterName(mi, i),
                    i => ControllerTarget.MidiDeviceParam(t, mi, i), i => ControllerTarget.MidiDeviceParam(t, mi, i));
                return (DeviceTypeKey.Builtin(FocusSection.Midi, kind), devices.GetMidiEffectName(mi), acc);
            }
        }
    }

    // A device inside a rack: Instrument Rack (the instrument, index -1), Audio Effect Rack (an
    // audio effect at its index), MIDI Effect Rack (a MIDI effect at its index).
    private static (string Key, string Name, Access Acc)? DescribeRackChild(Track track, DeviceAddress a, RackPath rp)
    {
        int t = track.Id, c = rp.Chain, s = rp.Slot;
        switch (a.Section)
        {
            case FocusSection.Midi:
            {
                int mi = a.Index, address = MidiEffectRack.AddressOf(mi);
                if (mi < 0 || mi >= track.Devices.MidiEffectCount) return null;
                var rack = track.Devices.MidiRackAt(mi);
                if (c < 0 || c >= rack.ChainCount || s < 0 || s >= rack.GetChainDeviceCount(c)) return null;
                int kind = rack.GetChainDeviceKind(c, s);
                string Name(int i) => rack.GetChainDeviceParameterName(c, s, i);
                var acc = new Access(rack.GetChainDeviceParameterCount(c, s), Name, Name,
                    i => ControllerTarget.RackChainDeviceParam(t, address, c, s, i));
                return (DeviceTypeKey.Builtin(FocusSection.Midi, kind), rack.GetChainDeviceName(c, s), acc);
            }
            case FocusSection.Instrument when !rp.Midi:
            {
                var rack = track.Rack;
                if (c < 0 || c >= rack.ChainCount) return null;
                if (s < 0)
                {
                    int kind = rack.GetChainInstrumentKind(c);
                    string pid = rack.GetChainInstrumentPluginId(c);
                    var acc = new Access(rack.GetChainInstrumentParameterCount(c), i => rack.GetChainInstrumentParameterName(c, i),
                        i => rack.GetChainInstrumentParameterId(c, i), i => ControllerTarget.RackChainInstrumentParam(t, -1, c, i))
                        { Value = i => rack.GetChainInstrumentParameter(c, i) };
                    return (pid.Length > 0 ? DeviceTypeKey.Plugin(pid) : DeviceTypeKey.Builtin(FocusSection.Instrument, kind),
                        rack.GetChainInstrumentName(c), acc);
                }
                if (s >= rack.GetChainDeviceCount(c)) return null;
                string Name(int i) => rack.GetChainDeviceParameterName(c, s, i);
                var dacc = new Access(rack.GetChainDeviceParameterCount(c, s), Name, Name,
                    i => ControllerTarget.RackChainDeviceParam(t, -1, c, s, i)) { Value = i => rack.GetChainDeviceParameter(c, s, i) };
                return (DeviceTypeKey.Builtin(FocusSection.Audio, rack.GetChainDeviceBuiltinKind(c, s)), rack.GetChainDeviceName(c, s), dacc);
            }
            case FocusSection.Audio when !rp.Midi:
            {
                int di = a.Index;
                if (track.Devices.AudioEffectAt(di)?.AsRack() is not { } rack || c < 0 || c >= rack.ChainCount) return null;
                if (s < 0 || s >= rack.GetChainDeviceCount(c)) return null;
                string Name(int i) => rack.GetChainDeviceParameterName(c, s, i);
                var acc = new Access(rack.GetChainDeviceParameterCount(c, s), Name, Name,
                    i => ControllerTarget.RackChainDeviceParam(t, di, c, s, i)) { Value = i => rack.GetChainDeviceParameter(c, s, i) };
                return (DeviceTypeKey.Builtin(FocusSection.Audio, rack.GetChainDeviceBuiltinKind(c, s)), rack.GetChainDeviceName(c, s), acc);
            }
        }
        // MIDI devices inside an Instrument Rack are controlled through the rack macros.
        return DescribeTopLevel(track, a);
    }

    private static string BuiltinName(FocusSection section, int kind)
        => BuiltinDeviceCatalog.Find(section switch
        {
            FocusSection.Instrument => BuiltinDeviceType.Instrument,
            FocusSection.Audio => BuiltinDeviceType.AudioEffect,
            _ => BuiltinDeviceType.MidiEffect,
        }, kind)?.Name ?? "";
}
