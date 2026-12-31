// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the MIDI Map tab shows (specs/154): the mappings grouped by what they drive, with the
// names their tracks, scenes and devices have now. Read-only: the saved order and the indices
// MCP uses stay as they are.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal enum MidiMapGroupKind { General, Track, Session, UserTools, Missing }

/// <summary>One mapping in words. Equal rows look the same (its range is read from the mapping).</summary>
internal sealed record MidiMapRowText(MidiMapping Mapping, GlyphKind Icon, string Source, string Channel,
    string SourceTip, string Target, string Device);

/// <summary>A heading and its mappings; <paramref name="ColorIndex"/> is null for all but tracks.</summary>
internal sealed record MidiMapGroup(MidiMapGroupKind Kind, int TrackId, string Name, int? ColorIndex,
    IReadOnlyList<MidiMapRowText> Rows)
{
    public bool SameAs(MidiMapGroup other) => this with { Rows = other.Rows } == other && Rows.SequenceEqual(other.Rows);
}

internal sealed partial class MidiMapContents(TrackCollection tracks, MidiLearnService learn)
{
    /// <summary>Transport and master, the tracks in project order, Session, user tools, then the
    /// mappings whose track is gone. Learned order inside a group; no empty groups.</summary>
    public List<MidiMapGroup> Read()
    {
        var groups = new List<MidiMapGroup>();
        if (learn.Mappings.Count == 0) return groups;

        int master = tracks.Master.Id;
        var order = new List<TrackSnapshot>();
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var track) && track.Id != master) order.Add(track);
        var ids = order.Select(t => t.Id).ToHashSet();

        var rows = learn.Mappings.ToLookup(m => Place(m.Target, master, ids), Row);
        void Add(MidiMapGroupKind kind, int track, string name, int? color = null)
        {
            var own = rows[(kind, track)].ToList();
            if (own.Count > 0) groups.Add(new MidiMapGroup(kind, track, name, color, own));
        }

        Add(MidiMapGroupKind.General, 0, Loc.T("midi_map.group_general"));
        foreach (var track in order)
            Add(MidiMapGroupKind.Track, track.Id, TrackNames.Of(tracks, track), ArrangementView.EffectiveColorIndex(tracks, track.Id));
        Add(MidiMapGroupKind.Session, 0, Loc.T("midi_map.group_session"));
        Add(MidiMapGroupKind.UserTools, 0, Loc.T("midi_map.group_user_tools"));
        Add(MidiMapGroupKind.Missing, 0, Loc.T("midi_map.group_missing"));
        return groups;
    }

    private static (MidiMapGroupKind Kind, int Track) Place(MidiTarget t, int master, HashSet<int> tracks)
    {
        if (t.Kind == MidiTargetKind.UserTool) return (MidiMapGroupKind.UserTools, 0);
        if (t.Kind == MidiTargetKind.SessionSceneLaunch) return (MidiMapGroupKind.Session, 0);
        if (t.TrackId < 0 || t.TrackId == master) return (MidiMapGroupKind.General, 0);
        if (!tracks.Contains(t.TrackId)) return (MidiMapGroupKind.Missing, 0);
        return t.Kind == MidiTargetKind.SessionSlotLaunch ? (MidiMapGroupKind.Session, 0) : (MidiMapGroupKind.Track, t.TrackId);
    }

    private MidiMapRowText Row(MidiMapping m)
    {
        var (icon, kind) = m.SourceKind switch
        {
            MidiSourceKind.Cc => (GlyphKind.CardKnob, Loc.T("midi_map.source_cc")),
            MidiSourceKind.Note => (GlyphKind.Keyboard, Loc.T("midi_map.source_note")),
            MidiSourceKind.Gamepad => (GlyphKind.Gamepad, Loc.T("midi_map.source_gamepad")),
            _ => (GlyphKind.Phone, Loc.T("midi_map.source_phone")),
        };
        string source = m.SourceLabel.Name;
        // Phone XY and tilt belong to one track's phone.
        if (m.SourceKind == MidiSourceKind.Phone && m.ScopeTrackId > 0) source += " · " + TrackNames.Of(tracks, m.ScopeTrackId);
        string channel = m.SourceKind is MidiSourceKind.Cc or MidiSourceKind.Note ? Loc.F("midi_map.channel", m.Channel + 1) : "";
        string tip = $"{kind}: {source}" + (channel.Length > 0 ? " · " + channel : "");
        string target = learn.SessionLabel(m) ?? (string.IsNullOrEmpty(m.DisplayName) ? m.Target.Kind.ToString() : Shown(m));
        return new MidiMapRowText(m, icon, source, channel, tip, target, MacroPanel.Short(DeviceName(m.Target)));
    }

    // The name a mapping was learned under is saved in the project in English; it is translated
    // here, so a project reads in whichever language is running. Only the names Nota itself gives
    // (by target kind): a plug-in or device parameter keeps the name it has.
    private static string Shown(MidiMapping m)
    {
        var name = m.DisplayName;
        return m.Target.Kind switch
        {
            MidiTargetKind.TransportPlay when name == "Play" => Loc.T("midi_map.play"),
            MidiTargetKind.TransportStop when name == "Stop" => Loc.T("common.stop"),
            MidiTargetKind.TransportRecord when name == "Record" => Loc.T("common.record"),
            MidiTargetKind.MasterVolume when name == "Master Volume" => Loc.T("midi_map.master_volume"),
            MidiTargetKind.TrackVolume when name == "Track Volume" => Loc.T("midi_map.track_volume"),
            MidiTargetKind.TrackPan when name == "Track Pan" => Loc.T("midi_map.track_pan"),
            MidiTargetKind.TrackMute when name == "Mute" => Loc.T("common.mute"),
            MidiTargetKind.TrackSolo when name == "Solo" => Loc.T("common.solo"),
            MidiTargetKind.PluginParam when MacroLabel().Match(name) is { Success: true } g =>
                Loc.F("common.macro", g.Groups[1].Value, g.Groups[2].Value),   // a rack macro
            _ => name,
        };
    }

    [GeneratedRegex(@"^Macro (\d+) · (.*)$")]
    private static partial Regex MacroLabel();

    // The device the mapping drives now, found by the same addresses ControlApplier uses; "" when
    // the target is not a device's or the device is gone.
    private string DeviceName(MidiTarget t)
    {
        if (t.Kind is MidiTargetKind.TransportPlay or MidiTargetKind.TransportStop or MidiTargetKind.TransportRecord
            or MidiTargetKind.TransportLoop or MidiTargetKind.TransportRewind or MidiTargetKind.TransportForward)
            return Loc.T("common.transport");
        if (t.TrackId < 0 || tracks.FindById(t.TrackId) is not { IsAvailable: true } track) return "";
        int at = t.DeviceIndex;
        var (chain, slot) = t.ChainSlot;
        return t.Kind switch
        {
            MidiTargetKind.MidiDeviceParam => track.Devices.GetMidiEffectName(at),
            MidiTargetKind.DeviceParam or MidiTargetKind.PluginParam or MidiTargetKind.RackVolume or MidiTargetKind.RackChainGain
                or MidiTargetKind.RackChainMute or MidiTargetKind.RackChainSolo => at <= MidiEffectRack.AddressBase
                    ? track.Devices.GetMidiEffectName(MidiEffectRack.IndexFromAddress(at)) : track.Devices.GetAudioEffectName(at),
            MidiTargetKind.RackChainDeviceParam => at <= MidiEffectRack.AddressBase
                    ? track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(at)).GetChainDeviceName(chain, slot)
                : at < 0 ? track.Rack.GetChainDeviceName(chain, slot)
                : track.Devices.EffectRackAt(at).GetChainDeviceName(chain, slot),
            MidiTargetKind.RackChainInstrumentParam => at < 0 ? track.Rack.GetChainInstrumentName(t.Sub)
                : track.Devices.EffectRackAt(at).GetChainInstrumentName(t.Sub),
            MidiTargetKind.NestedRackDeviceParam => track.Rack.GetNestedDrumRack(at)?.GetChainDeviceName(chain, slot) ?? "",
            MidiTargetKind.NestedRackInstrumentParam => track.Rack.GetNestedDrumRack(at)?.GetChainInstrumentName(t.Sub) ?? "",
            MidiTargetKind.RhythmVoiceDeviceParam => track.Rhythm.GetVoiceDeviceName(at, t.Sub),
            _ => "",
        };
    }
}
