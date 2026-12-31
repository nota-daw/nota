# Implementation Plan: PipeWire availability and miniaudio fallback

**Branch**: `feat/linux-pipewire` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/152-pipewire-fallback/spec.md`

## Summary

Select PipeWire only when its real output and input stream paths both open successfully before one shared 1-second deadline. Reuse the existing stream implementation through internal availability entry points, stop every attempted stream, and pass the resulting Boolean through Linux selection and the PipeWire factory so no second probe occurs. Any library, connection, negotiation, timeout, input, or output failure selects the existing miniaudio driver.

The clarified full-duplex rule is mandatory: at least one usable `Audio/Source` **and** one usable `Audio/Sink`. This targets music-production machines and protects the input-audio path that motivated the fallback.

## Technical Context

**Language/Version**: C++20; native Linux audio module.

**Primary Dependencies**: existing dynamically loaded `libpipewire-0.3`, existing miniaudio backend, Catch2. No new dependency.

**Storage**: N/A — no persistence or format change.

**Testing**: Catch2 fake-stream scenarios for responsive/refused/timeout/missing-direction cases; real factory ID checks; native header and IO suites; host-dependent real-daemon quickstart; full `scripts/build.sh` smoke gate.

**Target Platform**: Linux only. macOS and Windows code paths remain unchanged.

**Project Type**: native desktop audio engine backend selection.

**Performance Goals**: availability result within 1 second by default and selection/cleanup within the specified 2-second bound; no work added to audio callbacks.

**Constraints**: AR-6 control-thread-only probe; no new public/C ABI/managed API; no JACK; no duplicate probe; all partial initialization cleaned up; readable reusable stream code; mandatory `clang-format`, strict warnings, header checks, and clean `clangd`.

**Scale/Scope**: one Linux driver-selection path, its private availability helper, and focused native tests/documentation.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Note |
|---|---|---|
| 0. Issue First | Pass | Work is scoped to #1565; the spec reference was corrected from #1536. |
| I. Real-Time Audio Safety | Pass | Probe and cleanup run only during control-thread driver registration. Normal audio callbacks are unchanged. |
| II. Boundary Discipline | Pass | Helpers remain under private `modules/io/src/`; no public header, C ABI, managed API, or JUCE change. |
| III. Licensing Hygiene | Pass | New files use AGPL-3.0-only headers; no dependency is added. |
| IV. Verification Gate | Pass | Deterministic native tests are added; full smoke build remains mandatory. No environment-dependent PipeWire assertion is added to managed smoke tests. |
| V. One Logical Change | Pass | One backend-selection feature and its directly required tests/docs. |
| VI. Documentation | Pass with noted external gap | CHANGELOG and FEATURES.md are in scope. `../nota-docs` is absent, so EN/RU manual updates cannot be made locally and must be reported. |
| VII. Spec-First | Pass | Spec, clarification, research, plan, and tasks precede implementation. |
| VIII. Safety Rules | Pass | No safety rule is weakened; precise deadline and cleanup are explicit. |
| IX. Native Readability | Pass | Availability is isolated in a focused module; existing stream code is reused rather than duplicated. Formatting and strict gates are planned. |

No constitution violation requires a complexity exception.

## Project Structure

### Documentation (this feature)

```text
specs/152-pipewire-fallback/
├── spec.md
├── checklists/requirements.md
├── plan.md
├── research.md
├── data-model.md
├── contracts/availability.md
├── quickstart.md
└── tasks.md
```

### Source Code (repository root)

```text
src/native/nota.engine/modules/io/
├── CMakeLists.txt
└── src/audio/drivers/
    ├── AudioDrivers.h                         # selection test seam
    ├── LinuxDriver_linux.cpp                  # one probe, then selection
    ├── PipewireDriverApi_linux.h             # precise thread-loop wait entry points
    ├── PipewireDriverApi_linux.cpp
    ├── PipewireDriverAvailability_linux.h    # new reusable probe sequence
    ├── PipewireDriverAvailability_linux.cpp  # new production availability evaluation
    ├── PipewireDriver_linux.h                # internal availability starts/factory result
    └── PipewireDriver_linux.cpp              # shared start implementation and deadline

src/native/nota.engine/tests/io/
├── CMakeLists.txt
├── test_pipewire_availability.cpp            # new deterministic scenarios
└── fixtures/FakePipewireProbeStreams.h       # new controllable stream doubles
```

**Structure Decision**: keep dynamic loading, device enumeration, stream implementation, and availability policy in their existing focused modules. Add only one availability module and one focused test file; do not create another registry/probe implementation.

## Design Decisions

1. **Real stream probe**: output starts silently and stops; input starts with a no-op callback and stops. Failure of either direction returns false.
2. **Shared implementation**: normal `start()` and `startForAvailability()` call the same private `startImpl()`. Probe mode alone skips device enumeration and native capture-format discovery.
3. **Shared deadline**: `waitForFormat()` accepts an absolute `steady_clock::time_point`. Precise waits use `pw_thread_loop_get_time()` / `pw_thread_loop_timed_wait_full()`; normal starts keep a legacy fallback and their existing 3-second timeout.
4. **Reusable tests**: `probePipewireStreams()` is a small template so fake streams exercise the exact production sequence without hardware.
5. **No duplicate probe**: `createLinuxDriver()` computes availability once and passes it through `selectLinuxDriver(bool)` and `createPipewireDriver(bool)`. Direct no-argument factory calls evaluate availability once.
6. **Cleanup**: every failed or successful attempt is explicitly stopped; existing RAII destructors remain a second line of defence. Exceptions during production probing convert to unavailable.

## Phase 0 Research

Completed in [research.md](research.md): real stream probing was selected over registry-only and unchanged-public-start alternatives; deadline, test, and factory-sharing decisions are recorded with rejected alternatives. No `NEEDS CLARIFICATION` remains.

## Phase 1 Design

- [data-model.md](data-model.md) defines the shared deadline, stream lifecycle, and selection result.
- [contracts/availability.md](contracts/availability.md) defines the private internal entry points; there is no external/C ABI contract.
- [quickstart.md](quickstart.md) defines deterministic and real-daemon validation.

Post-design constitution re-check: no new violation. The only external documentation gap is the absent `../nota-docs` checkout, which will be reported rather than hidden.

## Verification and Smoke Boundary

- Deterministic behavior is tested at the private native boundary with fake streams and real factory IDs; this avoids host-dependent CI failures.
- No new C ABI is introduced, so managed smoke tests cannot inject availability without expanding the public boundary, which FR-009 forbids. Existing `tests/Nota.SmokeTest` remains a regression gate through `scripts/build.sh`; deterministic selection coverage belongs in `catch2_test_io`.
- Real-daemon scenarios are documented separately in quickstart and are not represented as universally repeatable CI tests.
- `CHANGELOG.md` and `FEATURES.md` will describe the implemented Linux backend selection. The absent sibling docs repository is an explicit remaining external documentation gap.
