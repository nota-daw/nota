# Arrangement track zoom, duplication and linked looping

**Feature branch** — `feat/arrangement-linked-workflow-1162`
**Created** — 2026-12-03
**Status** — Draft
**Input** — [Approved issue #1162](https://github.com/nota-daw/nota/issues/1162)

## User scenarios and testing

### P0 — Zoom track heights where I am editing

As an Arranger user, I can scroll up or down with Ctrl+Alt held to zoom vertically while keeping the track under the pointer anchored. With tracks of different heights in view, the gesture scales them proportionally within height limits. It leaves the time zoom, time scroll and playhead in place. Over a track header the gesture changes just that track. Elsewhere in Arrangement, including the ruler and empty space, it scales all tracks. Ctrl+wheel continues to zoom the timeline.

### P0 — Duplicate a clip or a block by dragging

As an Arranger user, I can Ctrl-drag audio or MIDI clip bodies to place independent copies, or Ctrl+Shift-drag to place linked copies. With selected clips on multiple tracks, the preview preserves their relative times and tracks. Dropping on compatible tracks creates copies under one undo step. A linked audio or MIDI source edit is visible and audible in every instance. An independent copy retains its own content after an original or linked source is edited.

### P0 — Loop a clip and make one repeat unique

As an Arranger user, I can drag an audio or MIDI clip's bottom-right corner to add linked repeats or shorten them. Dragging to a non-integral multiple creates a partial final repeat. The top-right audio release gesture and the standard trim gesture between the corner handles each retain their own hit area. I can double-click a repeat to edit the shared source, then use Make Unique on one occurrence and edit it independently without changing the neighboring repeats.

### P1 — Edit playback within linked regions

As an Arranger user, I can set independent loop endpoints and an offset, slip the offset from the clip body, and use the context menu to select, consolidate, or unlink related instances. A three-beat pattern can repeat across four bars. Each linked instance can keep its own playback properties. Audio repeats can use an adjustable crossfade while keeping the original source intact.

### Edge cases

- At collapsed track heights and low horizontal zoom, resize, release and repeat hit areas must stay distinguishable. Standard trim remains available when a clip has no room for non-overlapping corner handles.
- Plain modifier clicks retain their existing selection gestures. Hold Alt from the initial clip-body press for slip mode. A normal move started without Alt still accepts Alt during the drag to bypass snapping.
- Invalid destinations and canceled drags leave the project unchanged. A multitrack selection succeeds as a whole or leaves the project unchanged.
- A partial repeat and notes held across repeat boundaries obey the same playback and note-off rules during continuous playback, seek, tempo changes, stop and export.
- Existing projects open with their previous clip content, timing, settings and shapes intact.

## Requirements

- **FR-001** — Ctrl+Alt+wheel over a track header resizes only that track. Anywhere else in Arrangement it scales all track heights smoothly and proportionally before applying current bounds. Up enlarges, down shrinks. The track at the gesture origin remains anchored wherever the scroll bounds allow it. Time zoom, time scroll and playback position remain stable.
- **FR-002** — Ctrl-drag on a clip body previews an independent copy. Ctrl+Shift-drag previews linked copies. Both support audio and MIDI, multiple selected clips, compatible destination tracks, existing snap rules and unchanged relative timing and track positions. A standalone Ctrl-click still toggles selection.
- **FR-003** — An independent duplicate preserves the original's clip properties and has isolated content edits. A linked duplicate shares source edits with other instances and keeps independent placement and playback properties.
- **FR-004** — The bottom-right corner is the sole drag handle for linked loops. Drag right to extend and left to shorten. The top-right audio release handle and the right edge between handles retain release and trim. Hover reveals the loop affordance and cursor. The drag shows repeat count and total duration.
- **FR-005** — Audio and MIDI repeat non-destructively. Show repeat boundaries, the partial final repeat and a link indicator in Nota's themes. Allow snapping to straight, dotted, triplet or custom subdivisions and allow free placement. Double-clicking a repeat opens the shared content for editing.
- **FR-006** — Make Unique works on a whole clip or an individual repetition while preserving playback, position and duration, including partial repetitions.
- **FR-007** — P1 separates the source loop range from the arrangement duration. Users can set arbitrary loop endpoints, derive a loop from a MIDI note selection or an audio time range, and set an exact repeat count. Changing arrangement length preserves the loop period.
- **FR-008** — P1 uses Alt-drag at the clip body to slip its playback offset and wrap inside the loop range, with live preview and snap or free adjustment. Reset Loop Offset restores the start. Slipping preserves arrangement position and duration.
- **FR-009** — P1 offers Make All Unique, Select All Linked Clips and Consolidate Loops. The highlighted or selected instances and the consolidated result preserve the requested scope and playback.
- **FR-010** — P1 permits per-instance transpose, velocity scale, offset, duration and mute for MIDI, and gain, pitch, offset, duration, fades and mute for audio. Source edits propagate across the group while these properties stay local.
- **FR-011** — P1 allows adjustable audio crossfades at loop boundaries, including offsets and partial repetitions, without rendering over or duplicating the source audio.
- **FR-012** — All content edits support undo and redo and survive save and reopen. Audio plays sample accurately, MIDI events remain ordered, and note-off handling prevents stuck notes. Tempo and meter changes retain musical placement. Editing large arrangements remains responsive and realtime playback keeps its existing performance.
- **FR-013** — New gestures and modified hit areas are represented in the Arrangement shortcut reference, with platform-appropriate modifiers. Existing gestures remain available outside the new hit areas and when their existing modifier sequence is used.

### Key entities

- **Shared clip content** — Identity, source duration, and MIDI notes and events or underlying audio with its source edits.
- **Clip instance** — Reference to shared or unique content, destination track, arrangement position, duration, loop bounds and playback offset, plus instance-level properties.
- **Loop occurrence** — An arrangement subrange associated with a source interval. An occurrence can be partial and can become an independent clip.

### Assumptions

- P0 is the first delivery boundary. P1 depends on the same source and instance relationship.
- Ctrl denotes the Arrangement primary modifier where macOS already uses Command. Ctrl+Alt+wheel names the vertical zoom gesture on Windows and Linux, with the corresponding primary modifier and Option on macOS.
- Arrangement editing preserves existing overlap behavior. An invalid track destination cancels the placement of the whole selection.

## Success criteria

- One gesture previews and places an audio-and-MIDI block of independent or linked copies, retaining pairwise arrangement times and track offsets.
- At three track heights and two time zoom levels, each corner handle and the intervening trim area start the intended operation.
- A three-beat MIDI source and a short audio source each repeat over a region containing a partial last repeat, preserving correct playback after a tempo change, save/reopen, undo and redo.
- Editing one source updates all linked occurrences. A made-unique occurrence can diverge without changing adjacent repetitions.
- On the same machine and buffer settings, an equivalent large arrangement of linked repeats preserves interactive editing and introduces no underruns compared with the existing manually duplicated arrangement.
