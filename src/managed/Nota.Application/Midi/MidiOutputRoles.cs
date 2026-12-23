// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Project MIDI output roles (specs/115 US4): a named destination such as "Stage Synth", bound to
// one output, that External MIDI tracks follow instead of naming the port themselves. When the
// interface changes before a show, the role is rebound once — with the transport stopped, after
// a look at exactly which tracks move — and every track keeps its own channel (FR-013 … FR-017).
// The table lives in the engine's undo snapshot; this is the rules around it, shared by the
// External MIDI card and the MCP tools.

using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Application.Midi;

public static class MidiOutputRoles
{
    public const int MaxNameLength = 40;

    /// <summary>Why a role edit was refused, or null when it is fine.</summary>
    public static string? CheckName(MidiIo midi, string name, string? exceptId = null)
    {
        string n = name.Trim();
        if (n.Length is 0 or > MaxNameLength) return Loc.F("midi_roles.name_length", MaxNameLength);
        if (midi.GetRoles().Any(r => r.Id != exceptId && string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase)))
            return Loc.F("midi_roles.name_taken", n);
        return null;
    }

    public static MidiRoleInfo? Find(MidiIo midi, string idOrName)
    {
        var roles = midi.GetRoles();
        foreach (var r in roles) if (r.Id == idOrName) return r;
        foreach (var r in roles) if (string.Equals(r.Name, idOrName, StringComparison.OrdinalIgnoreCase)) return r;
        return null;
    }

    /// <summary>A new role (one undo step); its id. Throws <see cref="ArgumentException"/> with the reason.</summary>
    public static string Create(MidiIo midi, string name, string? outputUid = null, string? outputName = null)
    {
        if (CheckName(midi, name) is { } why) throw new ArgumentException(why);
        string id = Guid.NewGuid().ToString("N");
        var roles = midi.GetRoles().ToList();
        roles.Add(new MidiRoleInfo(id, name.Trim(), outputUid ?? "", outputName ?? ""));
        midi.SetRoles(roles);
        return id;
    }

    public static void Rename(MidiIo midi, string roleId, string name)
    {
        var roles = midi.GetRoles();
        if (!roles.Any(r => r.Id == roleId)) throw new ArgumentException(Loc.T("midi_roles.no_such_role"));
        if (CheckName(midi, name, roleId) is { } why) throw new ArgumentException(why);
        midi.SetRoles(roles.Select(r => r.Id == roleId ? r with { Name = name.Trim() } : r).ToList());
    }

    /// <summary>The External MIDI tracks that follow a role — what a rebind moves (FR-015's preview).</summary>
    public static IReadOnlyList<int> UsedBy(TrackCollection tracks, string roleId)
    {
        var ids = new List<int>();
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.At(i) is { } track && track.GetExternalMidi() is { } d && d.RoleId == roleId)
                ids.Add(track.Id);
        return ids;
    }

    /// <summary>Deletes an unused role; a role tracks still follow is refused, naming them.</summary>
    public static void Delete(TrackCollection tracks, MidiIo midi, string roleId)
    {
        var users = UsedBy(tracks, roleId);
        if (users.Count > 0)
            throw new ArgumentException(Loc.F("midi_roles.still_followed", string.Join(", ", users.Select(id => tracks.FindById(id)?.Name ?? ""))));
        midi.SetRoles(midi.GetRoles().Where(r => r.Id != roleId).ToList());
    }

    /// <summary>Binds the role to an output and moves its tracks there, one undo step (FR-015/016).
    /// Refused while the transport plays.</summary>
    public static void Rebind(Transport transport, MidiIo midi, string roleId, string outputUid, string outputName)
    {
        if (transport.IsPlaying) throw new InvalidOperationException(Loc.T("midi_roles.stop_to_rebind"));
        if (!midi.RebindRole(roleId, outputUid, outputName)) throw new ArgumentException(Loc.T("midi_roles.no_such_role"));
    }

    /// <summary>Points an External MIDI track at a role (its channel kept).</summary>
    public static bool Assign(MidiIo midi, Track track, string roleId)
    {
        var cur = track.GetExternalMidi();
        if (cur is null) return false;
        foreach (var role in midi.GetRoles())
            if (role.Id == roleId)
                return track.SetExternalMidi(role.OutputUid ?? "", cur.Value.Channel, role.OutputName ?? "", role.Id);
        return false;
    }
}
