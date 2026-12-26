# Feature Specification: On-screen MIDI controller

**Feature Branch**: `feat/1483-onscreen-controller`

**Created**: 2026-12-24

**Status**: Draft

**Input**: User description: "An on-screen virtual MIDI keyboard, done as in Nota Remote: a dockable
panel or a separate window with an adaptive interface. It holds a keyboard, an LED display of the
current instrument or effect, knobs, and the usual transport, track and knob-page buttons we already
have. It looks like an ordinary MIDI controller in Nota's style. As the window shrinks, controls
leave by importance but stay reachable through tabs. The display must never show black bars."

**Issue**: [nota-daw/nota#1483](https://github.com/nota-daw/nota/issues/1483)

**Mockup**: [`mockup.html`](mockup.html) — the agreed look and behaviour: docked and in a window,
dark and light, seven sizes plus free resizing, six kinds of track (drums, synths, a plug-in with 12
pages, an audio track, a track with no devices), playing and recording. Where this text and the
mockup differ on looks, the mockup wins.

## Context

**What exists today**

- **Nota Remote** (specs 014, 090, 100, 114) turns a phone into a controller: keys, scale and chord
  modes, pads, a transport, and the Macros screen with an LED display over eight knobs.
- **The LED display** (spec 114) is a 128 × 48 picture of a device page that Nota draws for every
  built-in device; plug-ins and racks show their knobs as bars.
- **Controller pages and focus** (specs 051, 107) decide which eight parameters a hardware
  controller's knobs turn, and which track, device and page it is on.
- **The computer keyboard** plays notes (A–K and W E T Y U, Z / X for octave, C / V for velocity),
  with nothing on screen showing the layout, octave or velocity. Its notes go to the armed tracks.
- **The Mixer** already works as a docked panel that can move into its own window.

**What is missing**: on the computer itself there is nothing to play with the mouse or a touch
screen, and no single place with notes, the current device's knobs and the transport.

**Parts and their order of importance**, used throughout this spec:

| Order | Part | Contents |
|---|---|---|
| 1 | Keyboard | Keys, Scale or Chords; octave; sustain; velocity; key letters; pitch and mod wheels |
| 2 | Display | LED display, track and device steppers |
| 3 | Knobs | The eight knobs of the current page, page buttons |
| 4 | Transport | Position, tempo, stop, play, record, loop, metronome, tap tempo, undo, redo |
| 5 | Pads | Sixteen pads |

## Clarifications

### Session 2026-12-24 (mockup review)

- Q: Panel or window? → A: Both; one button switches between them.
- Q: What happens when the panel gets smaller? → A: Parts leave by importance and stay reachable
  through tabs.
- Q: May the display have black bars when its place has other proportions? → A: Never. The layout
  adapts to the display, not the other way round.
- Q: Is the transport kept in the docked panel, although the main window has one? → A: Yes, as in
  the agreed mockup.
- Q: Where do computer keys play while the controller is open? → A: The track it shows, so a letter
  on a key and a click on it always play the same track. Without the controller, everything is as
  it is now (FR-006).
- Q: Are track faders and an XY pad part of this? → A: Not in the agreed mockup; out of scope.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Play a track without a MIDI keyboard (Priority: P1)

Someone with only a laptop opens the controller, sees which track it plays, and plays notes with the
mouse, a finger or the computer keyboard. The letters on the keys show which computer key plays which
note, and the octave and velocity are always readable. When they record, the notes land in the clip.

**Why this priority**: playing notes is the point of a MIDI keyboard, and it is useful with no other
part of the feature.

**Independent Test**: on a project with one synth track, open the controller, play with the mouse,
touch and computer keys, change octave and velocity, record four bars and check the clip.

**Acceptance Scenarios**:

1. **Given** the controller shows a synth track, **When** a key is pressed, **Then** the note sounds
   on that track at the shown velocity and the key lights until release.
2. **Given** a key is held with the mouse, **When** the pointer slides to the next key, **Then** the
   first note ends and the next one sounds.
3. **Given** key letters are on, **When** the octave is raised with the button or with X, **Then**
   the letters move up an octave and the readout changes.
4. **Given** a note is held, **When** the octave, mode or track changes, **Then** the held note ends
   and none is left sounding.
5. **Given** the shown track is armed and recording, **When** notes are played on the controller,
   **Then** they are in the recorded clip with their timing, length and velocity.
6. **Given** notes reach the track from a hardware keyboard, a phone or a clip, **When** they sound,
   **Then** the matching keys are marked in the track's colour.
7. **Given** Scale or Chords is picked, **When** the surface is played, **Then** every cell plays a
   note, or a triad, of the project's key.
8. **Given** an audio track, **When** it is shown, **Then** the surface says the track has no
   instrument to play, and neither the surface nor the computer keyboard sounds anything.
9. **Given** the controller shows one track while another is armed, **When** a note is typed on the
   computer keyboard, **Then** it sounds on the shown track only.
10. **Given** the same project, **When** the controller is closed and a note is typed, **Then** it
    sounds on the armed track, as before this feature.

---

### User Story 2 - Shape the current device from the controller (Priority: P1)

A player steps to a track and one of its devices. The display shows a picture of the device's page
and the eight knobs turn that page's parameters. Turning a knob redraws the picture and shows the
knob's name and value on the display.

**Why this priority**: this is what makes it a controller rather than a keyboard picture.

**Independent Test**: on a track with a synth and a reverb, step devices and pages, turn every knob,
and compare with the device card and with Nota Remote on the same page.

**Acceptance Scenarios**:

1. **Given** a synth page, **When** a knob is turned, **Then** the sound, the device card, the
   knob's value and the display change together, and the display names the parameter for about a
   second.
2. **Given** a synth followed by a reverb, **When** Next device is pressed, **Then** the display and
   knobs show the reverb's first page.
3. **Given** a plug-in with 12 pages, **When** pages do not fit as buttons, **Then** a stepper shows
   the page's name and its place among them ("3/12").
4. **Given** a page with fewer than eight parameters, **When** it is shown, **Then** the unused knobs
   are drawn as empty and do not turn.
5. **Given** Follow is on and a hardware controller is connected, **When** either one changes track,
   device or page, **Then** the other shows the same.
6. **Given** Follow is off, **When** the track is changed on the controller, **Then** Nota's
   selection and the hardware controller stay where they are.
7. **Given** a track with no devices, **When** it is shown, **Then** the display says so and all
   knobs are empty.
8. **Given** a knob was turned in one drag, **When** Undo is used, **Then** the whole drag is undone
   in one step.

---

### User Story 3 - Fit it into any space (Priority: P1)

The controller sits docked under the arrangement, or in its own window on a second screen. The user
makes it any size. Less important parts move into tabs, and nothing is lost.

**Why this priority**: the user asked for it explicitly, and without it a panel with this many
controls does not fit a laptop screen.

**Independent Test**: drag the panel and the window through the supported sizes. At each size, reach
every part, and check the display's edges.

**Acceptance Scenarios**:

1. **Given** the panel is wide and tall enough, **When** it is shown, **Then** all five parts are on
   the surface and there are no tabs.
2. **Given** everything fits, **When** the width is reduced, **Then** pads leave first, then
   transport, and each appears as a tab at the moment it leaves the surface.
3. **Given** a tab is picked, **When** its part comes back, **Then** it appears with as many of the
   more important parts as still fit beside it.
4. **Given** there is no height for the keyboard and another part together, **When** the panel is
   shown, **Then** the keyboard is a tab of its own and is the one shown first.
5. **Given** any supported size, **When** the display is visible, **Then** its picture fills its
   frame with the same narrow bezel on all four sides.
6. **Given** the transport is in a tab, **When** another tab is open, **Then** stop, play and record
   are still on screen.
7. **Given** the docked panel, **When** the window button is pressed, **Then** the controller moves
   to its own window with the same track, device, page and settings; pressing it there docks it back.
8. **Given** the controller was shown when Nota closed, **When** Nota opens again, **Then** it is
   shown in the same place at the same size.

---

### User Story 4 - Run the song from the controller (Priority: P2)

With the controller on a second screen, the user starts, stops and records, switches the loop and the
metronome, taps a tempo, and undoes a bad take without going back to the main window.

**Why this priority**: convenient and expected on a controller, but the main window already has it.

**Independent Test**: with the controller in its own window, use each button and compare the main
window's transport after each press.

**Acceptance Scenarios**:

1. **Given** the song is stopped, **When** Play is pressed on the controller, **Then** playback starts
   and both transports show it.
2. **Given** loop is switched in the main window, **When** the controller is visible, **Then** its
   loop button shows the new state.
3. **Given** a take was just recorded, **When** Undo is pressed on the controller, **Then** the take
   is removed exactly as Undo in the main window removes it.

---

### User Story 5 - Play drums on pads and add expression (Priority: P3)

On a drum track the pads show the kit's sound names. On a synth the player bends notes with the pitch
wheel, adds modulation, and holds chords with sustain.

**Why this priority**: it completes the instrument, but notes and knobs are useful without it.

**Independent Test**: play a drum kit from the pads; on a synth move both wheels and sustain while
recording and check the take.

**Acceptance Scenarios**:

1. **Given** a drum track, **When** the pads are visible, **Then** each filled pad has its sound's
   name, with the lowest note at the bottom left.
2. **Given** a held note, **When** the pitch wheel is dragged and released, **Then** the note bends
   and returns to its pitch.
3. **Given** the mod wheel was moved, **When** it is released, **Then** it stays where it was left.
4. **Given** sustain is on, **When** keys are released, **Then** the notes hold until sustain is
   switched off.

### Edge Cases

- A key, pad or wheel is held while the controller is closed, docked, detached or resized, or its
  window loses focus: held notes end and the pitch wheel returns to centre.
- The shown track or device is deleted, or another project is opened: the controller moves to a track
  and device that exist, and held notes end.
- A second finger presses a key already held: the note sounds once and ends when the last finger
  lifts.
- Several fingers play a chord on a touch screen: each plays its own key.
- The same note is held with the mouse and on the computer keyboard: it ends when both are released.
- A text field has focus: computer keys type text and do not play.
- The octave reaches the end of the MIDI range: the button that would go further is unavailable, and
  no key outside 0–127 is shown.
- The project has no key: Scale and Chords use C major.
- The docked panel's saved height does not fit a smaller main window: the panel shrinks to the height
  available and the main view keeps its minimum height.
- The saved window position is on a screen that is no longer connected: the window opens on a
  connected screen.

## Requirements *(mandatory)*

### Functional Requirements

**Opening and place**

- **FR-001**: Users MUST be able to show and hide the controller from the toolbar, the View menu and
  the command palette. The toolbar button MUST read as on while the controller is shown in either
  place.
- **FR-002**: The controller MUST work as a panel docked at the bottom of the main window under
  Arrangement, Session and Modular, together with the Mixer and Detail panels, and as a separate
  window. One button MUST switch between them.
- **FR-003**: Whether it is shown, its place, its size in each place, the picked tab, the play mode,
  key letters and Follow MUST be restored on the next launch. These are user settings and MUST NOT
  mark a project as changed.

**Playing**

- **FR-004**: Keys, Scale, Chords and pads MUST be playable with a mouse and with several fingers on
  a touch screen. Sliding across keys or cells MUST play each one in turn.
- **FR-005**: Notes played on the surface MUST go to the track the controller shows, whether or not
  it is armed, and MUST be recorded when it is armed and recording, by the same rules as notes from
  Nota Remote.
- **FR-006**: While the controller is shown, docked or in its window, the computer keyboard's notes MUST
  go to the track the controller shows, whichever Nota window has focus, plug-in windows included.
  While it is hidden, they MUST go where they go today. A note already held when the controller is
  shown or hidden MUST end on the track it started on.
- **FR-007**: The octave and velocity on the controller MUST be the same ones the computer keyboard
  uses; changing either one anywhere MUST show on the controller.
- **FR-008**: Key letters MUST show the user's own key bindings for notes, and the user MUST be able
  to hide them.
- **FR-009**: Keys and pads being pressed MUST look different from those sounding from another source
  on the shown track.
- **FR-010**: Scale and Chords MUST follow the project's key and change with it.
- **FR-011**: The number of keys shown MUST follow the width, so keys stay wide enough to hit and the
  octave played by the computer keyboard is always among them.
- **FR-012**: The pitch wheel MUST return to centre on release; the mod wheel MUST keep its value.
  Both wheels and sustain MUST reach the instrument and the recorded take as pitch bend, modulation
  and sustain.
- **FR-013**: No action on the controller, and no change to it, may leave a note sounding.

**Device control**

- **FR-014**: The display MUST show the same picture for a device page as Nota Remote's, in the
  track's colour, and update while the sound or a parameter changes.
- **FR-015**: The knobs MUST turn the parameters of the page a hardware controller would turn,
  including pages the user has edited, and show each parameter's name and value at all times.
- **FR-016**: Knobs MUST follow Nota's rules for device knobs: vertical drag, fine adjustment with a
  modifier, double-click for the default, typing a value, the parameter's right-click menu with MIDI
  Learn, automation recording, and one undo step per drag.
- **FR-017**: Track, device and page steppers MUST stop at the first and last item and show that
  there is nowhere further to go.
- **FR-018**: With Follow on, the controller, Nota's selection and a hardware controller's focus MUST
  stay together. With Follow off, the controller MUST keep its own track, device and page. Follow is
  on by default.

**Transport**

- **FR-019**: The transport MUST offer stop, play, record, loop, metronome, tap tempo, undo and redo,
  and show position and tempo. Each MUST do exactly what the main window's control does and show the
  same state.

**Adaptive layout**

- **FR-020**: Parts MUST leave the surface in the reverse order of the importance table and return in
  that order. A part that is not on the surface MUST have a tab.
- **FR-021**: At every supported size, each part MUST be reachable with at most one press.
- **FR-022**: Stop, play, record, the current track and the dock / window button MUST be on screen at
  every supported size.
- **FR-023**: When the keyboard's own strip is too narrow for the wheels, velocity, sustain or key
  letters, those controls MUST be available in a Perform tab.
- **FR-024**: The display MUST keep the proportions of its picture (128 : 48) at every size, with an
  equal bezel on all sides. Space left over MUST go to the buttons around it, to neighbouring parts
  or to the keyboard, never to an empty area inside the display's frame.
- **FR-025**: The smallest supported size of the controller, without a window title bar, MUST be 340
  wide × 190 high; it cannot be made smaller.
- **FR-026**: Resizing MUST NOT change the track, device, page, mode, octave or any parameter.

**Look and access**

- **FR-027**: The controller MUST follow Nota's design guideline and work in every built-in colour
  theme and in user themes. The display's glass stays dark in all of them, as in Nota Remote.
- **FR-028**: Every control MUST have an accessible name and a tooltip, and MUST be usable from the
  computer keyboard. Tooltips MUST show the current shortcut where there is one.
- **FR-029**: All text MUST be translatable like the rest of Nota.

### Key Entities

- **Controller settings**: per user, not per project: shown or hidden, docked or window, a size for
  each place, window position, picked tab, play mode, key letters, Follow.
- **Controller focus**: the track, device and page shown. Shared with Nota and a hardware controller
  while Follow is on, the controller's own while it is off.
- **Part**: one of keyboard, display, knobs, transport, pads, or Perform when needed; it is either on
  the surface or behind a tab.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Starting from an open project with a synth track, a new user plays a note within 10
  seconds of opening the controller, with no setup.
- **SC-002**: Notes played on the controller sound as quickly as notes typed on the computer
  keyboard, with no difference a listener can point out.
- **SC-003**: Across a sweep of at least 1,000 combinations of size, tab and track, from the smallest
  size to 1400 × 760: every part is reachable, no control is cut off or overlaps another, and the
  display's bezel is equal on all four sides to within one pixel.
- **SC-004**: After 200 random actions while notes are held (octave, mode, track, tab, resize, dock,
  window, close), no note is left sounding.
- **SC-005**: For every built-in device page, the controller's display and Nota Remote's show the
  same picture.
- **SC-006**: With the controller open during playback, a project that plays without dropouts still
  plays without dropouts; with it hidden, it costs nothing measurable.
- **SC-007**: Dragging the panel's edge follows the pointer without visible stutter.
- **SC-008**: A four-bar take played on the controller, with bend, modulation and sustain, plays back
  as it was heard.

## Assumptions

- Every existing entry point keeps working: the computer keyboard plays with the controller closed,
  and Nota Remote and hardware controllers behave as today.
- Only the computer keyboard changes its destination while the controller is shown (FR-006). A gamepad,
  hardware keyboards and phones keep their own routing.
- Pads and keys share the one velocity setting. Velocity from where a pad is hit, note repeat and
  per-note expression, which Nota Remote has, are not part of this version.
- The controller has a rebindable command with no default shortcut, so no existing key changes.
- Track steppers walk the tracks in the Arrangement's order, groups included, as a controller's
  buttons do.
- Tap tempo, undo and redo use the main window's behaviour unchanged.

**Out of scope**: track faders, an XY pad, clip launching, changing the scale from the panel, sending
the controller's notes to external MIDI outputs, and changes to Nota Remote.

**Related**: [#1126](https://github.com/nota-daw/nota/issues/1126) proposes a Musical Typing window,
and its author has a prototype. The two should end up as one on-screen keyboard, so its extra keys
(bend, modulation and sustain from the computer keyboard) need to be agreed with that author before
planning. [#1112](https://github.com/nota-daw/nota/issues/1112) asks for more playable computer keys;
FR-008 shows whatever keys are bound, so it can land independently.
