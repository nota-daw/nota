# Feature Specification: Deactivate tracks

**Feature Branch**: `feat/545-deactivate-tracks`

**Created**: 2026-12-26

**Status**: Agreed

**Input**: Issue [nota-daw/nota#545](https://github.com/nota-daw/nota/issues/545): switch a whole track off, with its devices, to free up resources without removing or bypassing devices one by one.

**Mockup**: [`mockup.html`](mockup.html) — the header, menu, device panel and Mixer strip of a track that is off, coming back, or off with its group. Agreed on 2026-12-26 with the power icon shown only while a track is off, and hosted plug-ins unloaded while it is off.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Switch a track off and back on (Priority: P1)

A producer has a heavy orchestral track they don't need right now. They right-click its header and choose **Deactivate track**. It goes quiet and grey, and its plug-ins leave memory. Later they activate it and it sounds as it did before.

**Why this priority**: This is the request. Mute already skips most processing, so freeing memory is what the feature adds.

**Independent Test**: Deactivate a track with a hosted instrument and an effect, check that it is silent and its plug-ins are unloaded, activate it, and compare its settings and sound with before.

**Acceptance Scenarios**:

1. **Given** a playing track, **When** it is deactivated, **Then** it falls silent without stopping playback or disturbing other tracks.
2. **Given** a track with hosted plug-ins, **When** it is off, **Then** the plug-ins are unloaded, their windows close, and their cards say so.
3. **Given** a track that is off, **When** it is activated, **Then** its plug-ins load in the background with the settings they had, and the header says they are loading.
4. **Given** a muted track, **When** it is switched off and on, **Then** it is still muted.

---

### User Story 2 - The state is clear everywhere and lasts (Priority: P1)

The producer can tell at a glance which tracks are off, in every view, and finds them still off after reopening the project.

**Why this priority**: A silent track with no visible reason looks like a fault.

**Independent Test**: Deactivate a track, look at each view, save, reopen, undo.

**Acceptance Scenarios**:

1. **Given** a track that is off, **When** the user looks at the Arrangement, Mixer, Session or device panel, **Then** it is greyed with nothing moved, and a power icon stands beside its name.
2. **Given** the power icon or the device panel's **Activate** button, **When** clicked, **Then** the track comes back.
3. **Given** a project saved with a track off, **When** it is opened, **Then** the track is off and its plug-ins were never loaded.
4. **Given** a track just switched off, **When** the user undoes, **Then** it is on again.

---

### User Story 3 - Several tracks and groups at once (Priority: P2)

The producer selects several headers, or a group, and switches them all together.

**Why this priority**: Large projects are where resources run out, and they are organised in groups.

**Independent Test**: Deactivate a selection and a group; check each member and one undo step.

**Acceptance Scenarios**:

1. **Given** a selection where any track is on, **When** `0` is pressed with the headers in use, **Then** all go off; pressed again, all come on. Each press is one undo step.
2. **Given** a group switched off, **When** its members are looked at, **Then** they are off with it; when it comes back, a member that was off on its own stays off.

### Edge Cases

- **Soloed track that is off**: its solo is kept but does not silence the others.
- **Armed or monitored track that is off**: neither records nor passes input; both settings are kept.
- **Source of a sidechain, MIDI, or resampling**: the receiving track gets silence or no notes, and the route is kept.
- **Playing Session clip**: stops when its track goes off; slots on it can't be launched.
- **Track being recorded or frozen**: can't be deactivated until that ends.
- **Frozen track**: can be switched off, and comes back still frozen.
- **Quick off and on, or off while a plug-in is still loading**: ends in the last state asked for, with settings intact.
- **Plug-in that fails to load on the way back**: shows today's "couldn't load" card with **Try again** and keeps its settings.
- **Edits while off**: clips, automation, routing and device order can be edited; a plug-in added to the track loads when the track comes on.
- **Moving a track into or out of a group that is off**: it follows the new parent at once.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Users MUST be able to deactivate and activate audio, instrument and group tracks from the header menu, for one track or a selection.
- **FR-002**: `0` MUST do the same when track headers were last used; with clips selected it MUST keep toggling clips.
- **FR-003**: A mixed selection MUST turn off first. One action MUST be one undo step.
- **FR-004**: A track MUST count as off when it or any group above it is off. Each track MUST keep its own state.
- **FR-005**: A track that is off MUST produce no sound, notes or sends, and MUST NOT be processed.
- **FR-006**: A track that is off MUST NOT add to delay compensation.
- **FR-007**: Going off or coming on MUST NOT stop playback or interrupt other tracks.
- **FR-008**: Hosted plug-ins on a track that is off, those inside racks included, MUST be unloaded, including when undo history still refers to them.
- **FR-009**: Activating MUST load them again in the background with the exact settings they had. Until each is ready, an instrument is silent and an effect passes sound through, as when a project opens.
- **FR-010**: Clips, devices, settings, automation, routing, mute, solo, arm and monitor MUST survive unchanged.
- **FR-011**: The state MUST be independent of mute, saved with the project, and carried by duplicate and copy. Projects without it MUST open with every track on.
- **FR-012**: Opening a project MUST NOT load plug-ins of tracks that are off.
- **FR-013**: Export and bounce MUST treat a track that is off as silent and MUST NOT load its plug-ins.
- **FR-014**: The Arrangement, Mixer, Session and device panel MUST show the state as in the mockup, by colour alone and without moving anything.
- **FR-015**: The power icon MUST show only while the track is off, and MUST activate it when clicked. On a member of a group that is off, it MUST activate that group.

### Key Entities

- **Track activity**: on or off, kept per track and group; the effective state also depends on the groups above.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Deactivating a track with a large sampler frees at least 90% of the memory that loading it took, as far as the plug-in itself releases it.
- **SC-002**: With all heavy tracks off, processing load is within 2 percentage points of the same project without them.
- **SC-003**: Every device setting reads the same after switching a track off and on, and after saving and reopening while it is off.
- **SC-004**: No dropout on other tracks when a track is switched during playback.
- **SC-005**: A project whose plug-in tracks are all off opens without loading any plug-in.

## Assumptions

- Return tracks and the Master are not included; the issue is about regular tracks.
- Built-in devices stay in memory: they stop processing, and they are small next to hosted plug-ins.
- Some plug-ins keep shared data for as long as another copy runs; Nota can't free that.
- Freeze stays as it is. Unloading the plug-ins of frozen tracks would be a separate request.
