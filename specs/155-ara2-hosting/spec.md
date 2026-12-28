# Feature Specification: ARA2 plug-ins on audio clips

**Feature Branch**: `feat/668-ara2-hosting`

**Created**: 2026-12-28

**Status**: Draft

**Input**: Issue [nota-daw/nota#668](https://github.com/nota-daw/nota/issues/668): use ARA 2 plug-ins (Melodyne, SpectraLayers and others) on audio clips, so that the plug-in sees whole clips, analyses them once and plays the edited result in place.

**Mockup**: [`mockup.html`](mockup.html) — adding a plug-in from a clip, analysis, the ARA2 size inside the card and in the panel above the chain, its own window, notes to MIDI, warp, and a missing plug-in.

**Trial**: [`windows-trial.md`](windows-trial.md) — a real plug-in editor inside a 260 high card on Windows.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Correct a vocal without recording it into the plug-in (Priority: P1)

A producer right-clicks a vocal clip and picks an ARA plug-in under **Edit in**. The plug-in appears first in the track's device chain and already has every audio clip on the track. It analyses them in the background. The producer corrects notes in it and hears the corrected vocal in the song.

**Why this priority**: This is the request. Everything else builds on it.

**Independent Test**: Add an ARA plug-in to a track with three audio clips, change one note, and compare playback and an export with the original recording.

**Acceptance Scenarios**:

1. **Given** a track with audio clips, **When** an ARA plug-in is picked under **Edit in**, **Then** it is placed first in the chain, gets every audio clip on the track and opens in ARA2.
2. **Given** the same track, **When** the plug-in is dropped on it from the browser, **Then** the result is the same.
3. **Given** clips being analysed, **When** the song plays, **Then** each clip plays as recorded until it is ready, and shows its progress.
4. **Given** a finished edit, **When** the song is played from any position, looped or exported, **Then** the edited sound is heard at the right place.
5. **Given** a plug-in without ARA, **When** it is added, **Then** it works as it does today.

---

### User Story 2 - Work in the plug-in without leaving the device chain (Priority: P1)

The device card has a third size, **ARA2**, beside S and L. A plug-in whose interface fits the ordinary 260 high card opens inside it. One that needs more height opens in the panel above the chain, as XL does for built-in devices. Nota picks the place.

**Why this priority**: The interface is the only way to edit with these plug-ins.

**Independent Test**: Open ARA2 for a plug-in that fits and for one that needs 600 px of height, then scroll the chain, open a dialog and use the transport keys.

**Acceptance Scenarios**:

1. **Given** a plug-in that fits, **When** ARA2 is chosen, **Then** its interface is inside the card, and the card is wider but no taller than its neighbours.
2. **Given** a plug-in that does not fit, **When** ARA2 is chosen, **Then** its interface opens in the panel above the chain and the card says where it is.
3. **Given** a plug-in larger than the panel, **When** it is open there, **Then** the user can scroll to every part of it and change the panel's height.
4. **Given** either place, **When** the user picks another of the track's clips in the arrangement, **Then** the plug-in is told to show that clip.
5. **Given** ARA2 is open, **When** the user moves the editor to its own window, **Then** the card says so, and the editor is never shown twice.
6. **Given** the card is partly scrolled out of view, **When** the chain is drawn, **Then** no part of the plug-in covers the browser or any other panel.
7. **Given** a menu or dialog of Nota's overlaps the plug-in, **When** it is open, **Then** it is fully visible.

---

### User Story 3 - Keep arranging after the edit (Priority: P1)

The producer moves, trims, splits, copies and deletes edited clips. The corrections stay with the audio they belong to.

**Why this priority**: Without this, the first arrangement change would lose or misplace the work.

**Independent Test**: Edit a note, then move, trim, split, copy and delete the clip, undoing each step, and listen after each one.

**Acceptance Scenarios**:

1. **Given** an edited clip, **When** it is moved, trimmed or split, **Then** its edits stay on the same audio.
2. **Given** an edited clip, **When** it is copied and the copy is edited, **Then** the original does not change.
3. **Given** a new audio clip on the track, **When** it is recorded, imported or moved there, **Then** the plug-in gets it.
4. **Given** any of these changes, **When** it is undone, **Then** the arrangement and the plug-in's edits are as before.

---

### User Story 4 - Open the project later, or elsewhere (Priority: P1)

The edits are saved with the project. On a computer without the plug-in, the clips play as recorded and the edits are kept.

**Why this priority**: Losing an edited vocal is worse than not having the feature.

**Independent Test**: Save, reopen and compare. Then open and save the project without the plug-in, and open it again with the plug-in.

**Acceptance Scenarios**:

1. **Given** a saved project, **When** it is reopened, **Then** the edits are there and the export is the same as before.
2. **Given** a computer without the plug-in, **When** the project is opened, **Then** the clips play as recorded and the card says the plug-in is missing.
3. **Given** the project was saved there, **When** it is opened again with the plug-in, **Then** all edits are back.

---

### User Story 5 - Stretch with the plug-in (Priority: P2)

A warped clip follows the song's tempo, stretched by the plug-in in one pass.

**Why this priority**: Stretching twice damages the sound, but many vocal edits need no warp.

**Independent Test**: Warp an edited clip, change the tempo, and check timing and which side did the stretching.

**Acceptance Scenarios**:

1. **Given** a warped clip and a plug-in that can stretch, **When** it plays, **Then** it follows Nota's tempo and warp markers and Nota does not stretch it too.
2. **Given** a plug-in that cannot stretch, **When** warp is on, **Then** the clip plays at its recorded speed and its Warp section says so.

---

### User Story 6 - Turn the plug-in's notes into MIDI (Priority: P3)

**Convert** offers the notes the plug-in found, corrections included, as a new MIDI track.

**Why this priority**: Useful, but Nota already converts audio to MIDI by itself.

**Independent Test**: Correct a note, convert the clip, and compare the MIDI notes with those in the plug-in.

**Acceptance Scenarios**:

1. **Given** a plug-in that shares its notes, **When** the clip is converted with them, **Then** a new MIDI track has the same pitches at the same times.
2. **Given** a plug-in that does not, **When** the menu is opened, **Then** only today's conversions are listed.

### Edge Cases

- The plug-in fails on a clip: that clip plays as recorded and says so; the others are not affected.
- The audio file is missing: the clip is silent, as today, and its edits are kept.
- The plug-in is bypassed or removed: clips play as recorded. Undoing a removal brings the edits back.
- A second ARA plug-in is added to the track: it loads as an ordinary effect, and its card says that another plug-in already has the clips.
- An ARA plug-in is moved from the first place in the chain: it still plays the clips, before the other effects.
- An ARA plug-in is on a MIDI, group, return or master track: it works as an ordinary effect, without ARA2.
- A clip has several takes: the plug-in gets the audio that is heard. Changing the take gives it the other audio, and each take keeps its edits.
- A clip is reversed, looped or repitched in Nota: the result sounds the same as without the plug-in, apart from the edits.
- A plug-in's interface changes its size while open: Nota checks again whether it fits, but moves it only when ARA2 is next opened.
- The system cannot show a plug-in inside Nota's window: ARA2 opens its own window instead.
- The system can show it there but cannot cut it to a part (macOS): it is hidden while part of it is scrolled away, and opens in its own window when its place is too small for it.
- The plug-in cannot read the edits saved in a project: the clips play without them, and they stay in the project until a version of the plug-in can.
- A clip loops more than 16,384 times: it plays as recorded.
- The project closes or Nota quits during analysis: it closes without waiting for the analysis to end.

## Requirements *(mandatory)*

### Functional Requirements

**Plug-in and clips**

- **FR-001**: Nota MUST recognise which installed plug-ins support ARA 2, and list them under **Edit in** in the menu of an audio clip. With none installed, the item is not shown.
- **FR-002**: An ARA plug-in added to an audio track MUST get every audio clip on it, whichever way it was added.
- **FR-003**: Each track MUST have at most one plug-in that plays its clips.
- **FR-004**: The plug-in MUST be told about clips that are added, moved, trimmed, split, copied, changed or deleted, and about tempo and time signature changes.
- **FR-005**: Every such change MUST be undone and redone together with the plug-in's edits to those clips.
- **FR-006**: A clip played by the plug-in MUST be marked in its title.

**Sound**

- **FR-007**: The plug-in's output MUST replace the clip's own sound, in time with the song, and then pass through the other devices on the track.
- **FR-008**: A clip MUST play as recorded until its analysis is ready, and show its progress. Analysis MUST NOT stop playback or editing.
- **FR-009**: Export, freeze and bounce MUST contain the edited sound, and MUST wait for an unfinished analysis. The user can cancel.
- **FR-010**: A clip's gain, fades and automation MUST work as they do without the plug-in.
- **FR-011**: With warp on, exactly one of Nota and the plug-in MUST stretch the clip. If the plug-in cannot, the clip plays at its recorded speed and Nota says so.

**Interface**

- **FR-012**: The card of a plug-in that plays clips MUST offer **S**, **L** and **ARA2**. Other plug-ins keep S and L.
- **FR-013**: Nota MUST open the interface inside the card when it fits the height of the ordinary 260 high card, and in the panel above the chain when it does not. The user is not asked.
- **FR-014**: Inside the card, the card MUST keep its height and grow only in width, up to the width the plug-in needs.
- **FR-015**: The panel MUST open 460 high, be resizable, and scroll when the plug-in is larger.
- **FR-016**: The plug-in's interface MUST be shown at its own scale, never shrunk to fit.
- **FR-017**: The interface MUST be movable to its own window and back, and be shown in one place at a time.
- **FR-018**: The interface MUST stay within its card or panel, and MUST NOT cover Nota's menus, dialogs or other panels.
- **FR-019**: Nota's transport keys MUST work while the plug-in has the focus, under the same rules as in today's plug-in windows. Typing in the plug-in's text fields MUST still work.

**Project**

- **FR-020**: The plug-in's edits MUST be saved in the project and restored when it is opened, including through autosave and saving a copy.
- **FR-021**: When the plug-in is missing or fails to load, its edits MUST be kept unchanged and saved again with the project.
- **FR-022**: Projects without ARA plug-ins MUST open and sound as before.
- **FR-023**: Closing a project, removing the plug-in or quitting MUST close the interface first and MUST NOT hang.

**Notes**

- **FR-024**: When the plug-in shares its notes, **Convert** MUST offer them as a new MIDI track, corrections included.

### Key Entities

- **ARA plug-in on a track**: the one device that plays the track's audio clips; has its own saved edits.
- **Audio source**: a recording the plug-in has analysed once, however many clips use it.
- **Edited version**: the plug-in's changes to a source. Clips split from each other share one until either is edited apart; a copy gets its own.
- **Clip region**: which part of an edited version plays, and when.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: From a clip to an open ARA plug-in takes one menu choice, with no recording into the plug-in.
- **SC-002**: With no edits made, playback through a plug-in that passes audio unchanged matches the original clip sample for sample, at every start position tested.
- **SC-003**: After save and reopen, an export matches the one made before, within the plug-in's own repeatability.
- **SC-004**: A project saved on a computer without the plug-in loses none of its edits.
- **SC-005**: Analysis and editing cause no dropouts in a project that plays without them.
- **SC-006**: In 20 open, close and quit cycles, with analysis running in half of them, Nota never hangs or crashes.
- **SC-007**: In every state of the mockup, no plug-in interface is drawn outside its card, panel or window.

## Scope

In scope: VST3 on Windows and macOS first; audio clips in the arrangement.

Out of scope for this feature:

- Audio Units. They follow once VST3 works.
- A separate process for plug-ins. The issue asks for ARA to work in one, but Nota runs plug-ins in its own process and only scans them separately.
- Clips in the Session view, which play as today.
- Tempo, chords and key found by a plug-in, and drawing its notes in Nota's clip editor.
- Exchanging edits between different plug-ins.

## Assumptions

- The ARA SDK (Apache-2.0) is accepted as a new dependency and listed with the other third-party licences.
- CLAP hosting ([nota-daw/nota#1538](https://github.com/nota-daw/nota/pull/1538)) changes some of the same parts. This work does not wait for it, and whichever is merged second resolves the overlap.
- On Linux, ARA2 opens its own window until showing a plug-in inside Nota's window has been tried there.
- OpenVoxTuner is the test plug-in for the interface and for loading. It shares no notes and does not stretch, so stories 3 to 6 also need a plug-in that edits clips, such as Melodyne or the ARA SDK's test plug-in.
- Displays scaled above 100 % and macOS still need the trial that was done on Windows.
