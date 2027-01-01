<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Native module and interface contract

This is a target design for [#1596](https://github.com/nota-daw/nota/issues/1596). Only the public C ABI and persisted data must remain binary-compatible. Rebuild all sibling C++ binaries together.

## Link boundaries

These are plug-in-related edges only. Retain the existing non-plug-in dependencies.

| Consumer | Allowed | Forbidden, including transitive edges |
|---|---|---|
| `nota_engine_core` / `nota::engine_runtime` | DSP host capability, SDK-free provider declaration | Composition implementation, scanner, host implementation, worker and vendor backends |
| `nota::engine` | C++ convenience target linking runtime and `nota_plugins` | C ABI dependency |
| `nota_engine` (C ABI) | Runtime, plugins and scanner entry points | Direct includes of backend registries or concrete catalogues |
| `nota_plugins` | Catalogue, registry and private host | Engine internals, scanner or probe objects |
| Private host code | Read-only lookup, live backends and common format rules | Scanner, probe targets or composition |
| `nota_pluginscanner` | Public catalogue and format interfaces in plugins, discovery, child launcher and codec | Live host API calls or probe objects |
| `nota-scanworker` | Probe implementations, wire codec and required SDK support | Scanner shared library, catalogue, live host, editor adapters, composition, engine or C ABI |

Build-order dependencies on fixture targets are separate from link edges. Check both source includes and actual link inputs, including private static objects. An executable dependency listing alone misses statically included probes. Preserve hidden visibility on every implementation target. Register public headers for standalone compilation.

## Engine and application assembly

- Keep `nota_engine_core` as the runtime binary. Give it the alias `nota::engine_runtime`. Make `nota::engine` an INTERFACE convenience target for rebuilt C++ clients. Use explicit export namespaces on the runtime when changing its alias.
- Preserve source-level `nota::Engine engine;` by supplying the host constructor argument from an exported default-provider function evaluated at the **call site**. Declare the function in a small standalone header, define it in `nota_plugins`. Do not reference the default from the runtime's implementation. Explicit injection requires a valid host. Tests supply a fake. Validate the split on MSVC as well as Clang before migrating callers.
- The constructor signature change requires rebuilding C++ clients. The C ABI stays unchanged. Test a C++-only deployment with `NOTA_BUILD_C_ABI=OFF` and an explicit-host consumer without any application service library on its search path.
- `PluginSystem` is a self-contained OOP entry point owning its own `PluginFormatRegistry`, `PluginHostBackendRegistry`, `PluginCatalogImpl`, and lazy `PluginHostImpl` (supporting isolated non-singleton instances as well as `PluginSystem::defaultInstance()` for the C ABI and default `nota::Engine()`). The scanner requests the shared catalogue through `nota_plugins` without including host or `PluginSystem` headers. Provide isolated and default catalogue/scanner factories preserving lazy production reads, per-format defaults, filter and retry options, and focused `hostFormats`, `hostFormat`, `openTestWindow`, and `pumpMessageLoop` operations.
- The C ABI delegates separately to the two production modules. No `setCatalog` on scan or creation. No mutable global factory installed by Engine. The process owner can be shared by handle-free C calls without making it a service locator inside engine code.
- `IPluginLookup` provides const `descriptorAt(index, out)` and `descriptorOfId(id, out)`. Both return success and copy the result. Preserve weak references for device adapters. Management and persistence remain in the scanner. Keep service headers free of concrete registry types.
- Split format and descriptor values out of the DSP umbrella into `nota::plugin_contracts` (header-only). Keep catalogue management in plugins and scan progress and scanner methods on the scanning side. Keep existing load and residency types, MIDI, device interfaces and `IPluginHost` in DSP. Update interface destructor ownership and export macros with their definitions.

## Discovery and worker

- Discovery retains canonical format ID, default paths, file/registry capability, enumeration, timestamp, existence and display name. No method on the production discovery interface can probe a candidate.
- `nota-scanworker <formatName> <fileOrIdentifier>` accepts the current arguments. Register only the requested format. Preserve existing exit codes for missing arguments (2) and unknown format (3), stdout framing, immediate flush and exit. Decode structured XML, nested `BACKEND_XML` and legacy JUCE results using the same codec.
- Build the codec and SimpleXml as a private shared source set or static target with neutral Windows linkage. Keep any scanner DLL exports as thin wrappers. Preserve the VST2 identifier helper that lives in SimpleXml. Worker code must not depend on DLL imports from the scanner.
- For JUCE, keep worker probing in `pluginscanner/src/worker/probes/JuceProbe.cpp` (`nota-scanworker` only) and headless VST3/AU discovery + hosting inside private `plugins/src/`. `nota_pluginscanner` stays JUCE-free. Preserve platform initialization for VST3/AU. Verify the standalone CLAP probe can still link without JUCE.
- Give LV2 an internal CMake target carrying only its model and lilv usage. Consume it privately from LV2 host and probe targets, plus focused tests. No public SDK includes or cross-module private source paths. Move the module-private model as a unit, without editing the acceptance algorithm in the move.

## Observable behaviour

Keep all `nota_*` names, signatures, calling conventions, numeric values, string lifetimes and error handling. No exceptions may escape the C ABI. Preserve handle-free use before an engine exists. Keep `nota_pluginhost_scan_format` results for invalid input (-1), unavailable worker (-2), caught exception (-3) and successful total catalogue count. Preserve existing marker parsing and [failure rules](../data-model.md). Do not add a fallback to local inspection.
