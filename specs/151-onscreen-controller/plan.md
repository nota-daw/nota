# Implementation Plan: On-screen MIDI controller

**Branch**: `feat/1483-onscreen-controller` | **Date**: 2026-12-24 | **Spec**: [spec.md](spec.md)

**Input**: [`spec.md`](spec.md), [`mockup.html`](mockup.html), issue
[nota-daw/nota#1483](https://github.com/nota-daw/nota/issues/1483)

## Summary

A controller view, docked or in its own window, that plays one track, shows the current device on the
LED display and turns its knobs. Most of it exists already: per-track notes, controller pages, the
display renderer, the knob and wheel controls, the Mixer's docking. The plan moves the parts Nota
Remote owns to where both can use them, adds one read to the engine (which notes a track is
sounding), and builds the view on a layout function ported from the mockup.

Reasons and rejected options are in [`research.md`](research.md).

## Technical Context

**Language/Version**: C# / .NET 10; C++20 for one read

**Primary Dependencies**: Avalonia 12.2.2, already used. No new dependency.

**Storage**: the user's settings file; nothing in projects

**Testing**: `Nota.UnitTests`, `Nota.ModularUiTest` (Avalonia headless), `Nota.SmokeTest`,
`Nota.ArchitectureTests`

**Target Platform**: Windows, macOS, Linux

**Project Type**: desktop app

**Performance Goals**: notes as quick as typed ones; the display redraws only when its frame
changes; no work while hidden

**Constraints**: the audio thread only stores two atomics; smallest size 340 × 190; the display is
always 128 : 48

**Scale/Scope**: one view, one window, two commands, one engine read, eleven settings

No open questions.

## Constitution Check

| Principle | Before | After design |
|---|---|---|
| 0. Issue first | #1483 is open; not yet labelled approved | Same |
| I. Audio safety | Pass | Pass: two relaxed stores when the held set changes |
| II. Boundary | Pass | Pass: one C function; import internal to `Nota.Engine` |
| III. Licensing | Pass | Pass: no dependency; SPDX headers on new files |
| IV. Verification | Pass | The smoke test gets the new read, a recorded take and frame parity |
| V. One change per PR | At risk: large feature | Pass with the slices below |
| VI. Documentation | Pass | CHANGELOG, `FEATURES.md`, manual and shortcuts in slice 4 and later |
| VII. Mockup and spec first | Pass | Mockup agreed on 2026-12-24 |
| VIII. Safety not weakened | Pass | Pass |
| IX. Native gates | Pass | `clang-format`, strict warnings, header sizes checked in slice 2 |

No violations to justify.

## Project Structure

### Documentation (this feature)

```text
specs/151-onscreen-controller/
├── mockup.html
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── engine-sounding-notes.md
│   └── ui-commands.md
├── checklists/requirements.md
└── tasks.md                     # /speckit-tasks
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/
├── c_abi/                       # nota_track_sounding_notes
└── engine/src/                  # two atomics in Track::LiveHeld, stored where the set changes

src/managed/
├── Nota.Engine/                 # Track.ReadSoundingNotes and its import
├── Nota.Application/
│   ├── Controllers/             # DeviceWalk, ControlParams (from Nota.Remote)
│   ├── Displays/                # DisplaySession (from RemoteHub.Led.cs)
│   ├── Midi/KeyChords.cs
│   ├── Palette/CommandCatalog.cs
│   └── Settings.cs
├── Nota.Presentation/
│   ├── OnScreenController/      # ControllerLayout, ControllerFocusModel, NoteHolds, TypedNotePlayer
│   └── Shell/BottomPanelFit.cs
├── Nota.Remote/                 # uses the moved classes
└── Nota.App/
    ├── OnScreenController/      # view, window, KeyboardSurface, PadSurface, LedDisplay, sections
    ├── MainWindow.OnScreenController.cs
    └── MainWindow.{Input,EditorKeys,Gamepad,Detail}.cs, MainWindow.axaml

tests/
├── Nota.UnitTests/OnScreenController/
├── Nota.ModularUiTest/          # --onscreen-controller
└── Nota.SmokeTest/              # OnScreenControllerTests.cs
```

**Structure Decision**: rules without Avalonia go in `Nota.Presentation`, where unit tests reach
them; what Remote and the app share goes in `Nota.Application`; views stay in `Nota.App`. The folder
is `OnScreenController` because `Controllers` already means hardware.

## Order of work

Each slice is one pull request that leaves `develop` working.

| # | Slice | Stories | What a user sees |
|---|---|---|---|
| 1 | Move the device walk, parameters and display session out of `Nota.Remote` | base for 2 | Nothing |
| 2 | Engine: `nota_track_sounding_notes` | base for 1 | Nothing |
| 3 | `TypedNotePlayer` replaces the two typed-note paths; `NoteHolds`; `BottomPanelFit` | base for 1, 3 | Nothing |
| 4 | View, panel and window, layout with tabs, and the keyboard, display, knobs and transport | 1, 2, 3, 4 | The controller |
| 5 | Pads, wheels, sustain, Perform tab | 5 | The rest of the mockup |

Slices 1 and 2 are independent of each other and of [#1126](https://github.com/nota-daw/nota/issues/1126).
Slice 4 is large because a controller with parts missing would not match the agreed mockup. Its tasks
are split by part, and its pull request carries screenshots beside the mockup at all seven sizes in
the dark and light themes.

## Where each requirement is met

| Requirements | Where | Checked by |
|---|---|---|
| FR-001, FR-002, FR-003 | Commands, toolbar button, `ControllerWindow`, `BottomPanelFit`, settings | UI test, by hand |
| FR-004, FR-011 | `KeyboardSurface`, `PadSurface`; the key range comes from the width and the typing octave | Unit and UI tests |
| FR-005, FR-006, FR-007, FR-013 | `NoteHolds`, `TypedNotePlayer` | Unit tests, smoke test |
| FR-008 | Letters read from the key bindings, redrawn when they change | Unit test |
| FR-009 | `nota_track_sounding_notes` | Smoke test |
| FR-010 | `KeyChords` | Unit test |
| FR-012 | `PerformWheel`, `SendTrackController` | Smoke test |
| FR-014, FR-015, FR-016 | `DisplaySession`, `DeviceWalk`, `ControlParams`, `Knob` | Smoke test, by hand |
| FR-017, FR-018 | `ControllerFocusModel` | Unit tests |
| FR-019 | Existing transport commands | UI test |
| FR-020, FR-021, FR-022, FR-023, FR-024, FR-025, FR-026 | `ControllerLayout`; the window's and row's minimum size | Unit sweep |
| FR-027, FR-028, FR-029 | Palette tokens, `Glyph`, automation names, `Loc` keys | Design token check in the smoke test, by hand |
| SC-007 | Layout is plain arithmetic; the view only moves controls | By hand |

## Risks

| Risk | What we do |
|---|---|
| #1126's author is building a similar window; not agreed (R15) | Go on without asking for now; the typed-note player and the keyboard stay open to share |
| Changing typed notes breaks playing without the controller | Slice 3 changes no behaviour and tests both routes first |
| Moving Remote's code changes the phone | Move without edits; Remote's tests and frame parity in the smoke test |
| Three bottom panels do not fit a small laptop (R10) | Pure fit function with tests at 768 px; the Mixer folds first |
| One parameter bound to two controls confuses MIDI Learn (R7) | Tried at the start of slice 4 |
| Touch cannot be tested here (R11) | Headless tests; the hand check is reported as not done until someone does it |
