# Research: On-screen MIDI controller

Decisions for [`plan.md`](plan.md), each checked against the code on `develop` at 5b28eb68.

## R1. Notes from the surface

- **Decision**: play through `MidiIo.SendTrackNoteOn` / `SendTrackNoteOff`, the path Nota Remote uses.
- **Rationale**: it addresses one track, armed or not, and is recorded only when that track holds
  the take, which is exactly FR-005. It goes through the engine's lock-free queue, as typed notes do,
  so SC-002 needs nothing new.
- **Rejected**: `MidiIo.NoteOn` reaches the armed tracks; arming the shown track would change the
  user's project behind their back.

## R2. The computer keyboard's destination

- **Decision**: one `TypedNotePlayer` owns typed notes, octave and velocity. It picks the destination
  when a key goes down (the controller's track while it is shown, otherwise `MidiIo.NoteOn`) and keeps
  it with the held key, so the release goes to the same place.
- **Rationale**: typed notes are started in two places today, `MainWindow.Input.cs` and
  `MainWindow.EditorKeys.cs` (keys caught over plug-in windows). Both only remember the pitch. A
  shared player gives FR-006 in every window and FR-007's shared octave and velocity.
- The gamepad (`MainWindow.Gamepad.cs`) reads the typing velocity but keeps its own octave and its
  own routing. It takes the velocity from the player and changes in nothing else.
- The controller's window forwards key down and key up to the main window, as `DetailWindow` and
  `DeviceWindow` do. `MixerWindow` forwards only transport keys, so it is not the model here.

## R3. Several hands on one pitch

- **Decision**: a `NoteHolds` table in the app counts holders per (track, pitch): each pointer, each
  computer key, each chord cell. The first holder sends note-on, the last one note-off.
- **Rationale**: the engine tells inputs apart by device and channel; everything the app sends has no
  device, so to the engine the mouse and a computer key are one input, and the first release would
  end the note.
- **Known limit**: a phone on the same track is also "no device". The same pitch held on a phone and
  on the controller ends at the first release. Telling them apart needs a source id in the engine's
  note calls; left out, as no requirement asks for it.

## R4. Showing what the track plays (FR-009)

- **Finding**: nothing the app can read answers this. `ReadLiveHeldNotes` is one list for the whole
  engine and has no clip notes; `Track.ReadHeldNotes` works only for Nota Pendulum.
- **Decision**: one new read in the C ABI, `nota_track_sounding_notes`, giving the 128 pitches the
  track's instrument is being held on, as two 64-bit words. The audio thread already keeps this set
  per track, after MIDI effects (`Track::LiveHeld::midiKey`). It copies the two words into two relaxed
  atomics when the set changes, once the block's events are applied: `touchMidiKey` runs before them.
- **Rationale**: covers clips, Session slots, hardware, phones and routed MIDI in one read. Two
  atomic stores on change: no allocation, lock or I/O on the audio thread. A read that mixes two
  blocks can only mislight a key for one frame.
- **Rejected**: working it out from clip notes and the playhead in the app. It would miss MIDI
  effects, Session, routing and other inputs.
- The surface draws its own presses first, then the rest of the set in the track's colour.

## R5. Device walk, parameters and display shared with Remote

- **Decision**: move the parts of Nota Remote that are not about phones into `Nota.Application`, and
  have both use them:
  - `RemoteMacros` → `Controllers/DeviceWalk`: the track's devices in chain order with their pages;
  - `RemoteParams` → `Controllers/ControlParams`: read, set, text, undo target;
  - the frame building in `RemoteHub.Led.cs` → `Displays/DisplaySession`: renders a page, tracks
    turned knobs, keeps the name and value on for about a second.
- **Rationale**: SC-005 asks for the same picture; one renderer gives that by construction. The
  architecture test lets `Nota.App` touch `Nota.Remote` only from its composition root, so calling
  Remote's classes from a panel would fail the build check.
- **Rejected**: copying the code (it would drift); an exception to the architecture rule.
- Remote's behaviour must not change. Its existing tests cover that.

## R6. Follow

- **Decision**: a `ControllerFocusModel` holds track, device and page. Follow on: it reads the
  selected track and `ControllerService.Focused`, and writes through `SelectTrackFromRemote`, the
  Devices panel's `SelectAddress` and `SetPage`, the calls Remote makes. Follow off: it only changes
  its own state.
- **Finding**: the page lives in each connected controller's state, and `SetPage` changes nothing
  when none is connected. So the model always keeps its own page and exchanges it with the hardware
  when there is some.
- Tracks step in `ControllerService.VisibleTrackOrder`, as a controller's Track buttons do. Groups are
  included; the phone's list leaves group devices out, the controller shows them.
- A device inside a rack is shown as its rack, as on the phone.

## R7. Knobs

- **Decision**: the existing `Knob`, bound with `MidiLearn.Bind` to the target from
  `ControllerService.ToMidiTarget`. Writes go through `ControlParams.Set`, which also latches
  automation, inside `BeginMixGesture` / `EndMixGesture`, so one drag is one undo step.
- **Rationale**: the control contract in `DESIGN.md` (drag, fine, default, typed value, menu) comes
  with the control.
- A drag keeps the parameter it started on. If the device goes or moves, the drag ends.
- **Checked**: the same parameter is then bound to two controls on screen, on the card and on the
  controller. MIDI Learn's overlay walks every bound control and compares targets, so it marks and
  accepts both (`P3` in `tests/Nota.ModularUiTest/OnScreenControllerPartsChecks.cs`).

## R8. Drawing the display

- **Decision**: a `LedDisplay` control draws the 128 × 48 `LedFrame` as cells in the track's colour on
  a dark glass, and redraws only when the frame differs from the last one.
- **Rationale**: 16 levels and one colour per track, as on the phone. Work happens on the existing UI
  tick and only while the display is on screen, so a hidden controller costs nothing (SC-006).

## R9. Layout

- **Decision**: port the mockup's layout function to `ControllerLayout.Plan`, a pure function in
  `Nota.Presentation`: size, picked tab and track facts in; rectangles, tabs and visible parts out.
  The view only places controls.
- **Rationale**: SC-003 becomes a unit test over the whole size range without a window. The mockup's
  function already passed a sweep of 1,488 layouts.
- Constants from the mockup: smallest size 340 × 190; minimum widths display 230, knobs 280,
  transport 196, perform 300, pads 200; device area at least 160 high, keys 104; two rows from 300;
  tabs move into the header from 760; bezel 6.
- **Rejected**: nested Avalonia panels with visibility rules. The display's proportions decide its
  neighbours' sizes, which a measure pass cannot express without several rounds.

## R10. Docking and the window

- **Decision**: a third bottom row under the Detail panel, with its own splitter. The view is one
  instance moved between the panel and a `ControllerWindow : NotaWindow`, as the Mixer's is.
- `FitBottomPanels` is now written for two panels. Its arithmetic moves to a pure `BottomPanelFit`
  for three, with tests. When the window is too short, the Mixer gives way first, then the
  controller, then the Detail panel, each down to its minimum.
- **Finding**: the main window's minimum height is the sum of the visible panels' minima. With three
  panels on a laptop that can exceed the screen. When the minima do not fit the screen's working
  area, the docked Mixer folds away until they do, the way it does when the clip editor fills the
  window. It is not recorded as hidden.
- When the clip editor fills the window, the controller stays: playing into the open clip is a main
  use of it.

## R11. Several fingers

- **Decision**: the keyboard and the pads are each one custom-drawn control that tracks pointers by
  id and finds the key under each on every move.
- **Rationale**: a captured pointer sends its moves to one control, so one control per key could not
  slide. One surface also draws in a single pass.
- **To check first**: touch on Windows, on a real touch screen. Without one, headless pointer events
  cover the logic, and the hand check stays open and is reported as such.

## R12. Scale and chords

- **Decision**: `KeyChords` in `Nota.Application/Midi` with the arithmetic of Remote's `music.ts`:
  the project's major or minor key, seven triads. No key means C major.
- **Rationale**: the phone runs TypeScript, so the code cannot be shared. The unit test uses a fixed
  table of all 24 keys, checked against the output of `music.ts`.

## R13. Pitch, modulation, sustain

- **Decision**: `SendTrackController` with the wheel (128), CC 1 and CC 64. The engine already plays
  and records them for one track.
- The wheel is the existing `PerformWheel` (spring for pitch). Leaving a track sends the wheel to
  centre and sustain up to that track; the mod wheel's value stays with the track, as on hardware.
- A take joins a controller's values with straight lines. Hardware sends a stream; a wheel on the
  screen that is held still and let go sends two values far apart, which would play back as a slow
  slide. So a held wheel says its value when it is taken and on every tick until it is let go
  (`PlayExpression.Touch` and `Hold`). The engine's recording is unchanged. A mod value typed in,
  with no hand on the wheel, still joins the one before it with a line.
- Under the pitch wheel is how far it is moved, in percent, not the semitones the mockup shows: each
  instrument has its own bend range, and a plug-in does not tell it.
- When the window loses focus the notes end and the pitch wheel centres. Sustain stays, as a pedal
  somebody put down does; leaving the track or hiding the controller lifts it.

## R14. Transport

- **Decision**: buttons run the existing commands (`transport.*`, undo, redo) and read
  `TransportViewModel`. No second transport logic (FR-019).

## R15. The Musical Typing proposal (#1126)

- Its author has a prototype of a similar window. `TypedNotePlayer` (R2) is where extra keys for
  bend, modulation and sustain would go, and `KeyboardSurface` is the keyboard to share.
- The spec asked to agree this with the author before planning.
- **Decision** (2026-12-25): go on without writing to the author for now. The
  two pieces above stay open to share, and slice 3 onwards accepts some rework if the author later
  proposes something better.
