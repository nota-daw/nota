# Tasks: On-screen MIDI controller

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md),
[mockup.html](mockup.html)

**Tests**: included, because the spec's success criteria (SC-003, SC-004, SC-005, SC-008) are checks
that have to exist. A test comes before the code it covers.

**Format**: `[P]` can run beside its neighbours (other files, nothing unfinished needed).
`[US1]`…`[US5]` is the user story in the spec.

**Short paths**: `App/`, `Application/`, `Presentation/`, `Engine/`, `Remote/` stand for
`src/managed/Nota.<name>/`; `native/` for `src/native/nota.engine/modules/`; `Unit/`, `Ui/`, `Smoke/`
for `tests/Nota.UnitTests/`, `tests/Nota.ModularUiTest/`, `tests/Nota.SmokeTest/`.

| Pull request (plan slice) | Phases | Tasks |
|---|---|---|
| 1. Shared device code | 2 | T003 – T008 |
| 2. Sounding notes | 3 | T009 – T014 |
| 3. Typed notes and panel fit | 4 | T015 – T023 |
| 4. The controller | 5 – 9 | T024 – T062 |
| 5. Pads and expression | 10 | T063 – T070 |

The checks in phase 11 are run for each pull request.

## Phase 1: Setup

- [x] T001 Build and run the full checks once on the untouched branch with `scripts/build-win.ps1`, so later failures are known to be ours; note any that already fail in the pull request
- [ ] T002 Ask in nota-daw/nota#1126 how the two on-screen keyboards become one, with the text approved by the user before it is posted; record the answer in `specs/151-onscreen-controller/research.md` § R15. Blocks T015 onwards, not T003 – T014

## Phase 2: Shared device code (pull request 1)

**Goal**: Nota Remote and the controller use one device walk, one set of parameter calls and one
display renderer. Nothing changes for users.

- [x] T003 Add a frame check to `Smoke/RemoteTests.cs`: for every built-in device page, keep the frame `RemoteHub.RenderDisplay` gives for a fresh device, including the frame after a knob turn. It must pass before and after the move
- [x] T004 Move `Remote/RemoteMacros.cs` to `Application/Controllers/DeviceWalk.cs` with neutral names (`WalkedDevice`, `WalkedPage`), logic unchanged
- [x] T005 Move the reading, setting, text and undo-target parts of `Remote/RemoteParams.cs` to `Application/Controllers/ControlParams.cs`, logic unchanged; phone-only parts (the XY pair) stay in Remote
- [x] T006 Move the frame building in `Remote/RemoteHub.Led.cs` to `Application/Displays/DisplaySession.cs`: page, parameters, turned-knob overlay, idle expiry, "changed since last frame". The sending stays in Remote
- [x] T007 Point `Remote/RemoteClient.cs`, `RemoteHub.Apply.cs`, `RemoteHub.State.cs` and `RemoteHub.Led.cs` at the moved classes
- [x] T008 Run the smoke test and `tests/Nota.ArchitectureTests`; T003's frames must be identical

**Checkpoint**: pull request 1.

## Phase 3: Notes a track is sounding (pull request 2)

**Goal**: [contracts/engine-sounding-notes.md](contracts/engine-sounding-notes.md). Independent of phase 2.

- [x] T009 [P] Write `Smoke/OnScreenControllerTests.cs` with the five cases of the contract's smoke test (clip note, live note on one track, Chord effect, stop, unknown track) and call it from `Smoke/Program.cs`
- [x] T010 Add two `std::atomic<uint64_t>` words to `Track::LiveHeld` in `native/engine/src/model/Track.h` and store them (relaxed) only when the held set changed. Store after the block's events are applied in `native/engine/src/render/RenderMidiAndSynth.cpp`, not in `touchMidiKey()`, which runs before them; `clearMidiKey()` stores zeros
- [x] T011 Expose the read on the engine's `Track` in `native/engine/include/nota/engine/Track.h` and `native/engine/src/api/TrackAndClipApi.cpp`; the public header stays under 180 lines
- [x] T012 Add `nota_track_sounding_notes` to `native/c_abi/include/nota/nota_engine.h` and `native/c_abi/src/nota_engine_track.cpp`, returning 0 on any null argument
- [x] T013 Import it in `Engine/Interop/NativeMethods.Tracks.cs` and add `ReadSoundingNotes(out ulong low, out ulong high)` to `Engine/Track.Instruments.cs`
- [ ] T014 Run `clang-format -i` on the changed native files, the strict build and the smoke test; compare `scripts/perf-gate.sh` with the base

**Checkpoint**: pull request 2.

## Phase 4: Typed notes and panel fit (pull request 3)

**Goal**: the pieces the controller plays through, with no visible change. Needs T002's answer.

