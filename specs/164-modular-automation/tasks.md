# Tasks: Automation timeline in Modular

## Phase 1: Engine (US1)

- [x] T001 Target `ModulatorParam`, field ranges, endpoint and apply (FR-001, FR-002)
- [x] T002 `LfoRateCurve` and its place in the routing plan (FR-003, FR-004, FR-016)
- [x] T003 Write, override, clipboard, value undo, node removal, track copy (FR-005, FR-006)
- [x] T004 Engine self-tests; `clang-format`; strict build in CI

## Phase 2: Managed (US1)

- [x] T005 `Nota.Engine`: target, `ModulatorFields` (names, ranges, levels, value text)
- [x] T006 Save and load with id mapping, format v43 (FR-007)
- [x] T007 MCP: `cv_param` in the lane tools (FR-015)

## Phase 3: The timeline (US2)

- [x] T008 CV targets in the lane menu, labels, ranges and levels; the Arrangement shows them (FR-014)
- [x] T009 `ModularTimeline`: ruler, clips, lanes, playhead, zoom and scroll (FR-008)
- [x] T010 Shared editor on it; both views stay in step (FR-009)
- [x] T011 Add, reveal and delete a lane (FR-010)

## Phase 4: Nodes and lanes (US3)

- [x] T012 Node controls: gestures, marks, right-click items (FR-012)
- [x] T013 Show automation opens the lane in Modular; lane ↔ node; Node filter (FR-010, FR-011)

## Phase 5: View state (US4)

- [x] T014 Resize, hide, remember; nothing in Global (FR-013)

## Phase 6: Finish

- [x] T015 Smoke, unit and headless UI checks; full build script
- [x] T016 CHANGELOG, FEATURES.md, ARCHITECTURE if needed, user docs EN + RU
- [ ] T017 Screenshots, pull request
