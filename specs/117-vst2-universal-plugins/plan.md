<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Implementation Plan: VST2 Plug-in Hosting (`Xaymar/vst2sdk`), Universal Backend API, Per-Format Scan Paths & Preferences UI

**Branch**: `117-vst2-universal-plugins` | **Date**: 2026-11-29 | **Spec**: [`spec.md`](spec.md)

**Input**: Feature specification [`spec.md`](spec.md) and approved GitHub issue [`nota-daw/nota#1138`](https://github.com/nota-daw/nota/issues/1138).

## Summary

Add end-to-end **VST2** scanning and hosting to Nota powered by clean-room [`Xaymar/vst2sdk`](https://github.com/Xaymar/vst2sdk) **`v0.4.0`** (`BSD-3-Clause`, CPM `DOWNLOAD_ONLY YES`), while refactoring `nota::pluginhost` into an SDK-agnostic backend registry (`IHostedPluginInstance`, `IPluginHostBackend`, `PluginHostBackendRegistry`) ready for LV2 (`#74`) and CLAP (`#75`). Extract shared OS binary loading (`DynamicModule`) into `nota::core` and shared format/MIDI contracts into `nota::dsp` to keep `nota::pluginscanner` lightweight and scan-only (`module-dag.md` Rule 4). Fix the removed-default-folder bug in `JucePluginFormatBackend::discoverCandidates()`, separate persisted scan paths per file-based format (`scanpaths.txt` for `VST3`, `scanpaths-<fmt>.txt` for others), expose per-format C ABI queries, and split **Settings → Plug-ins** (`PreferencesWindow.Plugins.cs`) with a dynamic Studio segmented format switcher.

## Technical Context

**Language/Version**: C++20 (native engine & tests), Objective-C++ (`*_mac.mm` macOS CFBundle/NSView bridges), C# / .NET 10 (`Nota.Application`, `Nota.Infrastructure`, `Nota.App`, `Nota.SmokeTest`)

**Primary Dependencies**:
- [`Xaymar/vst2sdk`](https://github.com/Xaymar/vst2sdk) **`v0.4.0`** (`BSD-3-Clause`, header-only `DOWNLOAD_ONLY YES` via CPM — confined to `pluginscanner/src/backends/vst2` & `pluginhost/src/backends/vst2`)
- JUCE `8.0.14` (confined strictly to `modules/pluginhost/src/backends/juce` + `src/hosting` and `modules/pluginscanner/src/backends/juce`)
- Avalonia (managed UI in `Nota.App` / `Nota.Presentation`)

**Storage**: `$NOTA_DATA_DIR/plugins.xml` (`format="VST2"`), `scanpaths.txt` & `scanpaths-removed.txt` (`VST3`), `scanpaths-<lower(id)>.txt` & `scanpaths-<lower(id)>-removed.txt` (all other file-based formats including `VST2`)

**Audio-Thread Impact**: All real-time VST2 audio/MIDI processing (`Vst2PluginInstance::process()`) runs strictly lock-free and allocation-free using preallocated per-channel float buffers, preallocated `vst_events_t`/`vst_event_midi_t` buffers, and stack-allocated `Vst2TimeInfo` populated from `dsp::TransportInfo` (AR-6, AR-9). Binary preloading (`DynamicModule::preload`) happens off the audio thread in `PluginLoader` (AR-4/AR-5 unchanged).

**Testing**: `ctest` (`test_core`, `test_pluginscanner`, `test_pluginhost`, `test_c_abi`, `test_headers_compile`) under `dev-cpp` (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`) and `dev-asan` (ASan+UBSan); `nota-vst2-probe` deterministic clean-room VST2 fixture; `./scripts/build.sh` + `Nota.SmokeTest` (`--default-scan-paths*`, `--hosted-plugins`, design token & localization checks).

**Target Platform**: macOS (primary verification), Linux, Windows (cross-platform OS paths and `DynamicModule` paths implemented cleanly).

## Constitution Check

- **Principle 0 (Issue Gate)**: `nota-daw/nota#1138` is OPEN with `approved` label. **PASS**.
- **Principle I & V (C ABI & Managed Shell)**: All managed/engine crossings stay inside `modules/c_abi/include/nota/nota_engine.h`. **PASS**.
- **Principle II (Audio-Thread Isolation AR-4/5/6)**: Preallocated MIDI/audio buffers, no mutex/malloc/I/O on RT path. **PASS**.
- **Principle III (JUCE & SDK Containment + Native Gates)**: Public `include/` headers contain zero JUCE, VST2, Win32, X11, or ObjC++ headers (`test_headers_compile`); ObjC++ restricted to `*_mac.mm`; `0` leaked dynamic symbols; `clang-format -i` mandatory. **PASS**.
- **Principle IV (Clean Dependencies & AGPL Licensing)**: `Xaymar/vst2sdk` `v0.4.0` is `BSD-3-Clause` (AGPL-3.0-compatible), pinned with exact SHA-256 hash, documented in `LICENSES/third-party.md` & `LICENSES/THIRD-PARTY-NOTICES.md`. **PASS**.
- **Principle VI & IX (Verification, Docs & Localization)**: `nota-vst2-probe` + `Nota.SmokeTest` extensions, new `en.json` keys without changing existing key meaning, `CHANGELOG.md`, `FEATURES.md`, and docs synced. **PASS**.

## Project Structure

### Documentation (this feature)

```text
specs/117-vst2-universal-plugins/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── plugin-backends-and-c-abi.md
├── checklists/
│   └── requirements.md
└── tasks.md
```

### Source Code (repository paths touched)

```text
LICENSES/
├── third-party.md
└── THIRD-PARTY-NOTICES.md

src/native/nota.engine/
├── CMakeLists.txt
├── cmake/dependencies.cmake
├── modules/
│   ├── core/
│   │   ├── CMakeLists.txt
│   │   ├── include/nota/core/DynamicModule.h
│   │   └── src/{DynamicModule.cpp, DynamicModule_mac.mm}
│   ├── dsp/
│   │   └── include/nota/dsp/PluginContracts.h
│   ├── pluginhost/
│   │   ├── CMakeLists.txt
│   │   ├── include/nota/pluginhost/{IHostedPluginInstance.h, IPluginHostBackend.h, PluginHostBackendRegistry.h, PluginHostImpl.h, PluginHostModule.h}
│   │   ├── src/
│   │   │   ├── PluginHostBackendRegistry.cpp
│   │   │   ├── PluginHostImpl.cpp
│   │   │   ├── backends/
│   │   │   │   ├── juce/JuceHostBackend.{h,cpp}
│   │   │   │   └── vst2/{Vst2AbiCompat.h, Vst2StateCodec.{h,cpp}, Vst2PluginInstance.{h,cpp}, Vst2HostBackend.{h,cpp}}
│   │   │   └── hosting/{PluginCommon.*, PluginLoader.*, PluginInstrument.*, PluginEffect.*, PluginEditorWindow.*, EditorSnapshot.h, NotaPlayHead.*}
│   │   └── tests/Vst2Probe.cpp
│   ├── pluginscanner/
│   │   ├── CMakeLists.txt
│   │   ├── include/nota/pluginscanner/PluginCatalogImpl.h
│   │   └── src/
│   │       ├── PluginCatalogImpl.cpp
│   │       ├── PluginScannerImpl.cpp
│   │       ├── PluginScannerModule.cpp
│   │       └── backends/{juce/JucePluginFormatBackend.cpp, vst2/Vst2ScanBackend.{h,cpp}}
│   └── c_abi/
│       ├── include/nota/nota_engine.h
│       └── src/abi_pluginscanner.cpp
└── tests/
    ├── test_core.cpp
    ├── test_pluginscanner.cpp
    ├── test_pluginhost.cpp
    └── test_c_abi.cpp

src/managed/
├── Nota.Application/
│   ├── Ports/IPluginCatalog.cs
│   └── Localization/en.json
├── Nota.Infrastructure/
│   └── Interop/{NativeMethods.PluginHost.cs, NotaEngine.PluginHost.cs, PluginCatalog.cs}
└── Nota.App/
    ├── PluginScan.cs
    ├── PreferencesWindow.cs
    ├── PreferencesWindow.Plugins.cs
    └── Theme/NotaText.cs

tests/Nota.SmokeTest/
├── DefaultScanPathsTests.cs
├── HostedPluginTests.cs
└── DesignTokenCheck.Labels.cs
```

**Structure Decision**: Mirror the modular registry architecture introduced in `116-modular-engine`: keep `nota_pluginscanner` strictly headless/scan-only while giving `nota_pluginhost` full ownership of runtime plugin hosting backends, placing shared OS/contract primitives cleanly in `nota_core` and `nota_dsp`.

## Complexity Tracking

No Constitution violations require waiver; every new abstraction directly serves approved scope `#1138` (`VST2` isolation without Steinberg headers + universal host backend API for `LV2`/`CLAP` + `module-dag.md` Rule 4 compliance).
