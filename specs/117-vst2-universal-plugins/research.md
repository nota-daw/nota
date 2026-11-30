<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Research: VST2 Support (`Xaymar/vst2sdk`), Universal Plugin Host API, and Per-Format Scan Paths

## 1. Clean-Room VST2 SDK (`Xaymar/vst2sdk` `v0.4.0`) vs JUCE `VSTPluginFormat`

- **Decision**: Use [`Xaymar/vst2sdk`](https://github.com/Xaymar/vst2sdk) pinned to tag **`v0.4.0`** (`commit 339d4f31590bf77c0d0d248e09a380ac6285e069`, tarball SHA-256 `3a665e2899bc19eda90b72b062dcdb419c83784cc9d339a18400fd93881b0ced`, `BSD-3-Clause`) via CPM (`DOWNLOAD_ONLY YES`), and build **native JUCE-free backends** in `modules/pluginscanner/src/backends/vst2/` and `modules/pluginhost/src/backends/vst2/`.
- **Rationale**:
  - JUCE 8 (`build/_deps/juce-src/modules/juce_audio_processors*/format_types/juce_VSTPluginFormat*`) hard-includes `<pluginterfaces/vst2.x/aeffect.h>` and `<pluginterfaces/vst2.x/aeffectx.h>` inside `namespace Vst2` when `JUCE_PLUGINHOST_VST=1` is defined. `Xaymar/vst2sdk` provides clean-room `include/vst.h` (`vst_effect_t`, `VST_EFFECT_OPCODE_*`, `VST_HOST_OPCODE_*`) without Steinberg SDK headers.
  - Implementing our own clean JUCE-free VST2 backend aligns with `specs/116-modular-engine/contracts/registries-and-io.md` and proves the universal backend abstraction needed for upcoming LV2 (`#74`) and CLAP (`#75`).
- **Binary ABI gaps in `v0.4.0`**:
  - `include/vst.h` leaves `VST_HOST_OPCODE_07` (`GetTime`) and `VST_EFFECT_OPCODE_4D` (`SetProcessPrecision`) marked `@todo`.
  - Solution: isolate those clean-room binary-ABI definitions inside private `modules/pluginhost/src/backends/vst2/Vst2AbiCompat.h` (`Vst2TimeInfo`, `Vst2TimeInfoFlags`, `kVstEffectSetProcessPrecision = 0x4D`, FXP/FXB state header structs). Never expose `vst.h` or `Vst2AbiCompat.h` outside `backends/vst2/`.

## 2. Backend API Ownership (`nota::pluginhost` vs `nota::pluginscanner` vs `nota::core`/`nota::dsp`)

- **Decision**:
  - `nota::pluginhost` owns the public SDK-agnostic runtime hosting contracts: `IHostedPluginInstance`, `IHostedPluginListener`, `IPluginHostBackend`, `PluginHostBackendRegistry`, and `registerBuiltinHostBackends()`.
  - `nota::pluginscanner` stays scan-only (`IPluginFormatBackend`, `PluginFormatRegistry`, `OutOfProcessScanner`, `PluginCatalogImpl`, headless `nota-scanworker`), respecting `specs/116-modular-engine/contracts/module-dag.md` Rule 4 (no dependency between `nota_pluginhost` and `nota_pluginscanner`).
  - Shared non-SDK foundations live in lower DAG tiers: `nota::core::DynamicModule` (OS shared-library/bundle loader in `DynamicModule.h`/`.cpp`/`_mac.mm`) and `nota::dsp::PluginContracts.h` (canonical `PluginFormatDescriptor` + `isFileBased` + `HostedMidiEvent` POD + per-format `IPluginCatalog` methods).
- **Rationale**: Prevents pulling `juce_gui_basics`, `AppKit`, or `nota::math` into `nota-scanworker`, avoids OS binary-loading duplication between `Vst2ScanBackend` and `Vst2HostBackend` (and future `CLAP`/`LV2`), and establishes a clean interface matching how `PluginFormatRegistry` already works for scanning.

## 3. Removed Default Scan Folder Bug (`JucePluginFormatBackend::discoverCandidates`)

- **Root Cause**: `JucePluginFormatBackend::discoverCandidates()` unconditionally initialized `search = format->getDefaultLocationsToSearch()` before appending `searchPaths`. Removing a `Default` scan folder wrote `scanpaths-removed.txt`, hiding it from `ScanPathCount`, yet scans still traversed JUCE's built-in defaults.
- **Fix**: When `onlyDir` is empty and `fileBased_ == true`, iterate **only** `searchPaths` passed by `PluginScannerImpl` (`catalog_->scanPathsFor(formatId)`), because `PluginCatalogImpl` already backfills unremoved defaults during initialization and omits tombstoned defaults. Keep `format->getDefaultLocationsToSearch()` only when `fileBased_ == false` (`AudioUnit`).
- **Migration / Compatibility**: `"VST3"` retains `scanpaths.txt` and `scanpaths-removed.txt`; other file-based formats (`"VST2"`, future `"LV2"`, `"CLAP"`) persist in `scanpaths-<lower(id)>.txt` and `scanpaths-<lower(id)>-removed.txt`.

## 4. Standard OS VST2 Paths & Entrypoints

- **Search Paths** (including `$VST_PATH`):
  - macOS: `~/Library/Audio/Plug-Ins/VST`, `/Library/Audio/Plug-Ins/VST`, `VST_PATH` (`:`)
  - Windows: `HKLM\Software\VST\VSTPluginsPath`, `%ProgramFiles%\Steinberg\VstPlugins`, `%ProgramFiles%\VstPlugins`, `%CommonProgramFiles%\VST2`, `VST_PATH` (`;`)
  - Linux: `~/.vst`, `/usr/local/lib/vst`, `/usr/lib/vst`, `VST_PATH` (`:`)
- **Entrypoints & Shell Plug-ins**: Resolve `VSTPluginMain`, `main` (Windows/Linux), and `main_macho` (macOS fallback). Validate `effect->magic_number == VST_MAGICNUMBER`. For `VST_EFFECT_CATEGORY_CONTAINER` (shell plug-ins), probe sub-IDs via `VST_EFFECT_OPCODE_CONTAINER_NEXT_EFFECT_ID` and answer `VST_HOST_OPCODE_CURRENT_EFFECT_ID` during instantiation.

## 5. Localization & Design Tokens (`Nota.App` & `DESIGN.md`)

- **UI**: Dynamic segmented switcher (`Classes = { "segmented" }` + `"seg"` `ToggleButton`s) in `PreferencesWindow.Plugins.cs` over `_catalog.Formats.Where(f => f.IsFileBased)`.
- **Localization rule (`CONTRIBUTING.md`)**: Never alter English meaning on existing keys in `en.json` — add `preferences.where_nota_looks_for_plugins`, `preferences.folders_are_searched_for_format`, and remove obsolete `VST3`-only keys (`preferences.where_nota_looks_for_vst3`, `preferences.folders_are_searched_for`). Add `"VST2"`, `"LV2"` to `NotaText.Fixed` and `DesignTokenCheck.Labels.cs` `ProperNouns`.
