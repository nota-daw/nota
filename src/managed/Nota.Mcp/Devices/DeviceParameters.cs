// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The raw parameters of any addressed device (specs/143): a top-level audio or MIDI effect, an
// instrument, a hosted plug-in, or a device inside a rack chain (through its DeviceEditTarget).
// set_device_params checks raw edits against it and puts a failed call back from its snapshot;
// the script edit journal keeps a listener's device edits with it. Use on the engine thread.

using Nota.Engine;

namespace Nota.Mcp.Devices;

public sealed class DeviceParameters
{
    private readonly Func<int> _count;
    private readonly Func<int, string> _name;
    private readonly Func<int, float> _get;
    private readonly Func<int, float, bool> _set;
    private readonly Func<int, (float, float)> _range;
    private readonly Func<int, string> _id;

    private DeviceParameters(ulong identity, Func<int> count, Func<int, string> name, Func<int, float> get, Func<int, float, bool> set,
        Func<int, (float, float)> range, Func<int, string>? id = null)
    {
        Identity = identity; _count = count; _name = name; _get = get; _set = set; _range = range; _id = id ?? (_ => "");
    }

    /// <summary>
    /// Which device this is: compare it with a later <see cref="For"/> at the same address to tell the
    /// same device from one that was moved or replaced in between. Zero when the engine gives none.
    /// </summary>
    public ulong Identity { get; }
    public int Count => _count();
    /// <summary>A parameter's stable id (built-in instruments and hosted plug-ins), or "".</summary>
    public string Id(int index) => _id(index);
    /// <summary>The index of the parameter with this stable id, or -1 (always for an empty id).</summary>
    public int IndexOfId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return -1;   // parameters without a stable id report "": never match them
        for (int i = 0, n = Count; i < n; i++) if (_id(i) == id) return i;
        return -1;
    }
    public string Name(int index) => _name(index);
    public float Get(int index) => _get(index);
    public (float Min, float Max) Range(int index) => _range(index);

    /// <summary>Writes one value; false when the device has no such parameter (any more).</summary>
    public bool Set(int index, float value) => index >= 0 && index < Count && float.IsFinite(value) && _set(index, value);

    public float[] Snapshot()
    {
        int n = Count;
        var values = new float[n];
        for (int i = 0; i < n; i++) values[i] = _get(i);
        return values;
    }

    /// <summary>Puts back every value that differs from <paramref name="snapshot"/>; returns how many it wrote.</summary>
    public int Restore(float[] snapshot)
    {
        int written = 0;
        for (int i = 0; i < Math.Min(snapshot.Length, Count); i++)
            if (_get(i) != snapshot[i] && _set(i, snapshot[i])) written++;
        return written;
    }

    /// <summary>The device at <paramref name="device"/>, or null when nothing is there.</summary>
    public static DeviceParameters? For(TrackCollection tracks, DeviceRef device)
    {
        if (tracks.FindById(device.Track) is not { } track) return null;
        var chain = track.Devices;
        string kind = device.Chain.Trim().ToLowerInvariant();
        if (device.Rack is { } rack) return ForTarget(RackTarget(track, kind, device.Index, rack));
        int index = device.Index;
        switch (kind)
        {
            case "audio" when index >= 0 && index < chain.AudioEffectCount:
                ulong effect = (ulong)chain.GetAudioEffectId(index);
                if (chain.GetAudioEffectPluginId(index).Length > 0) return Plugin(effect, chain, index);
                return new(effect, () => chain.GetAudioEffectParameterCount(index), p => chain.GetAudioEffectParameterName(index, p),
                    p => chain.GetAudioEffectParameter(index, p), (p, v) => { chain.SetAudioEffectParameter(index, p, v); return true; },
                    p => (chain.GetAudioEffectParameterMin(index, p), chain.GetAudioEffectParameterMax(index, p)));
            case "midi" when index >= 0 && index < chain.MidiEffectCount:
                return new(chain.GetMidiEffectIdentity(index), () => chain.GetMidiEffectParameterCount(index), p => chain.GetMidiEffectParameterName(index, p),
                    p => chain.GetMidiEffectParameter(index, p), (p, v) => { chain.SetMidiEffectParameter(index, p, v); return true; },
                    p => (chain.GetMidiEffectParameterMin(index, p), chain.GetMidiEffectParameterMax(index, p)));
            case "instrument" when chain.InstrumentKind >= 0 || chain.InstrumentPluginId.Length > 0:
                return Plugin((ulong)chain.InstrumentId, chain, -1);
            default:
                return null;
        }
    }

    // Built-in instruments and hosted plug-ins share the normalized plug-in parameter path.
    private static DeviceParameters Plugin(ulong identity, DeviceChain chain, int index) =>
        new(identity, () => chain.GetPluginParameterCount(index), p => chain.GetPluginParameterName(index, p),
            p => chain.GetPluginParameter(index, p), (p, v) => { chain.SetPluginParameter(index, p, Math.Clamp(v, 0f, 1f)); return true; },
            _ => (0f, 1f), p => chain.GetPluginParameterId(index, p));

    private static DeviceParameters? ForTarget(DeviceEditTarget? target) => target is null ? null :
        new(target.Identity, () => target.ParameterCount, target.GetParameterName,
            p => target.TryGetParameter(p, out float v) ? v : float.NaN, target.TrySetParameter, target.GetParameterRange);

    /// <summary>The rack chain device <paramref name="rack"/> names inside the rack at that place on the track.</summary>
    internal static DeviceEditTarget? RackTarget(Track track, string chainKind, int index, RackRef rack)
    {
        if (rack.Chain < 0 || rack.Slot < 0) return null;
        string inner = rack.Kind.Trim().ToLowerInvariant();
        var chain = track.Devices;
        return chainKind switch
        {
            // The instrument is an instrument rack: its chains hold an instrument, MIDI and audio effects.
            "instrument" => inner switch
            {
                "instrument" => track.Rack.GetChainInstrumentTarget(rack.Chain),
                "midi" => track.Rack.GetChainMidiTarget(rack.Chain, rack.Slot),
                "audio" => track.Rack.GetChainDeviceTarget(rack.Chain, rack.Slot),
                _ => null,
            },
            "audio" when index >= 0 && index < chain.AudioEffectCount => inner switch
            {
                "audio" => chain.EffectRackAt(index).GetChainDeviceTarget(rack.Chain, rack.Slot),
                "instrument" => chain.EffectRackAt(index).GetChainInstrumentTarget(rack.Chain),
                _ => null,
            },
            "midi" when index >= 0 && index < chain.MidiEffectCount && inner == "midi" =>
                chain.MidiRackAt(index).GetChainDeviceTarget(rack.Chain, rack.Slot),
            _ => null,
        };
    }
}
