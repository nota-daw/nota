// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One way to name any device (specs/143 contracts/device-tools.md): a track's audio or MIDI
// effect, its instrument, or a device inside a rack chain at one of those places.

using System.ComponentModel;
using Nota.Engine;

namespace Nota.Mcp.Devices;

[Description("A device inside a rack chain.")]
public sealed record RackRef(
    [property: Description("Rack chain index (0-based)")] int Chain,
    [property: Description("\"audio\", \"midi\" or \"instrument\": which part of the chain")] string Kind,
    [property: Description("Position in that part of the chain; ignored for \"instrument\"")] int Slot = 0);

[Description("Which device: a track (track id; the master is get_overview masterTrackId), its chain and position.")]
public sealed record DeviceRef(
    [property: Description("Track id")] int Track,
    [property: Description("\"audio\" (insert effects), \"midi\" (MIDI effects) or \"instrument\"")] string Chain,
    [property: Description("Position in the chain (0-based); ignored for \"instrument\"")] int Index = 0,
    [property: Description("A device inside the rack at this place")] RackRef? Rack = null);

public sealed record PluginIdentity(string Id, string Name);

public sealed record DeviceIdentity(string Family, int? Kind, string Name, string? Profile, int? ProfileVersion, PluginIdentity? Plugin);

/// <summary>A device address checked against the project: who is there and how to reach its parameters.</summary>
internal sealed record ResolvedDevice(DeviceRef Ref, ProfileFamily Family, DeviceIdentity Identity, DeviceProfile? Profile,
    string RawScope, IReadOnlyDictionary<string, object?> Address);

internal static class DeviceResolver
{
    public static ProfileFamily ParseFamily(string value, string field) => value.Trim().ToLowerInvariant() switch
    {
        "audio" => ProfileFamily.Audio,
        "midi" => ProfileFamily.Midi,
        "instrument" => ProfileFamily.Instrument,
        _ => throw new ArgumentException($"{field}: must be \"audio\", \"midi\" or \"instrument\""),
    };

    /// <summary>Resolves on the engine thread. Throws an error naming the field that does not resolve.</summary>
    public static ResolvedDevice Resolve(TrackCollection tracks, DeviceRef device)
    {
        var track = tracks.FindById(device.Track) ?? throw new ArgumentException($"device.track: no track {device.Track}");
        var devices = track.Devices;
        var family = ParseFamily(device.Chain, "device.chain");
        var address = new Dictionary<string, object?> { ["trackId"] = device.Track };
        int index = family == ProfileFamily.Instrument ? -1 : device.Index;
        int count = family switch
        {
            ProfileFamily.Audio => devices.AudioEffectCount,
            ProfileFamily.Midi => devices.MidiEffectCount,
            _ => 1,
        };
        if (family != ProfileFamily.Instrument && (index < 0 || index >= count))
            throw new ArgumentException($"device.index: {device.Chain} chain of track {device.Track} has {count} device(s)");

        if (device.Rack is { } rack) return ResolveRack(devices, device, family, index, rack, address);

        switch (family)
        {
            case ProfileFamily.Audio:
            {
                address["deviceIndex"] = index;
                string plugin = devices.GetAudioEffectPluginId(index);
                string name = devices.GetAudioEffectName(index);
                if (plugin.Length > 0)
                    return new(device, family, new("audio", null, name, null, null, new(plugin, name)), null, "plugin", address);
                int kind = devices.GetAudioEffectBuiltinKind(index);
                var profile = DeviceProfiles.Find(family, kind);
                return new(device, family, new("audio", kind, name, profile?.Slug, profile?.Version, null), profile, "audio", address);
            }
            case ProfileFamily.Midi:
            {
                address["index"] = index;
                int kind = devices.GetMidiEffectKind(index);
                var profile = DeviceProfiles.Find(family, kind);
                return new(device, family, new("midi", kind, devices.GetMidiEffectName(index), profile?.Slug, profile?.Version, null),
                    profile, "midi", address);
            }
            default:
            {
                address["deviceIndex"] = -1;
                string plugin = devices.InstrumentPluginId;
                if (plugin.Length > 0)
                    return new(device, family, new("instrument", null, track.Name, null, null, new(plugin, plugin)), null, "plugin", address);
                int kind = devices.InstrumentKind;
                if (kind < 0) throw new ArgumentException($"device.chain: track {device.Track} has no instrument");
                var profile = DeviceProfiles.Find(family, kind);
                return new(device, family, new("instrument", kind, profile?.Slug ?? $"instrument {kind}", profile?.Slug, profile?.Version, null),
                    profile, "instrument", address);
            }
        }
    }

    // Rack chains: the scopes the rack tools served before (specs/143 contracts/migration.md rows 71–78).
    private static ResolvedDevice ResolveRack(DeviceChain devices, DeviceRef device, ProfileFamily family, int index, RackRef rack,
        Dictionary<string, object?> address)
    {
        var inner = ParseFamily(rack.Kind, "device.rack.kind");
        if (rack.Chain < 0) throw new ArgumentException("device.rack.chain: must be 0 or more");
        address["chain"] = rack.Chain;
        string scope;
        switch (family, inner)
        {
            case (ProfileFamily.Instrument, ProfileFamily.Instrument): scope = "rack.instrument"; break;
            case (ProfileFamily.Instrument, ProfileFamily.Midi): scope = "rack.midi"; address["index"] = rack.Slot; break;
            case (ProfileFamily.Audio, _): scope = "effectrack.chain"; address["deviceIndex"] = index; break;
            case (ProfileFamily.Midi, ProfileFamily.Midi):
                scope = "midirack.midi"; address["midiIndex"] = index; address["device"] = rack.Slot; break;
            default: throw new ArgumentException($"device.rack.kind: a {device.Chain} rack has no {rack.Kind} devices");
        }
        string name = family switch
        {
            ProfileFamily.Audio => devices.GetAudioEffectName(index),
            ProfileFamily.Midi => devices.GetMidiEffectName(index),
            _ => "instrument rack",
        };
        return new(device, inner, new(rack.Kind, null, $"{name} · chain {rack.Chain + 1}", null, null, null), null, scope, address);
    }
}
