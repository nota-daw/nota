<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Data Model: VST2 Support & Per-Format Plug-in Architecture

## 1. Native Value Types & Interfaces

### `nota::core::DynamicModule` (`modules/core/include/nota/core/DynamicModule.h`)
- **Owns**: OS library/bundle handle (RAII non-copyable, movable): `void* handle_` (+ `CFBundleRef` bridge in `_mac.mm` on macOS).
- **Operations**:
  - `open(utf8Path, isBundleDir, outError) -> bool`
  - `close()`
  - `symbol(name) const -> void*`
  - `isLoaded() const -> bool`
  - `static preload(utf8Path, isBundleDir, outError) -> bool` (off-audio-thread loader helper; checks Mach-O/ELF/PE loadability cleanly)

### `nota::dsp` Contracts (`modules/dsp/include/nota/dsp/PluginContracts.h`)
- **`PluginFormatKind`**: `Unknown = 0`, `Vst3 = 1`, `AudioUnit = 2`, `Clap = 3`, `Lv2 = 4`, `Vst2 = 5`.
- **`PluginFormatDescriptor`**:
  - `PluginFormatKind kind`
  - `std::string id` (`"VST3"`, `"AudioUnit"`, `"VST2"`, future `"LV2"`, `"CLAP"`)
  - `std::string displayName` (`"VST3"`, `"Audio Unit"`, `"VST2"`, ...)
  - `bool supportsInProcessScan`
  - `bool supportsOutOfProcessScan`
  - `bool isFileBased` (`true` for folder-scanned formats `VST3`, `VST2`, future `LV2`, `CLAP`; `false` for `AudioUnit`)
- **`HostedMidiEvent`** (RT-safe POD):
  - `int32_t samplePosition = 0`
  - `uint8_t numBytes = 0`
  - `uint8_t data[4] = {}`
- **`IPluginCatalog`** additions:
  - `supportedFormats() const -> std::vector<PluginFormatDescriptor>`
  - `scanPathsFor(const std::string& formatId) const -> std::vector<std::string>`
  - `addScanPathFor(const std::string& formatId, const std::string& dir) -> bool`
  - `removeScanPathFor(const std::string& formatId, int32_t index) -> bool`
  - `scanPathCountFor(const std::string& formatId) const -> int32_t`
  - `scanPathAtFor(const std::string& formatId, int32_t index) const -> std::string`
  - `isScanPathRemovedFor(const std::string& formatId, const std::string& dir) const -> bool`
  - `restoreDefaultScanPaths(const char* format) -> int32_t`
  - Pure per-format abstract contract (`= 0`); legacy unscoped C ABI compatibility delegates to `"VST3"` strictly at the `abi_pluginscanner.cpp` boundary.

### `nota::pluginhost` Public Runtime Entities
- **`IHostedPluginListener`**: `onParameterChanged(int32_t index, float normalizedValue)`, `onGestureBegin(int32_t index)`, `onGestureEnd(int32_t index)`.
- **`IHostedPluginInstance`**:
  - Identity: `name()`, `formatId()`, `identifier()`, `isParallelRenderSafe()`, `minProcessChannels(int32_t nonAllocatedChans)`
  - Lifecycle: `prepare(double sampleRate, int32_t maxBlockSize)`, `release()`, `latencySamples()`, `tailSeconds()`, `inputChannelCount()`, `outputChannelCount()`, `hasSidechain()`, `sidechainChannelOffset()`, `sidechainChannelCount()`
  - RT Audio/MIDI: `process(float* const* channels, int32_t numChannels, int32_t frames, const dsp::HostedMidiEvent* midiEvents, int32_t numMidiEvents, const dsp::TransportInfo* transport)`
  - Parameters: `paramCount()`, `paramId(int32_t)`, `paramName(int32_t)`, `paramText(int32_t)`, `paramDefault(int32_t)`, `paramGet(int32_t)`, `paramSet(int32_t, float)`, `paramIndexOfId(int32_t)`, `setListener(IHostedPluginListener*)`
  - State: `getState() -> std::vector<uint8_t>`, `setState(const void* data, size_t size) -> bool`
  - Editor: `hasEditor()`, `preferredEditorSize(int32_t& width, int32_t& height)`, `attachNativeEditor(void* nativeParentHandle, EditorResizeCallback)`, `detachNativeEditor()`, `idleEditor()`, `nativeJuceEditorComponent() -> void*` (opaque JUCE component pointer used internally by `src/hosting/` only)
- **`IPluginHostBackend`**: `descriptor()`, `supports(const dsp::PluginDescriptor&)`, `preloadBinary(const dsp::PluginDescriptor&, std::string& error)`, `createInstance(const dsp::PluginDescriptor&, double sampleRate, int32_t maxBlock, std::string* error)`.
- **`PluginHostBackendRegistry`**: thread-safe singleton registry (`instance()`, `registerBackend()`, `unregisterBackend()`, `find(formatId)`, `orderedBackends()`, `listFormats()`).

## 2. Persistence Layout (`NOTA_DATA_DIR`)

| Format ID | Scan Paths File | Removed-Default Tombstones | Notes |
|---|---|---|---|
| `"VST3"` | `scanpaths.txt` | `scanpaths-removed.txt` | Preserves existing filename contract for upgrade safety |
| `"VST2"` | `scanpaths-vst2.txt` | `scanpaths-vst2-removed.txt` | Prefilled from `Vst2ScanBackend::defaultSearchPaths()` + `<data>/plugins/VST2` (`IPluginStore.PluginsDirFor("VST2")`) |
| Any future `<ID>` (`isFileBased`) | `scanpaths-<lower(ID)>.txt` | `scanpaths-<lower(ID)>-removed.txt` | Generic naming function in `PluginCatalogImpl` |
| `plugins.xml` | `plugins.xml` | n/a | `<PLUGIN format="VST2" .../>` (reads both `"VST2"` and legacy `"VST"` as `PluginFormatKind::Vst2`) |

## 3. Managed DTOs (`Nota.Application` & `Nota.App`)

- **`Nota.Application.Ports.PluginFormatInfo`**:
  - `string Id` (e.g., `"VST3"`, `"AudioUnit"`, `"VST2"`)
  - `string DisplayName` (e.g., `"VST3"`, `"Audio Unit"`, `"VST2"`)
  - `bool IsFileBased`
- **`PreferencesWindow` state**: `_pluginScanFormat` (`string`, defaults to first `IsFileBased` format i.e. `"VST3"`).
