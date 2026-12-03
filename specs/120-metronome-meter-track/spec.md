<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Feature Specification for the metronome pattern editor and Time Signature Track

**Feature branch** `feat/metronome-meter-track`

**Created** 2026-12-02

**Status** Draft

**Input** [Issue #588](https://github.com/nota-daw/nota/issues/588)

## User Scenarios & Testing

### User Story 1 — Arrange a song with changing meters (P1)

**Why this priority** — The project's meter regions establish the ruler, editing grid, and click through a song.

**Independent test** — Set up a song that changes from 4/4 to 7/8 to 6/8 to 5/4, then seek and play through each boundary with the track visible and hidden.

1. Given an existing project in 4/4, when a 7/8 marker is added later in the song, then the ruler, Piano Roll grid and click reflect the new meter from that marker.
2. Given multiple regions, when a marker is edited, moved or deleted, then each affected region updates across the ruler, grid and click. Undo and redo restore the corresponding marker state.
3. Given a hidden or collapsed Time Signature Track, when playback crosses a marker, then the change takes effect at the same position. Saving and reopening restores the musical settings.

### User Story 2 — Build reusable click patterns (P2)

**Why this priority** — A custom accent sequence makes irregular meters easier to follow.

**Independent test** — Create and save a 7/8 pattern, assign it to one region, and assign a different pattern to another 7/8 region.

1. Given the existing metronome control, when the user right-clicks it, then an editor opens with Click Pattern, Sounds and Options tabs.
2. Given a 7/8 region, when the user configures 3+4 grouping and sets subdivisions to strong, normal or muted, then playback reflects those choices. The user can configure any combination of the three states.
3. Given a custom click sample and a saved preset, when the preset is loaded and applied, then the pattern and selected click sounds return. Editing one region does not overwrite another region's assignment.
4. Given the Click Pattern tab, when the user opens a pattern, then the click count and preset picker are visible above the subdivision grid. Each column shows one click position and its current accent level. The user can select an accent level directly in the grid.

### User Story 3 — Adjust visual accents independently (P3)

**Why this priority** — The visible grid can describe phrasing independently of the click.

**Independent test** — Mark a line as thick where the click is muted, and leave a normal line where a strong click plays. Check both editors.

1. Given an irregular meter or triplet grid, when the user selects individual subdivisions for thick lines, then Arrangement and Piano Roll draw those accents at the corresponding project positions.
2. Given separate audible and visual accents, when either is edited, then the other retains its settings.

### Edge Cases

- Existing projects open with their saved meter and usual metronome behavior.
- Seeking, starting mid-song and looping across a marker use the meter and pattern at the playback position.
- Equal adjacent meters can carry distinct patterns and visual accents.
- If an imported click sample is unavailable, the metronome remains usable with built-in sounds.
- A Piano Roll clip can span a meter boundary or start inside a meter region.

## Requirements

### Functional Requirements

- **FR-001** Place a collapsible, hideable Time Signature Track directly below Sections, with a transport visibility button next to Assistant. Visibility affects the editor layout only. Keep the existing Return and Master footer layout.
- **FR-002** Allow adding, editing, moving and deleting meter markers. A marker starts a region through the next marker. The initial region covers the start of the project.
- **FR-003** Snap markers to bar boundaries. Keep later markers anchored to their bar numbers when an earlier meter changes the lengths of preceding bars. Each marker starts a full bar in its new meter.
- **FR-004** Apply the active meter consistently to the Arrangement ruler, Piano Roll grid and metronome. Marker edits participate in undo and redo.
- **FR-005** Keep the existing metronome toggle workflow and open the editor via right-click. Provide Click Pattern, Sounds and Options tabs.
- **FR-006** Support arbitrary strong, normal and muted subdivisions, including groupings such as 3+4 and 2+2+3. Allow assigning different patterns to regions with identical meters.
- **FR-007** Support importing custom audio for metronome click sounds and saving and loading user presets.
- **FR-008** Allow independent thick-grid-line placement at individual subdivisions, including triplets, in both Arrangement and Piano Roll.
- **FR-009** Persist meter markers, their click and visual accents, and custom sound selections across project save and reopen. Provide a compatible default for projects without these settings.
- **FR-010** Preserve tempo automation and Time Scale Tool behavior. A meter edit changes the musical grid and click while retaining clip and tempo automation positions.
- **FR-011** Keep click playback and meter changes reliable when seeking or looping, including loops whose start is inside a bar or region.
- **FR-012** Present the Click Pattern tab as a compact popover anchored to the metronome button. Put **Clicks** and **Pattern** controls above a grid with one editable column per subdivision. Use three labeled levels for strong, normal and muted. The pattern's click count sets the number of subdivisions in the bar while the Time Signature Track determines the meter.
- **FR-013** Apply meter changes as steps at bar boundaries while other automation plays or is edited. Allow users to double-click empty lane space or right-click the track to open the meter editor at the nearest bar, drag a marker to an empty bar, and see the active meter in Transport.

### Key Entities

- **Meter region** — A timeline start position, a time signature, and assigned click and visual accents.
- **Click pattern** — A set of subdivision positions and their strong, normal or muted states.
- **Grid accents** — Subdivision positions that use thicker vertical lines.
- **Metronome preset** — A reusable collection of pattern and click sound settings.

## Success Criteria

### Measurable Outcomes

- **SC-001** A project cycling through 4/4, 7/8, 6/8 and 5/4 shows and plays all three transitions at their marked positions, including after save and reopen.
- **SC-002** Two regions in the same meter retain distinct patterns, and a user can save then reload a custom pattern and sound selection.
- **SC-003** Matching subdivisions show the configured visual accents in both editors, even when their audible click is muted.
- **SC-004** Hiding the Time Signature Track, seeking into a region and looping across a boundary each preserve the expected meter and pattern at the playback position.
- **SC-005** A legacy single-meter project and an existing tempo-automation project retain their prior behavior before the user adds meter changes.

## Assumptions

- The existing project time signature is the starting meter for a project with no marker edits.
- Saved presets are reusable across projects. A region retains the musical choices saved with the project.
- The current meter editing and click shortcuts retain their existing actions unless the approved feature explicitly adds a gesture.
- The supplied UI reference guides the layout of the Click Pattern tab. The popover, controls, grid and typography follow Nota's design system.
