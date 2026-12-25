// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Per-note articulations in the piano roll (specs/085, US2): right-click a note → Articulation →
// one of the track's map. The choice goes on every selected note of that track (a chord, a
// phrase, overlapping notes — each keeps its own id) as one undo step. Notes of reference clips
// and of other tracks in a multi-track editor are left alone. Clear sets the note back to none,
// which plays as the map's default.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Nota.Application.Articulations;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation.Piano;

namespace Nota.App;

public sealed partial class PianoRollView
{
    /// <summary>The articulation map of a track, or null when it has none. Set by the host.</summary>
    public Func<int, ArticulationMap?>? ArticulationMapOf { get; set; }

    // ---- note colour by articulation (US4, FR-015) ------------------------------------------

    /// <summary>Notes take their articulation's colour instead of the track's. App-wide, like
    /// <see cref="AuditionEnabled"/>: seeded from and saved to Settings by the host; off by default.</summary>
    public static bool NoteColorByArticulation { get; set; }
    /// <summary>Fired when a clip editor's colour chip flips <see cref="NoteColorByArticulation"/>.</summary>
    public static event Action? NoteColorModeChanged;
    public static void SetNoteColorByArticulation(bool on)
    {
        if (NoteColorByArticulation == on) return;
        NoteColorByArticulation = on;
        NoteColorModeChanged?.Invoke();
    }

    // Follow the switch while on screen only: a roll is rebuilt for every clip, so a lasting
    // subscription would leak (as the keys column does with the label mode).
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        NoteColorModeChanged += Invalidate;
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        NoteColorModeChanged -= Invalidate;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Note i's articulation colour (its own, or the default it plays as), or null for the
    /// track colour — no map, or an id the map doesn't hold (enabled) any more.</summary>
    private Avalonia.Media.Color? ArticulationColourOf(int i)
    {
        if (i < 0 || i >= _notes.Count) return null;
        var shown = ArticulationColours.Shown(CachedArticulationMap(TrackOfSlot(_owner[i])), _notes[i].ArticulationId);
        return shown is null ? null : ArticulationImportPreview.ColourOf(shown);
    }

    // Drawing reads the map on every frame; reading and parsing it each time would cost a frame's
    // worth of work. A track's map is fetched at most twice a second, and again at once after this
    // roll changes it. An undo or another view changing it shows within that half second.
    private readonly Dictionary<int, (long At, ArticulationMap? Map)> _artMaps = new();
    private const long ArtMapRefreshMs = 500;

    internal ArticulationMap? CachedArticulationMap(int track)
    {
        if (ArticulationMapOf is null || track <= 0) return null;
        long now = Environment.TickCount64;
        if (_artMaps.TryGetValue(track, out var c) && now - c.At < ArtMapRefreshMs) return c.Map;
        var map = ArticulationMapOf(track);
        _artMaps[track] = (now, map);
        return map;
    }

    /// <summary>FR-014: a note whose articulation the track's map doesn't hold (deleted, or
    /// disabled). It plays as the map's default; the roll marks it.</summary>
    internal bool HasMissingArticulation(int i)
    {
        if (i < 0 || i >= _notes.Count || _notes[i].ArticulationId <= 0) return false;
        var map = CachedArticulationMap(TrackOfSlot(_owner[i]));
        return map is not null && map.Find(_notes[i].ArticulationId) is not { Enabled: true };
    }

    internal static class ArticulationSelection
    {
        internal static List<int> Targets(PianoRollView roll, int track)
            => roll._gridControl.Dragging ? new() : roll._selection.Where(i => i >= 0 && i < roll._notes.Count &&
                !roll.IsLocked(i) && !roll.IsHiddenGhost(i) && roll.TrackOfSlot(roll._owner[i]) == track).OrderBy(i => i).ToList();

        internal static (int Count, int Articulation, int Revision) Read(PianoRollView roll, int track)
        {
            var targets = Targets(roll, track);
            if (targets.Count == 0) return default;
            var hash = new HashCode();
            hash.Add(roll);
            hash.Add(roll._set);
            int current = roll._notes[targets[0]].ArticulationId;
            foreach (int i in targets)
            {
                hash.Add(i);
                hash.Add(roll._owner[i]);
                hash.Add(roll._notes[i] with { ArticulationId = 0 });
                if (roll._notes[i].ArticulationId != current) current = -1;
            }
            return (targets.Count, current, hash.ToHashCode());
        }
    }

