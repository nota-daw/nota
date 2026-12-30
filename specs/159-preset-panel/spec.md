# Feature Specification: Preset panel for device cards

**Feature Branch**: `feat/159-preset-panel`

**Created**: 2026-12-30

**Status**: Draft

**Input**: Issue [nota-daw/nota#1567](https://github.com/nota-daw/nota/issues/1567): every instrument and effect has a preset field at the top, but it opens a plain menu. Make choosing a preset there more convenient.

**Mockup**: [`mockup.html`](mockup.html) — the panel in every state, live. Agreed on 2026-12-30, including favorites, My presets and Save as….

## Nota Context

**Feature area**: UI (Avalonia) — follow `DESIGN.md`. The managed app also changes, to list saved presets per device and remember favorite presets. The audio engine does not change.

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Try presets one after another (Priority: P1)

A producer has a clip looping through Nota Sampler and wants a different pad. They click the preset field, and a panel opens above the card with the current preset in view. They click Pads, then Glass Pad, and hear it at once. The panel stays open. They press the down key to hear the next one, decide the first sound was better, and click "Back to Warm Pad".

**Why this priority**: This is the request. Today each try means opening a long menu again.

**Independent Test**: On a device with more than 16 presets, open the panel, pick a category, apply three presets without reopening it, then go back to the first sound.

**Acceptance Scenarios**:

1. **Given** a device card, **When** the user clicks the preset field, **Then** the panel opens next to the field with the current preset marked and in view.
2. **Given** the open panel, **When** the user clicks a preset, **Then** it applies at once, the header shows its name, and the panel stays open in the same place.
3. **Given** the open panel, **When** the user presses the down or up key, **Then** the next or previous preset in the list as shown applies and is scrolled into view.
4. **Given** the panel, **When** the user picks a category, **Then** only that category's presets are listed. The sound does not change.
5. **Given** another preset was applied since the panel opened, **When** the user clicks "Back to …", **Then** the sound from the moment of opening returns, with any knob changes it had.
6. **Given** the open panel, **When** the user presses Esc, double-clicks a preset or clicks outside, **Then** the panel closes and the last applied preset stays.

---

### User Story 2 - Find a preset by name (Priority: P1)

The producer remembers that the preset has "bass" in its name. They click the field and type straight away. The list shrinks to the matches, and Enter loads the first one and closes the panel.

**Why this priority**: With 25–40 presets per device, typing is the quickest way to a known sound.

**Independent Test**: Open the panel, type part of a name without clicking anything first, and press Enter.

**Acceptance Scenarios**:

1. **Given** the panel has just opened, **When** the user types, **Then** the text goes into the search field.
2. **Given** a search text, **When** the list updates, **Then** it shows every preset of this device with that text in its name, in any letter case and from all categories, with the matching part marked and the category beside the name.
3. **Given** matches that do not include the current preset, **When** the user presses Enter, **Then** the first match applies and the panel closes. If the current preset is among the matches, Enter only closes the panel.
4. **Given** no matches, **When** the list is empty, **Then** it says that no presets match the text.
5. **Given** a search text, **When** the user presses Esc, **Then** the first press clears the text and the second closes the panel.

---

### User Story 3 - Use my own presets here (Priority: P2)

The producer has saved two sounds for this instrument. They open the panel, click My presets and load one. After changing a few knobs, they click "Save as…" and give the sound a name. It then appears under My presets.

**Why this priority**: Saved presets can be loaded only from the browser today. Stories 1 and 2 are useful without this one.

**Independent Test**: Save a preset from the panel, load a factory preset, then load the saved one from My presets.

**Acceptance Scenarios**:

1. **Given** saved presets for this kind of device, **When** the panel opens, **Then** they are listed under My presets. Presets saved for other devices are not.
2. **Given** a saved preset, **When** the user clicks it, **Then** it applies to this device in place, without adding a device or a track.
3. **Given** the panel, **When** the user chooses "Save as…" and enters a name, **Then** the preset is saved as with today's Save preset command, the header shows its name, and it is in My presets the next time the panel opens.
4. **Given** no saved presets, **When** the user opens My presets, **Then** a line explains how to add one.

---

### User Story 4 - Keep favorites (Priority: P3)

The producer stars the presets they use most. In any project, they open the panel, click Favorites and see only those.

**Why this priority**: A convenience on top of the other stories.

**Independent Test**: Star a factory preset and a saved one, restart Nota, open another project and look in Favorites on the same kind of device.

**Acceptance Scenarios**:

1. **Given** a preset in the list, **When** the user clicks its star, **Then** it is added to or removed from Favorites. The sound does not change.
2. **Given** starred presets, **When** the user opens Favorites on any device of that kind, in any project and after a restart, **Then** those presets are listed with their categories.
3. **Given** no favorites, **When** the user opens Favorites, **Then** a line explains how to add one.

---

### Edge Cases

- **Short lists**: a device with 16 presets or fewer, saved ones included and Init not counted, gets a small list without search, categories or category headings. Saved presets still sit under a My presets heading. Stars, "Save as…" and "Back to …" work the same, and the arrow keys and Enter still work.
- **Presets with no category**: they appear in All only.
- **Drum Rack and Nota Rhythm kits**: kits are listed as presets. Applying one replaces the pads or voices, as today.
- **Nota Mosaic packs**: each pack is a category. A loaded program that is not a preset still shows its name in the field.
- **A sound that cannot be brought back exactly**: "Back to …" is not shown. It never restores only part of a sound.
- **Plug-ins**: a plug-in card that shows the preset field today opens the panel with the presets saved in Nota for that plug-in. Cards without the field stay without it.
- **A preset that fails to load**: the sound and the name stay as they were, the usual message is shown, and the panel stays open.
- **A saved preset deleted or renamed outside the panel**: it is not listed under the old name, also not in Favorites.
- **Two presets with the same name**: both are listed, and only the one in use is marked.
- **The device is removed, or another track is selected, while the panel is open**: the panel closes, and nothing is applied to another device.
- **Undo while the panel is open**: the mark in the list and the name in the header follow the sound.
- **Changed sound**: the header keeps its " *" mark. Clicking the marked preset again reloads it without the changes, and "Back to …" brings them back.
- **Little room**: the panel opens on the side of the field that has space and stays inside the screen. The list scrolls.
- **Typing with the computer keyboard as a piano**: while the panel's search has the focus, letters go into the search and play no notes. Once a preset is picked, or "Back to …" is used, the keyboard leaves the search and plays notes, so the sound can be heard, and Space plays and stops the song. In a short list, which has no search, this is so from the start. A click on the search, or Tab, goes back to it. MIDI controllers and playback carry on.

## Requirements *(mandatory)*

### Functional Requirements

**Opening and layout**

- **FR-001**: Clicking the preset field MUST open the preset panel in place of the menu, on every device card that has the field, on the preset key of small cards, and in the device windows that show the field.
- **FR-002**: The preset field, the previous / next arrows and the preset entries in the header's right-click menu MUST keep their place and behaviour.
- **FR-003**: The panel MUST open with All selected, an empty search, and the current preset marked and in view.
- **FR-004**: A device with more than 16 presets MUST get search, categories and the list. One with 16 or fewer MUST get the small list.
- **FR-005**: The panel MUST match the agreed mockup in all four colour themes.

**Finding**

- **FR-006**: The panel MUST list All, Favorites and My presets, then the device's own categories in library order, each with its number of presets. Init MUST NOT be counted.
- **FR-007**: All MUST show Init first, then My presets, then the factory presets under category headings.
- **FR-008**: The search field MUST have the focus on opening, and MUST search all presets of the device whichever category is selected. Picking a category MUST clear the search. Picking a preset MUST take the focus from the search, so the computer keyboard plays notes.

**Applying**

- **FR-009**: A click on a preset, or the up and down keys, MUST apply the preset at once and leave the panel open and in place. The keys MUST walk the list as shown and wrap at its ends.
- **FR-010**: Applying a preset from the panel MUST be undoable exactly as applying it from the menu is today, one step per preset. A plug-in's saved preset is the exception: the undo history cannot hold a plug-in's state, so loading one, or going back from it, is no undo step. "Back to …" returns the whole state.
- **FR-011**: "Back to …" MUST appear once a preset applied from the panel has changed the starting sound, name the starting preset, and restore the starting sound with its changes as one undo step. An effect inside a rack chain is the exception: none of its changes are in the undo history today, so restoring it is not either. It MUST be hidden when that sound cannot be restored in full.
- **FR-012**: Applying a preset MUST NOT stop playback or recording.
- **FR-013**: Esc, Enter, a double-click on a preset and a click outside MUST close the panel and keep the last applied preset. With a search text, the first Esc MUST only clear it.

**Own presets and favorites**

- **FR-014**: My presets MUST list the presets saved in the user's presets folder for this kind of device, or for this plug-in, and apply them in place.
- **FR-015**: "Save as…" MUST use the existing save flow. It MUST be hidden where the device cannot be saved as a preset today.
- **FR-016**: Users MUST be able to star and unstar any preset except Init. Favorites MUST be kept for all projects and across restarts.

**Access**

- **FR-017**: Every action in the panel MUST be reachable from the keyboard, and its controls MUST have names for screen readers.
- **FR-018**: All new text MUST be available in every interface language Nota ships.

### Key Entities

- **Preset**: a named sound for one kind of device. It comes from the factory library, a kit, a pack or the user's presets folder, and may belong to one category.
- **Favorite**: a mark on one preset, kept for the user rather than the project.
- **Starting sound**: the state of the device when the panel opened, kept until the panel closes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Trying ten presets in a row takes one opening of the panel. Today it takes ten.
- **SC-002**: A preset whose name the user knows loads in one click, a few letters and Enter.
- **SC-003**: The panel is ready to use within 100 ms of the click on the largest built-in list, with 100 saved presets for that device.
- **SC-004**: Every preset that could be chosen from the old menu can be chosen from the panel, on every built-in device.
- **SC-005**: "Back to …", when shown, returns every parameter of the device to its value at opening.

## Assumptions

- The preset is heard on the device itself, from a playing clip or a controller. The panel has no separate preview player.
- The previous / next arrows in the header walk the same list as today, whatever is selected in the panel. They do not visit saved presets.
- The limit of 16 matches the SoundFont picker, which shows a search field from 17 presets.
- The SoundFont picker inside Nota Mosaic and the presets inside a plug-in's own window are not part of this change.
- Showing favorite presets in the browser, and renaming, overwriting or deleting saved presets from the panel, are out of scope. See [nota-daw/nota#849](https://github.com/nota-daw/nota/issues/849) for overwriting.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file carries the AGPL-3.0-only SPDX header
- [ ] No new dependency
- [ ] Audio-thread impact considered: none expected, since presets apply through the path used today
- [ ] No new crossing of the managed/native boundary
- [ ] Smoke test covers the panel: list contents per device, apply and undo, "Back to …", favorites
- [ ] `CHANGELOG.md` `[Unreleased]` entry, `FEATURES.md`, user docs and the shortcuts screen planned
- [ ] UI follows `DESIGN.md`
