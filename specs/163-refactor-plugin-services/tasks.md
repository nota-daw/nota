<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Tasks — Independent plug-in services

[Issue #1596](https://github.com/nota-daw/nota/issues/1596) · [Plan](plan.md) · [Acceptance criteria](spec.md) · [Validation](quickstart.md)

Paths beginning with `modules/`, `cmake/` or native `tests/` are relative to `src/native/nota.engine/`. Other paths are repository-relative. [P] marks work on independent files within each group. All macOS-verifiable tasks are complete; Linux/Windows CI builds run on PR.

## Phase 1 — Setup

- [x] T001 Record the reference revision and run the focused cycle in `specs/163-refactor-plugin-services/quickstart.md` with isolated fixture storage. Save reference exports, descriptors, worker outcomes and cache copies outside the tree.
- [x] T002 Inventory the callers of `modules/dsp/include/nota/dsp/PluginContracts.h` and concrete module access from `modules/engine/CMakeLists.txt` and `modules/c_abi/CMakeLists.txt`. Record current and desired edges in the test design.

## Phase 2 — Foundations

- [x] T003 [P] Add reference tests for lazy catalogue reads, removed defaults, duplicates, UID fallback and retry history in `tests/pluginscanner/test_pluginscanner.cpp`.
- [x] T004 [P] Add the graph-check harness and a negative fixture for direct, transitive and private static edges in `tests/plugin_boundaries.cmake`, registered in `tests/CMakeLists.txt`. Preserve the existing ban on host/scanner cross-links.
- [x] T005 Add `modules/plugins/CMakeLists.txt` and `modules/plugins/include/nota/plugins/PluginDescriptor.h`. Extract SDK-free metadata with unchanged values, register headers and migrate dependencies via `src/native/nota.engine/CMakeLists.txt`. Keep compatibility includes until T009. Build plugins before pluginscanner. Keep host sources private to plugins.

## Phase 3 — US1 · Independent engine startup (P1, MVP)

Prove both startup orders, a live C++-only catalogue and independent injected hosts. Covers FR-001–003, FR-007–008 and SC-001.

- [x] T006 [P] [US1] Cover scan-first, engine-first, two handles and post-destruction calls in separate processes in `tests/c_abi/test_c_abi.cpp`. Retain the seeded catalogue test in `tests/engine_cpp/test_engine_cpp.cpp`.
- [x] T007 [P] [US1] Add a runtime-only fixture in `tests/engine_cpp/test_engine_runtime.cpp` and `tests/engine_cpp/CMakeLists.txt`. Demonstrate failure before injection. Exercise built-in rendering, distinct host counters, nested rack restore, undo, clone and pending loads after one engine closes.
- [x] T008 [US1] Define `modules/plugins/include/nota/plugins/IPluginLookup.h` and implement lookup in `modules/pluginscanner/include/nota/pluginscanner/PluginCatalogImpl.h`. Narrow host construction and weak references in `modules/pluginhost/src/PluginHostImpl.cpp`, `modules/pluginhost/src/hosting/` and corresponding headers. Adapt `tests/pluginhost/fixtures/FakeCatalog.h`.
- [x] T009 [US1] Move catalogue and scan interfaces from `modules/dsp/include/nota/dsp/PluginContracts.h` and destructor definitions from `modules/dsp/src/Capabilities.cpp` to their owners in `modules/plugins/` and `modules/pluginscanner/`. Update exports and standalone header checks. Remove transitional DSP forwarding and keep DSP independent of scanning.
- [x] T010 [US1] Implement process assembly in `modules/plugins/src/PluginSystem.cpp` with public accessors in `modules/plugins/include/nota/plugins/PluginSystem.h` and build rules in `modules/plugins/CMakeLists.txt`. Preserve lazy production reads and existing test factory behaviour in `modules/pluginscanner/src/PluginScannerModule.cpp`.
- [x] T011 [US1] Switch `modules/c_abi/src/abi_pluginscanner.cpp`, `modules/c_abi/src/nota_engine_core.cpp`, `modules/c_abi/src/nota_engine_device.cpp` and `modules/engine/src/api/EngineCoreApi.cpp` together to the shared composition root. Construct the process host with the plugins catalogue once. Remove per-call rebinding and direct C adapter registry calls. Preserve all error codes and handle-free operations.
- [x] T012 [US1] Add the call-site default provider and explicit injection path in `modules/engine/include/nota/engine/Engine.h`, `modules/engine/src/api/EngineCoreApi.cpp`, `modules/engine/src/api/ApiImpl.h` and `modules/engine/src/core/EngineRuntime.h`. Prove MSVC and Clang linkage before switching all clients.
- [x] T013 [P] [US1] Route device creation, missing effects, load servicing and workgroup lifecycle through the runtime host in `modules/engine/src/devices/EngineDevices.cpp`, `modules/engine/src/devices/EnginePluginLoads.cpp` and `modules/engine/src/io/AudioSessionManager.cpp`. Test idle teardown and active device detachment.
- [x] T014 [P] [US1] Replace static factory installation in `modules/engine/src/core/EngineLifecycle.cpp`, `modules/engine/src/devices/EngineRack.cpp` and `modules/engine/src/devices/RackOps.h`. Propagate restore context through `modules/devices/include/nota/devices/racks/RackCore.h`, `modules/devices/src/racks/RackCore.cpp`, `modules/devices/src/racks/RackState.cpp` and all rack construction and clone paths.
- [x] T015 [US1] After the last runtime caller migrates, retire unused shared accessors in `modules/pluginhost/src/PluginHostModule.cpp`. Split runtime and convenience targets in `modules/engine/CMakeLists.txt`. Update `modules/c_abi/CMakeLists.txt`, enable the runtime graph assertions in `tests/plugin_boundaries.cmake` and run US1 checks including `tests/engine_cpp/test_track_activity.cpp` in dev and dev-cpp.

## Phase 4 — US2 · Contain candidate inspection (P1)

Prove that a faulty candidate runs in a child, cannot hang the session indefinitely and leaves later scans usable. Covers FR-004–005, FR-007 and SC-002.

- [x] T016 [US2] Extend `modules/pluginscanner/tests/ScannerSelfTest.cpp` and `tests/pluginscanner/test_pluginscanner.cpp` for malformed frames, empty answers, failed launch, deferred retries, stop and recovery. Add a PID check to a controlled probe fixture in `tests/pluginhost/Lv2Probe.cpp`.
- [x] T017 [US2] Build `modules/pluginscanner/src/wire/ScanWireCodec.cpp` and `modules/pluginscanner/src/xml/SimpleXml.cpp` for both binaries in `modules/pluginscanner/CMakeLists.txt`. Preserve scanner exports and remove worker-side DLL imports.
- [x] T018 [US2] Add a private probe registry and move dispatch from `modules/pluginscanner/src/PluginScannerModule.cpp` to `modules/pluginscanner/src/worker/main.cpp`. Replace the legacy worker path together with all format probes. Preserve framing, argument validation, registration filter and immediate exit.
- [x] T019 [P] [US2] Separate probing from `modules/pluginscanner/src/backends/clap/ClapScanBackend.cpp`. Test the worker and keep the JUCE-free target in `tests/pluginscanner/test_pluginscanner_clap_nojuce.cpp`.
- [x] T020 [P] [US2] Separate module loading and shell enumeration from `modules/pluginscanner/src/backends/vst2/Vst2ScanBackend.cpp`. Preserve identifier computation and adapt `tests/pluginscanner/test_pluginscanner_vst2.cpp`.
- [x] T021 [P] [US2] Split bundle inspection from filesystem discovery in `modules/pluginscanner/src/backends/lv2/Lv2ScanBackend.cpp`. Replace direct calls in `tests/pluginhost/test_pluginhost_lv2.cpp` with a subprocess fixture.
- [x] T022 [P] [US2] Split VST3/AU probing from `modules/pluginscanner/src/backends/juce/JucePluginFormatBackend.cpp` within the same authorised directory. Preserve discovery order, registry semantics, GUI initialization, ARA and opaque XML. Update `tests/pluginscanner/test_pluginscanner_vst3.cpp`.
- [x] T023 [US2] Wire per-format sources in `modules/pluginscanner/CMakeLists.txt` as each split lands. Remove legacy dispatch and public probing in `modules/pluginscanner/include/nota/pluginscanner/IPluginFormatBackend.h` and `modules/pluginscanner/include/nota/pluginscanner/PluginScannerModule.h`. Migrate remaining mocks and CLAP tests in `tests/pluginscanner/`, update fixture dependencies and enforce worker and scanner edges in `tests/plugin_boundaries.cmake`.

## Phase 5 — US3 · Format parity (P2)

Prove consistent LV2 decisions, stable catalogue identity and project round trips. Covers FR-006–008 and SC-003.

- [x] T024 [P] [US3] Extend `tests/pluginhost/fixtures/lv2/probe.ttl` and `tests/pluginhost/test_pluginhost_lv2.cpp` with accepted and rejected port and required-feature cases. Verify the same rules through worker and host.
- [x] T025 [P] [US3] Add cross-version descriptor and multi-product comparisons in `tests/pluginscanner/test_pluginscanner_clap.cpp` and `tests/pluginscanner/test_pluginscanner.cpp`. Include moved legacy products, path priority and duplicate IDs.
- [x] T026 [US3] Move `modules/lv2shared/Lv2/Lv2Model.h` into `modules/plugins/formats/lv2/`. Define the private model target there. Replace loose includes in `modules/pluginhost/CMakeLists.txt`, `modules/pluginscanner/CMakeLists.txt` and `tests/pluginhost/CMakeLists.txt`.
- [x] T027 [US3] Audit common identity rules in `modules/pluginhost/src/backends/` and `modules/pluginscanner/src/backends/`. Share demonstrated duplicates only. Run the full fixture and saved-project matrix from `specs/163-refactor-plugin-services/quickstart.md`.

## Phase 6 — Cross-cutting checks and closeout

- [x] T028 [P] Document final build and process boundaries in `ARCHITECTURE.md` and `BUILD.md`. Remove stale LV2 and JUCE descriptions. Confirm no UI, shortcut, manual, FEATURES.md or CHANGELOG.md change applies.
- [x] T029 [P] Verify sibling and worker deployment in `scripts/package-linux.sh`, `scripts/package-win.ps1`, `scripts/package-dmg.sh` and `src/managed/Nota.App/Nota.App.csproj`. Check isolated installed launches, exports and both macOS slices. Adjust packaging only if required.
- [x] T030 Audit AGPL headers against `CONTRIBUTING.md`, confirm no external dependency entry in `LICENSES/third-party.md` is needed, run clang-format on all changed native sources and check clangd, strict presets, graph tests, headers and sanitizers per `specs/163-refactor-plugin-services/quickstart.md`.
- [x] T031 Run `scripts/build.sh`, `scripts/build-linux.sh` and `scripts/build-win.ps1` on their platforms, covering `tests/Nota.SmokeTest/` and existing hosted, upgrade and scale fixtures. Extend smoke coverage for any uncovered contract. Verify CI performance budgets and record actual results.
- [x] T032 Check FR-001–008 and SC-001–004 against evidence in `specs/163-refactor-plugin-services/spec.md`. Run convergence before submitting implementation. Reference #1596 in review units and reserve closure for the final unit.

## Dependencies and execution order

Setup → foundations → US1 → US2 → US3 → closing checks. Capture passing behaviour before moves. Demonstrate new isolation tests fail on the old graph before making them pass. Keep each reviewed unit buildable by integrating its CMake changes with the corresponding code.

| Story | Parallel examples | Join point |
|---|---|---|
| US1 | T006 with T007, then T013 with T014 after T012 | T015 |
| US2 | T019–T022 after T018, with one owner integrating shared CMake changes | T023 |
| US3 | T024 with T025 | T026–T027 |

## Implementation strategy

T015 is the smallest independently useful milestone. Apply all relevant closing checks to any interim release. Keep the existing worker operational throughout US1. Switch one format at a time in US2. Keep the LV2 move separate from compatibility logic in US3. Repeat relevant checks for each review unit.
