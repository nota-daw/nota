<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Feature Specification: MIDI Map tab redesign

**Feature Branch**: `feat/1495-midi-map-redesign`

**Created**: 2026-12-26

**Status**: Draft

**Issue**: [#1495](https://github.com/nota-daw/nota/issues/1495)

**Mockup**: [`mockup.html`](mockup.html) — the tab beside today's, in four themes and three
browser widths: typical, crowded, empty, hover, dragging a range, typing a value, and the room
kept for later requests. Agreed on 2026-12-26.

**Input**: Redesign the MIDI Map browser tab following the agreed mockup. Only this tab: the
other browser tabs (#1494) and new functions (#722, #837, #742, #860) are out of scope.

## Nota Context

**Feature area**: UI, in the managed app. The engine, the C ABI and the project format do not
change.

**Docs**: [`DESIGN.md`](../../DESIGN.md), [`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`FEATURES.md`](../../FEATURES.md).

**Today**: a flat list of bordered cards in the order the mappings were learned. Names carry no
track or device, so two "Cutoff" mappings look the same. At the browser's minimum width, Max and
Invert are cut off.

## User Scenarios & Testing

### User Story 1 - See what is mapped to what (Priority: P1)

A musician with many mappings opens the tab and finds which control moves which target.

**Why this priority**: this is the tab's purpose, and what the issue asks for first.

**Independent Test**: open a project with CC, note, gamepad and Nota Remote mappings on several
tracks, and name the source and target of each from the tab alone.

**Acceptance Scenarios**:

1. **Given** mappings on two tracks, the transport and the Session, **When** the tab opens,
   **Then** they appear under "Transport and master", one heading per track with its colour and
   name, and "Session"; each heading shows its count.
2. **Given** a mapping to a device parameter, **When** its row is read, **Then** the source (type
   icon, control, channel if it has one) comes first, then the parameter, then its device.
3. **Given** two "Cutoff" mappings on different tracks, **When** the tab is read, **Then** their
   headings tell them apart.
4. **Given** a mapping to an on/off target such as Mute, **When** it is shown, **Then** it takes
   one line, with no range and no Invert.

---

### User Story 2 - Adjust a mapping (Priority: P1)

The musician narrows a knob's effect to part of a parameter's range, reverses it, or removes the
mapping, without leaving the tab.

**Why this priority**: every function the tab has today must stay available.

**Independent Test**: change Min, Max and Invert on one mapping, move its control and check the
target's movement; save, reopen and check the values; delete the mapping.

**Acceptance Scenarios**:

1. **Given** a range of 0–100 %, **When** its right end is dragged to 60 %, **Then** the bar and
   Max follow the drag, and full travel of the control now reaches 60 %.
2. **Given** a value beside the bar, **When** it is dragged, or double-clicked and typed, **Then**
   the range takes the new value.
3. **Given** a range of 20–85 %, **When** Invert is turned on, **Then** the slope in the bar turns
   around, the two values stay, and full travel reaches 20 %.
4. **Given** any mapping, **When** its delete button is clicked, **Then** it is removed at once and
   its control no longer moves the target.

---

### User Story 3 - Work in a narrow browser (Priority: P2)

On a small screen the browser is narrow, and the tab stays readable and usable.

**Why this priority**: the issue names it, and today's tab loses controls there.

**Independent Test**: drag the browser from its default width to its minimum, on either side of
the window, and use every control.

**Acceptance Scenarios**:

1. **Given** the default width of 344, **When** a row is shown, **Then** source and target share
   one line and the range sits under them.
2. **Given** a width of 240, **When** a row is shown, **Then** the source is above its target, and
   the values and Invert are under the bar.
3. **Given** the minimum of 160, **When** a row is shown, **Then** no control is cut off and the
   list does not scroll sideways.

---

### User Story 4 - Make the first mapping (Priority: P2)

Someone who has never mapped a control opens the empty tab and learns how.

**Why this priority**: without it a new user cannot tell what the tab is for.

**Independent Test**: open the tab in a new project and make a mapping by following only its text.

**Acceptance Scenarios**:

1. **Given** no mappings, **When** the tab opens, **Then** it says "No mappings yet" and lists
   three steps: turn on MIDI, click a highlighted control, move or press a control on a
   controller, gamepad or phone.
2. **Given** the empty tab is open, **When** the first mapping is learned, **Then** the steps give
   way to its row.
3. **Given** one mapping, **When** it is deleted, **Then** the steps return.

### Edge Cases

- **Track deleted while its mappings remain**: they are listed under "Missing track" at the end
  and can be deleted. Today they stay in the list until the project is reopened.
- **Device no longer there**: the row shows the parameter's saved name without a device.
- **Devices reordered or replaced**: the row names the device the mapping drives now.
- **Min above Max**: allowed, as today. The bar spans both values and slopes the way the target
  will move; Invert reverses that.
- **Min equal to Max**: both ends stay visible and either can be dragged away.
- **One control with several targets**: each target has its own row.
- **User tool target**: listed under "User tools", with its range, as today.
- **Phone XY or tilt tied to a track**: the source names that track; the row is grouped by its
  target.
- **Long names, or Text size set to Largest**: text ends in an ellipsis with the full text in a
  tooltip. Values and controls are never cut.
- **A mapping is added or changed elsewhere (MIDI learn, MCP) during a drag**: the drag continues.

## Requirements

### Functional Requirements

**List**

- **FR-001**: The tab MUST group mappings by what they drive, in this order: Transport and master
  (including Cue level), tracks in project order, Session
  launches, User tools, Missing track. Empty groups are not shown.
- **FR-002**: Within a group, mappings MUST keep the order they were learned in. Grouping MUST NOT
  change the saved order or the indices MCP uses.
- **FR-003**: Each group MUST show its name and count; a track's group also shows its colour.
- **FR-004**: Each row MUST show the source, then the target's name, then its device where it has
  one. MIDI CC, MIDI note, gamepad and Nota Remote sources MUST have different icons, and a
  tooltip that names the type.
- **FR-005**: Track, scene and device names and track colours MUST be current whenever the tab is
  shown, and MUST follow a change made while it is visible.
- **FR-006**: The footer MUST show the total number of mappings.

**Editing**

- **FR-007**: Every target that has a range today MUST show it as a bar with two draggable ends
  and both values as whole percentages, always visible.
- **FR-008**: The bar MUST show which way the target moves as the control goes up.
- **FR-009**: The bar and values MUST follow the interaction contract in `DESIGN.md`: fine steps
  with a modifier, typing in place, double-click on an end to restore its default (0 % or 100 %),
  and no jump on a click. Tab and Shift+Tab in a typed value MUST move to the next and previous
  value of the tab.
- **FR-010**: Invert MUST be a labelled Nota switch. On/off targets have neither range nor Invert.
  Tab MUST reach it and Space MUST turn it then; its name and state are given to screen readers.
  After a click Space stays Play, as everywhere.
- **FR-011**: Every row MUST have a delete button that is visible without hovering. Deleting takes
  effect at once, without confirmation, as today.
- **FR-012**: Edits MUST apply to the next movement of the control and MUST NOT move the target
  themselves.
- **FR-013**: The list MUST keep its scroll position when a mapping is edited, added or deleted.

**Layout and look**

- **FR-014**: The layout MUST adapt to the browser's width as in the mockup, down to the minimum,
  on either side of the window.
- **FR-015**: The tab MUST follow `DESIGN.md` in all four colour themes and at every Text size,
  with orange on a range only while it is being set.
- **FR-016**: The empty tab MUST show the three steps. This departs from the one-line empty state
  in `DESIGN.md` and MUST be recorded there under Accepted exceptions.
- **FR-017**: Every icon-only control MUST have a tooltip, and every new text MUST be translatable.
- **FR-018**: The layout MUST leave the places marked in the mockup for sorting (#837), removing
  several (#742), disabling (#722) and a response curve (#860), and MUST NOT show anything there.

**Unchanged**

- **FR-019**: Learning, dispatching, saving and loading mappings, and the MCP tools, MUST behave as
  before. Existing projects MUST open with the same mappings, ranges and inversions.

### Key Entities

- **Mapping**: one source, one target, a range (Min and Max) and Invert. Already saved with the
  project; nothing is added.
- **Source**: a CC or note with its channel, a gamepad control, or a phone control that may belong
  to a track.
- **Target**: what the mapping drives. It decides the group, the device name and whether there is
  a range.

## Success Criteria

- **SC-001**: In a project with 30 mappings on 6 tracks, a user finds the control that drives a
  named parameter in under 10 seconds.
- **SC-002**: At the default width, a window height that shows 8 of today's continuous mappings
  shows at least 10 in the new tab, spread over up to three groups.
- **SC-003**: At widths of 344, 240 and 160 every value and control is fully visible and usable.
- **SC-004**: Every action possible in today's tab is possible in the new one, for all four source
  types.
- **SC-005**: A new user makes a first mapping by following only the empty tab's text.
- **SC-006**: A project saved before the change opens with identical mappings, and saving it again
  without edits leaves them identical.

## Assumptions

- Percentages describe the target's normalised range, as 0.00–1.00 does today. Showing the
  target's own units (dB, Hz) is a separate request.
- Range, Invert and delete are not undoable today and stay so; undo is a separate request.
- Groups do not collapse, and there is no search in the tab: both would be new functions.
- "User tools" and "Missing track" are not drawn in the mockup; they use the same group heading.
- #1494 may later restyle parts shared by all tabs. This tab uses the current guide until then.
- User docs, `FEATURES.md`, the changelog and before/after screenshots are part of the change.

## Nota Compliance Checklist

- [ ] Every new source file carries the AGPL-3.0-only SPDX header
- [ ] No new dependency
- [ ] Audio thread, C ABI and native engine untouched
- [ ] UI checks cover grouping, every source type, the three widths, editing and the empty state
- [ ] `CHANGELOG.md`, `FEATURES.md` and user docs updated
- [ ] Follows `DESIGN.md`; the empty-state exception is recorded there
