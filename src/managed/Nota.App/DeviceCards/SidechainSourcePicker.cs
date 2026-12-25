// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The sidechain key source dropdown every keyed card shares (specs/050). It lists "Internal"
// (no key), then every other track — and, under a track whose instrument has parts (a Drum
// Rack's pads, an Instrument Rack's chains, Nota Rhythm's voices), each part indented: the
// tree "Drums ▸ Whole track / Kick / Snare …" as one flat list, so a pad is two clicks away.
// While closed the list follows the key (MCP, project load) and rebuilds when the tracks, their
// parts or the route pool change (pads come and go while the card is up). Sources the route
// pool can't take are greyed.

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class SidechainSourcePicker
{
    private readonly TrackCollection _tracks;
    private readonly int _ownTrack;
    private readonly Func<SidechainKey> _get;
    private readonly Func<int, int, int> _set;
    private readonly string _none;
    private readonly List<SidechainKey> _keys = new();
    private string _shape = "";
    private bool _syncing;

    /// <summary>The dropdown, styled like the cards' other compact combos.</summary>
    public ComboBox Combo { get; }

    /// <summary>A source was picked (after it was set): the card's own follow-up, such as
    /// switching External on.</summary>
    public event Action<SidechainKey>? Picked;

    /// <param name="get">The consumer's key now.</param>
    /// <param name="set">Set (source, part). Returns 0 on success or -2 when no route is free.</param>
    /// <param name="none">The no-key entry ("Internal" for a detector, "None" for React).</param>
    public SidechainSourcePicker(TrackCollection tracks, int ownTrack, Func<SidechainKey> get, Func<int, int, int> set,
        string none = "Internal", double minWidth = 92)
    {
        _tracks = tracks;
        _ownTrack = ownTrack;
        _get = get;
        _set = set;
        _none = none;
        Combo = new ComboBox
        {
            FontSize = 8, Height = 18, MinHeight = 18, MinWidth = minWidth, Padding = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The open list shows a part by its own name under its track; the closed box names the
        // track too ("Drums · Kick"), since two tracks may both have a "Kick".
        Combo.SelectionBoxItemTemplate = new FuncDataTemplate<Row>((row, _) => new TextBlock { Text = row?.Full ?? "" });
        Rebuild();
        // Rows hold a part by its index, so they must be current when the list opens: rebuild
        // before the ComboBox sees the click or key that opens it (tunnel = ahead of it).
        Combo.AddHandler(InputElement.PointerPressedEvent, (_, _) => RefreshIfStale(), RoutingStrategies.Tunnel);
        Combo.AddHandler(InputElement.KeyDownEvent, (_, _) => RefreshIfStale(), RoutingStrategies.Tunnel);
        Combo.SelectionChanged += (_, _) =>
        {
            int s = Combo.SelectedIndex;
            if (_syncing || s < 0 || s >= _keys.Count) return;
            if (Shape() != _shape) { Rebuild(); return; }   // the rows went stale while open: pick again
            var k = _keys[s];
            if (k == _get()) return;
            int result = _set(k.SourceTrackId, k.Part);
            if (result != 0)
            {
                if (result == -2) ToolTip.SetTip(Combo, Loc.T("device.sidechain.no_free_routes_every_sidechain"));
                Sync();
                return;
            }
            Picked?.Invoke(k);
        };
    }

    /// <summary>"Internal", "Drums" or "Drums · Kick" (with "missing" for a deleted part).</summary>
    public string SourceName() => Name(_tracks, _get(), _none);

    /// <summary>The name of a key's source, as the cards and readouts show it.</summary>
    public static string Name(TrackCollection? tracks, SidechainKey k, string none = "Internal")
    {
        if (k.SourceTrackId < 0) return none;
        if (tracks is null) return Loc.F("common.track_n", k.SourceTrackId);
        string track = TrackNames.Of(tracks, k.SourceTrackId);
        if (k.Part == SidechainKey.WholeTrack) return track;
        if (k.Part == SidechainKey.Missing) return Loc.F("device.sidechain.missing", track);
        string part = tracks.FindById(k.SourceTrackId)?.Devices.GetPartName(k.Part) ?? "";
        return $"{track} · {(part.Length > 0 ? part : $"Part {k.Part + 1}")}";
    }

    /// <summary>Follow the key while the list is closed — call from the card's readout tick.</summary>
    private void RefreshIfStale()
    {
        if (!Combo.IsDropDownOpen && Shape() != _shape) Rebuild();
    }

    public void Sync()
    {
        if (Combo.IsDropDownOpen) return;
        int want = _keys.IndexOf(_get());
        if (want < 0 || Shape() != _shape) { Rebuild(); return; }
        if (Combo.SelectedIndex != want) Select(want);
    }

    // What the list shows, as text: the tracks with their names and parts, frozen tracks, and —
    // while the pool is full — which sources hold a route (that decides which rows are enabled).
    // Cheap enough for the readout tick.
    private string Shape()
    {
        var sb = new StringBuilder();
        var probe = _tracks.FindById(_ownTrack)?.Devices ?? _tracks.At(0)?.Devices;
        bool full = probe is not null && probe.SidechainRoutesFree == 0;
        sb.Append(full ? 'F' : 'o');
        for (int i = 0; i < _tracks.Count; i++)
        {
            if (!_tracks.TryGetSnapshot(i, out var ti) || ti.Id == _ownTrack) continue;
            if (_tracks.At(i) is not { IsAvailable: true } srcTrack) continue;
            sb.Append('|').Append(ti.Id).Append(':').Append(TrackNames.Of(_tracks, ti));
            if (full && srcTrack.Devices.IsSidechainRouteInUse(ti.Id, SidechainKey.WholeTrack)) sb.Append('^');
            int parts = srcTrack.Devices.PartCount;
            if (parts > 0 && srcTrack.IsFrozen) sb.Append('*');
            for (int p = 0; p < parts; p++)
            {
                sb.Append('/').Append(srcTrack.Devices.GetPartName(p));
                if (full && srcTrack.Devices.IsSidechainRouteInUse(ti.Id, p)) sb.Append('^');
            }
        }
        return sb.ToString();
    }

    private void Select(int i)
    {
        _syncing = true;
        Combo.SelectedIndex = i;
        _syncing = false;
    }

    /// <summary>One row of a source list: a track (Part false) or one of its parts, indented
    /// under it. Disabled rows carry the reason as a tooltip.</summary>
    public readonly record struct Entry(SidechainKey Key, string Label, bool IsPart, bool Enabled, string? Tip);

    /// <summary>Every source a key on <paramref name="ownTrack"/> may pick, in track order, each
    /// track followed by its parts — for the cards that list sources in their own flyout.
    /// <paramref name="parts"/> false lists whole tracks only (a MIDI key has no parts).</summary>
    public static List<Entry> Entries(TrackCollection? tracks, int ownTrack, SidechainKey cur, bool parts = true)
    {
        var list = new List<Entry>();
        if (tracks is null) return list;
        var probe = tracks.FindById(ownTrack)?.Devices ?? tracks.At(0)?.Devices;
        bool full = probe is not null && probe.SidechainRoutesFree == 0;
        // A source is takeable when it already has a route, when it is the one this key holds
        // (moving off it frees that route), or while any route is free.
        bool Takeable(DeviceChain devices, int src, int part) => !full || devices.IsSidechainRouteInUse(src, part) || cur == new SidechainKey(src, part);
        string NoRoute = Loc.T("device.sidechain.no_free_routes_every_sidechain");
        for (int i = 0; i < tracks.Count; i++)
        {
            if (!tracks.TryGetSnapshot(i, out var ti) || ti.Id == ownTrack) continue;
            if (tracks.At(i) is not { IsAvailable: true } srcTrack) continue;
            var devices = srcTrack.Devices;
            bool whole = Takeable(devices, ti.Id, SidechainKey.WholeTrack);
            list.Add(new Entry(new SidechainKey(ti.Id, SidechainKey.WholeTrack), TrackNames.Of(tracks, ti), false, whole, whole ? null : NoRoute));
            int n = parts ? devices.PartCount : 0;
            bool frozen = n > 0 && srcTrack.IsFrozen;
            for (int p = 0; p < n; p++)
            {
                string name = devices.GetPartName(p);
                bool ok = !frozen && Takeable(devices, ti.Id, p);
                list.Add(new Entry(new SidechainKey(ti.Id, p), name.Length > 0 ? name : Loc.F("device.sidechain.part", p + 1), true, ok,
                    frozen ? Loc.T("device.sidechain.frozen_its_parts_dont_play") : ok ? null : NoRoute));
            }
            if (parts && cur.SourceTrackId == ti.Id && cur.Part == SidechainKey.Missing)
                list.Add(new Entry(cur, Loc.T("device.sidechain.missing_part"), true, false, Loc.T("device.sidechain.the_keyed_part_was_deleted")));
        }
        return list;
    }

    /// <summary>Tracks and source parts for a device's key menu, with disabled rows for unavailable routes.</summary>
    public static List<(string Label, bool Checked, Action? Pick, string? Tip)> MenuRows(DeviceCardContext ctx, EffectCardEditing edit,
        Action changed, string prefix = "")
    {
        var current = edit.CurrentSidechainKey;
        var tracks = ctx.Tracks;
        var rows = new List<(string, bool, Action?, string?)>();
        foreach (var entry in Entries(tracks, ctx.TrackId, current))
        {
            var key = entry.Key;
            Action? pick = entry.Enabled ? () => { if (edit.SetSidechainKey(key.SourceTrackId, key.Part) == 0) changed(); } : null;
            rows.Add((prefix + Name(tracks, key), current == key, pick, entry.Tip));
        }
        return rows;
    }

    /// <summary>A radio menu item for a source row: disabled with its reason when it can't be
    /// picked. <paramref name="after"/> runs after a pick (the card's refresh).</summary>
    public static MenuItem MenuItemFor((string Label, bool Checked, Action? Pick, string? Tip) row, Action? after = null)
    {
        var mi = new MenuItem { Header = row.Label, ToggleType = MenuItemToggleType.Radio, IsChecked = row.Checked, IsEnabled = row.Pick != null };
        if (row.Tip != null) ToolTip.SetTip(mi, row.Tip);
        if (row.Pick is { } pick) mi.Click += (_, _) => { pick(); after?.Invoke(); };
        return mi;
    }

    // A list row: its label in the open list, and the full source name for the closed box.
    private sealed record Row(string Short, string Full)
    {
        public override string ToString() => Short;
    }

    private void Rebuild()
    {
        var cur = _get();
        _syncing = true;
        _keys.Clear();
        Combo.Items.Clear();
        void Add(SidechainKey k, string label, bool indent, bool enabled, string? tip)
        {
            _keys.Add(k);
            var row = new Row(label, k.SourceTrackId < 0 ? label : Name(_tracks, k, _none));
            var item = new ComboBoxItem { Content = row, IsEnabled = enabled, Padding = new Thickness(indent ? 18 : 6, 2, 6, 2) };
            if (tip != null) ToolTip.SetTip(item, tip);
            Combo.Items.Add(item);
        }
        Add(SidechainKey.None, _none, false, true, null);
        foreach (var e in Entries(_tracks, _ownTrack, cur)) Add(e.Key, e.Label, e.IsPart, e.Enabled, e.Tip);
        int at = _keys.IndexOf(cur);
        Combo.SelectedIndex = at >= 0 ? at : 0;
        _shape = Shape();
        _syncing = false;
    }
}
