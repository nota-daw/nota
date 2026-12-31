# Tasks: PipeWire availability and miniaudio fallback

**Input**: Design documents from `/specs/152-pipewire-fallback/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/availability.md](contracts/availability.md)

**Tests**: Required by FR-010. Write the fake-stream scenarios first and confirm they fail before implementing the production probe.

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Record the agreed behavior and preparation needed by all stories.

- [X] T001 Document option 3 (both `Audio/Source` and `Audio/Sink` required), correct issue #1565, and complete spec/plan/research/contracts in `specs/152-pipewire-fallback/`.
- [X] T002 Add `src/native/nota.engine/tests/io/test_pipewire_availability.cpp` and `fixtures/FakePipewireProbeStreams.h`, and register them in `src/native/nota.engine/tests/io/CMakeLists.txt`; confirm the new test build fails because the availability API does not yet exist.

**Checkpoint**: Spec and test scenarios are ready; the expected red test is documented.

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Add the deadline and shared stream entry points needed by every availability scenario.

- [X] T003 Add `pw_thread_loop_get_time` / `pw_thread_loop_timed_wait_full` to `PipewireDriverApi_linux.h/.cpp`, retaining compatibility fallback for normal starts.
- [X] T004 Refactor `PipewireDriver_linux.h/.cpp` so normal `start()` and internal `startForAvailability()` share `startImpl()` and `waitForFormat(deadline)`; only probe mode skips device/native-format resolution.

**Checkpoint**: Real streams can honor one absolute deadline without changing normal engine starts.

## Phase 3: User Story 1 - Use PipeWire when both directions work (Priority: P1) 🎯 MVP

**Goal**: Select PipeWire after successful output and input negotiation through the real stream path.

**Independent Test**: Responsive fake output and input return true, share one deadline, and are both stopped; `selectLinuxDriver(true)` returns `pipewire`.

### Tests for User Story 1

- [X] T005 [US1] Add the responsive full-duplex and PipeWire-selection scenarios to `src/native/nota.engine/tests/io/test_pipewire_availability.cpp` using `fixtures/FakePipewireProbeStreams.h`; run them before production implementation and confirm the expected failure.

### Implementation for User Story 1

- [X] T006 [US1] Add `PipewireDriverAvailability_linux.h/.cpp` with the reusable `probePipewireStreams()` sequence and production `isPipewireAvailable()` using a shared 1-second deadline and exception-to-false conversion.
- [X] T007 [US1] Pass the computed Boolean through `createPipewireDriver(bool)` in `PipewireDriver_linux.h/.cpp` and `selectLinuxDriver(bool)` in `AudioDrivers.h` / `LinuxDriver_linux.cpp`, without probing twice; register the new module in `src/native/nota.engine/modules/io/CMakeLists.txt`.

**Checkpoint**: US1 responsive and selection tests pass; normal stream behavior remains unchanged.

## Phase 4: User Story 2 - Fall back cleanly (Priority: P1)

**Goal**: Select miniaudio for library/connection/timeout failures and for either missing audio direction, with cleanup on every path.

**Independent Test**: Refused output, missing input, missing output, and controlled timeout all return false, stop every attempted stream, and select `miniaudio` within the test bound.

### Tests for User Story 2

- [X] T008 [US2] Add refused-connection, missing-input, missing-output, timeout/deadline, cleanup, and miniaudio-selection scenarios to `src/native/nota.engine/tests/io/test_pipewire_availability.cpp`.

### Implementation for User Story 2

- [X] T009 [US2] Complete failure handling in `PipewireDriverAvailability_linux.cpp` and `LinuxDriver_linux.cpp`: output failure short-circuits, input failure falls back, every attempt stops, exceptions return false, and no second availability probe occurs.

**Checkpoint**: All US2 scenarios pass within 2 seconds and resource counts are balanced.

## Phase 5: User Story 3 - Keep scope narrow (Priority: P2)

**Goal**: Preserve non-Linux behavior and avoid JACK, public API, managed API, persistence, and Settings changes.

**Independent Test**: Inspect changed surfaces and run existing native/managed checks; only private Linux selection and its tests/docs differ.

- [X] T010 [US3] Audit the diff for FR-006 through FR-009: no JACK registration, no non-Linux behavior change, no public/C ABI/managed/persistence/Settings surface, and no availability call from an audio callback.

**Checkpoint**: Scope audit is clean.

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: Documentation and all project verification gates.

- [X] T011 Update `CHANGELOG.md` `[Unreleased]` and `FEATURES.md` via `nota-features` with the implemented PipeWire/full-duplex fallback behavior.
- [X] T012 Run `nota-docs` for EN+RU manual coverage; if `../nota-docs` remains absent, record the external documentation gap explicitly instead of claiming completion. `nota-shortcuts` is N/A (no shortcut change).
- [X] T013 Run only modification-related smoke coverage at the user's request: isolated real-backend audiocheck and targeted native selection tests pass. The full `scripts/build.sh` was intentionally stopped and is not claimed green; deterministic tests remain in `catch2_test_io` with no public test-only C ABI.
- [X] T014 Run mandatory `clang-format -i`, strict C++20 warnings, `test_headers_compile`, clean `clangd`, and targeted Clang ASan+UBSan tests; verify AGPL headers and no new dependency (`LICENSES/third-party.md` N/A). GCC `libasan` is unavailable; unrelated ASIO fixture leaks and all environment limits are recorded in `verification.md`.
- [X] T015 Run `/speckit-converge`, complete any appended work, and obtain **Converged** before review/PR.
- [X] T016 Fix the audiocheck buffer-negotiation regression in `PipewireDriver_linux.cpp`: query the current quantum with RT-safe `pw_stream_get_time_n()` and record actual process sizes; isolated real-backend audiocheck passes at 48000 Hz / 2048 frames. Add persistent quantum-policy and production full-duplex integration tests.

## Dependencies & Execution Order

- T001 → T002 (red test) → T003/T004 (shared stream foundation) → T005/T006/T007 (US1) → T008/T009 (US2) → T010 (scope) → T011–T015 (polish).
- T003 and T004 touch different files but T004 depends on the wait API shape from T003; execute sequentially.
- Test tasks precede their corresponding implementation tasks. Tasks touching `PipewireDriver_linux.h/.cpp` are sequential.
- US3 and documentation audits begin only after US1/US2 behavior is green.

## Parallel Opportunities

- T011 (`CHANGELOG.md` / `FEATURES.md`) and T012 (external docs investigation) can proceed in parallel after behavior is green.
- Strict compilation, `clangd`, and documentation review can run in parallel during T014 once formatting is complete.

## Implementation Strategy

### MVP First (US1)

Complete the red responsive test, shared deadline/start implementation, production probe, and true-selection path. Validate responsive full-duplex behavior before adding failure cases.

### Incremental Delivery

1. Setup + foundation → real streams honor a shared deadline.
2. US1 → responsive output/input selects PipeWire.
3. US2 → every failure selects miniaudio with balanced cleanup.
4. US3 + polish → scope, docs, strict gates, full smoke build, and convergence.
