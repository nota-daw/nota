// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// An instrument track's MIDI input pickers (track menu, inspector) — specs/086. All inputs (the
// computer keyboard, gamepad and Nota Remote too) or one connected MIDI device, and a channel:
// all or 1–16. A device the track names that isn't connected stays listed, greyed, so the pick
// isn't lost (its label says "not connected"); an MPE setup with a single channel gets a warning (MPE spreads notes over
// channels).

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Nota.Application.Localization;

namespace Nota.App;

internal static class MidiInputPick
{
    private static (string? Uid, int Channel, bool Connected) CurrentInput(TrackCollection tracks, int trackId)
        => tracks.FindById(trackId)?.GetMidiInput() ?? (null, 0, true);

    /// <summary>The device entries: All inputs, then every enabled connected input, then the
    /// track's own device when it isn't connected.</summary>
    public static List<(string? Uid, string Label, bool Connected)> Devices(MidiIo midi, TrackCollection tracks, int trackId)
    {
        var cur = CurrentInput(tracks, trackId);
        var list = new List<(string?, string, bool)> { (null, Loc.T("midi_input.all_inputs"), true) };
        IReadOnlyList<ConnectedDevice> devices;
        try { devices = MidiIo.GetInputDevices(); }
        catch (InvalidOperationException) { devices = []; }
        bool listed = cur.Uid is null;
        foreach (var d in devices)
        {
            if (!midi.IsInputEnabled(d.Uid) && d.Uid != cur.Uid) continue;
            list.Add((d.Uid, d.Name.Length > 0 ? d.Name : d.Uid, cur.Uid != d.Uid || cur.Connected));
            if (d.Uid == cur.Uid) listed = true;
        }
        if (!listed) list.Add((cur.Uid, Loc.F("midi_input.not_connected", cur.Uid!), false));
        return list;
    }

    /// <summary>What the track listens to, short: "All inputs", a device, "· Ch 3" — or, for a list
    /// of ports or a set of channels (specs/115), "2 ports" / a device with "Ch 3, 7, 11".</summary>
    public static string ShortLabel(MidiIo midi, TrackCollection tracks, int trackId)
    {
        if (ListLabel(midi, tracks, trackId) is { } list) return list;
        var cur = CurrentInput(tracks, trackId);
        string dev = Loc.T("midi_input.all_inputs");
        foreach (var d in Devices(midi, tracks, trackId))
            if (d.Uid == cur.Uid) { dev = d.Label; break; }
        return cur.Channel > 0 ? Loc.F("midi_input.device_channel", dev, cur.Channel) : dev;
    }


    /// <summary>The label of an input specs/086's pickers can't show (two ports, or a set of
    /// channels on one); null when they can.</summary>
    public static string? ListLabel(MidiIo midi, TrackCollection tracks, int trackId)
    {
        if (tracks.FindById(trackId) is not { } track) return null;
        var (allInputs, _, routes) = track.GetMidiInputs();
        if (allInputs) return null;
        if (routes.Count == 0) return Loc.T("midi_input.no_input");
        if (routes.Count > 1) return Loc.F("midi_input.ports.n_ports", routes.Count);
        var route = routes[0];
        var chs = Enumerable.Range(1, 16).Where(c => (route.Channels & (1 << (c - 1))) != 0).ToArray();
        if (chs.Length <= 1 || chs.Length == 16) return null;
        string dev = midi.GetPorts().FirstOrDefault(p => p.Uid == route.Uid).Name
            ?? (route.Name.Length > 0 ? route.Name : route.Uid);
        return Loc.F("midi_input.ports.device_channels", dev, string.Join(", ", chs));
    }

