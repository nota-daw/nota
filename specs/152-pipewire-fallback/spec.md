# Feature Specification: PipeWire availability and miniaudio fallback

**Feature Branch**: `feat/linux-pipewire`

**Created**: 2026-12-27

**Status**: Converged

**Issue**: [#1565](https://github.com/nota-daw/nota/issues/1565) — native PipeWire integration with robust miniaudio fallback, without JACK in this change.

**Input**: User description: "Share `isPipewireAvailable()` and use it in Linux driver creation so it can fall back from PipeWire to miniaudio. Availability must test an effective, bounded PipeWire connection. PipeWire selection requires at least one audio input and one audio output; otherwise miniaudio must be selected. No JACK integration."

## Clarifications

### Session 2026-12-29

- Q: Should fallback occur when only one audio direction is available? → A: Yes. Option 3 is required: at least one `Audio/Source` **and** at least one `Audio/Sink` must be present. These machines are intended for music production and should have inputs; the miniaudio problems observed during testing concern input audio, so silently selecting PipeWire without a usable capture path is not acceptable.

## Nota Context

**Feature area**:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [ ] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [ ] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Use PipeWire when the server and both audio directions are usable (Priority: P1)

On Linux, when Nota starts and a PipeWire server accepts a connection, answers a synchronization round-trip, and exposes at least one audio input and one audio output, Nota selects the native PipeWire driver instead of silently using another backend.

**Why this priority**: This is the primary path and delivers the intended native PipeWire integration for music-production machines, including their capture path.

**Independent Test**: Start with a running PipeWire server exposing at least one `Audio/Source` and one `Audio/Sink`, then verify that Linux driver creation returns the PipeWire driver and can enumerate its devices.

**Acceptance Scenarios**:

1. **Given** a running and responsive PipeWire server with at least one input and one output, **When** Nota registers its built-in Linux audio drivers, **Then** the native PipeWire driver is selected.
2. **Given** the selected PipeWire driver, **When** audio devices are enumerated, **Then** the existing PipeWire enumeration path is used.

### User Story 2 - Fall back cleanly when PipeWire is unavailable (Priority: P1)

When the PipeWire library, server, synchronization response, audio input, or audio output is unavailable, Nota selects the existing miniaudio driver rather than failing startup or waiting indefinitely.

**Why this priority**: Systems without a usable PipeWire server must retain audio output through PulseAudio, ALSA, or the existing null fallback.

**Independent Test**: Start with an invalid PipeWire remote or an empty runtime directory and verify that driver creation returns miniaudio within the bounded probe time.

**Acceptance Scenarios**:

1. **Given** no PipeWire server at the configured remote, **When** Nota registers its Linux audio drivers, **Then** miniaudio is selected.
2. **Given** a PipeWire connection that does not complete its synchronization round-trip before the deadline, **When** the probe ends, **Then** miniaudio is selected and all probe resources are released.
3. **Given** both PipeWire and miniaudio device initialization are unavailable, **When** fallback completes, **Then** the existing null-driver behavior remains intact.
4. **Given** a responsive PipeWire server with no `Audio/Source`, **When** Nota selects its Linux driver, **Then** miniaudio is selected because the required capture path is missing.
5. **Given** a responsive PipeWire server with no `Audio/Sink`, **When** Nota selects its Linux driver, **Then** miniaudio is selected because the required playback path is missing.

### User Story 3 - Keep the integration scope narrow (Priority: P2)

The change remains a native Linux startup-selection change and does not add JACK, a settings UI, or a new managed API.

**Why this priority**: It prevents the availability probe from expanding into unrelated backend and application work.

**Independent Test**: Inspect the changed surfaces and run the existing non-Linux and managed test suites; no JACK registration or new public API is present.

**Acceptance Scenarios**:

1. **Given** the completed change, **When** Linux built-in drivers are registered, **Then** no JACK driver is added by this work.
2. **Given** macOS or Windows, **When** audio drivers are registered, **Then** their existing behavior is unchanged.

### Edge Cases

- The PipeWire shared library cannot be loaded: availability is false and fallback occurs without a crash.
- The server socket is missing, refuses the connection, or the remote name is invalid: availability is false.
- The connection exists but the synchronization response never arrives: the bounded wait expires and fallback occurs.
- The server responds but exposes no `Audio/Source`: fallback occurs because music-production capture is required.
- The server responds but exposes no `Audio/Sink`: fallback occurs because playback is required.
- Any probe failure occurs after partial initialization: every acquired resource is released on that path.
- PipeWire disappears after initial selection: existing stream error handling applies; automatic runtime re-selection is outside this change.
- The availability check is never run from an audio callback.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Linux driver creation MUST verify an effective PipeWire connection, including a successful synchronization round-trip, before selecting the native PipeWire driver.
- **FR-011**: PipeWire selection MUST require at least one enumerated `Audio/Source` **and** at least one enumerated `Audio/Sink`. If either direction is empty, Linux driver creation MUST select miniaudio. This full-duplex requirement is intentional for music-production machines and their input-audio requirements.
- **FR-002**: The availability probe MUST have a bounded wait and MUST release all resources on success, failure, and timeout.
- **FR-003**: When PipeWire is unavailable, Linux driver creation MUST fall back to the existing miniaudio driver.
- **FR-004**: When PipeWire is available, Linux driver creation MUST return the native PipeWire driver.
- **FR-005**: The availability result MUST be shared by the PipeWire driver factory and Linux driver selection without duplicating the probe.
- **FR-006**: This change MUST NOT register or select a JACK driver.
- **FR-007**: The probe MUST run only on a control thread and MUST NOT allocate, lock, or perform I/O on the audio thread.
- **FR-008**: macOS and Windows behavior MUST remain unchanged.
- **FR-009**: This change MUST NOT add a C ABI, managed API, persistence format, or Settings UI surface.
- **FR-010**: Automated tests MUST cover a responsive server with both audio directions, a refused/missing connection, a missing input, a missing output, and the fallback result; the timeout path MUST be covered by a controlled non-responsive test double or equivalent deterministic test.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In 100% of responsive-server test runs with at least one input and one output, Linux selection chooses PipeWire.
- **SC-006**: In 100% of test runs missing either the input or the output direction, Linux selection chooses miniaudio.
- **SC-002**: In 100% of unavailable-server test runs, Linux selection chooses miniaudio and completes within 2 seconds of starting the probe.
- **SC-003**: The deterministic timeout test completes within the same 2-second bound and leaves no probe resources alive.
- **SC-004**: Existing macOS, Windows, and managed tests show no regressions attributable to this change.
- **SC-005**: No audio callback executes the availability probe or its connection and cleanup operations.

## Assumptions

- The probe runs once during built-in Linux driver registration, on the control thread.
- Both an input and an output are required because the target machines are intended for music production; observed miniaudio problems concern input audio, so capture availability is part of backend selection.
- The default probe deadline is 1 second; the 2-second success bound allows cleanup and driver construction overhead.
- Runtime loss of PipeWire after successful startup selection is handled by existing driver error paths, not by automatic re-selection in this change.
- Miniaudio retains its existing PulseAudio/ALSA/null behavior.
- No new dependency is required.
- Issue #1565 covers the native PipeWire integration; JACK remains outside this change.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned — no new dependency
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — probe is control-thread-only
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports) — no new crossing or JUCE use
- [x] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing — planning must address the existing 1,107-line `PipewireDriver_linux.cpp` without growing the monolith
- [x] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` — planning must identify the feasible native coverage and smoke boundary
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them) — active backend selection can be visible to users; EN/RU manual gap recorded in `documentation-gaps.md`
- [x] UI change → follows `DESIGN.md` (Studio design language) — no UI change
