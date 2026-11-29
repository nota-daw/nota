<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Tasks: VST2 Plug-in Hosting (`Xaymar/vst2sdk`), Universal Backend API, Per-Format Scan Paths & Preferences UI

**Input**: Design documents from `/specs/117-vst2-universal-plugins/`
**Prerequisites**: `plan.md`, `spec.md`, `research.md`, `data-model.md`, `contracts/plugin-backends-and-c-abi.md`

## Phase 1: Setup & Dependencies (CPM + Licensing)

- [x] T001 Add pinned `Xaymar/vst2sdk` `v0.4.0` (`URL_HASH SHA256=3a665e2899bc19eda90b72b062dcdb419c83784cc9d339a18400fd93881b0ced`, `DOWNLOAD_ONLY YES`) in `src/native/nota.engine/cmake/dependencies.cmake` and add `vst2sdk` to `_nota_dep` cache loop in `src/native/nota.engine/CMakeLists.txt`
- [x] T002 [P] Document `Xaymar vst2sdk` `v0.4.0` (`BSD-3-Clause`, Note 9 SDK isolation & Steinberg VST trademark caveats) in `LICENSES/third-party.md` and `LICENSES/THIRD-PARTY-NOTICES.md`

---

## Phase 2: Foundational Shared Layer (`nota::core` & `nota::dsp`)

**Purpose**: Establish zero-SDK OS binary/bundle loading and universal per-format contracts before backend implementations.

- [x] T003 Create `nota::core::DynamicModule` public header and OS loaders in `src/native/nota.engine/modules/core/include/nota/core/DynamicModule.h`, `src/native/nota.engine/modules/core/src/DynamicModule.cpp`, and `src/native/nota.engine/modules/core/src/DynamicModule_mac.mm`; register in `src/native/nota.engine/modules/core/CMakeLists.txt` and add unit tests in `src/native/nota.engine/tests/test_core.cpp`
- [x] T004 Update `src/native/nota.engine/modules/dsp/include/nota/dsp/PluginContracts.h` with `PluginFormatDescriptor::isFileBased`, canonical format descriptors (`vst3FormatDescriptor()`, `audioUnitFormatDescriptor()`, `vst2FormatDescriptor()`), RT-safe `HostedMidiEvent` POD, and purely per-format abstract `IPluginCatalog` methods (`= 0`)

**Checkpoint**: `nota_core` and `nota_dsp` compile cleanly under strict C++20 and `test_headers_compile`.

---

## Phase 3: Universal `nota::pluginhost` Backend API & Native VST2 Backend (US1, US2)

**Goal**: Make `nota::pluginhost` the owner of the public SDK-agnostic hosting backend API, extract JUCE hosting to `backends/juce/`, and implement full clean-room VST2 hosting (`backends/vst2/`) + deterministic `nota-vst2-probe`.

- [x] T005 [US2] Create public SDK-free hosting contracts in `src/native/nota.engine/modules/pluginhost/include/nota/pluginhost/IHostedPluginInstance.h`, `IPluginHostBackend.h`, `PluginHostBackendRegistry.h`, `src/native/nota.engine/modules/pluginhost/src/PluginHostBackendRegistry.cpp`, and update `PluginHostImpl.h` / `PluginHostModule.h`
- [x] T006 [US2] Move JUCE hosting backend into `src/native/nota.engine/modules/pluginhost/src/backends/juce/JuceHostBackend.{h,cpp}` implementing `IPluginHostBackend` + `IHostedPluginInstance` (`VST3`, `AudioUnit`), reusing `DynamicModule::preload()`
- [x] T007 [US2] Refactor `PluginLoader.{h,cpp}`, `PluginInstrument.{h,cpp}`, `PluginEffect.{h,cpp}`, `PluginEditorWindow.{h,cpp}`, `PluginCommon.{h,cpp}`, and `PluginHostImpl.cpp` under `src/native/nota.engine/modules/pluginhost/src/` to run purely on `IHostedPluginInstance` + `PluginHostBackendRegistry` (supporting native child view attach/detach for non-JUCE backends + generic parameter editor fallback); remove legacy `IPluginFormatHost.h` & `JuceFormatHost.cpp`
- [x] T008 [US1] Implement private VST2 clean-room ABI compatibility & state codec in `src/native/nota.engine/modules/pluginhost/src/backends/vst2/Vst2AbiCompat.h` and `Vst2StateCodec.{h,cpp}`
- [x] T009 [US1] Implement `Vst2PluginInstance.{h,cpp}` and `Vst2HostBackend.{h,cpp}` in `src/native/nota.engine/modules/pluginhost/src/backends/vst2/` with AR-6 RT-safe audio/MIDI processing, `Vst2TimeInfo` sync, container shell support, automation listener callbacks, and native child editor lifecycle
- [x] T010 [P] [US1] Build clean-room deterministic VST2 probe plug-in in `src/native/nota.engine/modules/pluginhost/tests/Vst2Probe.cpp` (`nota-vst2-probe`) and wire `nota_pluginhost_vst2`, public headers (`NOTA_PLUGINHOST_PUBLIC_HEADERS`), and probe target in `src/native/nota.engine/modules/pluginhost/CMakeLists.txt`
- [x] T011 [US1] [US2] Add unit tests in `src/native/nota.engine/tests/test_pluginhost.cpp` covering both an SDK-free mock `IPluginHostBackend` (`PluginLoader`/`PluginInstrument`/`PluginEffect`) and end-to-end `nota-vst2-probe` audio, MIDI, transport, parameter automation, state round-trip, and clone behavior