    /// <summary>Opens "Ports and channels…" for the track (specs/115).</summary>
    public static void OpenPorts(MidiIo midi, TrackCollection tracks, int trackId, Action? edited = null)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (tracks.FindById(trackId) is not { } track) return;
        var win = new MidiInputPortsWindow(midi, track, edited);
        if (owner is not null) _ = win.ShowDialog(owner);
        else win.Show();
    }

    /// <summary>The channel entries: All, then 1–16.</summary>
    public static List<(int Channel, string Label)> Channels()
    {
        var list = new List<(int, string)> { (0, Loc.T("midi_input.all_channels")) };
        for (int c = 1; c <= 16; c++) list.Add((c, Loc.F("midi_input.channel_n", c)));
        return list;
    }

    /// <summary>One entry of the compact MIDI selectors (header, mixer, Session I/O): a live
    /// input — All inputs or a device, keeping the track's channel — or another instrument
    /// track to take MIDI from (<see cref="FromTrack"/> &gt; 0).</summary>
    public readonly record struct Entry(string? Uid, int FromTrack, string Label);

    /// <summary>Entry.FromTrack of the "ports and channels" entry: the track keeps its list.</summary>
    public const int KeepList = -2;
    public const int KeepInternalSources = -3;

    public static string InternalSourcesLabel(TrackCollection tracks, int trackId, IEnumerable<(int Id, string Name)> instruments)
    {
        var sources = tracks.FindById(trackId)?.GetMidiSources() ?? [];
        if (sources.Length == 0) return Loc.T("common.none");
        var names = instruments.ToDictionary(t => t.Id, t => t.Name);
        return string.Join(", ", sources.Select(id => names.TryGetValue(id, out var name)
            ? string.IsNullOrEmpty(name) ? Loc.F("common.track_n", id) : name
            : Loc.T("common.removed_track")));
    }

    /// <summary>The compact selectors' list: the live inputs (the current one with its channel),
    /// then "From" each other instrument track; and which entry is current. A MIDI In track that
    /// was removed stays listed, as "From a removed track" (#504), so the selector never shows
    /// another source as the one in use.</summary>
    public static (List<Entry> Items, int Current) Compact(MidiIo midi, TrackCollection tracks, int trackId, IEnumerable<(int Id, string Name)> instruments)
    {
        var cur = CurrentInput(tracks, trackId);
        var track = tracks.FindById(trackId);
        int from = track?.GetMidiSource() ?? -1;
        var fromTracks = track?.GetMidiSources() ?? [];
        var instrumentList = instruments.ToArray();
        bool multiple = fromTracks.Length > 1;
        var items = new List<Entry>();
        int current = 0;
        foreach (var d in Devices(midi, tracks, trackId))
        {
            bool isCur = d.Uid == cur.Uid;
            if (isCur && from <= 0) current = items.Count;
            items.Add(new Entry(d.Uid, -1, isCur && cur.Channel > 0 ? Loc.F("midi_input.device_channel", d.Label, cur.Channel) : d.Label));
        }
        // A list of ports or a set of channels (specs/115) is its own entry: picking it keeps it.
        if (ListLabel(midi, tracks, trackId) is { } ports)
        {
            if (from <= 0) current = items.Count;
            items.Add(new Entry(cur.Uid, KeepList, ports));
        }
        bool listed = from <= 0;
        foreach (var (id, name) in instrumentList)
        {
            if (id == trackId) continue;
            if (!multiple && id == from) { current = items.Count; listed = true; }
            items.Add(new Entry(cur.Uid, id, Loc.F("midi_input.from_track", name)));
        }
        if (multiple)
        {
            current = items.Count;
            var names = instrumentList.ToDictionary(t => t.Id, t => t.Name);
            string label = string.Join(" · ", fromTracks.Select(id => names.TryGetValue(id, out var name)
                ? Loc.F("midi_input.from_track", name) : Loc.T("midi_input.from_removed_track")));
            items.Add(new Entry(cur.Uid, KeepInternalSources, label));
        }
        else if (!listed)
        {
            current = items.Count;
            items.Add(new Entry(cur.Uid, from, Loc.T("midi_input.from_removed_track")));
        }
        return (items, current);
    }

    /// <summary>Applies a compact entry: a live input clears MIDI from; a track sets it.</summary>
    public static void Apply(TrackCollection tracks, int trackId, Entry e)
    {
        if (e.FromTrack == KeepInternalSources || tracks.FindById(trackId) is not { } track) return;
        if (e.FromTrack == KeepList)
        {
            track.SetMidiSource(-1);
            return;
        }
        if (e.FromTrack > 0)
        {
            track.SetMidiSource(e.FromTrack);
            return;
        }
        track.SetMidiInput(e.Uid, track.GetMidiInput().Channel);
        track.SetMidiSource(-1);
    }

    /// <summary>MPE input on and the track listening to one channel: an MPE controller plays
    /// each note on its own channel, so most of them would not arrive.</summary>
    public static bool MpeWarning(MidiIo midi, TrackCollection tracks, int trackId)
        => CurrentInput(tracks, trackId).Channel > 0 && midi.GetMpe().Enabled;

    /// <summary>MIDI input ▸ for the track menu: the devices, Channel ▸, the MPE warning.</summary>
    public static MenuItem? Menu(MidiIo midi, TrackCollection tracks, int trackId, Action? edited = null)
    {
        if (tracks.FindById(trackId) is not { } track) return null;
        var cur = track.GetMidiInput();
        var menu = MenuKit.ValueItem(Loc.T("midi_input.menu"), GlyphKind.Input, ShortLabel(midi, tracks, trackId));
        bool hasPortList = ListLabel(midi, tracks, trackId) is not null;
        foreach (var d in Devices(midi, tracks, trackId))
        {
            var mi = new MenuItem { Header = d.Label, ToggleType = MenuItemToggleType.Radio, IsChecked = !hasPortList && d.Uid == cur.Uid };
            string? uid = d.Uid;
            mi.Click += (_, _) => { if (track.IsAvailable && track.SetMidiInput(uid, cur.Channel)) edited?.Invoke(); };
            menu.Items.Add(mi);
        }
        // specs/115: several ports, or a set of channels — the list editor.
        var ports = new MenuItem
        {
            Header = Loc.T("midi_input.ports.menu"), ToggleType = MenuItemToggleType.Radio,
            IsChecked = hasPortList,
        };
        ports.Click += (_, _) => OpenPorts(midi, tracks, trackId, edited);
        menu.Items.Add(ports);
        menu.Items.Add(new Separator());
        var ch = MenuKit.ValueItem(Loc.T("midi_input.channel"), null,
            cur.Channel > 0 ? cur.Channel.ToString(System.Globalization.CultureInfo.CurrentCulture) : Loc.T("midi_input.all_channels"));
        foreach (var (c, label) in Channels())
        {
            var mi = new MenuItem { Header = label, ToggleType = MenuItemToggleType.Radio, IsChecked = c == cur.Channel };
            int channel = c;
            mi.Click += (_, _) => { if (track.IsAvailable && track.SetMidiInput(cur.Uid, channel)) edited?.Invoke(); };
            ch.Items.Add(mi);
        }
        menu.Items.Add(ch);
        if (MpeWarning(midi, tracks, trackId))
            menu.Items.Add(new MenuItem { Header = Loc.T("midi_input.mpe_warning"), IsEnabled = false });
        return menu;
    }
}
