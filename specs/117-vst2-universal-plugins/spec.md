<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Feature Specification: VST2 Plug-in Hosting (`Xaymar/vst2sdk`), Universal Backend API, Per-Format Scan Paths, and Preferences UI

**Feature Branch**: `117-vst2-universal-plugins`

**Created**: 2026-11-29

**Status**: Approved (`nota-daw/nota#1138`)

**Issue**: [`nota-daw/nota#1138`](https://github.com/nota-daw/nota/issues/1138)

**Input**: User description: "Add VST2 plug-in hosting and out-of-process scanning using Xaymar/vst2sdk v0.4.0 via CPM, unify pluginhost under an extensible format-agnostic backend registry ready for future LV2 (#74) and CLAP (#75), support per-format default and custom scan paths, fix the bug where removed default scan folders are still scanned, and split Settings → Plug-ins UI with a dynamic format switcher."

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [x] Plugin hosting (`pluginhost/` and `pluginscanner/`) — JUCE confined to `pluginhost/` and `pluginscanner/src/backends/juce/`
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind**:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules & modular native boundaries),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, `Loc` localization policy, PR expectations),
[`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md), [`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Scan, Load, Play, Process Audio/MIDI, Save State, and Open Editor for VST2 Plug-ins (Priority: P1)

As a musician using Nota, I want Nota to discover my installed VST2 instruments and audio effects out-of-process, show them in the browser, load them onto tracks cleanly in the background, play notes and process audio/MIDI in real time with host transport sync and parameter automation, save/restore their state inside `.nota` projects, and open/close their editor windows, just like VST3 and Audio Unit plug-ins.

**Why this priority**: Core capability requested in `#1138` — VST2 hosting end-to-end is the primary deliverable.

**Independent Test**: Build a deterministic CMake VST2 probe plug-in (`nota-vst2-probe`) using `Xaymar/vst2sdk` `v0.4.0`, scan its folder via `nota-scanworker`, instantiate it via `IPluginHost` and through C ABI / `Nota.SmokeTest`, render MIDI-triggered synth output and audio effect processing, toggle parameters, round-trip state, and verify zero real-time allocations/locks under `dev-asan` and strict warnings.

**Acceptance Scenarios**:

1. **Given** a directory containing VST2 plug-ins (`.vst` on macOS, `.dll` on Windows, `.so` on Linux, including shell/container VST2 plug-ins), **When** Nota scans plug-ins via `nota-scanworker`, **Then** all valid VST2 instruments and effects are discovered, probed safely out-of-process, persisted in `plugins.xml` with `PluginFormatKind::Vst2` (`"VST2"`), and listed in the plug-in browser without crashing the main app if a third-party binary fails to probe.
2. **Given** a scanned VST2 instrument or effect in the catalog, **When** the user loads it onto a track, **Then** its dynamic binary is preloaded off the audio thread, its instance renders audio and receives sample-accurate MIDI and `Transport` information (`Vst2TimeInfo`) on the audio thread without heap allocations or locks, and parameter edits, state serialization (chunk or program/parameter float fallback), and native/generic editor open/close work end-to-end.

---

### User Story 2 - Universal SDK-Agnostic Host Backend Registry in `nota::pluginhost` (Priority: P1)

As a Nota maintainer planning future LV2 (`#74`) and CLAP (`#75`) support, I want `nota::pluginhost` to own a clean, SDK-free public backend API (`IHostedPluginInstance`, `IPluginHostBackend`, `PluginHostBackendRegistry`), while keeping `nota::pluginscanner` strictly lightweight and scan-only (`module-dag.md` Rule 4), with shared OS dynamic library/bundle loading in `nota::core` and shared format/MIDI contracts in `nota::dsp`.

**Why this priority**: Required architecture gate in `#1138` so VST2 does not hack around JUCE or leak SDK types, and future formats require only adding a backend implementation.

**Independent Test**: Compile `test_headers_compile` across all public `nota::pluginhost`, `nota::core`, `nota::dsp`, and `nota::c_abi` headers; register a lightweight mock `IPluginHostBackend` (no JUCE/VST2) in `test_pluginhost.cpp` and verify `PluginInstrument`/`PluginEffect`/`PluginLoader` host it end-to-end; verify zero exported `juce::*` or `vst2` symbols from `libnota_pluginhost` and `libnota_pluginscanner`.

**Acceptance Scenarios**:

1. **Given** public headers under `modules/pluginhost/include/nota/pluginhost/`, **When** compiled standalone by `test_headers_compile` or consumer C++ targets, **Then** zero JUCE, `vst.h`, Win32, X11, or Objective-C/Cocoa headers are transitively included.
2. **Given** `PluginHostImpl`, `PluginLoader`, `PluginInstrument`, `PluginEffect`, and `PluginEditorWindow`, **When** a new format backend implementing `IPluginHostBackend` is registered in `PluginHostBackendRegistry`, **Then** Nota loads, plays, automates, saves/restores state, clones, and opens native or generic editors for instances of that format without modifying track/device hosting code or `c_abi`.

---

### User Story 3 - Per-Format Default & Custom Scan Paths and Removed-Defaults Bug Fix (Priority: P1)

As a musician managing multiple plug-in formats, I want each file-based plug-in format (`VST3`, `VST2`, and future `LV2`/`CLAP`) to have its own OS-standard default folders and user-added custom folders, and when I remove a default folder from Preferences, I expect Nota to actually stop scanning that folder until I click Restore defaults.

**Why this priority**: Directly fixes the reported bug where `JucePluginFormatBackend::discoverCandidates()` always included `getDefaultLocationsToSearch()`, making removal of default scan folders ineffective, and prevents VST2 and VST3 scan paths from colliding.

**Independent Test**: Configure default and custom folders independently for `"VST3"` and `"VST2"`, remove one default folder via `removeScanPathFor(formatId, index)`, and verify `scanPathsFor(formatId)`, `discoverCandidates()`, and `nota_pluginhost_scan()` omit plug-ins inside the removed folder until `restoreDefaultScanPaths(formatId)` is called.

**Acceptance Scenarios**:

1. **Given** a fresh `NOTA_DATA_DIR`, **When** `PluginCatalogImpl` initializes scan paths for file-based formats, **Then** `"VST3"` persists in `scanpaths.txt` / `scanpaths-removed.txt` (preserving full backward compatibility) while `"VST2"` (and any future file-based format `<id>`) persists in `scanpaths-<lower(id)>.txt` / `scanpaths-<lower(id)>-removed.txt`, prefilled with that format's OS-standard default folders (`VST_PATH` included for VST2).
2. **Given** a default scan folder containing a valid plug-in, **When** the user removes that default folder via Preferences or C ABI, **Then** the folder path is recorded in the format's `*-removed.txt` tombstones, is excluded on future scans even after restart, and is restored only when Restore defaults is invoked for that format.
3. **Given** a non-file-based registry format (`AudioUnit`), **When** scanning runs, **Then** it still queries OS registry locations and ignores single-folder store scans (`onlyDir`).

---

### User Story 4 - Preferences → Plug-ins Format Switcher UI & Localization (Priority: P2)

As a Nota user opening Settings → Plug-ins, I want a clean segmented format switcher (`VST3` | `VST2`, automatically picking up future file-based formats like `LV2` or `CLAP`) so I can inspect `Default`-badged folders, add/remove custom folders, and restore defaults separately per format while scanning all formats together cleanly.

**Why this priority**: Makes per-format folder configuration discoverable and usable inside Nota's UI following `DESIGN.md` Studio tokens.

**Independent Test**: Launch/exercise `PreferencesWindow` and `Nota.SmokeTest` localization & design-token checks across all four themes (`Studio Dark`, `Studio Light`, `Ember Graphite`, `Ember Paper`), confirming format switcher controls update displayed folders, subtitles, and `Default` tags per format.

**Acceptance Scenarios**:

1. **Given** the engine reports file-based formats via `IPluginCatalog.Formats`, **When** the user opens Settings → Plug-ins, **Then** a segmented control renders one segment per file-based format (`VST3`, `VST2`, and any future registered file-based format) using `DESIGN.md` segmented button styling.
2. **Given** the user switches between `VST3` and `VST2` segments, **When** toggling segments, adding a folder, removing a folder, or clicking Restore defaults, **Then** only the selected format's list and persisted `scanpaths*.txt` update, the caption reflects the active format (`Loc.F("preferences.folders_are_searched_for_format", displayName)`), Nota's per-format user plug-in folders (`<data>/plugins/VST3`, `<data>/plugins/VST2`) are created/ensured and tagged `Default` on their respective tabs, and **Rescan plug-ins** scans all enabled formats and reports total searched folder count.

---

### Edge Cases

- What if a VST2 binary exports `main` / `main_macho` / `VSTPluginMain`, or neither, or returns `nullptr` / wrong `magic_number`? The loader/scanner rejects it gracefully with an informative error string, never crashing the host process (and probing runs inside `nota-scanworker` during scans).
- What if a VST2 shell plug-in (`VST_EFFECT_CATEGORY_CONTAINER`) wraps multiple sub-plug-ins? `probeInWorker()` iterates `VST_EFFECT_OPCODE_CONTAINER_NEXT_EFFECT_ID` and `Vst2HostBackend` sets current effect ID when `VST_HOST_OPCODE_CURRENT_EFFECT_ID` is invoked during instantiation.
- What if a VST2 plug-in uses parameters instead of `VST_EFFECT_FLAG_CHUNKS`, or requests variable block sizes / sample rates before audio start, or triggers `VST_HOST_OPCODE_AUTOMATE` / `PARAM_START_EDIT` / `PARAM_STOP_EDIT` / `EDITOR_RESIZE` / `VST_HOST_OPCODE_07` (`GetTime`)? Both chunk and parameter/program serialization are handled (`Vst2StateCodec`), transport info is populated cleanly via `Vst2AbiCompat.h`, and GUI parameter/resize notifications route safely through `IHostedPluginListener`.
- What if a legacy `scanpaths.txt` or `scanpaths-removed.txt` already exists from an older Nota version? `"VST3"` continues reading/writing `scanpaths.txt` and `scanpaths-removed.txt` seamlessly while `"VST2"` reads/writes `scanpaths-vst2.txt` and `scanpaths-vst2-removed.txt`.
- What if `plugins.xml` already has `<PLUGIN format="VST" .../>` or `<PLUGIN format="VST2" .../>` entries? `SimpleXml` maps both `"VST"` and `"VST2"` to `PluginFormatKind::Vst2`.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST fetch [`Xaymar/vst2sdk`](https://github.com/Xaymar/vst2sdk) pinned to tag **`v0.4.0`** (`SHA256=3a665e2899bc19eda90b72b062dcdb419c83784cc9d339a18400fd93881b0ced`) via CPM (`DOWNLOAD_ONLY YES`), register it for sibling preset cache reuse in `CMakeLists.txt`, and document its `BSD-3-Clause` license + Steinberg trademark notes in `LICENSES/third-party.md` and `LICENSES/THIRD-PARTY-NOTICES.md`.
- **FR-002**: System MUST isolate `Xaymar/vst2sdk` headers (`include/vst.h`) and clean-room binary-ABI gap definitions (`Vst2AbiCompat.h` for `Vst2TimeInfo`, `VST_EFFECT_OPCODE_4D` process precision, FXP/FXB state chunk headers) strictly inside `modules/pluginscanner/src/backends/vst2/` and `modules/pluginhost/src/backends/vst2/`, with zero third-party/OS/SDK header leakage into `PUBLIC include/` directories or exported library symbols.
- **FR-003**: System MUST provide OS dynamic library & bundle loading (`nota::core::DynamicModule`) shared by scanner and host backends without violating `module-dag.md` Rule 4 (no dependency between `nota_pluginhost` and `nota_pluginscanner`).
- **FR-004**: System MUST define canonical `PluginFormatDescriptor` (`id`, `displayName`, `kind`, `isFileBased`, capabilities), `HostedMidiEvent` (RT-safe POD), and per-format `IPluginCatalog` methods in `nota::dsp::PluginContracts.h`.
- **FR-005**: System MUST define an SDK-agnostic public backend API in `nota::pluginhost` (`IHostedPluginInstance`, `IHostedPluginListener`, `IPluginHostBackend`, `PluginHostBackendRegistry`, `registerBuiltinHostBackends()`) and refactor `PluginLoader`, `PluginInstrument`, `PluginEffect`, `PluginEditorWindow`, and `JuceHostBackend` (`src/backends/juce/`) onto it.
- **FR-006**: System MUST implement `Vst2HostBackend`, `Vst2PluginInstance`, and `Vst2StateCodec` in `modules/pluginhost/src/backends/vst2/` supporting instrumentation, effects, sidechain if declared, sample-accurate MIDI, `Vst2TimeInfo` transport sync, lock/allocation-free audio rendering (AR-6), automation listener callbacks, chunk + param/program state save/restore, and native child-handle or generic editor UI.
- **FR-007**: System MUST implement `Vst2ScanBackend` in `modules/pluginscanner/src/backends/vst2/` supporting OS default paths (`VST_PATH` env var, macOS `~/Library/Audio/Plug-Ins/VST` & `/Library/Audio/Plug-Ins/VST`, Windows Registry + standard VST folders, Linux `~/.vst` & `/usr/{,local/}lib/vst`), container/shell VST2 probing in `nota-scanworker`, and stable unique identifiers.
- **FR-008**: System MUST store per-format scan paths and removed-default tombstones (`scanpaths.txt` / `scanpaths-removed.txt` for `"VST3"`; `scanpaths-<lower(id)>.txt` / `scanpaths-<lower(id)>-removed.txt` for all other file-based formats) and MUST fix `JucePluginFormatBackend::discoverCandidates()` so `fileBased_ == true` formats search strictly the configured `searchPaths`, omitting removed defaults.
- **FR-009**: System MUST expose format enumeration and per-format scan-path management in `nota_engine.h` (pure C ABI, AR-7) and `Nota.Application` / `Nota.Infrastructure` (`IPluginCatalog`, `NotaEngine`), keeping legacy unscoped VST3 scan-path APIs working via delegation to `"VST3"`.
- **FR-010**: System MUST split Settings → Plug-ins UI into `PreferencesWindow.Plugins.cs` with a dynamic segmented switcher for all file-based formats reported by `IPluginCatalog.Formats`, per-format `Default` badging, per-format Add/Remove/Restore defaults, updated localization keys in `en.json` / `NotaText.cs` / `DesignTokenCheck.Labels.cs`, updated `CHANGELOG.md`, `FEATURES.md`, and user docs.

### Key Entities

- **`nota::core::DynamicModule`**: RAII wrapper over `CFBundleRef`/`dlopen`/`LoadLibraryW` with preloading (`preload`) and entrypoint lookup (`symbol`), zero SDK dependencies.
- **`nota::dsp::PluginFormatDescriptor` & `HostedMidiEvent`**: Canonical format metadata (`kind`, `id`, `displayName`, `isFileBased`, scan capabilities) and fixed-size POD MIDI packet shared across `pluginscanner` and `pluginhost`.
- **`nota::pluginhost::IHostedPluginInstance` / `IPluginHostBackend` / `PluginHostBackendRegistry`**: Public C++20 runtime hosting contract and registry decoupled from any SDK; owns `JuceHostBackend` (`VST3`, `AudioUnit`), `Vst2HostBackend` (`VST2`), and future `Lv2HostBackend`/`ClapHostBackend`.
- **`nota::scanner::IPluginFormatBackend` / `PluginCatalogImpl`**: Headless scan-only backend contract (`JucePluginFormatBackend`, `Vst2ScanBackend`) and per-format persisted scan-path catalog (`scanpaths*.txt`).
- **`nota-vst2-probe`**: Clean-room CMake test VST2 plug-in built strictly against `Xaymar/vst2sdk` providing synth + effect + parameter + state chunk behavior for automated C++ and `Nota.SmokeTest` verification.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: `nota-vst2-probe` is discovered out-of-process by `nota-scanworker`, registered with format `"VST2"`, loaded onto a track via `PluginHostImpl` and C ABI, produces non-silent MIDI-triggered audio and filtered/gained effect output, preserves parameters and state across save/reload (`getState`/`setState`), and passes C++ unit tests + `Nota.SmokeTest`.
- **SC-002**: A lightweight SDK-free mock `IPluginHostBackend` passes end-to-end hosting tests (`PluginLoader`, `PluginInstrument`, `PluginEffect`, `PluginEditorWindow` fallback) in `test_pluginhost`, proving adding `LV2`/`CLAP` requires only a backend class + registration.
- **SC-003**: Removing a default `VST3` or `VST2` scan folder excludes plug-ins inside that directory from discovery on subsequent scans, and `RestoreDefaultScanPaths` restores the default folder and rediscovers its plug-ins.
- **SC-004**: `dev-cpp` (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`), `dev-asan` (ASan + UBSan), `test_headers_compile`, symbol export audit (`0` leaked `juce::*`/`vst2`/`vst_effect` symbols in `libnota_pluginhost` & `libnota_pluginscanner`), `clang-format --dry-run --Werror`, and `./scripts/build.sh` + `Nota.SmokeTest` all exit `0`.

## Assumptions

- `Xaymar/vst2sdk` tag `v0.4.0` remains clean-room BSD-3-Clause header-only (`include/vst.h`); missing structs/opcodes in `v0.4.0` (`Vst2TimeInfo`, `VST_EFFECT_OPCODE_4D`, chunk headers) are implemented independently in private `Vst2AbiCompat.h` matching the documented VST2 binary ABI layout without copying Steinberg SDK source code.
- Third-party VST2 binaries compiled for another CPU architecture (e.g. Intel x86_64-only `.vst` on Apple Silicon) fail cleanly in `DynamicModule::preload` / `nota-scanworker` with an architecture mismatch error unless running under matching architecture.
- Future LV2 (`#74`) and CLAP (`#75`) implementations are out of scope for this ticket except for providing the extensible registries, file-based format persistence, and dynamic UI switcher.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] New dependency `Xaymar/vst2sdk` `v0.4.0` (`BSD-3-Clause`) is AGPL-compatible, pinned by hash, and `LICENSES/third-party.md` + `LICENSES/THIRD-PARTY-NOTICES.md` updates are planned
- [x] Audio-thread impact considered: `Vst2PluginInstance::process()` uses preallocated channel pointers, preallocated `vst_events_t`/`vst_event_midi_t` buffers, stack/member `Vst2TimeInfo`, zero allocations/locks/I/O (AR-6), command queue & snapshots unchanged (AR-4/5)
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/src/backends/juce/` + `src/hosting/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [x] Engine readability & architecture gates planned: `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), split `< 400`-line files in `backends/vst2/` and `hosting/`, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, mandatory `clang-format -i`
- [x] Smoke-test impact assessed: `DefaultScanPathsTests.cs` (`--default-scan-paths*`, updated `RunIdentity()`), `HostedPluginTests.cs`, and `DesignTokenCheck.Labels.cs` extended
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]`, `FEATURES.md` (`nota-features`), and user docs (`nota-docs`) planned
- [x] UI change → follows `DESIGN.md` (`segmented` / `seg` styling, sentence-case labels, Studio + Ember themes)
