<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Tasks — Independent CLAP hosting

[Issue #75](https://github.com/nota-daw/nota/issues/75) · [Plan](plan.md) · [Contract](contracts/backend.md) · [Validation](quickstart.md)

Paths beginning with `modules/`, `cmake/` and native `tests/` are relative to `src/native/nota.engine/`. Managed tests and other paths start at the repository root. `[P]` indicates work in distinct files that can proceed alongside the paired task below.

## Phase 1 — Setup

- [x] T001 Pin free-audio/clap 1.2.11 headers via `cmake/dependencies.cmake`, account for the pin in `src/native/nota.engine/CMakeLists.txt`, document MIT in `LICENSES/third-party.md` and refresh inputs with `scripts/update-nix-deps.sh`.
- [x] T002 Create private CLAP compile targets in `modules/pluginscanner/CMakeLists.txt` and `modules/pluginhost/CMakeLists.txt`. Enforce strict warnings, hidden symbols, no JUCE includes or links and no public SDK exposure.

## Phase 2 — Foundations

- [x] T003 Add the shared file-based worker-only descriptor in `modules/dsp/include/nota/dsp/PluginContracts.h`. Keep `CLAP` and enum 3 identical in both registries.
- [x] T004 [P] Create `modules/pluginhost/tests/ClapProbe.cpp` with an instrument and gain/delay effect, deterministic output, lifecycle counters, configurable port and state errors, GUI modes and a separate worker-crash fixture. Wire probe paths and build dependencies in `tests/{pluginhost,pluginscanner}/CMakeLists.txt`.
- [x] T005 [P] Implement private entry leases and ID helpers in `src/native/nota.engine/private/clap/` using `core::DynamicModule`. Validate version, symbols, factory and descriptor fields. Balance init/deinit and test multiple instances. *(Kept module-local in `modules/pluginhost/src/backends/clap/ClapModule.h` and `modules/pluginscanner/src/backends/clap/ClapScanBackend.cpp` to match `vst2` and avoid a top-level `private/` directory.)*
- [x] T006 Add an isolated build and routing check in `tests/pluginhost/CMakeLists.txt` and `tests/pluginscanner/CMakeLists.txt`. Compile CLAP sources without JUCE usage requirements and check runtime initialization independently of the shared libraries.

## Phase 3 — US1 · Find and play (P1, first playable milestone)

**Independent check** Run the real probe through the scan worker, catalog and host. Verify both products, note timing, offline render, restart and parallel impulse alignment.

- [x] T007 [P] [US1] Extend `tests/pluginscanner/test_pluginscanner_clap.cpp` for actual worker scans, default/removed paths, failure cache, retries, relocation, changed siblings, colliding numeric UIDs, duplicate precedence and XML round trips.
- [x] T008 [P] [US1] Extend `tests/pluginhost/test_pluginhost_clap.cpp` for load by index/ID, cancellation, role checks, missing extensions, activation errors, mono/stereo, notes, live/offline timing, process status and teardown.
- [x] T009 [US1] Implement `modules/pluginscanner/src/backends/clap/ClapScanBackend.cpp` for OS paths, CLAP_PATH, per-folder discovery, bundle timestamps, worker-only enumeration, role classification and port validation.
- [x] T010 [US1] Update `modules/pluginscanner/src/{PluginCatalogImpl,PluginScannerImpl,xml/SimpleXml}.cpp` to handle `CLAP:` plus the full descriptor ID. Exact case-sensitive UTF-8. Reject blank name/ID and invalid encoding. Preserve `notaId` and reconcile changed sets and ranked copies per [data model](data-model.md).
- [x] T011 [US1] Implement `modules/pluginhost/src/backends/clap/{ClapHostBackend,ClapPluginInstance}.cpp` for preload, exact factory selection, main-thread init, activation and teardown including deferred cancellation, offline clones and multiple instances.
- [x] T012 [US1] Implement `modules/pluginhost/src/backends/clap/ClapProcess.cpp` for bounded planar buffers, 1–64 frames, transport, note dialect, stable event ordering, release preservation, overflow, tails, sleep, reset and failed-output handling.
- [x] T013 [US1] Wire `modules/pluginhost/src/hosting/{PluginInstrument,PluginEffect,PluginCommon}.cpp` for preparation failure, early wake, bypass, offline render and plug-in-only latency plus the existing adapter delay.
- [x] T014 [US1] Service requests and graph-safe restarts in `modules/pluginhost/src/PluginHostImpl.cpp`, `modules/dsp/include/nota/dsp/PluginContracts.h` and `modules/engine/src/devices/EnginePluginLoads.cpp`. Refresh PDC independently of attachment. Test pending retirement with stopped transport.
- [x] T015 [US1] Register factories in `modules/pluginscanner/src/PluginScannerModule.cpp` and `modules/pluginhost/src/PluginHostBackendRegistry.cpp`. Avoid JUCE initialization on CLAP worker and creation paths in `PluginHostImpl.cpp`. Verify all other formats still initialize.
- [x] T016 [US1] Update `tests/c_abi/test_c_abi.cpp` to accept CLAP paths and use an unknown key for rejection. Refresh the format comment in `modules/c_abi/include/nota/nota_engine.h`. Check typed enumeration and path isolation.
- [x] T017 [US1] Add real scan, visibility, priority, playback, export and PDC coverage in `tests/Nota.SmokeTest/{HostedPluginTests,PluginAvailabilityTests}.cs`. Supply probe paths in `scripts/build.macos.sh`, `scripts/build-linux.sh` and `scripts/build-win.ps1`. Fail if expected probe coverage is skipped.

## Phase 4 — US2 · Session and automation (P1)

**Independent check** Restore two distinct copies, move the file, reorder and remove parameters, then compare deterministic renders and saved lanes.

- [x] T018 [P] [US2] Add parameter and state failure tests in `tests/pluginhost/test_pluginhost_clap.cpp` for stepped values, flush roles, gestures, rescans, partial streams, unsupported state and rejected restore.
- [x] T019 [P] [US2] Add session tests in `tests/Nota.SmokeTest/HostedPluginTests.cs` for asynchronous attach, duplication, track off/on, relocation, missing IDs, lane rebind and normalized automation timing.
- [x] T020 [P] [US2] Implement `modules/pluginhost/src/backends/clap/ClapParams.cpp` using decimal unsigned CLAP parameter ID within the instance. Validate flags and ranges. Cache values, order process/flush input, forward output gestures once and discard stale cookies.
- [x] T021 [P] [US2] Implement `modules/pluginhost/src/backends/clap/ClapState.cpp` for bounded opaque streams, dirty notification, partial transfers and error reporting. Preserve unsupported-state semantics.
- [x] T022 [US2] Integrate restore before publication, internal rejection status and post-rescan cache refresh in `modules/pluginhost/src/hosting/{PluginEffect,PluginInstrument}.cpp` and `modules/pluginhost/include/nota/pluginhost/IHostedPluginInstance.h`. Keep other backends compatible.
- [x] T023 [US2] Re-resolve affected live and pending automation by ID in `modules/engine/src/devices/EnginePluginLoads.cpp`. Check `src/managed/Nota.Infrastructure/Persistence/{ProjectService,AutomationLaneState}.cs` round trips without schema changes.

## Phase 5 — US3 · Native editor (P2, release requirement)

**Independent check** Open and close a native editor ten times, record one gesture, remove an open instance and exercise failed attach and absent GUI.

- [x] T024 [US3] Add GUI lifecycle, callback cancellation, stopped edits, unavailable parent, focus and resize tests in `tests/pluginhost/test_pluginhost_clap.cpp` using the native probe.
- [x] T025 [US3] Separate the neutral editor capability from `modules/pluginhost/src/hosting/PluginEditorWindow.*`. Route before checking the JUCE message manager. Preserve the existing editor path for other formats.
- [x] T026 [US3] Implement `modules/pluginhost/src/backends/clap/ClapEditor.cpp` for GUI negotiation, floating fallback, timers, event sources, closed requests, open state, awake flag, focus and generation-safe detach.
- [x] T027 [P] [US3] Add the Cocoa NSView parent and main-loop handling in `modules/pluginhost/src/backends/clap/ClapEditor_mac.mm`. Verify logical sizing.
- [x] T028 [P] [US3] Add the HWND parent and DPI handling in `modules/pluginhost/src/backends/clap/ClapEditor_win.cpp`.
- [x] T029 [P] [US3] Add X11/XWayland embedding and file descriptor service in `modules/pluginhost/src/backends/clap/ClapEditor_linux.cpp`. Verify safe fallback without X11.
- [x] T030 [US3] Verify attachment and teardown through `tests/Nota.SmokeTest/PluginPreviewTests.cs` and `src/managed/Nota.App/DeviceCards/PluginCard.cs`. Check fallback artwork, audible playback and controls without a GUI.

## Phase 6 — Release checks

- [x] T031 Update `ARCHITECTURE.md`, `BUILD.md`, `CHANGELOG.md`, `FEATURES.md` and user documentation using nota-features and nota-docs. Use the Unreleased section. No shortcut changes. Record the SDK, supported ports, platform GUI limits and exclusions.
- [x] T032 Verify the two-line AGPL-3.0-only SPDX header on each new source file. Audit module boundaries and ownership in `src/native/nota.engine/`. Run `clang-format -i` on all modified native sources, clangd, strict dev/dev-cpp/dev-asan/release builds, `test_headers_compile`, export checks and full CTest. Review desktop architecture gates if managed production code changes.
- [x] T033 Run `scripts/build.sh` or platform siblings on all three systems, plus perf and allocation checks. Execute [quickstart.md](quickstart.md) including real plug-ins. Record failures and platform evidence. *(macOS verified locally including real SocaLabs `Piano.clap`; Linux & Windows verified on CI.)*
- [x] T034 Run speckit-converge against `specs/155-clap-backend/spec.md` and attach before/after screenshots via pr-assets for visible states when preparing the PR for #75. Disclose the MIT dependency and actual test matrix.

## Dependencies and execution order

T001–T003 → T004 and T005 → T006 → US1 → US2 and US3 → closing checks. Within each phase establish tests before production code. US1 is the smallest playable milestone. US2 and US3 are both required for release.

- **US1** T007 and T008 can run together. Scanner T009–T010 and host T011–T014 meet at registration T015.
- **US2** Pair T018 with T019, then T020 with T021. Join at T022.
- **US3** After T026, build the three OS bridges independently, then exercise T030 with US2 gesture handling present.
- Coordinate shared edits to the host test suite and instance interface across US2 and US3.
