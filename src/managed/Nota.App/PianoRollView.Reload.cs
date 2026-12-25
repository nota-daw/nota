// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Presentation.Piano;

namespace Nota.App;

// A reload under the pointer (#1247). A gesture in the grid keeps note indices and the notes of
// the press, and a reload (a recording take, an undo, another edit) replaces and renumbers them.
public sealed partial class PianoRollView
{
    private sealed partial class NoteGrid
    {
        /// <summary>A gesture taken off the notes for the length of a reload.</summary>
        internal sealed record LiveEdit(HeldNotes? Swept, NotePress.Lifted? Drag, OpenClip[] Clips, double Origin);

        // The notes Erase or Mute touched so far, or the selection a box adds to.
        private HashSet<int>? Swept => _drag switch
        {
            Mode.Erase => _erasing, Mode.MuteSweep => _muting, Mode.Marquee => _selBase, _ => null,
        };

        private bool HoldsNotes => HasValueDrag || _drag is Mode.Move or Mode.Resize or Mode.ResizeLeft or Mode.Place;

        internal LiveEdit? BeforeReload(bool recordingRefresh)
        {
            if (HasValueDrag && !(recordingRefresh && _o._loadedOrigin == _o._set.Origin)) DiscardNotePreview();
            if (Swept is null && !HoldsNotes && _drag != Mode.Stroke) return null;
            return new LiveEdit(Swept is { } swept ? _o.Hold(swept) : null,
                HoldsNotes ? _press.Lift(_orig.Keys.Concat(_chordTones.Select(t => t.Index)), _o._notes, _o._owner, _o.KeyOf) : null,
                _o._loadedClips, _o._loadedOrigin);
        }

        internal void NotesReloaded(LiveEdit? edit)
        {
            if (edit is null) return;
            int SlotNow(int slot) => _o._set.IndexOf(edit.Clips[slot].TrackId, edit.Clips[slot].ClipIndex);
            double shift = edit.Origin - _o._set.Origin;
            if (edit.Drag is { } drag) DragReloaded(edit, drag, SlotNow, shift);
            else if (edit.Swept is { } held) SweepReloaded(held);
            else StrokeReloaded(SlotNow(_strokeSlot), shift);
        }

        // The sweep goes on with the notes it touched, or ends when one of them is gone.
        private void SweepReloaded(HeldNotes held)
        {
            var now = held.Find(_o._notes.Count, _o.KeyOf);
            var swept = Swept!;
            swept.Clear();
            if (now is not null) swept.UnionWith(now.Values);
            else if (_drag != Mode.Marquee) { CancelActiveDrag(); return; }
            _eraseLast = _muteLast = GridPoint(_lastGrid);
        }

        // The stroke's notes are not in the clip before the release: draw them over the new notes.
        private void StrokeReloaded(int slot, double shift)
        {
            _press.Take(_o._notes, _o._owner);
            if (!_o._set.IsEditable(slot)) { CancelActiveDrag(); return; }
            _strokeSlot = slot;
            for (int i = 0; i < _strokePath.Count; i++) _strokePath[i] = (_strokePath[i].Beat + shift, _strokePath[i].Pitch);
            RebuildStroke();
        }

        // A velocity, stretch or Draw drag carries on over a take. A Move, Resize or Place drag does
        // when the number of notes is the same (#617); else the next pointer event drops it.
        private void DragReloaded(LiveEdit edit, NotePress.Lifted drag, Func<int, int> slotNow, double shift)
        {
            int pressCount = _press.Notes.Count;
            var now = _drawPlaced && !_liveStarted ? AddDrawn(drag, slotNow)
                : _press.Rebase(drag, _o._notes, _o._owner, _o.KeyOf, slotNow, shift);
            if (now is null || HasValueDrag && !ClipsHold(edit, slotNow))
            {
                // The held note is gone: the drag ends here, over the notes as they were loaded.
                _chordTones.Clear();
                _drawPlaced = _liveStarted = false;
                DiscardNotePreview();
                return;
            }
            HeldNotes.Renumber(_orig, now);
            foreach (var (i, n) in _orig.ToArray()) _orig[i] = (n.start + shift, n.pitch, n.len, slotNow(n.owner));
            for (int i = 0; i < _chordTones.Count; i++) _chordTones[i] = (now[_chordTones[i].Index], _chordTones[i].Offset);
            _primary = now[_primary];
            if (!HasValueDrag && !_drawPlaced)
            {
                _dragTargets.Reloaded(true, _o._notes.Count, pressCount);
                if (_o._notes.Count != pressCount) return;
            }
            foreach (var (old, (note, owner)) in drag.Preview)
            {
                _o._notes[now[old]] = note with { StartBeat = note.StartBeat + shift };
                _o._owner[now[old]] = slotNow(owner);
                _o._selection.Add(now[old]);
            }
        }

        // The engine has not heard of a note Draw just placed: it goes on top of the loaded ones.
        private Dictionary<int, int>? AddDrawn(NotePress.Lifted drag, Func<int, int> slotNow)
        {
            _press.Take(_o._notes, _o._owner);
            if (drag.Preview.Values.Any(n => !_o._set.IsEditable(slotNow(n.Owner)))) return null;
            var now = new Dictionary<int, int>();
            foreach (var (old, (note, owner)) in drag.Preview.OrderBy(n => n.Key))
            {
                now[old] = _o._notes.Count;
                _o.AddNote(note, slotNow(owner));
            }
            return now;
        }

        private bool ClipsHold(LiveEdit edit, Func<int, int> slotNow) => _orig.Values.All(n =>
        {
            var (was, slot) = (edit.Clips[n.owner], slotNow(n.owner));
            return _o._set.IsEditable(slot) && _o._set.Clips[slot].StartBeat == was.StartBeat
                && (_drag != Mode.Stretch || _o._set.Clips[slot].LengthBeats >= was.LengthBeats);
        });
    }
}