    /// <summary>The notes a menu opened on <paramref name="hit"/> would change: the selection's
    /// notes on the same track as the hit, in editable clips.</summary>
    internal List<int> ArticulationTargets(int hit)
    {
        int track = TrackOfSlot(_owner[hit]);
        var picked = _selection.Contains(hit) ? _selection.ToList() : new List<int> { hit };
        return picked.Where(i => i >= 0 && i < _notes.Count && !IsLocked(i) && TrackOfSlot(_owner[i]) == track).OrderBy(i => i).ToList();
    }

    /// <summary>Sets the articulation of <paramref name="targets"/> to <paramref name="id"/> (0 = none)
    /// as one undo step. False when nothing changed.</summary>
    internal bool SetArticulation(IReadOnlyList<int> targets, int id)
    {
        bool changed = false;
        foreach (int i in targets)
        {
            if (_notes[i].ArticulationId == id) continue;
            var n = _notes[i];   // copy the note: its expression and everything else travel with it
            n = n with { ArticulationId = Math.Max(0, id) };
            _notes[i] = n;
            changed = true;
        }
        if (!changed) return false;
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
        return true;
    }

    // The note as it was loaded: the host updates the clip set in place before it reloads the notes.
    private NoteIdentity KeyOf(int i) => KeyOf(_notes[i], _owner[i]);

    private NoteIdentity KeyOf(MidiNote note, int owner)
    {
        var clip = _loadedClips[owner];
        var (track, index) = clip.TrackId >= 0 ? (clip.TrackId, clip.ClipIndex) : _loadedKey;   // a Session slot has no track
        return NoteIdentity.Of(track, index, _loadedOrigin, note);
    }

    private HeldNotes Hold(IEnumerable<int> notes) => new(notes, KeyOf);

    /// <summary>Where the notes a menu was opened on are now; null when one of them is gone, was
    /// changed meanwhile or can no longer be edited.</summary>
    private int[]? StillHeld(HeldNotes held)
        => held.Find(_notes.Count, KeyOf) is { } now && !now.Values.Any(IsLocked) ? now.Values.Order().ToArray() : null;

