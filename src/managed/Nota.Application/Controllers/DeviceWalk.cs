// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What an on-screen controller surface walks (specs/114, specs/151): the track's devices in chain
// order — MIDI effects, the instrument (or rack), the audio effects — one entry per device, each
// with the controller's pages for it (edited → catalog → plug-in default, specs/051), so Nota
// Remote and the hardware's knobs always show the same eight parameters on the same page. A page
// slot resolves to a ControlParam that is read and written; devices inside racks are reached
// through their rack's macros, as on the controller.

using Nota.Engine;

namespace Nota.Application.Controllers;

/// <summary>One page of a device: its name and eight knobs (null = empty).</summary>
public sealed record WalkedPage(string Name, IReadOnlyList<ControlParam?> Knobs);

/// <summary>One device of the track's chain with its controller pages.</summary>
public sealed record WalkedDevice(string Name, DeviceAddress Address, string TypeKey, IReadOnlyList<WalkedPage> Pages);

public static class DeviceWalk
{
    /// <summary>List the track's devices in chain order with their controller pages.</summary>
    public static List<WalkedDevice> For(Track track, Func<DeviceAddress, FocusedDevice?> resolve)
    {
        var list = new List<WalkedDevice>();
        int trackId = track.Id;
        var devices = track.Devices;
        for (int m = 0, count = devices.MidiEffectCount; m < count; m++)
            Add(list, track, new DeviceAddress(trackId, FocusSection.Midi, m), resolve);
        if (devices.InstrumentKind != -2) Add(list, track, DeviceAddress.Instrument(trackId), resolve);
        for (int d = 0, count = devices.AudioEffectCount; d < count; d++)
            Add(list, track, new DeviceAddress(trackId, FocusSection.Audio, d), resolve);
        return list;
    }

    private static void Add(List<WalkedDevice> list, Track track, DeviceAddress a, Func<DeviceAddress, FocusedDevice?> resolve)
    {
        var f = resolve(a);
        if (f is null) return;
        var pages = new List<WalkedPage>(Math.Max(1, f.PageCount));
        for (int p = 0; p < f.PageCount; p++)
        {
            var knobs = f.Knobs(p);
            var ps = new ControlParam?[DevicePage.Knobs];
            for (int k = 0; k < DevicePage.Knobs && k < knobs.Length; k++)
                if (knobs[k].Target is { } t) ps[k] = ToParam(t, knobs[k].Name, f.DeviceName);
            pages.Add(new WalkedPage(f.PageName(p) is { Length: > 0 } n ? n : (p + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), ps));
        }
        if (pages.Count == 0) pages.Add(new WalkedPage("1", new ControlParam?[DevicePage.Knobs]));
        string name = a.Section == FocusSection.Instrument ? ControlParams.InstrumentName(track) : f.DeviceName;
        list.Add(new WalkedDevice(name, a, f.TypeKey, pages));
    }

    /// <summary>A controller target as a surface drives it; null for targets it doesn't
    /// reach (inside a rack — the rack's macros stand for them).</summary>
    public static ControlParam? ToParam(ControllerTarget t, string name, string device) => t.Kind switch
    {
        ControllerTargetKind.DeviceParam => new ControlParam(ControlParamKind.DeviceParam, t.TrackId, t.Device, t.Param, name, device),
        ControllerTargetKind.PluginParam => new ControlParam(ControlParamKind.PluginParam, t.TrackId, t.Device, t.Param, name, device),
        ControllerTargetKind.MidiDeviceParam => new ControlParam(ControlParamKind.MidiParam, t.TrackId, t.Device, t.Param, name, device),
        _ => null,
    };

    /// <summary>The index of <paramref name="a"/> in <paramref name="devs"/>, or −1.</summary>
    public static int IndexOf(IReadOnlyList<WalkedDevice> devs, DeviceAddress a)
    {
        for (int i = 0; i < devs.Count; i++)
            if (devs[i].Address.Section == a.Section && devs[i].Address.Index == a.Index && devs[i].Address.TrackId == a.TrackId) return i;
        return -1;
    }
}
