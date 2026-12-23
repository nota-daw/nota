<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Articulation map editor
[Issue #1266](https://github.com/nota-daw/nota/issues/1266) · 2026-12-14

## User Scenarios & Testing
### US1 — Edit one articulation (P1)
A composer selects a string technique and edits its switches. Given a keyswitch followed by a controller, the editor shows the send order, channel, key, velocity, controller and value. Moving the controller above the keyswitch updates both positions. Adding or removing a message preserves all other values.

### US2 — Navigate a library (P2)
With unsaved edits, hide and restore the map library. The same articulation remains selected with edits intact. Switching maps still asks before discarding work.

### US3 — Check timing (P2)
With a selected track, edit note offset and trigger lead independently. The effective note offset reflects only the track and articulation offsets. Save, revert, export and assignment follow existing rules.

### Edge Cases
No maps, empty map, no actions, long names, 760 × 440 window, many messages and a missing track.

## Requirements
### Functional Requirements
- FR1. Give the selected articulation the largest pane. Make map browsing collapsible and expose map metadata separately from articulation names.
- FR2. Label MIDI fields according to type and number messages in send order. Support every existing message kind, channel and edit operation.
- FR3. Keep colour, trigger, group, enabled, default, timing, validation and library operations accessible. Preserve project assignment and unsaved-change protection.
- FR4. Support all four themes with visible feedback, keyboard access and scrolling at minimum size.

- FR5. Use the approved rounded cards and selected rows. Show floating help on hover or keyboard focus. Preview the keyswitch pitch and velocity on a keyboard without sending MIDI.

### Key Entities
Map, selected articulation and ordered messages retain their existing identities.

## Success Criteria
### Measurable Outcomes
At the default size the editor occupies over half the width and at least two messages fit without scrolling. One click hides or restores the library. No data changes on resize. A map with all five action kinds survives a save and reopen cycle.

## Assumptions
Use existing mappings, MIDI semantics and file formats.

## Clarifications
The requester prioritizes one articulation and a larger MIDI action editor over batch editing or library organization.

The approved OpenPencil design includes rounded outer corners (10 px in the mockup, 9 px with Nota’s standard card token), 8 px gaps, a compact palette, a keyboard preview and a persistent footer.
The requester chose neutral selection shading and a thin marker in place of orange highlights. Keep the palette and note colours available.