- [ ] T015 [P] Tests in `Unit/OnScreenController/NoteHoldsTests.cs`: first holder sends note-on, last sends note-off, a second holder sends nothing, `ReleaseAll()` ends every note
- [ ] T016 [P] Tests in `Unit/OnScreenController/TypedNotePlayerTests.cs`: armed tracks by default; the controller's track when one is set; a held key ends where it started after the destination, octave or velocity changes; octave "−4 … 4"; velocity "1 … 127, starts at 100"; the same pitch from a pointer and a key
- [ ] T017 [P] Tests in `Unit/Shell/BottomPanelFitTests.cs`: today's results for Mixer and Detail are kept; the third panel; order Mixer, controller, Detail when short; a 768 px high window; the Mixer folds when the minima do not fit and is not recorded as hidden
- [ ] T018 `Presentation/OnScreenController/NoteHolds.cs`, sending through a small note interface so tests need no engine
- [ ] T019 `Presentation/OnScreenController/TypedNotePlayer.cs`: octave, velocity, `Changed`, held key → destination and pitch
- [ ] T020 Use `TypedNotePlayer` in `App/MainWindow.Input.cs`, `App/MainWindow.EditorKeys.cs` and `App/MainWindow.axaml.cs`; delete `_typingOctave`, `_typingVelocity`, `_heldNotePitch` and `_editorHeldPitch`
- [ ] T021 Read the velocity from the player in `App/MainWindow.Gamepad.cs`; its octave and routing stay
- [ ] T022 `Presentation/Shell/BottomPanelFit.cs`, a pure function for three panels, used by `FitBottomPanels` in `App/MainWindow.Detail.cs` with two panels for now
- [ ] T023 Run `scripts/build-win.ps1`; by hand: type notes in the main window, over a plug-in window, in the clip editor and in the Modular window

**Checkpoint**: pull request 3. Typing, the gamepad and the Mixer behave as before.

## Phase 5: Controller shell (pull request 4 starts)

**Goal**: an empty controller that opens docked. Blocks the user stories below.

- [ ] T024 [P] Tests in `Unit/OnScreenController/ControllerLayoutTests.cs`: a sweep of at least 1,000 combinations from 340 × 190 to 1400 × 760 with every tab and kind of track, checking the "Always true" list in data-model.md; parts leave in the order pads, transport, knobs, display; resizing changes nothing but the layout
- [ ] T025 [P] Tests in `Unit/OnScreenController/ControllerFocusModelTests.cs`: the transitions in data-model.md, with and without hardware, Follow on and off, a removed track, device and project
- [ ] T026 `Presentation/OnScreenController/ControllerLayout.cs`: port `plan`, `rowSizes` and the glass arithmetic from `mockup.html`, with the constants in research.md § R9
- [ ] T027 `Presentation/OnScreenController/ControllerFocusModel.cs`; its link to `ControllerService` and the track selection in `App/MainWindow.OnScreenController.cs` (research.md § R6)
- [ ] T028 [P] Settings from data-model.md in `Application/Settings.cs`, with their defaults and rules ("At least 190"; "Unknown or not offered → first tab"; "unknown → `keys`")
- [ ] T029 [P] Text keys in `Application/Localization/en.json`; every label, tooltip and accessible name goes through `Loc`
- [ ] T030 `App/OnScreenController/ControllerView.cs` and `ControllerHeader.cs` (name and close): a raised body with pressed-in sections, places parts from the layout result, draws nothing while hidden
- [ ] T031 The docked panel: third bottom row and splitter in `App/MainWindow.axaml` and `App/MainWindow.Detail.cs`; double-click on the splitter restores 390
- [ ] T032 `view.controller` in `Application/Palette/CommandCatalog.cs`, `App/MainWindow.Commands.cs`, `App/MainWindow.MenuKeys.cs` and the View menu; the toolbar button after Mixer in `App/MainWindow.axaml`, `App/MainWindow.TransportFit.cs` and `App/MainWindow.TransportOverflow.cs`; no default key
- [ ] T033 `Ui/OnScreenControllerChecks.cs` behind `--onscreen-controller` in `Ui/Program.cs`, added to `scripts/build-win.ps1`, `scripts/build-linux.sh` and `scripts/build.macos.sh`; first checks: opens, closes, the button reads as on

## Phase 6: User Story 1, play a track without a MIDI keyboard (P1) 🎯 MVP

**Goal**: notes from the mouse, touch and computer keys on the shown track.

**Independent test**: one synth track; play with mouse, touch and keys, change octave and velocity,
record four bars and check the clip.

