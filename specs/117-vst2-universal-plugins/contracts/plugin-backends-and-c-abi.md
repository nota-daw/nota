<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Contract: Public Plugin Host Backend API, Scanner Boundary, and C ABI

## 1. Module DAG & Symbol Hygiene

- **`nota::core`** -> OS APIs (`CFBundle`/`dlopen`/`LoadLibraryW` isolated to `DynamicModule*.cpp/_mac.mm`). Zero SDK/JUCE dependencies.
- **`nota::dsp`** -> depends on `nota::math`, `nota::core`. Owns `PluginContracts.h` (`PluginFormatKind`, `PluginFormatDescriptor`, `PluginDescriptor`, `HostedMidiEvent`, `IPluginCatalog`, `IPluginScanner`, `IPluginHost`).
- **`nota::pluginhost`** -> depends on `nota::dsp`, `nota::core`. Owns public `IHostedPluginInstance`, `IHostedPluginListener`, `IPluginHostBackend`, `PluginHostBackendRegistry`, `registerBuiltinHostBackends()`.
  - Private JUCE backend in `src/backends/juce/` (`VST3`, `AudioUnit`).
  - Private VST2 backend in `src/backends/vst2/` (`Xaymar/vst2sdk` `v0.4.0` + `Vst2AbiCompat.h`).
- **`nota::pluginscanner`** -> depends on `nota::dsp`, `nota::core`, `nota::media`? No, strictly `nota::core` + `nota::dsp` (headless, zero `AppKit`/`juce_gui_basics`, zero dependency on `nota_pluginhost` or vice versa).
  - Private JUCE scan backend in `src/backends/juce/`.
  - Private VST2 scan backend in `src/backends/vst2/` (`Xaymar/vst2sdk` `v0.4.0`).

**Mandatory verification invariants**:
1. `test_headers_compile` MUST pass for every header in `modules/{core,dsp,pluginhost,pluginscanner,c_abi}/include/**`.
2. Zero public headers under `include/` may `#include` `<vst.h>`, `<JuceHeader.h>`, JUCE headers, `<windows.h>`, `<CoreFoundation/...>`, or `<AppKit/...>`.
3. `nm -gU libnota_pluginhost.*` and `nm -gU libnota_pluginscanner.*` MUST export `0` `juce::` / `vst_effect` / `VST_` symbols.

## 2. C ABI Extensions (`src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h`)

All returned `const char*` pointers are valid until the next query or engine teardown (AR-7 thread-local / engine string pool, UTF-8, null-terminated).

```c
/* Format enumeration & metadata (sourced from authoritative PluginHostBackendRegistry). */
NOTA_API int32_t     nota_pluginhost_format_count(void);
NOTA_API const char* nota_pluginhost_format_id(int32_t index);
NOTA_API const char* nota_pluginhost_format_display_name(const char* format);
NOTA_API int32_t     nota_pluginhost_format_is_file_based(const char* format);

/* Per-format scan path configuration (unscoped legacy calls delegate to "VST3"). */
NOTA_API NotaResult  nota_pluginhost_add_scan_path_for(const char* format, const char* dir);
NOTA_API NotaResult  nota_pluginhost_remove_scan_path_for(const char* format, int32_t index);
NOTA_API int32_t     nota_pluginhost_scan_path_count_for(const char* format);
NOTA_API const char* nota_pluginhost_scan_path_for(const char* format, int32_t index);
NOTA_API int32_t     nota_pluginhost_is_scan_path_removed_for(const char* format, const char* dir);
```

## 3. Scan Wire & Catalog Format Compatibility

- `ScanWireCodec`: transmits `PluginDescriptor` lines containing `formatName = "VST2"` (`formatKind = 5`), `fileOrIdentifier`, `uniqueId`, `isInstrument`, `numInputs`, `numOutputs`, etc.
- VST2 deterministic `identifier`: `"VST2-<sanitized_name>-<fnv1a32_path_hex>-<uid_hex>"` matching JUCE/Nota length-safe UTF-8 XML serialization (`plugins.xml` `<PLUGIN format="VST2" .../>`), while `SimpleXml` maps both `"VST2"` and `"VST"` to `PluginFormatKind::Vst2`.

## 4. Managed Ports (`Nota.Application` / `Nota.Infrastructure`)

- `IPluginCatalog`:
  - `IReadOnlyList<PluginFormatInfo> Formats`
  - `int ScanPathCountFor(string format)`
  - `string ScanPathFor(string format, int index)`
  - `void AddScanPathFor(string format, string dir)`
  - `void RemoveScanPathFor(string format, int index)`
  - `bool IsScanPathRemovedFor(string format, string dir)`
  - Existing `ScanPathCount`, `ScanPath(int)`, `AddScanPath(string)`, `RemoveScanPath(int)`, `IsScanPathRemoved(string)` delegate to `"VST3"`.
