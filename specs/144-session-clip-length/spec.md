# Feature Specification: Session clip length you can find and set freely

**Feature Branch**: `feat/315-461-session-clip-length`

**Created**: 2026-12-22

**Status**: Draft

**Input**: User description: "Session MIDI clip length easy to find and set freely (#315) +
hide the inactive Notes | Envelopes switch on Session slots in the clip editor (#461, option
'hide'). Scope: (1) in the clip editor, a Session slot's clip end on the ruler can be dragged
(snapped, Alt = free) to set its length, as for arrangement clips (right edge only; a slot has
no start); (2) the Session inspector Length field accepts a typed bars.beats value besides the
presets, and the presets go beyond 16 bars (32, 64); (3) the slot context menu offers Double
length / Halve length; (4) user docs say where clip length is set; (5) the clip editor of a
Session slot does not show the Notes | Envelopes switch (session slots carry no clip envelope).
Engine/C ABI unchanged."

Issues: [#315](https://github.com/nota-daw/nota/issues/315),
[#461](https://github.com/nota-daw/nota/issues/461) (milestone 0.63.2).

**Mockup**: [`mockup.html`](mockup.html) (Studio Dark, 1 : 1).

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

A UI-only change. The engine already stores any positive Session slot length, makes each
change one undo step and saves it with the project; this feature only gives the user more
ways to reach that value.

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

## Today

- The Session inspector's **Length** field offers only 1 beat, 2 beats and 1, 2, 4, 8 and 16
  bars. Nothing else can be picked there, and a user who did not open the inspector did not
  find the length at all (#315).
- The clip editor's Clip panel already has a typed **Length** field for a Session slot, but
  the clip end drawn in the roll cannot be dragged, unlike an arrangement clip's edge on the
  ruler.
- The slot right-click menu has no length commands.
- In the clip editor of a Session slot, the Notes | Envelopes switch is shown greyed out and
  does nothing when clicked (#461): Session slots have no clip envelopes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Drag a Session clip's end in the clip editor (Priority: P1)

A user editing a Session MIDI clip sees where the loop ends and drags that edge on the
ruler to make the clip longer or shorter, landing on the grid.

**Why this priority**: It is where the user who reported #315 looked. The clip editor is
where notes are written, so the length belongs under the same hand.

**Independent Test**: Open a 1-bar Session MIDI clip in the clip editor, drag the clip end on
the ruler to bar 4; the slot now loops 3 bars, the Clip panel and the inspector say 3 bars,
and one Undo brings back 1 bar.

**Acceptance Scenarios**:

1. **Given** a Session MIDI clip open in the clip editor, **When** the pointer is over its
   clip end on the ruler's top edge, **Then** the cursor becomes the ↔ resize cursor.
2. **Given** snap on, **When** the user drags the clip end and releases, **Then** the slot's
   length becomes the snapped position, the roll redraws with the new end, and the slot
   keeps playing on its new loop.
3. **Given** the drag, **When** the user holds Alt, **Then** the end follows the pointer
   without snapping.
4. **Given** a drag in progress, **When** the user presses Escape, **Then** the length is not
   changed.
5. **Given** a Session clip, **When** the pointer is at the clip's start (beat 0), **Then**
   there is nothing to grab: a slot has no start to move.
6. **Given** a length change by drag, **When** the user presses Undo once, **Then** the
   previous length returns.

---

### User Story 2 - Type any length in the Session inspector (Priority: P1)

A user picks a Session clip and sets its length in the inspector: one of the presets, now
including 32 and 64 bars, or any value typed as bars.beats (3 bars, 5 beats, 2.2…).

**Why this priority**: The inspector is the existing home of the value; today it cannot
express 3 bars or 5 beats at all.

**Independent Test**: Select a Session clip, type `3` into the Length field and confirm; the
slot loops 3 bars. Type `1.1` in 4/4; it loops 5 beats (bars.beats.sixteenths, counted
from 0, as in the clip editor's Length field).

**Acceptance Scenarios**:

1. **Given** a selected Session clip, **When** the user opens the Length presets, **Then**
   they see 1 beat, 2 beats, 1, 2, 4, 8, 16, 32 and 64 bars, the current one checked.
2. **Given** the Length field, **When** the user types a length and confirms (Enter or leaving
   the field), **Then** the slot takes that length and the field shows it formatted.
3. **Given** text that is not a length (empty, zero, negative, letters, past the maximum),
   **When** the user confirms, **Then** the length is unchanged and the field shows the
   current value again.
4. **Given** a typed change, **When** the user presses Undo once, **Then** the previous length
   returns.

---

### User Story 3 - Double or halve from the slot menu (Priority: P2)

A user right-clicks a Session MIDI clip and picks **Double length** or **Halve length**.

**Why this priority**: A quick, discoverable path for the most common change, familiar from
other DAWs; it does not need the inspector or the editor open.

**Independent Test**: Right-click a 2-bar Session MIDI clip, pick Double length; it loops 4
bars. Pick Halve length twice; it loops 1 bar.

**Acceptance Scenarios**:

1. **Given** a filled Session MIDI slot, **When** the user opens its context menu, **Then** it
   shows Double length and Halve length.
2. **Given** Double length, **When** it is picked, **Then** the length doubles and the notes
   stay where they are (the new half is empty).
3. **Given** Halve length, **When** it is picked, **Then** the length halves; notes past the
   new end are kept in the clip but are not played, and come back if the length grows again.
4. **Given** a length at the maximum (or minimum), **When** the menu opens, **Then** Double
   (or Halve) is shown disabled.

---

### User Story 4 - No dead Envelopes switch on Session slots (Priority: P2)

A user opening a Session MIDI clip in the clip editor sees no Notes | Envelopes switch,
because Session slots carry no clip envelopes; an arrangement MIDI clip keeps the switch.

**Why this priority**: A visible control that does nothing reads as a bug (#461).

**Independent Test**: Open a Session MIDI clip in the clip editor: no Notes | Envelopes
switch in the toolbar. Open an arrangement MIDI clip: the switch is there and works.

**Acceptance Scenarios**:

1. **Given** a Session slot in the clip editor, **Then** the Notes | Envelopes switch is not
   shown and the toolbar closes the gap.
2. **Given** an arrangement MIDI clip in the clip editor, **Then** the switch is shown and
   switching to Envelopes works as before.

---

### User Story 5 - The docs say where clip length is set (Priority: P3)

The Session view page of the user docs (EN and RU) says where a Session clip's length is set:
the inspector, the clip editor (field and ruler edge), and the slot menu.

**Independent Test**: Read the Session view page; the three places are named.

### Edge Cases

- A Session slot that is recording: the length paths act as today's Length field does (the
  engine keeps the recording loop in sync); the menu items follow the same rule as the
  existing inspector field.
- A meter other than 4/4: bars in presets, typed text and doubling count the project's bars
  (3/4: 1 bar = 3 beats), as the existing presets do.
- A Session audio slot: the inspector field (presets and typing) keeps applying to it as it
  does today; Double / Halve and the ruler drag are offered for MIDI slots only, like the
  clip editor's existing Length field.
- The track is removed while a menu or drag is open: nothing happens.
- Dragging the end to the left of beat 0 or below the minimum: clamped to the minimum length.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: In the clip editor of a Session MIDI slot, the clip's end on the ruler MUST be
  draggable to set the slot's length, with the same grab zone, cursor, snapping, Alt-free and
  Escape-cancel behaviour as an arrangement clip's edge; the start edge MUST NOT be grabbable.
- **FR-002**: A ruler drag MUST commit once, on release, as one undo step, and the editor's
  Clip panel and the Session view MUST show the new length.
- **FR-003**: The Session inspector's Length presets MUST include 32 and 64 bars besides the
  current ones.
- **FR-004**: The Session inspector's Length field MUST accept typed text, read the same way
  as the clip editor's Length field (bars.beats durations in the project's meter), and apply
  it on Enter or on losing focus.
- **FR-005**: Lengths MUST stay within 1/4 beat and 256 bars; out-of-range or unreadable
  input MUST leave the length unchanged.
- **FR-006**: The context menu of a filled Session MIDI slot MUST offer Double length and
  Halve length, each one undo step; each is disabled when its result would leave the range of
  FR-005.
- **FR-007**: Changing a slot's length MUST NOT add, move or delete notes.
- **FR-008**: The clip editor of a Session slot MUST NOT show the Notes | Envelopes switch;
  an arrangement clip's editor MUST keep it.
- **FR-009**: All new labels MUST go through the app's string catalog (`en.json`; other UI
  languages are translated from it).
- **FR-010**: The user docs' Session view page (EN, RU), CHANGELOG `[Unreleased]` and
  FEATURES.md MUST describe where a Session clip's length is set.

### Key Entities

- **Session slot length**: the loop length in beats of a filled Session slot; already
  stored, saved and undoable. No new data.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user can set a Session MIDI clip to 3 bars (a length no preset offers) in at
  most 2 actions from the inspector or 1 drag from the clip editor.
- **SC-002**: Every length from 1/4 beat up to 256 bars, in 1/4-beat steps, can be set from
  either the inspector field or the clip editor.
- **SC-003**: Each length change by any of the paths is undone by exactly one Undo.
- **SC-004**: The clip editor of a Session slot shows zero controls that do nothing when
  clicked in its toolbar (the Envelopes switch is gone).

## Assumptions

- "Double / Halve length" changes the loop length only, as the ×2 / ÷2 buttons of other
  DAWs do; it does not duplicate notes.
- Session clip envelopes (#461's first option) are out of scope; this change takes the
  "hide the switch" option. Envelopes on Session slots can come later under their own issue.
- Clip start / loop markers for Session clips are #460's scope, not this one.
- The upper bound of 256 bars is far above any live loop and keeps typed nonsense out.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency
- [x] Audio-thread impact considered: none — uses the existing slot-length setter (immutable snapshot republish)
- [x] Managed/native crossings go through the pure C ABI only (no new crossing)
- [x] Engine readability & architecture gates: no native code touched
- [x] Smoke-test impact assessed: no engine behaviour change
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry, FEATURES.md, user docs planned
- [x] UI change → follows `DESIGN.md` (Studio design language)
