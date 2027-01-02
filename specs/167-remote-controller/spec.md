# Feature Specification: Controller screen in Nota Remote

**Feature Branch**: `feat/remote-controller`

**Created**: 2027-01-02

**Status**: Draft

**Input**: Issue [nota-daw/nota#1622](https://github.com/nota-daw/nota/issues/1622): one screen on the phone to play keys or pads and turn knobs at the same time, with the LED display showing it, and a layout that adapts like the app's on-screen controller.

**Mockup**: [`mockup.html`](mockup.html) — the screen at eight sizes, on three kinds of track, with the menu and several fingers. Agreed on 2027-01-02, with two requests: four tabs, and more room between Keys, Pads, Scale and Chords.

## Nota Context

**Feature area**: Nota Remote, the phone page and its server.

**Builds on**: [`specs/114-remote-led-display`](../114-remote-led-display/spec.md), [`specs/151-onscreen-controller`](../151-onscreen-controller/spec.md) and [`specs/163-led-screens`](../163-led-screens/spec.md). Their rules on pictures, data rate, permissions, following and undo stay in force.

**Nota docs to keep in mind**: [`ARCHITECTURE.md`](../../ARCHITECTURE.md), [`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Play and shape at once (Priority: P1)

A player holds a chord with one hand and opens the filter with the other. They see the filter's curve move on the display and hear the change. They turn a second knob with another finger without letting go of the first.

**Why this priority**: It is the request. Today keys, pads and knobs are on separate screens, and a phone can hold one knob at a time.

**Independent Test**: On a phone, hold three keys and turn two knobs. All five touches work until each finger is lifted.

**Acceptance Scenarios**:

1. **Given** an instrument track, **When** the user holds keys and turns a knob, **Then** the notes keep sounding, the parameter changes in Nota and the display shows it.
2. **Given** one knob is held, **When** another is turned and let go, **Then** the first still follows its finger.
3. **Given** two knobs were turned in one go, **When** the user undoes, **Then** each knob is its own step.
4. **Given** a Drum Rack on its Pad page, **When** two of its knobs are held and one is let go, **Then** the display stays on that pad until the second is let go too.
5. **Given** a page or device change while a knob is held, **Then** the held knob is let go and no other parameter moves.

---

### User Story 2 - One screen that fits any phone (Priority: P1)

The same screen works upright, on its side and on a tablet. The display, all eight knobs and the keys or pads are always there. Less room makes them smaller; none of them is dropped.

**Why this priority**: The user asked for the app's adaptive layout.

**Independent Test**: Open the screen at the mockup's eight sizes and compare.

**Acceptance Scenarios**:

1. **Given** any phone from 360 × 540, **When** the screen opens, **Then** the display, eight knobs and the playing surface are visible without scrolling, and nothing overlaps.
2. **Given** a phone on its side, **Then** the display and knobs sit side by side above the keys.
3. **Given** a tablet, **Then** keys and pads are both on the screen.
4. **Given** the expand button, **When** it is on, **Then** the list of screens is hidden and the keys get its room. The same button brings it back.
5. **Given** Keys, Pads, Scale and Chords, **Then** they are equal cells across the free width, with a clear gap between them.

---

### User Story 3 - Four tabs (Priority: P1)

The user sees Controller, Scenes, Mixer and the three-dot menu. Pads, Keys, XY, CC and Macros open from the menu and work as before. The menu also has the settings that were in the header's menu.

**Why this priority**: Requested with the mockup.

**Independent Test**: Reach every screen and every setting from the tabs and the menu.

**Acceptance Scenarios**:

1. **Given** the page, **When** the user opens the menu, **Then** it lists the five other screens first and then the settings.
2. **Given** a screen from the menu is open, **Then** the menu tab is picked and shows that screen's name.
3. **Given** a phone that was last on a screen now in the menu, **When** it connects again, **Then** that screen opens.
4. **Given** a new phone, **Then** Controller opens first.

---

### User Story 4 - Pads, scales and chords (Priority: P2)

On a drum track the surface opens on pads with their names, on an instrument track on keys. The user can switch to a scale or to chords in the project's key, and move by octaves.

**Independent Test**: Step between a drum track and an instrument track, and try each mode.

**Acceptance Scenarios**:

1. **Given** a drum track is chosen, **Then** Pads opens; **given** an instrument track is chosen next, **Then** the last used of Keys, Scale and Chords opens.
2. **Given** a finger slides from one key to the next, **Then** the first note ends and the next one starts.
3. **Given** the track plays by itself, **Then** its notes light up on the surface.
4. **Given** an audio, group or return track, **Then** the knobs and the display take the space, and a line says there is nothing to play.

---

### User Story 5 - Pitch, modulation and sustain (Priority: P2)

The user opens the wheels beside the keys, bends a held chord, adds modulation and holds the sound with Sustain.

**Independent Test**: Use each control on a synth track and record it.

**Acceptance Scenarios**:

1. **Given** the pitch wheel is let go, **Then** it returns to the centre. The modulation wheel stays.
2. **Given** a bend or Sustain is on, **When** the phone changes track, leaves the screen or loses its link, **Then** the bend is centred and Sustain is lifted on the track they were played on.
3. **Given** the track is recording, **When** a wheel is held still, **Then** the take keeps that value and has no slow slide.

### Edge Cases

- The phone may only play notes: keys, pads, wheels and Sustain work, knobs say why they do not.
- The link drops with fingers down: the screen dims, and Nota ends the notes, the bend and Sustain.
- A hardware controller moves to another track: with Follow the controller on, the phone goes there too. Opening the screen never changes the track.
- Two phones: each has its own held knobs, wheels and shown pad.
- A page has fewer than eight parameters: the empty places stay and do nothing.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Nota Remote MUST have a Controller screen with the display, the device and page steps, eight knobs and a playing surface.
- **FR-002**: Every finger MUST work on its own, and one phone MUST be able to hold all eight knobs at once.
- **FR-003**: Each knob touch MUST be checked against the track, device and page it began on, and be one undo step, as on Macros.
- **FR-004**: The display, all eight knobs and the surface MUST fit without scrolling from 360 × 540 up to a tablet, upright and sideways.
- **FR-005**: The surface MUST offer Keys, Pads, Scale and Chords in equal, clearly separated cells.
- **FR-006**: The screen MUST offer pitch, modulation, Sustain and octave steps.
- **FR-007**: Nota MUST centre the bend and lift Sustain when the phone goes, changes track or leaves the screen.
- **FR-008**: The tabs and the side list MUST be Controller, Scenes, Mixer and the menu. Every other screen and every setting MUST stay reachable from the menu.
- **FR-009**: The five screens in the menu MUST keep their functions.
- **FR-010**: The device and page MUST be shared by Controller and Macros.

### Key Entities

- **Held knob**: a phone's touch on one of eight knobs, with the parameter it began on.
- **Wheel state**: a phone's bend, modulation and Sustain, with the track each was played on.

## Success Criteria *(mandatory)*

- **SC-001**: Two knobs and three notes held at once all respond, and none stays on after the fingers lift.
- **SC-002**: At every size of the mockup nothing is cut off or overlaps, in every mode.
- **SC-003**: Every screen and setting of the previous version is reached in two taps or fewer from the tabs.
- **SC-004**: After a lost link, no note, bend or Sustain stays on the track.

## Assumptions

- Per-note expression and pad Repeat stay on the Keys and Pads screens.
- The track is stepped in the header, as on every screen. There is no second track step on Controller.
- The page is served by the same Nota it controls, so both sides change together.
- Modulation stays where it was left, as with the on-screen controller.
