# Feature Specification: Pattern step sequencer for every MIDI track

**Feature Branch**: `feat/665-pattern-grid`

**Created**: 2026-12-05

**Status**: Draft

**Input**: [Approved issue #665](https://github.com/nota-daw/nota/issues/665) — "Pattern: Improvements to the Grid". The Pattern tab becomes a general step sequencer: it works on any MIDI clip, not only a Drum Rack track; each row has its own step resolution (including triplets); velocity is drawn inside the steps of every row. Reference: the Avril-style grid in the issue screenshot. Each row header shows a name, a step count and a resolution. Steps are tall, and the fill level shows velocity.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

Today's Pattern tab (`DrumPatternView`) is shown only on Drum Rack tracks. It takes one row per loaded pad and uses one shared resolution (1/4–1/32) for every row. A separate velocity lane shows only the selected row. The grid holds no state of its own: the grid **is** the clip's notes. That principle stays.

## Clarifications

### Session 2026-12-05

- Q: Where is a row's resolution kept, when clips have no lasting identity? → A: Per track and row pitch, checked against each clip's notes on open (FR-009).
- Q: Does every row fill the whole clip, or can a row have its own length (polymeter, as in the reference screenshot)? → A: Every row fills the whole clip. A per-row length is out of scope.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Sequence any instrument from the Pattern tab (Priority: P1)

I use a third-party drum plugin, or any other instrument. I select a MIDI clip on that track, open the **Pattern** tab and program the beat as a step grid. Today the workaround is a disabled Drum Rack on another track routed into the plugin. That is no longer needed. Each row is one pitch. I can name rows after what the plugin plays on that note (for example "Kick", "Snare", "Ride bell"). I can add rows, remove them and change their pitch.

**Why this priority**: This removes the issue's main limitation. The Pattern tab is useless without a Drum Rack today, and everything else builds on rows that are not tied to pads.

**Independent Test**: On a track with any instrument other than a Drum Rack (or no instrument at all), select a MIDI clip and open Pattern. Add a row, set its pitch to C2 and name it "Kick". Click four steps. The clip now holds four C2 notes, they show up in the piano roll, and the instrument plays them.

**Acceptance Scenarios**:

1. **Given** a MIDI clip on a track whose instrument is not a Drum Rack, **When** the user selects the clip, **Then** the Pattern tab is visible and enabled next to Clip.
2. **Given** a clip that already has notes on pitches C2, D2 and F#2, **When** the user opens Pattern on a non-Drum-Rack track for the first time, **Then** there is one row per pitch present, ordered low to high from the top, each named by its note name (C2, D2, F#2).
3. **Given** an empty clip on a non-Drum-Rack track with no saved rows, **When** the user opens Pattern, **Then** one chromatic octave of rows appears, C2–B2, named by their notes. The user can edit or remove any of them.
4. **Given** a row, **When** the user renames it, **Then** the new name shows in the row header and is saved with the project. Renaming a row on a Drum Rack track does not rename the pad.
5. **Given** a row, **When** the user changes its pitch to one that no other row uses, **Then** the notes in that row move to the new pitch as one undo step. The pitch of another row is refused with a short status message.
6. **Given** a row with notes, **When** the user removes it, **Then** the row and its notes are deleted as one undo step. A row without notes is removed silently.
7. **Given** a Drum Rack track, **When** the user opens Pattern, **Then** the rows are its loaded pads, as today (pad names and colours). The user can still give a row a custom name that overrides the pad name in this view only.
8. **Given** a row header, **When** the user presses it, **Then** the track's instrument auditions that row's pitch while the button is held, for any instrument.

---

### User Story 2 - Give each row its own resolution (Priority: P1)

In a one-bar 4/4 clip I set the hats to 1/16 (16 steps), the snare to 1/8 (8 steps), a shaker to 1/8T (12 steps) and the kick to 1/4 (4 steps). Each row fills the whole clip with its own subdivision, so I can build triplet and polyrhythmic figures without one shared grid.

**Why this priority**: This is the first item of the issue and the main musical gain. Without it the grid stays a 16-step drum machine.

**Independent Test**: In a one-bar 4/4 clip, set four rows to 1/16, 1/8, 1/8T and 1/4. Each row shows 16, 8, 12 and 4 steps across the same width. Turn on step 2 of the 1/8T row. A note appears at beat 1/3 (one eighth-note triplet), lasting 1/3 of a beat.

**Acceptance Scenarios**:

1. **Given** a row, **When** the user picks a resolution from its header (1/4, 1/8, 1/16, 1/32, 1/4T, 1/8T, 1/16T, 1/32T), **Then** the row redraws with clip length ÷ step length steps, all rows keep the same total width, and the step count shown in the header updates.
2. **Given** rows at different resolutions, **When** the clip plays, **Then** each row's playhead highlight moves at that row's own step rate, and the vertical playhead line crosses all rows at the same time position.
3. **Given** a row at 1/16 with notes, **When** the user switches it to 1/8, **Then** no note is moved or deleted. Notes that sit on the new grid show as lit steps. Notes between grid steps show as an off-grid marker in the step they fall into (see FR-012).
4. **Given** a clip whose length is not a whole number of steps at a row's resolution (for example a 3-beat clip at 1/8T), **When** the row is drawn, **Then** the last step is drawn partial (cut at the clip end), and a note placed in it is clipped to the clip end.
5. **Given** a clip with notes but no saved resolutions for its rows, **When** Pattern opens, **Then** each row's resolution is detected from its notes: the coarsest supported resolution on which every note of that row sits within a small tolerance. A row with no notes uses the last resolution the user picked anywhere (default 1/16). A row whose notes fit none of them uses 1/16 and shows its notes as off-grid.
6. **Given** a row header, **When** the user selects **Detect** from its resolution menu, **Then** detection runs again for that row alone.

---

### User Story 3 - See and shape velocity on every step (Priority: P2)

I see the dynamics of the whole pattern at a glance. Each lit step is filled from the bottom to a height that matches its velocity, on every row at once. I Shift-drag up or down on a step to set its velocity. Shift-dragging across a row sets the velocity of each step the pointer passes. The separate velocity lane is gone, and its height goes to taller steps.

**Why this priority**: It adds a lot of readability and uses space better. It comes after the first two stories because the grid works without it.

**Independent Test**: Turn on 8 steps in two rows. Shift-drag one step from its bottom to its top. The fill rises, and the note's velocity follows the pointer from about 1 % to 100 %. Both rows show their fills together, with no velocity lane below the grid.

**Acceptance Scenarios**:

1. **Given** lit steps in several rows, **When** the grid is drawn, **Then** every lit step shows a filled part from its bottom whose height matches the note's velocity, in the row's colour on a dimmed track of the same colour. Unlit steps show no fill.
2. **Given** a lit step, **When** the user presses Shift on it and drags vertically, **Then** the velocity follows the pointer's height inside the step (bottom about 1 %, top 100 %), live, as one undo step for the whole gesture.
3. **Given** an unlit step, **When** the user Shift-presses it, **Then** a note is placed at the velocity matching the pointer height, and dragging continues to shape it.
4. **Given** a Shift-drag that leaves the first step horizontally, **When** the pointer passes other steps of the same row, **Then** each lit step it passes takes the velocity at the pointer height (a velocity "brush"). Unlit steps are left alone.
5. **Given** the Pattern view, **When** it opens, **Then** there is no separate velocity lane, and the rows use the freed height.
6. **Given** a step that is hovered, **When** the user scrolls the mouse wheel with the platform's fine-adjust modifier held, **Then** the step's velocity changes in small increments (each wheel notch nudges it), as one undo step per gesture.

---

### User Story 4 - Paint runs of steps by dragging (Priority: P2)

I press on an empty step and drag along the row (or across rows) to turn on every step I pass. Pressing on a lit step and dragging turns them off. The whole stroke is one undo step.

**Why this priority**: The current grid is meant to support this, but a step that the pointer enters while the button is held does not reliably receive the event. A new grid must make painting work. This is required for the new grid, not a separate feature.

**Independent Test**: Press on step 1 of an empty row and drag to step 8. Steps 1–8 are lit. Undo once, and all eight go away.

**Acceptance Scenarios**:

1. **Given** an empty step, **When** the user presses and drags across steps in any rows, **Then** every step passed turns on (with the default velocity).
2. **Given** a lit step, **When** the user presses and drags, **Then** every lit step passed turns off.
3. **Given** a painting drag, **When** the pointer is released anywhere (inside or outside the grid or the window), **Then** painting stops and the stroke is one undo entry.
4. **Given** rows at different resolutions, **When** a stroke crosses them, **Then** each row paints the steps of its own resolution under the pointer.

---

### Edge Cases

- **Two rows, one pitch**: forbidden. Adding a row or changing its pitch to one already used is refused with a short status message. On a Drum Rack, two pads on the same note collapse to one row, as today.
- **Notes on pitches with no row**: left untouched, never deleted by Clear or by any row edit. The header shows how many of these notes there are, with an **Add rows** action that creates a row for each of their pitches.
- **Two notes in one step**: the step draws as lit with the louder velocity. Turning the step off removes both (the current behaviour).
- **A note longer than its step**: drawn lit in its start step. Length is not changed by the grid. Notes placed by the grid get the row's step length.
- **Long clips**: the existing paging by bars stays. One page shows the same span of time for every row. Its width is chosen so that the finest row resolution on screen still has at least a minimum step width. Steps of coarser rows are wider.
- **Very fine resolutions on a narrow panel**: when the steps would be narrower than a minimum, the page shows fewer bars. When even one bar would be too narrow, the grid scrolls horizontally rather than drawing unclickable steps.
- **The instrument changes** (Drum Rack added or removed, plugin swapped): rows switch source on the next reload. Custom names and resolutions per pitch are kept, so switching back restores them.
- **A clip with a time signature change in its span**: steps are measured in beats from the clip start. Bar shading follows the project meter, as the existing grid does.
- **Session slots**: the Pattern tab works on a Session MIDI slot of any track, with the same rules as for an arrangement clip.
- **Audio clips and audio tracks**: no Pattern tab.
- **Undo and redo** of any row-structure change (pitch change, remove with notes) restores the notes. Row names and resolutions are view settings and are not undone, the same as other view settings in Nota.
- **A row header renamed to an empty string** goes back to the default name (pad name or note name).

## Requirements *(mandatory)*

### Functional Requirements

**Availability and rows**

- **FR-001**: The Pattern tab MUST be available for any MIDI clip (arrangement or Session slot) on any track that can hold MIDI clips, whatever its instrument. Today it is limited to Drum Rack tracks. On tracks without a MIDI clip selected it MUST behave as the Clip tab does (disabled with the existing status hint).
- **FR-002**: On a Drum Rack track the rows MUST be its loaded pads, in today's order and colours. On any other track the rows MUST be the track's saved row set, or, the first time, one row for every semitone of the octaves the clip's notes span, or C2–B2 when the clip is empty. Rows are named by their notes until the user renames them.
- **FR-003**: Users MUST be able to add a row, remove a row, rename a row and change a row's pitch from the row header (context menu plus double-click to rename). On a Drum Rack track adding, removing and re-pitching rows is not offered (pads define the rows), but renaming is.
- **FR-004**: Re-pitching a row MUST move all the row's notes to the new pitch as one undo step. Removing a row that has notes MUST delete them as one undo step.
- **FR-005**: The row set, row names and row pitches of a non-Drum-Rack track MUST be shared by all clips of that track and saved with the project. Custom names on Drum Rack rows are saved the same way, keyed by pitch.
- **FR-006**: Pressing a row header MUST audition its pitch on the track's instrument while held. Releasing, losing the pointer or rebuilding the grid MUST release the note (no stuck notes).

**Per-row resolution**

- **FR-007**: Every row MUST have its own resolution from: 1/4, 1/8, 1/16, 1/32 and the triplets 1/4T, 1/8T, 1/16T, 1/32T. A row's step count MUST equal the clip length divided by the step length, with a partial final step when it does not divide evenly.
- **FR-008**: Every row MUST span the same time width, so one step at 1/8 lines up with two steps at 1/16, and three steps at 1/8T fill the same width as two steps at 1/8.
- **FR-009**: A row's resolution MUST be remembered per track and row pitch and saved with the project. When a clip opens, a remembered resolution is used if the row's notes in that clip sit on it. Otherwise the row's resolution for that clip is detected (FR-010). Clips have no lasting identity across edits, so the resolution is not stored per clip.
- **FR-010**: When a row has no remembered resolution, or its notes in the opened clip do not sit on it, the resolution MUST be detected from the row's notes when Pattern opens. Detection picks the coarsest supported resolution on which every note start of the row lies within ±1/64 of a beat of a step. Rows with no notes use the last resolution the user picked (default 1/16). A row that fits none uses 1/16. The user MUST be able to re-run detection for one row from its resolution menu.
- **FR-011**: The header MUST keep a whole-grid resolution control that sets every row at once. This keeps today's one-click workflow.
- **FR-012**: A note whose start is not on a step of its row's resolution MUST be drawn as an off-grid marker in the step it falls into. It MUST never be moved or deleted by a resolution change. Clicking a step that holds only off-grid notes turns the step on (adds an on-grid note). Clicking it again turns it off and removes every note in the step, on-grid or not.

**Velocity**

- **FR-013**: Each lit step MUST show its velocity as a fill height from the bottom of the step, on every row at once. The separate velocity lane MUST be removed.
- **FR-014**: Shift-press plus vertical drag on a step MUST set its velocity from the pointer's height inside the step, live, as one undo step. A Shift-press on an unlit step MUST place a note at that velocity. A Shift-drag leaving the step horizontally MUST apply the pointer height to every lit step it passes in that row.
- **FR-015**: A Shift-click without vertical movement MUST keep today's accent toggle (switch between the default velocity and full velocity), so the existing gesture keeps working.

**Painting and playback**

- **FR-016**: Press-and-drag MUST paint steps on (when the first step was empty) or off (when it was lit) along every step of the starting row the pointer passes; the stroke MUST stay on that row whatever row the pointer drifts over (user review on the PR). A step painted on MUST take the velocity of the pointer's height in it (top loud, bottom quiet), so a plain click sets the note's velocity too. The whole stroke MUST be one undo step, and releasing the pointer anywhere MUST end it.
- **FR-017**: While the clip plays, each row MUST highlight its current step at its own resolution, and one vertical playhead line MUST cross all rows at the clip-local position.
- **FR-018**: Every grid edit MUST write the clip's notes immediately and show in the arrangement, the Session grid and an open piano roll, as the current Pattern tab does. A piano-roll edit MUST show in the Pattern grid on the next reload.
- **FR-019**: **Clear** MUST remove only notes on pitches that have a row. Other notes stay.

**Layout and design**

- **FR-020**: The layout MUST follow the issue's reference and `DESIGN.md`. Each row header holds the row name (with the pad colour swatch on a Drum Rack), the pitch, a step-count readout and a resolution chip. Steps are tall cells, with a lit step filled in the row's colour and the velocity as fill height. The playhead is one vertical line. Grouping by beat and bar stays readable at every resolution. All four themes (Studio Dark, Studio Light, Ember Graphite, Ember Paper) MUST be covered, and every new string MUST go through the localisation table (`en.json`, keys only, no literals in the view).
- **FR-022**: On a non-Drum-Rack track the header MUST offer a **Scale** (off by default, which shows every row): a key (C–B) and a mode from the piano roll's scale list. With a scale on, rows whose pitch is outside it MUST be hidden (folded), not removed, and their notes kept; the summary says how many rows are folded. The scale is per track and saved with the project. **Add row** picks the next pitch in the scale.
- **FR-023**: Every row header MUST have a clear control (a × shown on hover, and **Clear row** in its menu) that removes that row's notes in the clip as one undo step, leaving other rows untouched.
- **FR-024**: Every row header MUST have **M** (mute) and **S** (solo) buttons drawn as on a track header (added in review, extending #665 at the maintainer's request). Mute sets the mute flag on every note of the row; solo clears it on the row and sets it on every other note of the clip, and a second click restores the mutes from before the solo (or unmutes the clip when they are no longer known). Both are read back from the notes (a row is muted when all its notes are, soloed when only its notes play), each click is one undo step, and an empty row's buttons are disabled. A note placed on a muted row comes in muted. Muted steps are drawn grey.
- **FR-021**: The row height MUST default to **Tall**, so a click's height sets a usable velocity, and the user MUST be able to switch to **Normal**, which fits a typical 8-row drum kit in the default docked panel without scrolling, with a normal/tall control in the header (Compact was removed in review). Steps MUST be separated clearly: a visible gap between steps and a wider one at each beat. The choice is saved as a preference.

### Key Entities

- **Pattern row**: one pitch on one track's Pattern grid. It has a pitch (MIDI note), an optional custom name, and, on a Drum Rack, the pad it comes from (name and colour). Rows have a fixed top-to-bottom order (lowest pitch on top on a Drum Rack, as today; user order on other tracks).
- **Track row set**: the ordered list of pattern rows for a non-Drum-Rack track, plus custom names for Drum Rack rows. Saved with the project and shared by all the track's clips.
- **Row resolution**: one of eight step lengths, remembered per track and row pitch. A clip whose notes in that row do not fit it gets a detected resolution instead.
- **Step**: one cell of a row at its resolution. It is lit when one or more notes of the row's pitch start inside it. It shows the louder velocity and an off-grid marker when the start is between steps.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user with a third-party drum plugin and no Drum Rack in the project programs a 4-row, one-bar beat in the Pattern tab without any routing workaround. This is confirmed by a manual run on a track hosting a VST3 instrument, and on a track with a built-in instrument.
- **SC-002**: The issue's example (rows at 1/16, 1/8, 1/8T and 1/4 in one 4/4 bar) shows 16, 8, 12 and 4 steps. Each lit step writes a note at exactly the expected beat (verified by tests on the step-to-beat mapping for all eight resolutions).
- **SC-003**: Opening Pattern on a clip whose rows were programmed at 1/8, 1/16 and 1/8T (and saved by the piano roll only) shows those three resolutions without any user action.
- **SC-004**: The velocities of every row are visible at once. Setting a velocity takes one Shift-drag, with no row selection first.
- **SC-005**: A drag across 16 steps lights all 16, and one undo clears all of them.
- **SC-006**: No note outside the rows' pitches, and no off-grid note, is changed by a resolution switch, detection, Clear or opening the view (verified by test).
- **SC-007**: A Drum Rack project made before this change opens with the same rows, colours and lit steps as before, all at the resolution it used (1/16 unless detection finds otherwise).
- **SC-008**: Editing a pattern of 16 rows × 64 steps stays smooth while the clip plays: no visible lag while painting, and the playhead keeps moving.

## Assumptions

- The rule "the grid is the clip" stays. The grid keeps no notes of its own, and only row metadata (names, pitches, resolutions, row height) is new saved state. It lives in the managed app's project sidecar (the same mechanism as the track-view and MIDI-learn sidecars), so the engine and the C ABI do not change.
- Row names and resolutions are view settings. They are saved with the project but are not part of the undo history. Note edits are undone as today.
- An empty clip on a non-Drum-Rack track starts on C2–B2, plain note rows: a melodic instrument is the common case, and drum names on a synth track were confusing (user review on the PR).
- Detection tolerance (±1/64 beat) absorbs small humanisation. A more swung groove shows as off-grid, which is honest and never destructive.
- Steps that are "rests" in Avril's sense (a row shorter than the clip, polymeter) are out of scope. Every row fills the clip, as the issue asks (confirmed in Clarifications). A per-row length could follow later as its own issue.
- Per-row swing, per-step probability, note length per step and other step parameters are out of scope.
- `B` / Draw Mode in the piano roll (#554) is unrelated and out of scope.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency
- [x] Audio-thread impact considered: no engine change. Notes are written through the existing clip-note calls, which already follow AR-4 / AR-5.
- [x] Managed/native crossings go through the pure C ABI only. No new ABI.
- [x] Engine readability & architecture gates: not applicable (no native code).
- [x] Smoke-test impact assessed: no engine behaviour change. The step-to-beat mapping, detection and row-set persistence are covered by managed unit tests.
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry, FEATURES.md (Pattern entry) and user docs via nota-features / nota-docs.
- [x] UI change → follows `DESIGN.md` (Studio design language), verified with a nota-design mockup before code.
