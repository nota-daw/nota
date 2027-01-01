# Feature Specification: Plug-in card sidechain, plug-in format switches and sample nudge

**Feature Branch**: `feat/0652-small-batch`

**Created**: 2027-01-01

**Status**: Implemented

**Input**: Three small requests from milestone 0.65.2, agreed as one pull request:
[#551](https://github.com/nota-daw/nota/issues/551) (pick the sidechain source on the S plug-in card),
[#306](https://github.com/nota-daw/nota/issues/306) (turn plug-in formats on and off),
[#339](https://github.com/nota-daw/nota/issues/339) (nudge clips by samples).

**Mockup**: [`mockup.html`](mockup.html) — the S card with its source list, the Formats table and the new
shortcut rows, in both Studio themes. Agreed on 2027-01-01.

## Nota Context

**Feature area**: Devices (plug-in card), Preferences → Plug-ins, Arrangement editing.

**Nota docs to keep in mind**: [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md),
[`specs/118-plugin-visibility`](../118-plugin-visibility/spec.md),
[`specs/039-arrangement-keyboard-moves`](../039-arrangement-keyboard-moves/spec.md).

## User Scenarios & Testing

### User Story 1 - Pick a sidechain source on the small card (Priority: P1)

A user keeps plug-in cards in the S size. They key a compressor from the kick without switching the card to L.

**Independent Test**: Put a plug-in with a sidechain input on a track, leave its card in S, and pick a source.

**Acceptance Scenarios**:

1. **Given** an S card of a plug-in with a sidechain input, **When** the user opens the Sidechain field,
   **Then** it lists None, every other track and each track's parts, as the L card does.
2. **Given** the open list, **When** a source is picked, **Then** it applies at once, one undo takes it back,
   and the L card shows the same source.
3. **Given** a source changed elsewhere (L card, MCP, undo), **When** the S card is shown, **Then** it follows.
4. **Given** a plug-in without a sidechain input, **Then** the S card has no Sidechain field.

### User Story 2 - Turn off a plug-in format (Priority: P1)

A user has the same plug-ins as VST3 and VST2. They turn VST2 off: it is no longer scanned or offered.

**Independent Test**: Turn a format off in Preferences → Plug-ins, then look at the browser and rescan.

**Acceptance Scenarios**:

1. **Given** plug-ins of two formats, **When** one format is turned off, **Then** its plug-ins leave the browser
   and every other list for adding devices at once, and their rows in Preferences are greyed.
2. **Given** a format that is off, **When** the user rescans, **Then** that format is not searched.
3. **Given** a format that is off, **When** it is turned on, **Then** its known plug-ins return at once, each with
   its own Enabled choice, and Nota scans that format only.
4. **Given** a project that uses a plug-in of a format that is off, **When** it is opened, **Then** the plug-in loads.
5. **Given** a changed choice, **When** Nota restarts, **Then** the choice is kept.

### User Story 3 - Align clips by samples (Priority: P2)

A user records a dry and a wet guitar. They move the wet clip by single samples until the two line up.

**Independent Test**: Select an audio clip, press the key, render, and compare where the sound starts.

**Acceptance Scenarios**:

1. **Given** a selected clip, **When** the user presses Ctrl+Alt+← / → (⌘⌥ on macOS), **Then** it moves by 10 samples.
2. **Given** a selected clip, **When** Shift is held too, **Then** it moves by 1 sample.
3. **Given** several selected clips, **Then** they move together, and each press is one undo step.
4. **Given** a clip less than a step from the song start, **When** it is nudged left, **Then** it stops at the start.

### Edge Cases

- Every sidechain route is in use: sources that need a new route are greyed and say why.
- The keyed part was deleted: the field says it is missing.
- Every format is off: a rescan searches nothing and keeps what is known.
- A plug-in installed from Get Plug-ins while its format is off is still registered, so projects can use it; it
  stays hidden until the format is turned on.
- Duplicate review ignores formats that are off, so it never keeps a plug-in the user can't add.
- The tempo changes between selected clips: the shift is measured at the earliest clip, and the clips keep their
  spacing in beats.
- The system takes Ctrl+Alt+arrows (some Linux desktops and graphics drivers): the keys can be changed in Shortcuts.

## Requirements

### Functional Requirements

- **FR-001**: The S card of a plug-in that accepts a sidechain MUST offer the same sources as the L card.
- **FR-002**: A pick on the S card MUST behave as one on the L card: immediate, saved, undoable.
- **FR-003**: The S field MUST follow changes made elsewhere while its list is closed.
- **FR-004**: Tap point, gain and mix MUST stay on the L card only.
- **FR-005**: Preferences → Plug-ins MUST have a switch for each format available on this system, all on by default.
- **FR-006**: A rescan MUST search only the formats that are on.
- **FR-007**: Plug-ins of a format that is off MUST NOT be offered for adding, in the app or through MCP.
- **FR-008**: Turning a format off MUST NOT change a plug-in's own Enabled choice or stop saved projects loading it.
- **FR-009**: Turning a format on MUST scan that format and no other.
- **FR-010**: Keys MUST nudge the selected clips by 10 samples and by 1 sample at the engine's sample rate.
- **FR-011**: The new keys MUST be listed in Shortcuts and be remappable.

## Success Criteria

- **SC-001**: A sidechain source is picked on an S card in two clicks, without changing the card's size.
- **SC-002**: After a format is turned off, none of its plug-ins is offered, with no restart or rescan.
- **SC-003**: A nudge moves the rendered sound by exactly 1 or 10 samples.

## Assumptions

- Ctrl+Alt+arrows are the keys #339 proposes. Nota has no other use for them.
- A plug-in already in a project is not replaced by a placeholder when its format is off.
- Built-in devices' S cards are outside #551.
