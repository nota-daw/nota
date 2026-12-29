# Feature Specification: Solo and mute on tracks

**Feature Branch**: `feat/370-solo-mute`

**Created**: 2026-12-28

**Status**: Implemented

**Input**: Issue [nota-daw/nota#370](https://github.com/nota-daw/nota/issues/370), points 2 to 5: show which tracks a solo silences, dim tracks that are not heard, solo one track alone with a modifier click, and keep chosen tracks audible during solo.

**Mockup**: [`mockup.html`](mockup.html) — the buttons, dimmed clips and header menu in every state, live. Agreed on 2026-12-28 with a still tint, not a pulse, on M while a solo silences the track, and a click on that M clearing every solo.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See what is not heard, and why (Priority: P1)

A producer solos the bass in a large project. Every track the solo silences shows a tinted M, and its clips dim. Tracks they muted themselves keep the solid M. One click on any tinted M brings the whole mix back.

**Why this priority**: Today a track silenced by a solo looks the same as one that plays. This is the main complaint in the issue.

**Independent Test**: Mute one track, solo another, look at the buttons and clips in each view, then click a tinted M and compare with the state before the solo.

**Acceptance Scenarios**:

1. **Given** nothing soloed, **When** a track is soloed, **Then** M is tinted on every track the solo silences, and the soloed track's M is plain.
2. **Given** a track the user muted, **When** another track is soloed, **Then** its M stays solid.
3. **Given** two soloed tracks, **When** a tinted M is clicked, **Then** both solos go off, no tint remains, and every mute is as it was before the solos.
4. **Given** a muted track or one silenced by solo, **When** the user looks at the Arrangement, **Then** its clips are dimmed but readable, and can be selected, moved and edited as usual.
5. **Given** tracks silenced by a solo, **When** the solo ends, **Then** tint and dimming go at once.

---

### User Story 2 - Audition one track after another (Priority: P2)

The producer Alt-clicks S on track after track. Each click leaves only that track soloed.

**Why this priority**: It turns two or more clicks per comparison into one, and is useful without solo safe.

**Independent Test**: Solo two tracks, Alt-click a third, then Alt-click it again.

**Acceptance Scenarios**:

1. **Given** other tracks soloed, **When** S on a track is Alt-clicked, **Then** it is the only soloed track.
2. **Given** a track that is the only one soloed, **When** its S is Alt-clicked, **Then** nothing is soloed.
3. **Given** a track soloed among others, **When** its S is Alt-clicked, **Then** it stays soloed and the others go off.
4. **Given** a plain click on S, **Then** it adds or removes that solo and leaves the others, as today.

---

### User Story 3 - Keep a track audible during solo (Priority: P2)

The producer marks a reference track solo safe. It keeps playing whatever they solo, and is still solo safe when the project is reopened.

**Why this priority**: It needs the first two stories to be seen and used well, and serves fewer projects.

**Independent Test**: Mark a track solo safe, solo another, check that both are heard, save and reopen.

**Acceptance Scenarios**:

1. **Given** a track, **When** its S is Shift-clicked or **Solo safe** is chosen in its menu, **Then** it becomes solo safe and a tinted shield replaces the letter S. The same action turns it off.
2. **Given** a solo-safe track, **When** another track is soloed or Alt-clicked, **Then** the solo-safe track is still heard, its M is plain and its clips are not dimmed.
3. **Given** a solo-safe track, **When** nothing is soloed, **Then** it sounds like any other and silences nothing.
4. **Given** a solo-safe track, **When** it is soloed itself, **Then** the shield takes the solid solo fill and the track behaves as soloed.
5. **Given** a project with a solo-safe track, **When** it is saved and reopened, **Then** the track is still solo safe.

### Edge Cases

- **Muted and solo safe**: mute wins; the track is silent with a solid M.
- **Soloing a muted track**: its mute is lifted for the solo and returns afterwards, as today. This holds whichever way the solo ends: plain click, Alt-click elsewhere, or a tinted M.
- **Groups**: a soloed or solo-safe group keeps everything in it audible. A group with a soloed or solo-safe member is not silenced, so its M is plain.
- **Member of a muted group**: its clips are dimmed. Its own M stays plain, because neither it nor a solo did this.
- **Tracks routed into another track**: a track feeding a soloed track is heard, so it is not marked. A track that only carries a soloed track's sound has a plain M, while its own clips, which are not heard, are dimmed.
- **Deactivated track**: its solo and solo safe are kept but do nothing. It keeps the deactivated look, with no tint or second dimming.
- **Returns and Master**: never silenced by solo, so they get neither a tint nor solo safe.
- **Folded group or hidden Mixer strips**: the existing marker for a hidden soloed track stays.
- **Soloed track deleted or brought back by undo**: tint and dimming follow the solos that remain.

## Requirements *(mandatory)*

### Functional Requirements

**Seeing what is silent**

- **FR-001**: While any solo acts, M MUST take the tint shown in the mockup on every track and group the solo silences and that is not muted itself.
- **FR-002**: The tint MUST be still and MUST be distinct from the solid fill of a track's own mute in every colour theme.
- **FR-003**: Clicking a tinted M MUST clear every solo, and MUST NOT mute the track or change any track's own mute.
- **FR-004**: A solid or plain M MUST keep today's behaviour.
- **FR-005**: The Arrangement MUST dim the clips of every track whose clips are not heard because of its own mute, a group's mute, a mute on the track it is routed into, or a solo. A send that is still heard counts as heard. So do notes sent to an external synth, whatever the audio output of their track.
- **FR-006**: Dimming MUST be lighter than on a deactivated track, and dimmed clips MUST stay fully editable.
- **FR-007**: What is marked MUST always match what is heard, including groups and tracks routed into other tracks.

**Soloing**

- **FR-008**: Alt-click on S MUST solo that track alone. If it is already the only solo, it MUST clear it.
- **FR-009**: Plain click on S MUST keep adding and removing single solos.

**Solo safe**

- **FR-010**: Users MUST be able to turn solo safe on and off for audio, instrument and group tracks by Shift-clicking S or from the track menu, where it is ticked while on.
- **FR-011**: From the menu it MUST apply to all selected headers. If any of them is not solo safe, all MUST become so.
- **FR-012**: A solo-safe track MUST stay audible while others are soloed, and MUST NOT silence others by itself.
- **FR-013**: Solo safe MUST only change when the user changes it, MUST be saved with the project, and MUST be carried by duplicate and copy. Projects without it MUST open with it off everywhere.
- **FR-014**: Export and bounce MUST treat solo-safe tracks as playback does.

**Everywhere**

- **FR-015**: The Arrangement, Mixer (compact strips included) and Session MUST show the same button states and accept the same clicks.
- **FR-016**: The track inspector's Solo and the stereo map MUST agree with solo safe: a solo-safe track is not shown as silenced.
- **FR-017**: The tooltips of M and S MUST name the current state and the modifier clicks, and the shortcuts list MUST include them.
- **FR-018**: Changes made from a controller, Nota Remote or MCP MUST update tint and dimming at once. A mute sent from those MUST still mute the track, tinted or not.
- **FR-019**: MCP MUST be able to read and set solo safe.
- **FR-020**: Changing solo or solo safe during playback MUST NOT stop playback or cause a dropout.

### Key Entities

- **Solo safe**: on or off, kept per track and group, independent of solo and mute.
- **Silenced by solo**: never stored; it follows from solos, solo safe, groups and routing.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In a project mixing groups, routed tracks, mutes, solos and solo-safe tracks, the marked tracks match the silent ones in 100% of checked combinations.
- **SC-002**: Moving a solo from one track to another takes one click, whatever number of tracks was soloed.
- **SC-003**: Returning from any number of solos to the full mix takes one click, and every mute reads as before.
- **SC-004**: Buttons and clips show a change within 100 ms in a project with 100 tracks.
- **SC-005**: Tinted and solid buttons pass the project's readability checks in all four built-in themes.
- **SC-006**: Existing projects sound the same as before.

## Assumptions

- Mute and solo are not part of undo today, and neither is solo safe. Undoing or redoing another edit leaves solo safe as the user last set it (FR-013).
- Alt means Option on macOS.
- A solo-safe track is not marked in any way beyond the shield while others are soloed.
- Muting one silenced track without leaving solo is done from a controller, Nota Remote or MCP; on screen, solo is cleared first. This is the agreed trade-off.
- The colours of Mute and Solo stay as they are.
- Out of scope, still open in #370: duplicating tracks by dragging, Alt-click on arm, new button colours, a monitor button on instrument tracks, and an options tab.