- [ ] T034 [P] [US1] Tests in `Unit/Midi/KeyChordsTests.cs`: a table of all 24 keys checked against `src/web/remote/src/lib/music.ts`; no key gives C major
- [ ] T035 [P] [US1] Pointer checks in `Ui/OnScreenControllerChecks.cs`: press, slide, release, three pointers at once, two pointers on one key, lost capture
- [ ] T036 [P] [US1] Test in `Unit/OnScreenController/HeldNotesRandomTests.cs`: 200 random actions with notes held (octave, mode, track, tab, resize, dock, window, close), fixed seed, no note left (SC-004)
- [ ] T037 [P] [US1] `Application/Midi/KeyChords.cs`
- [ ] T038 [US1] `App/OnScreenController/KeyboardSurface.cs`: one drawn control for Keys, Scale and Chords; pointers by id; the key range follows the width and always holds the typing octave; nothing outside 0 – 127
- [ ] T039 [US1] Drawing in `KeyboardSurface.cs`: own presses solid accent, `ReadSoundingNotes` in the track's colour, key letters from the user's bindings
- [ ] T040 [US1] `App/OnScreenController/KeyboardStrip.cs`: mode, octave, velocity, key letters; octave buttons unavailable at the ends
- [ ] T041 [US1] Set the player's destination while the controller is shown, in `App/MainWindow.OnScreenController.cs`; call `ReleaseAll()` in the cases listed in data-model.md, and when Nota loses focus
- [ ] T042 [US1] Audio track or no instrument: "This track has no instrument to play" in `KeyboardSurface.cs`; neither surface nor typed keys sound
- [ ] T043 [US1] Arrow keys move over the surface, Space or Enter plays; accessible names per contracts/ui-commands.md, in `KeyboardSurface.cs`
- [ ] T044 [US1] Recording cases in `Smoke/OnScreenControllerTests.cs`: an armed track records timing, length and velocity; an unarmed one sounds and records nothing

**Checkpoint**: story 1 works in a docked panel.

## Phase 7: User Story 2, shape the current device (P1)

**Goal**: the display and eight knobs of the shown device.

**Independent test**: synth and reverb on one track; step devices and pages, turn every knob, compare
with the card and Nota Remote.

- [ ] T045 [US2] Try one parameter bound to two visible controls, card and controller, with the overlay in `App/MidiLearn.cs`; settle research.md § R7 before T048
- [ ] T046 [P] [US2] Frame parity in `Smoke/OnScreenControllerTests.cs`: the controller's frame equals Remote's for every built-in page (SC-005)
- [ ] T047 [P] [US2] `App/OnScreenController/LedDisplay.cs`: 128 × 48 cells in the track's colour, 6 px bezel, dark in every theme, redrawn only when the frame changed; "NO DEVICES" for an empty track
- [ ] T048 [US2] `App/OnScreenController/KnobSection.cs`: eight `Knob`s in 4 × 2 or a row, name and value always shown, empty knobs do not turn; `MidiLearn.Bind`, `ControlParams.Set` and one mix gesture per drag; the drag ends if its device goes
- [ ] T049 [US2] `App/OnScreenController/FocusSteppers.cs`: track, device and page steppers that stop at the ends; page buttons up to five pages, else "3/12"
- [ ] T050 [US2] The Follow button in the header, wired to `ControllerFocusModel`, in `App/OnScreenController/ControllerHeader.cs`
- [ ] T051 [US2] Checks in `Ui/OnScreenControllerChecks.cs`: a drag is one undo step, a 12-page plug-in, a page with fewer than eight parameters, a track with no devices, a rack

**Checkpoint**: stories 1 and 2 work.

## Phase 8: User Story 3, fit it into any space (P1)

**Goal**: tabs, the window, restoring.

**Independent test**: drag the panel and the window through all sizes and reach every part.

- [ ] T052 [US3] Tabs in `ControllerHeader.cs`, in the header from 760 wide and in their own row below; a picked tab returns its part with whatever still fits; stop, play, record, the track and the dock button always shown
- [ ] T053 [US3] `App/OnScreenController/ControllerWindow.cs` on `NotaWindow`: smallest content 340 × 190, all keys forwarded as `App/DetailWindow.cs` does, position on a connected screen
- [ ] T054 [US3] `view.controllerFloat` and the dock and window buttons in `App/MainWindow.OnScreenController.cs`: one view moved, not rebuilt; track, device, page and settings kept
- [ ] T055 [US3] Restore on launch in `App/MainWindow.OnScreenController.cs`; quitting is not hiding
- [ ] T056 [US3] Pass the controller's height to `BottomPanelFit` in `App/MainWindow.Detail.cs`; it stays when the clip editor fills the window; the Mixer folds when the minima do not fit
- [ ] T057 [US3] Checks in `Ui/OnScreenControllerChecks.cs`: every part reachable in one press at the seven mockup sizes, nothing clipped, an equal bezel on all four sides to within one pixel, dock and window round trip, restore, 768 px high with the Mixer and a clip open

**Checkpoint**: stories 1 to 3 work.

