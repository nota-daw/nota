// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The MIDI routes overview (specs/115 US3, FR-018 … FR-021): one row per instrument track — what
// it listens to (every input, or ports with their channels), every internal source, and
// where it sends (its own instrument, or External MIDI's port or role and channel) — with every
// endpoint that isn't there marked. Read-only: building rows never changes playback or routing.
// The Mixer's MIDI routes panel and MCP get_midi_routes both read it.

using Nota.Engine;

namespace Nota.Application.Midi;

/// <summary>One endpoint in a row: a port, a role or a track, with its availability.</summary>
public sealed record MidiRouteEnd(string Key, string Name, string Detail, RouteAvailability Availability);

/// <summary>One instrument track's routes. <see cref="Inputs"/> is empty for every input
/// (<see cref="AllInputs"/>); <see cref="Destination"/> is null for a local instrument.</summary>
public sealed record MidiRouteRow(
    int TrackId, string TrackName, int TrackColorIndex,
    bool AllInputs, string AllInputsChannels, IReadOnlyList<MidiRouteEnd> Inputs,
    MidiRouteEnd? MidiFrom,
    string InstrumentName, MidiRouteEnd? Destination)
{
    /// <summary>Every internal source; MidiFrom retains the first for existing callers.</summary>
    public IReadOnlyList<MidiRouteEnd> MidiSources { get; init; } = MidiFrom is { } first ? [first] : [];
    /// <summary>Anything this row names that isn't there.</summary>
    public bool HasMissing => Inputs.Any(i => i.Availability != RouteAvailability.Available)
                              || MidiSources.Any(i => i.Availability != RouteAvailability.Available)
                              || Destination is { Availability: not RouteAvailability.Available };
}

public static class MidiRoutesQuery
{
    /// <summary>"3, 7, 11" — or "" for all sixteen.</summary>
    public static string ChannelsText(ushort mask)
    {
        if (mask == TrackMidiRoute.AllChannels || mask == 0) return "";
        return string.Join(", ", Enumerable.Range(1, 16).Where(c => ((mask >> (c - 1)) & 1) != 0));
    }

    /// <summary>Every instrument track's row, in track order, with their current names. Filters keep
    /// the rows whose inputs or MIDI In include <paramref name="source"/> (a port uid or "track:id")
    /// and whose destination is <paramref name="destination"/> (an output uid or "role:id").</summary>
    public static IReadOnlyList<MidiRouteRow> Rows(TrackCollection tracks, MidiIo midi, string? source = null, string? destination = null)
    {
        var ports = midi.GetPorts();
        var outputs = midi.GetOutputs();
        var roles = midi.GetRoles();
        var names = new Dictionary<int, string>();
        var instruments = new List<Track>();
        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks.At(i) is not { } track) continue;
            names[track.Id] = track.Name;
            if (track.TryGetSnapshot(out var snapshot) && snapshot.Kind == TrackKind.Instrument)
                instruments.Add(track);
        }

        var rows = new List<MidiRouteRow>();
        foreach (var track in instruments)
        {
            var list = track.GetMidiInputs();
            var inputs = list.AllInputs ? new List<MidiRouteEnd>() : list.Routes.Select(r =>
            {
                string live = ports.FirstOrDefault(p => p.Uid == r.Uid).Name ?? "";
                string name = live.Length > 0 ? live : r.Name.Length > 0 ? r.Name : r.Uid;
                return new MidiRouteEnd(r.Uid, name, ChannelsText(r.Channels), MidiRouteResolver.ResolveInput(ports, r.Uid));
            }).ToList();

            var from = track.GetMidiSources().Select(src => names.TryGetValue(src, out var sn)
                    ? new MidiRouteEnd("track:" + src, sn, "", RouteAvailability.Available)
                    : new MidiRouteEnd("track:" + src, "", "", RouteAvailability.Missing)).ToArray();

            MidiRouteEnd? dest = null;
            if (track.GetExternalMidi() is { } d)
            {
                string channel = d.Channel == ExternalMidiInfo.KeepChannels ? "keep" : d.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (d.RoleId.Length > 0 && roles.FirstOrDefault(r => r.Id == d.RoleId) is { } role)
                {
                    var a = role.OutputUid is not { Length: > 0 } uid ? RouteAvailability.Unbound : MidiRouteResolver.ResolveOutput(outputs, uid);
                    dest = new MidiRouteEnd("role:" + role.Id, role.Name, channel, a);
                }
                else if (d.OutputUid.Length > 0)
                {
                    string live = outputs.FirstOrDefault(o => o.Uid == d.OutputUid).Name ?? "";
                    dest = new MidiRouteEnd(d.OutputUid, live.Length > 0 ? live : d.OutputName.Length > 0 ? d.OutputName : d.OutputUid,
                        channel, MidiRouteResolver.ResolveOutput(outputs, d.OutputUid));
                }
                else dest = new MidiRouteEnd("", "", channel, RouteAvailability.Unbound);
            }

            var row = new MidiRouteRow(track.Id, names[track.Id], track.ColorIndex,
                list.AllInputs, list.AllInputs ? ChannelsText(list.AllChannels) : "", inputs, from.FirstOrDefault(),
                track.Devices.GetAudioEffectName(-1), dest)
                { MidiSources = from };
            rows.Add(row);
        }
        return Filter(rows, roles, source, destination);
    }

    /// <summary>The rows of an earlier <see cref="Rows"/> call that pass the filters (see there), so
    /// one hardware listing serves both the filter menus and the list.</summary>
    public static IReadOnlyList<MidiRouteRow> Filter(IReadOnlyList<MidiRouteRow> rows, IReadOnlyList<MidiRoleInfo> roles,
        string? source, string? destination)
    {
        if (source is not { Length: > 0 } && destination is not { Length: > 0 }) return rows;
        var kept = new List<MidiRouteRow>();
        foreach (var row in rows)
        {
            if (source is { Length: > 0 } && !(row.Inputs.Any(x => x.Key == source) || row.MidiSources.Any(x => x.Key == source) || (row.AllInputs && source == "all"))) continue;
            // A port matches the tracks sent to it directly and those following a role bound to it.
            bool toDest = row.Destination is { } rd && (rd.Key == destination ||
                          (rd.Key.StartsWith("role:", StringComparison.Ordinal) && roles.Any(r => "role:" + r.Id == rd.Key && r.OutputUid == destination)));
            if (destination is { Length: > 0 } && !toDest) continue;
            kept.Add(row);
        }
        return kept;
    }
}
