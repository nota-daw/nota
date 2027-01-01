# Tasks: LED screens that show what plays and what each knob does

**Input**: [`spec.md`](spec.md), [`plan.md`](plan.md), [`mockup.html`](mockup.html)

## Phase 1: Shared parts

- [x] T001 `FocusSection.Track`, the new `ControlParamKind`s and their get, set, text, undo and automation in `Controllers/ControlParams.cs`
- [x] T002 Track entry, Pad page, `ExtraPages` and `Landing` in `Controllers/DeviceWalk.cs`
- [x] T003 Strip on every page, value grid and side column in `Displays/`

## Phase 2: Groups in Nota Remote (US3)

- [x] T004 [US3] Groups and parents in the Remote state; follow a group (`RemoteHub.State.cs`)
- [x] T005 [US3] Track list with groups above indented members; groups open Macros (`src/web/remote`)

## Phase 3: Pad, track and group screens (US1, US2)

- [x] T006 [US1] Shown pad with hold in `Controllers/PadFocus.cs`, with unit tests
- [x] T007 [US1] Pad picture: wave, markers, playhead, pad map, empty state
- [x] T008 [US2] Track pictures: clip, countdown, recording take; group output and member meters
- [x] T009 [US1] [US2] Wire Nota Remote and the on-screen controller to the walk

## Phase 4: Real values (US4)

- [x] T010 [US4] `Controllers/InstrumentUnits.cs`, used by `ControlParams.Text` and `DisplayParams`, with unit tests
- [x] T011 [US4] Filter type and slope, EQ-3 scale, real sample waves, envelope playhead from notes

## Phase 5: Twin and the other devices (US5, US6)

- [x] T012 [US5] Twin's eight pages in `DevicePages.json` and their pictures
- [x] T013 [US6] Pages drawn in the mockup: racks and plug-ins, Volt's layout, EQ-8, EQ-3, Compressor, Valve, Shutter, Delay
- [x] T014 [US6] Every other page marked "Redraw" or "Fix" in the mockup

## Phase 6: Checks and delivery

- [x] T015 Smoke test: Track entry, Pad page, groups, and at least 90 % of knob slots moving their picture
- [x] T016 Screenshots of the new screens
- [x] T017 `CHANGELOG.md`, `FEATURES.md`, user docs
- [x] T018 Full build and test run, then the pull request
