// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · track commands on the header selection: select all, copy / cut / paste,
// duplicate, delete (keys while the track headers have focus, and the header menus), the
// multi-track context menu, and where a context-menu "Add track" lands. The engine expands
// a set with every descendant of a group in it, so a group always travels with its children,
// and each command is a single undo step.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    /// <summary>The selected tracks (multi-selection + primary) in row order. Returns and the
    /// master live in the footer, not in the rows, so they never take part.</summary>
    internal List<int> SelectedTrackIds()
        => _tracks.Where(t => IsTrackMultiSelected(t.Id)).Select(t => t.Id).ToList();

    /// <summary>True when the pointer event landed in the track-header column (the header
    /// cards, the empty column below them, or the return/master headers in the footer) —
    /// MainWindow routes the track keys there.</summary>
    internal bool IsInTrackHeaders(PointerEventArgs e)
    {
        if (e.Source is not Visual v) return false;
        var chain = v.GetSelfAndVisualAncestors();
        if (chain.Contains(_footerHeaders)) return true;
        if (!chain.Contains(_scroller)) return false;
        double x = e.GetPosition(_headers).X;
        return x >= 0 && x < HeaderW;
    }

    // Select exactly these tracks; the first becomes the primary (device panel).
    private void SetTrackSelection(IReadOnlyList<int> ids)
    {
        var shown = ids.Where(id => _tracks.Any(t => t.Id == id)).ToList();
        if (shown.Count == 0) { Select(-1, -1); return; }
        Select(shown[0], -1);
        if (shown.Count > 1) foreach (var id in shown) _selTracks.Add(id);
        UpdateHeaderSelection();
    }

    // After a structural edit (and the Refresh): let the session grid + device panel follow.
    private void AfterTrackEdit()
    {
        SessionChanged?.Invoke();
        TrackSelected?.Invoke(SelTrackId);
    }

    // Select the pasted/duplicated set by its top-level members (their children come along).
    private void SelectNewTracks(int[] newIds)
    {
        var set = new HashSet<int>(newIds);
        SetTrackSelection(_tracks.Where(t => set.Contains(t.Id) && !set.Contains(t.GroupId)).Select(t => t.Id).ToList());
    }

    // ---- commands (keys: Cmd+A / C / X / V / D, Delete; header menus) ------
    /// <summary>Cmd+A over the track headers — select every track row.</summary>
    public bool SelectAllTracks()
    {
        if (_tracks.Count == 0) return false;
        var ids = _tracks.Select(t => t.Id).ToList();
        // Keep the current primary (and its device panel) when it's a row.
        int primary = ids.Contains(SelTrackId) ? SelTrackId : ids[0];
        ids.Remove(primary);
        ids.Insert(0, primary);
        SetTrackSelection(ids);
        return true;
    }

    public bool CopySelectedTracks()
    {
        var ids = SelectedTrackIds();
        return CopyTracksToClipboard(ids);
    }

    public bool CutSelectedTracks() => CutTracks(SelectedTrackIds());

    /// <summary>Pastes the copied tracks after the last selected one (in its group), or at
    /// the end when nothing is selected.</summary>
    public bool PasteTracks()
    {
        var ids = SelectedTrackIds();
        return PasteTracksAfter(ids.Count > 0 ? ids[^1] : -1);
    }

    public bool DuplicateSelectedTracks() => DuplicateTracks(SelectedTrackIds());

    /// <summary>Delete over the headers: the selected rows, or the selected return (a return
    /// is only ever selected on its own, from the footer).</summary>
    public bool DeleteSelectedTracks()
    {
        var ids = SelectedTrackIds();
        if (ids.Count == 0 && _returns.Any(r => r.Id == SelTrackId)) ids.Add(SelTrackId);
        return DeleteTracks(ids);
    }

    private bool CutTracks(IReadOnlyList<int> ids)
    {
        if (!CopyTracksToClipboard(ids)) return false;
        return DeleteTracks(ids);
    }

    private bool PasteTracksAfter(int anchorTrackId)
    {
        if (_engine?.Tracks is not { HasClipboard: true } tracks) return false;
        var newIds = tracks.PasteAfter(anchorTrackId);
        if (newIds.Length == 0) return false;
        if (_clipboardHeights is { } heights) CarryHeights(heights, newIds);   // pasted rows keep their height
        Refresh();
        SelectNewTracks(newIds);
        AfterTrackEdit();
        return true;
    }

    private bool DuplicateTracks(IReadOnlyList<int> ids)
    {
        if (_engine?.Tracks is not { } tracks || ids.Count == 0) return false;
        var newIds = tracks.Duplicate(ids.ToArray()).Select(static track => track.Id).ToArray();
        if (newIds.Length == 0) return false;
        CarryHeightsFrom(ids, newIds);   // a duplicate keeps its source's height
        Refresh();
        SelectNewTracks(newIds);
        AfterTrackEdit();
        return true;
    }

    /// <summary>Deletes one track the way the header's Delete does (selection and refresh
    /// included) — the Devices panel's route for deleting a track with its instrument (specs/043).</summary>
    public bool DeleteTrack(int trackId) => DeleteTracks(new[] { trackId });

    private bool DeleteTracks(IReadOnlyList<int> ids)
    {
        if (_engine?.Tracks is not { } tracks || ids.Count == 0 || !tracks.Remove(ids.ToArray())) return false;
        Refresh();
        // Drop what went with them (a group takes its children); a surviving primary stays.
        bool Alive(int id) => _tracks.Any(t => t.Id == id) || _returns.Any(t => t.Id == id);
        if (!Alive(SelTrackId)) Select(-1, -1);
        else { _selTracks.RemoveWhere(id => !Alive(id)); UpdateHeaderSelection(); }
        AfterTrackEdit();
        return true;
    }

    // ---- "Add track" placement ---------------------------------------------
    /// <summary>Moves a freshly added (appended) track next to the row its context menu was
    /// opened on: right after a track, in that track's group; for a group, into it as its
    /// last child. No-op without an anchor row. Call inside the caller's undo group.</summary>
    internal void PlaceNewTrack(int newTrackId, int anchorTrackId)
    {
        if (anchorTrackId <= 0 || _engine?.Tracks is not { } tracks || tracks.FindById(newTrackId) is not { } track) return;
        var anchor = _tracks.FirstOrDefault(t => t.Id == anchorTrackId);
        if (anchor is null) return;   // a return / the master: new tracks stay at the end
        int parent = anchor.IsGroup ? anchor.Id : anchor.GroupId;
        int after = anchor.IsGroup ? LastDescendantOf(anchor.Id) : anchor.Id;
        if (parent >= 0 && tracks.FindById(parent) is { } group) tracks.TrySetGroup(track, group);
        // The new track is the last regular one, so every other index is unaffected by its
        // removal inside MoveTrack: after's index + 1 is the slot right behind it.
        int idx = RegularIndexOf(after);
        if (idx >= 0) tracks.TryMove(track, idx + 1);
    }

    // The group's last descendant in engine order (collapsed children included), or the
    // group itself when it's empty — the new child goes behind it to become the last one.
    private int LastDescendantOf(int groupId)
    {
        if (_engine?.Tracks is not { } tracks) return groupId;
        var parents = new Dictionary<int, int>();
        var order = new List<int>();
        int count = tracks.Count;
        for (int i = 0; i < count; i++)
        {
            if (!tracks.TryGetSnapshot(i, out var ti) || ti.Kind == TrackKind.Return) continue;
            parents[ti.Id] = ti.GroupId;
            order.Add(ti.Id);
        }
        bool Inside(int id)
        {
            for (int a = parents.GetValueOrDefault(id, -1), hops = 0; a >= 0 && hops < 64; hops++)
            {
                if (a == groupId) return true;
                a = parents.GetValueOrDefault(a, -1);
            }
            return false;
        }
        int last = groupId;
        foreach (var id in order) if (Inside(id)) last = id;
        return last;
    }

    // ---- multi-track context menu ------------------------------------------
    private void ShowTracksMenu(Control anchor, List<int> ids) => BuildTracksMenu(ids)?.ShowAt(anchor, showAtPointer: true);

    internal MenuFlyout? BuildTracksMenu(List<int> ids)
    {
        if (_engine?.Tracks is not { } tracks) return null;
        var flyout = new MenuFlyout();
        flyout.FlyoutPresenterClasses.Add("rows");
        MenuKit.AddGroups(flyout.Items,
            new Control[] { MenuKit.Header(Loc.F("arrangement.tracks.tracks", ids.Count), null, "") },
            new Control[] { TrackColourRow(ids), TrackHeightRow(ids) },
            new[] { Activity.MenuItem(ids) }.Concat(TrackMix.SoloSafeItem(tracks, ids, TrackKeys.Follow)),
            FreezeTracksMenuItems?.Invoke(ids),
            new Control[] { MenuKit.Item(Loc.T("arrangement.group_tracks"), GlyphKind.Folder, () => GroupTracks(-1), MenuKit.GroupKey) },
            MenuKit.ClipboardGroup(() => CopyTracksToClipboard(ids), () => CutTracks(ids),
                () => PasteTracksAfter(ids[^1]), () => DuplicateTracks(ids), tracks.HasClipboard),
            new Control[] { MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, () => DeleteTracks(ids), MenuKit.DeleteKey) });
        return flyout;
    }

    // ---- shared track-menu rows (spec 034) ----------------------------------

    // "Audio · 3": the track's kind and its position in the list, for the menu header.
    private string TrackBadge(int trackId)
    {
        int pos = _tracks.FindIndex(v => v.Id == trackId);
        var vm = pos >= 0 ? _tracks[pos] : null;
        string kind = vm is null ? Loc.T("common.track") : vm.IsGroup ? Loc.T("common.group") : vm.IsReturn ? Loc.T("common.return") : vm.IsInstrument ? Loc.T("common.instrument") : Loc.T("common.audio");
        return pos >= 0 ? $"{kind} · {pos + 1}" : kind;
    }

    // The colour grid for one or more tracks: the stored colour is ringed (Auto when none is
    // stored; nothing when a selection disagrees). A pick is one undo step for all of them.
    private MenuItem TrackColourRow(IReadOnlyList<int> ids)
    {
        var stored = ids.Select(id => _engine?.Tracks.FindById(id)?.ColorIndex ?? -1).Distinct().ToList();
        int current = stored.Count == 1 ? stored[0] : int.MinValue;
        return MenuKit.ColourGrid(current, ci => SetTrackColours(ids, ci));
    }

    internal void SetTrackColours(IReadOnlyList<int> ids, int colorIndex)
    {
        if (_engine is not { } engine) return;
        engine.History.BeginGroup();
        try
        {
            foreach (var id in ids)
                if (engine.Tracks.FindById(id) is { } track) track.ColorIndex = colorIndex;
        }
        finally { engine.History.EndGroup(); }
        Refresh(); SessionChanged?.Invoke();
    }

    // ---- the track inspector's view of a track (specs/060) -------------------------------

    /// <summary>Redraws the headers and the Session grid after an edit made outside them.</summary>
    internal void RefreshAfterTrackEdit() { Refresh(); SessionChanged?.Invoke(); }

    internal double TrackRowHeight(int trackId) => StoredRowHeight(trackId);

    /// <summary>An audio track's record-input choices in picker order (hardware, Master, the
    /// other tracks, the returns), with their menu labels.</summary>
    internal List<(RecordInputPick Pick, string Label)> RecordInputChoices(int trackId)
    {
        var list = RecordInputPick.HardwareEntries(_engine?.Audio, _engine?.Tracks, trackId, probe: true).Select(h => (h.Pick, h.Label)).ToList();
        list.Add((RecordInputPick.Track(-1), Loc.T("common.master")));
        foreach (var v in _tracks)
            if (v.Id != trackId) list.Add((RecordInputPick.Track(v.Id), v.Name.Length > 0 ? v.Name : Loc.F("common.track_n", v.Id)));
        foreach (var v in _returns)
            list.Add((RecordInputPick.Track(v.Id), v.Name.Length > 0 ? v.Name : Loc.F("common.return_n", v.Id)));
        return list;
    }

    /// <summary>The instrument tracks another instrument track can take its MIDI from.</summary>
    internal List<(int Id, string Name)> MidiSourceChoices(int trackId)
        => _tracks.Where(v => v.Id != trackId && v.IsInstrument)
                  .Select(v => (v.Id, v.Name.Length > 0 ? v.Name : Loc.F("common.track_n", v.Id))).ToList();

    // Compact / Standard / Large for one or more tracks (the chosen key when they all sit on
    // that preset); Option / Alt applies the height to every track.
    private MenuItem TrackHeightRow(IReadOnlyList<int> ids)
    {
        (string, double)[] presets = { (Loc.T("common.compact"), CompactRowHeight), (Loc.T("arrangement.tracks.standard"), StandardRowHeight), (Loc.T("arrangement.tracks.large"), LargeRowHeight) };
        double? chosen = presets.Select(p => p.Item2)
            .Where(h => ids.Count > 0 && ids.All(id => Math.Abs(StoredRowHeight(id) - h) < 0.5))
            .Select(h => (double?)h).FirstOrDefault();
        return MenuKit.Segments(Loc.T("arrangement.tracks.height"), presets, chosen, (h, all) =>
        {
            if (all) SetAllTrackHeights(h); else SetTrackHeights(ids, h);
        });
    }

    // Compact / Standard / Large for a footer row (specs/045): the right-clicked return — or the
    // selected returns it belongs to — or the master. Never "all tracks", so Alt/Option is ignored.
    private MenuItem FooterHeightRow(int footerRow)
    {
        (string, double)[] presets = { (Loc.T("common.compact"), CompactRowHeight), (Loc.T("arrangement.tracks.standard"), StandardRowHeight), (Loc.T("arrangement.tracks.large"), LargeRowHeight) };
        var (returns, master) = FooterResizeTargets(footerRow);
        var current = returns.Select(StoredRowHeight).Concat(master ? new[] { _masterHeight } : Array.Empty<double>()).ToList();
        double? chosen = presets.Select(p => p.Item2)
            .Where(h => current.Count > 0 && current.All(c => Math.Abs(c - h) < 0.5))
            .Select(h => (double?)h).FirstOrDefault();
        return MenuKit.Segments(Loc.T("arrangement.tracks.height"), presets, chosen, (h, _) => SetFooterHeights(returns, master, h));
    }

    // "Recent" instruments under Add track (spec 034 US5): the host (MainWindow) builds the
    // items from the recent-instruments list; each adds a track after the anchor.
    public Func<int, IReadOnlyList<MenuItem>>? RecentInstrumentItems;

    private void AddRecentInstruments(MenuItem addTrack, int anchorTrackId)
        => MenuKit.AddRecent(addTrack, RecentInstrumentItems?.Invoke(anchorTrackId));
}
