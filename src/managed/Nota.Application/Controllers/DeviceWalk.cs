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
public sealed record WalkedDevice(string Name, DeviceAddress Address, string TypeKey, IReadOnlyList<WalkedPage> Pages)
{
    /// <summary>How many of the first pages only the surfaces have (a Drum Rack's Pad page, specs/163).
    /// A page number shared with a hardware controller starts after them.</summary>
    public int ExtraPages { get; init; }
    /// <summary>What chose the pad of the Pad page; null for a device without one.</summary>
    internal PadFocus? Pads { get; init; }
}

/// <summary>What a surface walks beyond the devices themselves (specs/163): the track with its sends,
/// and the Drum Rack pad that <paramref name="Pads"/> shows.</summary>
public sealed record WalkSurface(int Returns, PadFocus Pads);

public static class DeviceWalk
{
    public const string TrackKeyPrefix = "track:";
    public const string AudioTrack = "track:audio", GroupTrack = "track:group", InstrumentTrack = "track:inst";
    /// <summary>The name of a Drum Rack's extra page.</summary>
    public const string PadPage = "Pad";
    public const int DrumRackKind = 4;

    /// <summary>List the track's devices in chain order with their controller pages. For a
    /// <paramref name="surface"/> the track itself comes first, and a Drum Rack opens on its Pad page.</summary>
    public static List<WalkedDevice> For(Track track, Func<DeviceAddress, FocusedDevice?> resolve, WalkSurface? surface = null)
    {
        var list = new List<WalkedDevice>();
        int trackId = track.Id;
        var devices = track.Devices;
        if (surface is not null && TrackEntry(track, surface.Returns) is { } entry) list.Add(entry);
        for (int m = 0, count = devices.MidiEffectCount; m < count; m++)
            Add(list, track, new DeviceAddress(trackId, FocusSection.Midi, m), resolve);
        if (devices.InstrumentKind != -2) Add(list, track, DeviceAddress.Instrument(trackId), resolve);
        if (surface is not null && devices.InstrumentKind == DrumRackKind && list.Count > 0 && list[^1] is { Address.Section: FocusSection.Instrument } rack)
            list[^1] = WithPad(rack, track, surface.Pads);
        for (int d = 0, count = devices.AudioEffectCount; d < count; d++)
            Add(list, track, new DeviceAddress(trackId, FocusSection.Audio, d), resolve);
        return list;
    }

    private static WalkedDevice WithPad(WalkedDevice rack, Track track, PadFocus pads)
        => rack with { Pages = [PadKnobs(track, pads.Shown(track)), .. rack.Pages.Skip(rack.ExtraPages)], ExtraPages = 1, Pads = pads };

    /// <summary>A walk made for one surface as another one sees it: with its own shown pad (specs/163).</summary>
    public static List<WalkedDevice> For(PadFocus pads, Track track, List<WalkedDevice> walk)
        => walk.Exists(d => d.Pads is not null && d.Pads != pads) ? walk.ConvertAll(d => d.Pads is null ? d : WithPad(d, track, pads)) : walk;

    /// <summary>The device a track opens on: its instrument, else the track itself, else the first one; −1 when there is none.</summary>
    public static int Landing(IReadOnlyList<DeviceAddress> devices)
    {
        for (int i = 0; i < devices.Count; i++) if (devices[i].Section == FocusSection.Instrument) return i;
        return devices.Count > 0 ? 0 : -1;   // the track is always first
    }

    // The track as a device: volume and pan, then its sends, eight knobs to a page.
    private static WalkedDevice? TrackEntry(Track track, int returns)
    {
        if (!track.TryGetSnapshot(out var info) || info.Kind == TrackKind.Return) return null;
        const string device = "Track";
        int id = track.Id;
        var knobs = new List<ControlParam?>
        {
            new(ControlParamKind.TrackVolume, id, -1, 0, "Volume", device),
            new(ControlParamKind.TrackPan, id, -1, 0, "Pan", device),
        };
        for (int bus = 0; bus < returns; bus++)
            knobs.Add(new(ControlParamKind.TrackSend, id, -1, bus, "Send " + SendLetter(bus), device));
        var pages = new List<WalkedPage>();
        for (int at = 0; at < knobs.Count; at += DevicePage.Knobs)
        {
            var page = new ControlParam?[DevicePage.Knobs];
            for (int k = 0; k < DevicePage.Knobs && at + k < knobs.Count; k++) page[k] = knobs[at + k];
            pages.Add(new WalkedPage(at == 0 ? "Mix" : "Sends " + (at / DevicePage.Knobs + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), page));
        }
        string key = info.Kind switch { TrackKind.Group => GroupTrack, TrackKind.Audio => AudioTrack, _ => InstrumentTrack };
        return new WalkedDevice(device, DeviceAddress.OfTrack(id), key, pages);
    }

    private static string SendLetter(int bus) => bus < 26 ? ((char)('A' + bus)).ToString() : (bus + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The knobs of one pad; what its instrument does not have stays empty.
    private static WalkedPage PadKnobs(Track track, int chain)
    {
        var knobs = new ControlParam?[DevicePage.Knobs];
        if (chain >= 0)
        {
            string pad = track.Rack.GetChainName(chain);
            ControlParam P(ControlParamKind kind, string name, int param = 0) => new(kind, track.Id, chain, param, name, pad);
            knobs[0] = P(ControlParamKind.PadVolume, "Volume");
            knobs[1] = P(ControlParamKind.PadPan, "Pan");
            knobs[2] = P(ControlParamKind.PadTune, "Tune");
            knobs[3] = P(ControlParamKind.PadDecay, "Decay");
            (string Id, string Name)[] own = [("start", "Start"), ("end", "End"), ("cutoff", "Cutoff"), ("resonance", "Resonance")];
            bool sampler = track.Rack.GetChainInstrumentKind(chain) == SamplerModel.Kind;
            for (int i = 0, n = track.Rack.GetChainInstrumentParameterCount(chain); i < n; i++)
            {
                string id = track.Rack.GetChainInstrumentParameterId(chain, i);
                int k = Array.FindIndex(own, o => o.Id == id);
                if (k >= 0 && (k >= 2 || sampler)) knobs[4 + k] ??= P(ControlParamKind.PadInstrument, own[k].Name, i);
            }
        }
        return new WalkedPage(PadPage, knobs);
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
