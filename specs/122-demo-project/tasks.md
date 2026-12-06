# Tasks: Demo project

**Input**: Design documents from `specs/122-demo-project/`
**Prerequisites**: plan.md, spec.md

## Format: `[ID] [P?] [Story] Description`

## Phase 1: Foundational

- [x] T001 Factor the Reverb and Delay returns out of `ProjectTemplate.ApplyDefault` into `ProjectTemplate.AddReturns` in `src/managed/Nota.Infrastructure/Persistence/ProjectTemplate.cs`
- [x] T002 [US3] Build the demo song in `src/managed/Nota.Infrastructure/Persistence/DemoProject.cs`: tracks, factory presets and tags, kit, clips and notes, sections, scenes, group, mix, Volume lane, empty undo history (FR-004, FR-005, FR-006, FR-010)

## Phase 2: User Story 2 — open the demo any time (P1)

- [x] T003 [US2] Split File → New's reset into `StartUntitledProject` / `ShowStartedProject` and add `DoOpenDemoAsync` with the save prompt and status line, in `src/managed/Nota.App/MainWindow.Files.cs` (FR-003, FR-010)
- [x] T004 [US4] The untitled project's name (window title, suggested file name), cleared on open and save, in `src/managed/Nota.App/MainWindow.Files.cs` (FR-006)
- [x] T005 [P] [US2] Command `help.demo` in `src/managed/Nota.Application/Palette/CommandCatalog.cs`, bound in `src/managed/Nota.App/MainWindow.Commands.cs`, in the Help menu of `src/managed/Nota.App/MainWindow.axaml` (FR-002)

## Phase 3: User Story 1 — a first launch offers the demo (P1) 🎯 MVP

- [x] T006 [US1] Optional **Open demo project** button in `src/managed/Nota.App/WelcomeWindow.cs`, offered by `src/managed/Nota.App/MainWindow.Welcome.cs` only with no recent projects (FR-001)
- [x] T007 [P] Strings in `src/managed/Nota.Application/Localization/en.json`; palette keywords listed as data in `tests/Nota.SmokeTest/LocalizationAllowList.txt` (FR-009)

## Phase 4: Tests

- [x] T008 [US3] [US4] Smoke test `tests/Nota.SmokeTest/DemoProjectTests.cs`, `--demo` and the full run in `tests/Nota.SmokeTest/Program.cs`: structure, presets, kit, notes in key, sections, scenes, group, sends, lane, no undo, a kit that can't be rendered, playback levels per section and per part, save/reload (FR-004–FR-008, FR-010)

## Phase 5: Polish

- [x] T009 CHANGELOG.md [Unreleased] entry and FEATURES.md (nota-features)
- [ ] T010 `scripts/build.sh` (and the Linux/Windows siblings) pass, smoke test included

## Dependencies

T001 → T002 → T003 → T004, T006, T008. T005 and T007 independent. T009–T010 last.