## Phase 9: User Story 4, run the song (P2)

**Goal**: the transport on the controller.

**Independent test**: with the controller in its window, press each button and compare the main
window's transport.

- [ ] T058 [P] [US4] `App/OnScreenController/TransportSection.cs`: position, tempo, stop, play, record, loop, metronome, tap, undo, redo; runs the existing commands and reads `TransportViewModel`; play and record solid when live, loop and metronome tinted
- [ ] T059 [US4] Stop, play and record in the header when the section is in a tab, in `ControllerHeader.cs`
- [ ] T060 [US4] Checks in `Ui/OnScreenControllerChecks.cs`: state follows both ways; Undo removes a take as in the main window
- [ ] T061 [US4] Screenshots beside the mockup at all seven sizes, Studio Dark and Studio Light, and each other built-in theme once; fix the differences in `App/OnScreenController/`
- [ ] T062 [US4] Documents for pull request 4: `CHANGELOG.md`, `FEATURES.md` (skill `nota-features`), the manual in English and Russian (skill `nota-docs`), and `DESIGN.md` if the controller's raised body needs a line there

**Checkpoint**: pull request 4. Pads and Perform are not offered as tabs yet.

## Phase 10: User Story 5, pads and expression (P3, pull request 5)

**Goal**: the rest of the mockup.

**Independent test**: play a kit from the pads; on a synth move both wheels and sustain while
recording and check the take.

- [ ] T063 [P] [US5] Recording case in `Smoke/OnScreenControllerTests.cs`: a four-bar take with bend, modulation and sustain plays back with the same values (SC-008)
- [ ] T064 [P] [US5] Pad and wheel checks in `Ui/OnScreenControllerChecks.cs`: slide across pads, pitch springs back, modulation stays
- [ ] T065 [US5] `App/OnScreenController/PadSurface.cs`: sixteen pads, 4 × 4 or 8 × 2, lowest note at the bottom left, names from `Presentation/DrumPads.cs`, the same pointer and sounding rules as the keyboard
- [ ] T066 [US5] Pitch and mod wheels beside the keys with `App/Controls/PerformWheel.cs`, sent with `SendTrackController`, in `KeyboardStrip.cs`
- [ ] T067 [US5] Sustain in `KeyboardStrip.cs` as CC 64; leaving a track lifts it and centres the wheel there
- [ ] T068 [US5] `App/OnScreenController/PerformSection.cs`, offered as a tab only when the strip has lost some of its controls
- [ ] T069 [US5] Turn on the pads and Perform tabs in `ControllerLayout.cs` and extend the sweep in `ControllerLayoutTests.cs`
- [ ] T070 [US5] Screenshots of pads and Perform; update `CHANGELOG.md`, `FEATURES.md` and the manual

**Checkpoint**: pull request 5.

## Phase 11: Checks for every pull request

- [ ] T071 `scripts/build-win.ps1` passes, with SPDX headers on new files and no new entries in the allow lists in `tests/Nota.SmokeTest/`
- [ ] T072 The hand checks in `specs/151-onscreen-controller/quickstart.md` that the pull request touches; say which were not done
- [ ] T073 Step 13 of `specs/151-onscreen-controller/quickstart.md` on a real touch screen (pull requests 4 and 5); without one, say so in the pull request
- [ ] T074 The performance run in `quickstart.md` with the controller hidden and shown (pull request 4), with a before and after table
- [ ] T075 `/speckit-converge` on `specs/151-onscreen-controller/` reports Converged before pull request 5 is submitted

## Dependencies

```text
T001 ─┬─ Phase 2 (PR 1) ───────────────┐
      ├─ Phase 3 (PR 2) ───────────────┤
      └─ T002 ── Phase 4 (PR 3) ───────┴─ Phase 5 ─┬─ US1 ─┐
                                                   ├─ US2 ─┼─ T061, T062 (PR 4) ── US5 (PR 5)
                                                   ├─ US3 ─┤
                                                   └─ US4 ─┘
```

- US1 needs phases 3 and 4. US2 needs phase 2.
- After phase 5 the four stories can be built in any order. They share
  `ControllerHeader.cs` (T050, T052, T059) and `OnScreenControllerChecks.cs`, so those tasks go one
  at a time.

## In parallel

- Pull requests 1 and 2 share no files.
- Phase 4: T015, T016, T017. Phase 5: T024, T025, T028, T029.
- US1: T034 to T037. US2: T046 with T047. US4: T058 beside any other story. US5: T063 with T064.

## Order to deliver

1. Pull requests 1 and 2: safe whatever the answer in #1126.
2. T002's answer, then pull request 3.
3. In pull request 4, phase 5 and US1 first: that is the smallest thing worth trying (the MVP). Show it
   to the user before building the rest.
4. US2, US3, US4, then pull request 5.
