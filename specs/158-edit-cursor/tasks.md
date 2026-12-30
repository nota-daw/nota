# Tasks: Edit cursor during playback

**Input**: [spec.md](spec.md), [plan.md](plan.md), [mockup.html](mockup.html)

## Phase 1: Cut and paste while the song plays (US1)

- [x] T001 [US1] `ArrangementEditCursor.cs`: position, click, clear, drawing in the ruler, lanes and footer
- [x] T002 [US1] Lane clicks in `ArrangementView.LaneControl.cs`, `ArrangementView.AutoEditor.cs` and `ArrangementView.AutoRangeMove.cs` go through it
- [x] T003 [US1] Split, Paste, automation paste, Paste bounced audio and the section commands use it
- [x] T004 [US1] Menu and palette title of Split, and the status texts

## Phase 2: Keep the place in view (US2)

- [x] T005 [US2] Placing pauses Follow; the ruler's arrow for a cursor out of view brings it back

## Phase 3: Keep the place after stopping (US3)

- [x] T006 [US3] The cursor survives Stop and Play; a lane click while stopped removes it; Esc clears it with the selection; loading a project clears it

## Phase 4: Finish

- [x] T007 Window checks `EditCursorChecks.cs`, run by the three build scripts
- [x] T008 `CHANGELOG.md`, `FEATURES.md`, `DESIGN.md`, Preferences → Shortcuts, review inventory
- [x] T009 User docs EN and RU in `nota-docs`
- [x] T010 Managed build, unit tests, window checks, smoke test, architecture check
- [x] T011 Screenshots, dark and light, beside the mockup

**Order**: T001 first. Phases 2 and 3 build on Phase 1 and can go in either order.