**Checkpoint**: `nota_pluginhost` compiles cleanly under `dev-cpp` and `dev-asan` with `0` JUCE/VST2 symbol exports.

---

## Phase 4: Per-Format Scanner, Removed-Defaults Bug Fix & VST2 Scan Backend (US1, US3)

**Goal**: Persist scan paths per file-based format, fix removed default folder exclusion in `JucePluginFormatBackend`, and add out-of-process VST2 scanning without coupling scanner to `nota_pluginhost`.

- [x] T012 [US3] Refactor `PluginCatalogImpl.{h,cpp}` and `PluginScannerImpl.cpp` in `src/native/nota.engine/modules/pluginscanner/` to maintain per-format scan state (`scanpaths.txt`/`scanpaths-removed.txt` for `"VST3"`, `scanpaths-<lower(id)>.txt`/`scanpaths-<lower(id)>-removed.txt` for all other file-based formats)
- [x] T013 [US3] Fix `JucePluginFormatBackend::discoverCandidates()` in `src/native/nota.engine/modules/pluginscanner/src/backends/juce/JucePluginFormatBackend.cpp` so `fileBased_ == true` formats search strictly the catalog's configured `searchPaths` rather than forcing `getDefaultLocationsToSearch()`
- [x] T014 [US1] Implement `Vst2ScanBackend.{h,cpp}` in `src/native/nota.engine/modules/pluginscanner/src/backends/vst2/` (OS default paths + `VST_PATH`, candidate discovery `.vst`/`.dll`/`.so`, worker probing including container shells via `DynamicModule`), register in `PluginScannerModule.cpp`, and wire `nota_pluginscanner_vst2` in `src/native/nota.engine/modules/pluginscanner/CMakeLists.txt`
- [x] T015 [US1] [US3] Extend `src/native/nota.engine/tests/test_pluginscanner.cpp` to verify VST2 registration, per-format `scanpaths*.txt` isolation, removed-default folder exclusion during discovery, and out-of-process probing of `nota-vst2-probe`

**Checkpoint**: `nota_pluginscanner` & `nota-scanworker` remain JUCE-GUI-free and scan both `VST3` and `VST2` with true removed-default exclusion.

---

## Phase 5: C ABI & Managed Preferences Format Switcher UI (US3, US4)

**Goal**: Expose format metadata and per-format scan paths over pure C ABI, update managed ports, and split Settings → Plug-ins with a dynamic Studio segmented format switcher.

- [x] T016 [US3] Expose `nota_pluginhost_format_{count,id,display_name,is_file_based}` and `nota_pluginhost_*_scan_path*_for` in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` and `src/native/nota.engine/modules/c_abi/src/abi_pluginscanner.cpp`, plus parity tests in `src/native/nota.engine/tests/test_c_abi.cpp`
- [x] T017 [US3] Update managed contracts and interop in `src/managed/Nota.Application/Ports/IPluginCatalog.cs`, `src/managed/Nota.Infrastructure/Interop/NativeMethods.PluginHost.cs`, `src/managed/Nota.Infrastructure/Interop/NotaEngine.PluginHost.cs`, `src/managed/Nota.Infrastructure/Interop/PluginCatalog.cs`, and `src/managed/Nota.App/PluginScan.cs`
- [x] T018 [US4] Extract `PluginsPane` into `src/managed/Nota.App/PreferencesWindow.Plugins.cs` (referenced cleanly from `PreferencesWindow.cs`) with a dynamic Studio segmented format switcher (`VST3 | VST2`, extensible to `LV2 | CLAP`), per-format folder list, `Default` tags, per-format Add/Remove/Restore defaults, and `Rescan plug-ins` summary
- [x] T019 [P] [US4] Update localization and design token allowlists in `src/managed/Nota.Application/Localization/en.json`, `src/managed/Nota.App/Theme/NotaText.cs`, and `tests/Nota.SmokeTest/DesignTokenCheck.Labels.cs`

---

## Phase 6: Integration Verification, Smoke Tests, Changelog & Documentation

- [x] T020 Extend `tests/Nota.SmokeTest/DefaultScanPathsTests.cs` (add `"VST2"` + `PluginFormats()` contract checks and update `RunIdentity()` to assert removed default folders exclude plug-ins until restored) and extend `tests/Nota.SmokeTest/HostedPluginTests.cs` with C ABI VST2 end-to-end test using `nota-vst2-probe`
- [x] T021 Run `clang-format -i` across all modified C/C++/ObjC++ files and verify `--dry-run --Werror`, `dev-cpp` (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`), `dev-asan`, `test_headers_compile`, and `nm -gU` zero symbol leaks
- [x] T022 Run `./scripts/build.sh` and `Nota.SmokeTest --default-scan-paths*` until all native, managed, localization, design token, and smoke checks pass
- [x] T023 [P] Add `[Unreleased]` entries in `CHANGELOG.md`, run `nota-features` skill to update `FEATURES.md`, and run `nota-docs` skill to sync user documentation
- [x] T024 Run `/speckit-converge` audit against `spec.md` / `plan.md` / `tasks.md` and verify AGPL-3.0-only headers on every new file
