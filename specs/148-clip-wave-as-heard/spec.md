<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: The clip's wave as it sounds

**Feature Branch**: not created yet; written on `feat/116-advanced-envelope-editing`, on which it builds

**Created**: 2026-12-23

**Status**: Draft

**Mockup**: [`mockup.html`](mockup.html) — the audio clip editor and the arrangement with every state, live, in both Studio themes (agreed 2026-12-23, with ADSR in the envelope list and the filled title band)

**Input**: The wave behind a clip envelope does not change when the envelope does, in the editor
or on the arrangement. ADSR has a tab of its own, whose panel section is also called "Envelope".
Clips on the arrangement should have a filled title band. GitHub issue: [#1456](https://github.com/nota-daw/nota/issues/1456).

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`)
- [x] Managed app (C#, `src/managed/*`)
- [x] UI (Avalonia) — follow `DESIGN.md` (Studio) — **main area**
- [ ] Plugin hosting (`pluginhost/`)
- [ ] Build / packaging / CI (`scripts/`, `.github/`)
- [ ] Docs only

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Where things stand today**:

- An audio clip plays its sample times its gain, its ADSR and its Volume envelope. The drawn wave
  follows the gain and the ADSR, and ignores Volume.
- In Envelope mode the ADSR is not shown at all, though it shapes the wave behind the line.
- The editor shows the whole sample with the played part between brackets. The envelope is spread
  over the whole width, so on a trimmed clip a point does not sit over the sound it changes.
- The Tinted clip style writes the name on the clip's tint. The Solid style already has a band.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See what the volume does to the wave (Priority: P1)

I pull a volume point down and the wave under it shrinks, in the editor and on the arrangement.

**Why this priority**: it is the request; the rest makes the same screen clearer.

**Independent Test**: loop a clip, drag a volume point from top to bottom, and compare the wave
under it in both places before, during and after the drag.

**Acceptance Scenarios**:

1. **Given** a clip with Volume points, **When** I open it, **Then** the solid wave is the sample times gain, ADSR and Volume, and the unshaped sample stays as a pale outline.
2. **Given** a drag of a point, a segment or a panel value, **When** it moves, **Then** the wave follows in the editor and on the arrangement before I let go; **When** I press Esc, **Then** both go back.
3. **Given** Volume at the bottom, **When** I look at that stretch, **Then** only the outline is there.
4. **Given** Pan points, **When** I edit them, **Then** the wave does not change.
5. **Given** no Volume points and a plain ADSR, **When** I open the clip, **Then** it looks as it does today, with no outline.
6. **Given** a trimmed, warped or reversed clip, **When** I edit an envelope, **Then** each point sits over the sound it changes.
7. **Given** a clip looped on the arrangement, **When** it has Volume points, **Then** the shape repeats with every pass, while the ADSR spans the whole clip.
8. **Given** a change made elsewhere (undo, redo, reset, paste, another clip that shares the source), **When** it lands, **Then** both waves show it.

---

### User Story 2 - One place for everything that shapes the clip (Priority: P1)

I open the envelope list and find Volume, Pan and ADSR together.

**Why this priority**: two things called "Envelope" in two tabs are what made this confusing.

**Independent Test**: set every ADSR value through the list, the panel and the handles, and check
nothing that the tab could do is missing.

**Acceptance Scenarios**:

1. **Given** the audio editor, **When** I look at its tabs, **Then** they are Sample and Envelope.
2. **Given** Envelope mode, **When** I open the list, **Then** it has Volume, Pan and ADSR, each with what is in use: the number of points, or on / off.
3. **Given** ADSR is picked, **When** I use the handles, the sliders, the curve cells or Alt-drag, **Then** they work as in the old tab, and the panel section is titled "ADSR".
4. **Given** ADSR is picked, **When** I look at the tools, **Then** those that do nothing here are off.
5. **Given** Volume is picked and the ADSR is not plain, **When** I look at the canvas, **Then** the ADSR is a faint dashed line with its name; **Given** ADSR is picked, **Then** Volume is that line.
6. **Given** the Reset menu, **When** I open it, **Then** it also resets the ADSR, and "Reset all envelopes" includes it, as one undo step.
7. **Given** a MIDI clip, **When** I open its list, **Then** it is unchanged: a MIDI clip has no ADSR.

---

### User Story 3 - Clips with a filled title band (Priority: P2)

Clips on the arrangement stand out, and their names read at a glance.

**Independent Test**: compare audio, MIDI, short, selected, off, looped and recording clips in all
four themes.

**Acceptance Scenarios**:

1. **Given** the Tinted clip style, **When** a row is tall enough for the name, **Then** the clip has a band at the top filled with its track colour, and the name on it in readable ink.
2. **Given** a short row, **When** the name does not fit, **Then** a thin band stays and the content keeps the height.
3. **Given** a selected clip, **When** I look at it, **Then** it keeps the light outline; the band does not turn orange.
4. **Given** an audio clip, **When** its ADSR handles show, **Then** the line and handles lie below the band.
5. **Given** a clip that carries no label, **When** I look at it, **Then** it has the band without a name.
6. **Given** the Solid clip style, **When** I use it, **Then** it looks as it does today.

### Edge Cases

- A clip deactivated with 0 keeps its veil over the band too.
- A looped clip's outline notches cut the band as they cut the body.
- In the editor, a clip looped on the arrangement shows one pass of its material, and Volume lies over that pass.
- Stacked left and right waves are both shaped.
- A clip being resized shows its real audio with the shape it had.
- Very short clips (under 12 px) show no ADSR line, as today.
- A Session slot opens in the same editor and gets stories 1 and 2; its cell in the grid is out of scope.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The editor and the arrangement MUST draw an audio clip's wave as sample × gain × ADSR × Volume, at the positions the engine applies them.
- **FR-002**: The editor MUST show the wave before ADSR and Volume as a pale outline whenever they change it. The outline includes the clip gain.
- **FR-003**: Pan MUST NOT change the wave.
- **FR-004**: The wave MUST follow a drag while it lasts in both views, and return on cancel.
- **FR-005**: In the editor an envelope MUST lie over the played part of the sample; new points can only be placed there. Envelope mode opens with the played part across the whole width, and leaving it brings the earlier view back.
- **FR-006**: The arrangement MUST repeat the Volume shape with each pass of a looped clip.
- **FR-007**: The envelope list MUST hold Volume, Pan and ADSR with what is in use. The ADSR tab goes.
- **FR-008**: Every ADSR control, gesture, read-out and undo step MUST stay, in the editor and on the arrangement.
- **FR-009**: The ADSR panel section MUST be titled "ADSR", and MUST come with Clip, Playback and Warp.
- **FR-010**: While Volume is edited a non-plain ADSR MUST show as a faint named line, and the other way round.
- **FR-011**: Reset MUST offer the ADSR alone and in "Reset all envelopes", each as one undo step.
- **FR-012**: The Tinted clip style MUST draw a title band in the full track colour with the name in readable ink, for audio and MIDI clips and drag previews. The red box of a recording in progress stays.
- **FR-013**: Notes, wave, ADSR line and handles MUST start below the band, and hit areas MUST match what is drawn.
- **FR-014**: Sound, saved projects and the Solid clip style MUST NOT change.

## Success Criteria *(mandatory)*

- **SC-001**: At any place in a clip, the drawn height matches the played level within one pixel.
- **SC-002**: During a drag both waves are redrawn with every pointer move, without visible lag on 200 clips.
- **SC-003**: Every action of the old ADSR tab is reached in the same number of clicks or one more.
- **SC-004**: Clip names take the more readable of the two inks and keep a contrast of at least 4.2 : 1 on their band in all themes and track colours, as in the Solid style.

## Assumptions

- A MIDI clip's Velocity and Volume envelopes do not change how its notes are drawn; that is a separate request.
- The band applies to the arrangement only. The Tinted style is changed in place, without a new setting.
- Going to "ADSR as a tab" is not kept as an option.