    internal void ShowArticulationMenu(Control anchor, int hit, double splitBeat)
    {
        if (hit < 0 || hit >= _notes.Count) return;
        var targets = ArticulationTargets(hit);
        _artMaps.Remove(TrackOfSlot(_owner[hit]));   // the menu shows the map as it is now
        var map = CachedArticulationMap(TrackOfSlot(_owner[hit]));
        // The notes can be reloaded while the menu is open: a choice finds them again.
        var held = Hold(targets);
        var clicked = Hold(new[] { hit });
        double splitAt = Origin + splitBeat;
        var flyout = new MenuFlyout();
        bool mute = Nota.Application.Editing.EditTools.NoteMute.Target(targets.Select(i => _notes[i].IsMuted));
        flyout.Items.Add(MenuKit.Item(mute ? Loc.T("piano_roll.mute_notes") : Loc.T("piano_roll.unmute_notes"),
            click: () => { if (StillHeld(held) is { } now) SetMute(now, mute); }, enabled: targets.Count > 0));
        var join = JoinCandidates();
        flyout.Items.Add(MenuKit.Item(Loc.T("piano_roll.split_note"), click: () => { if (StillHeld(clicked) is { } now) SplitNotes(now, splitAt - Origin); },
            enabled: CanSplit(hit, splitBeat)));
        flyout.Items.Add(MenuKit.Item(Loc.T("piano_roll.join_notes"), click: () => JoinNotes(),
            enabled: join.Length > 1, gesture: MenuKit.Bound("roll.joinNotes")));
        flyout.Items.Add(new Separator());
        if (map is null || targets.Count == 0)
        {
            flyout.Items.Add(MenuKit.Item(map is null ? Loc.T("articulations.menu.no_map") : Loc.T("articulations.menu.locked"), enabled: false));
            flyout.ShowAt(anchor, showAtPointer: true);
            return;
        }

        var ids = targets.Select(i => _notes[i].ArticulationId).Distinct().ToList();
        string current = ids.Count > 1 ? Loc.T("articulations.menu.mixed") : Label(map, ids[0]);
        var sub = MenuKit.ValueItem(Loc.T("articulations.menu.articulation"), null, current);
        foreach (var a in map.Articulations.Where(a => a.Enabled))
        {
            int id = a.Id;
            var mi = MenuKit.Item(a.Name, click: () => { if (StillHeld(held) is { } now) SetArticulation(now, id); });
            mi.ToggleType = MenuItemToggleType.Radio;
            mi.IsChecked = ids.Count == 1 && ids[0] == id;
            MenuKit.SetTrailing(mi, MenuKit.Swatch(ArticulationImportPreview.Swatch(a)));
            sub.Items.Add(mi);
        }
        sub.Items.Add(new Separator());
        // Notes whose id is gone from the map (or disabled) play the default: say so (FR-014).
        bool missing = ids.Any(i => i > 0 && map.Find(i) is not { Enabled: true });
        sub.Items.Add(MenuKit.Item(missing ? Loc.T("articulations.menu.clear_missing") : Loc.T("articulations.menu.clear"),
            click: () => { if (StillHeld(held) is { } now) SetArticulation(now, 0); }, enabled: ids.Any(i => i != 0)));
        flyout.Items.Add(sub);
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    private void SetMute(IReadOnlyList<int> targets, bool mute)
    {
        foreach (int i in targets)
        {
            var note = _notes[i];
            note = note with { IsMuted = mute };
            _notes[i] = note;
        }
        CommitNotes();
        Invalidate();
        Changed?.Invoke();
    }

    private bool CanSplit(int hit, double beat)
    {
        if (hit < 0 || hit >= _notes.Count || IsLocked(hit)) return false;
        var note = _notes[hit];
        return beat - note.StartBeat >= 1.0 / 1024 && note.StartBeat + note.LengthBeats - beat >= 1.0 / 1024
            && (note.ExpressionId == 0 || (CreateExpression is not null && ExprOf(note.ExpressionId).Length > 0));
    }

    private void SplitSelectionAtPlayhead()
    {
        if (_playheadBeat >= 0) SplitNotes(_selection.ToArray(), _playheadBeat);
    }

    private void SplitNotes(IReadOnlyList<int> targets, double beat)
    {
        bool changed = false;
        foreach (int hit in targets)
        {
            if (!TrySplitNote(hit, beat)) continue;
            if (!changed) _selection.Clear();
            _selection.Add(hit);
            _selection.Add(_notes.Count - 1);
            changed = true;
        }
        if (!changed) return;
        _placementPending = false;
        CommitNotes();
        Invalidate();
        Changed?.Invoke();
    }

    private bool TrySplitNote(int hit, double beat)
    {
        if (!CanSplit(hit, beat)) return false;
        var left = _notes[hit];
        var right = left;
        double cut = beat - left.StartBeat;
        right = right with { StartBeat = beat };
        right = right with { LengthBeats = right.LengthBeats - (cut) };
        left = left with { LengthBeats = cut };
        if (!SplitExpression(ref left, ref right, (float)cut)) return false;
        _notes[hit] = left;
        AddNote(right, _owner[hit]);
        return true;
    }

    private int[] JoinCandidates()
    {
        int[] picked = _selection.Where(i => i >= 0 && i < _notes.Count && !IsLocked(i))
            .OrderBy(i => _notes[i].StartBeat).ThenBy(i => i).ToArray();
        if (picked.Length < 2 || picked.Length != _selection.Count) return Array.Empty<int>();
        var first = _notes[picked[0]];
        int owner = _owner[picked[0]];
        double end = first.StartBeat + first.LengthBeats;
        foreach (int i in picked)
        {
            var note = _notes[i];
            if (_owner[i] != owner || note.Pitch != first.Pitch || note.Velocity != first.Velocity
                || note.ArticulationId != first.ArticulationId || note.IsMuted != first.IsMuted || note.ExpressionId != 0 || note.StartBeat > end + 1e-8)
                return Array.Empty<int>();
            end = Math.Max(end, note.StartBeat + note.LengthBeats);
        }
        return picked;
    }

    private void JoinNotes()
    {
        var picked = JoinCandidates();
        if (picked.Length == 0) return;
        int first = picked[0];
        var note = _notes[first];
        note = note with { LengthBeats = picked.Max(i => _notes[i].StartBeat + _notes[i].LengthBeats) - note.StartBeat };
        _notes[first] = note;
        int remainingIndex = first - picked.Skip(1).Count(i => i < first);
        foreach (int i in picked.Skip(1).OrderByDescending(i => i)) RemoveNoteAt(i);
        _selection.Clear();
        _selection.Add(remainingIndex);
        _placementPending = false;
        CommitNotes();
        Invalidate();
        Changed?.Invoke();
    }

    /// <summary>How a note's articulation reads: its name; none → the default's ("Default · Long");
    /// an id the map doesn't hold (any more) → "Missing".</summary>
    internal static string Label(ArticulationMap map, int id)
    {
        if (id > 0) return map.Find(id) is { Enabled: true } a ? a.Name : Loc.T("articulations.menu.missing");
        return map.DefaultArticulationId is int d && map.Find(d) is { Enabled: true } def
            ? Loc.F("articulations.menu.default_named", def.Name)
            : Loc.T("articulations.menu.default");
    }
}
