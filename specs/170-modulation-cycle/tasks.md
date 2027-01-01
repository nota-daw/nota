# Tasks: Modulation foundation and cycle modulators

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/c-abi.md](contracts/c-abi.md)

**Tests**: required: engine changes extend the smoke test (constitution IV).

Paths: `E/` is `src/native/nota.engine/modules/engine/src/`, `M/` is `src/managed/`.

## Phase 1: Foundation in the engine (US1, US2, US3)

- [x] T001 Field ranges and the log rate scale in `E/automation/ModFields.{h,cpp}`
- [x] T002 [P] Response curves in `E/automation/CvCurve.h`
- [x] T003 New fields, running state and cable numbers in `E/automation/Modulation.{h,cpp}`
- [x] T004 Target kinds 3 and 4 in `ModulationInternal.h`, `EngineModulation.cpp`, `EngineCvTopology.cpp`, `E/routing/EngineRouting.cpp`
- [x] T005 Group cables by target in `E/render/RenderRoutingPlan.{h,cpp}`
- [x] T006 [US2] Sum the sources in `E/automation/EngineModulationApply.cpp`
- [x] T007 [US1] One control step in `E/automation/EngineModulationTick.cpp`, with settling after a start
- [x] T008 [US1] Remove cables into what was removed, on publish and on delete; keep them out of rack edits
- [x] T009 [US1] Undo of field and depth moves in `E/core/EngineHistory.cpp`
- [x] T010 Copy modulators and cables with a duplicated or pasted track in `E/tracks/TrackLifecycle.cpp`

## Phase 2: Cycle modulators in the engine (US4–US8)

- [x] T011 [US5] Clock, retrigger, phase, limits in `E/automation/ModCycle.{h,cpp}`; note-on counter in `E/model/Track.*`
- [x] T012 [US6] Shapes, warps, wavetable frame in `E/automation/ModShape.{h,cpp}`; Aurora's banks as tables in `modules/devices`
- [x] T013 [US7] Random with slides
- [x] T014 [US8] Steps: Hold, Gate, Trigger
- [x] T015 [US4] Replace, shape, curve, table and live reads in `E/automation/EngineModulationShape.cpp`
- [x] T016 C ABI per the contract, and its Engine API
- [x] T017 Catch2 tests in `tests/c_abi/test_modulation.cpp`

## Phase 3: Managed layers

- [x] T018 `M/Nota.Engine/ModulatorCollection.Cycle.cs`, interop
- [x] T019 [P] Units and rates in `M/Nota.Application/Modulation/`
- [x] T020 Format v43: save, load, tables, migration in `M/Nota.Infrastructure/Persistence/`
- [x] T021 Unit tests: migration, units; smoke tests: round trip, equal exports, legacy sound

## Phase 4: Modular UI, per the mockup

- [x] T022 [US5] Common rows, unit and Retrigger menus, graphs, folding
- [x] T023 [US1] CV input on every modulator; drop on a row, the port's list, a cable's diamond; Global view
- [x] T024 [US2] Range and value now on modulated rows; sources in the parameter menu; remove all
- [x] T025 [US3] Cable editor with the curve
- [x] T026 [US4] Replace menu
- [x] T027 [US6] Shape window
- [x] T028 [US8] Drawing steps
- [x] T029 [US7] [US8] Random and Steps in the browser and the command palette
- [x] T030 Texts in `en.json`; headless checks in `tests/Nota.ModularUiTest`

## Phase 5: Finish

- [x] T031 `clang-format` on every changed native file; full build and tests
- [ ] T032 Benchmark before and after
- [x] T033 `CHANGELOG.md`, `FEATURES.md`, the manual
- [ ] T034 Converge, screenshots, pull request

## Phase 6: Convergence

- [x] T035 Save the LFO's wavetable frame and play it when the table's file is missing per Edge Cases, `research.md` § 6 (partial)
