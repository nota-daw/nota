<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Decisions and evidence

Baseline `cfaa0dbb` on develop. [Issue #75](https://github.com/nota-daw/nota/issues/75) establishes the release boundary. Paths below are relative to [native modules](../../src/native/nota.engine/modules/) unless indicated.

## 1. Use the two existing registries

`dsp/PluginContracts.h` already reserves `PluginFormatKind::Clap = 3`. `pluginscanner/src/PluginScannerModule.cpp` registers scanner backends in both app and worker. `pluginhost/src/PluginHostBackendRegistry.cpp` independently registers runtime factories. Follow the VST2 registration pattern. A JUCE wrapper would violate the requested independence and a second engine-facing hosting API would duplicate the device adapters.

The existing CLAP Catch2 suites inject mocks. `tests/c_abi/test_c_abi.cpp` under the native root even expects CLAP path registration to fail. Retain the mock contract tests and add an actual loadable test binary.

## 2. Source the SDK the same way as other native dependencies

Use [free-audio/clap 1.2.11](https://github.com/free-audio/clap/tree/1.2.11) at `e0657772aac32bb40ab383d9bc2e342ee77aab6a`. The [MIT licence](https://github.com/free-audio/clap/blob/1.2.11/LICENSE) permits this dependency under Nota's policy. Keep its notice. The issue's vendor directory suggestion predates the [CPM policy](../../BUILD.md#source-dependencies-cpm). Fetch pinned headers only with CPM, refresh Nix inputs and document the pin. No helper, adapter or draft-extension dependency.

## 3. Preserve identity through the catalog

The [descriptor](https://github.com/free-audio/clap/blob/1.2.11/include/clap/plugin.h) has a string ID and the [factory](https://github.com/free-audio/clap/blob/1.2.11/include/clap/factory/plugin-factory.h) can enumerate multiple products. `pluginscanner/src/xml/SimpleXml.cpp` already round-trips explicit `notaId` via the worker codec. `PluginCatalogImpl.cpp` currently merges by path and two numeric UIDs, then replaces on arrival. That collapses siblings with default UIDs and gives parallel workers control of the winning copy. Compare full IDs and rank paths deterministically. `unknownCandidates` skips known files, so an updated multi-product bundle needs explicit invalidation.

## 4. Separate the editor as well as audio

All four creation paths in `pluginhost/src/PluginHostImpl.cpp` call `ensureJuceGui()`. Even the native child container in `hosting/PluginEditorWindow.cpp` depends on JUCE's message manager, timer and document window. A native child alone would leave these dependencies in the path. Use the [CLAP GUI protocol](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/gui.h) with OS parents and a platform event pump. Keep the existing Nota action and card. Other backends keep their current editor services.

## 5. Align control and audio ownership

[Thread roles](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/thread-check.h), [host requests](https://github.com/free-audio/clap/blob/1.2.11/include/clap/host.h), [parameter rules](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/params.h) and [latency](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/latency.h) require explicit ownership. `PluginLoader::finishOne` already separates background preload from main-thread completion. `engine/src/devices/EnginePluginLoads.cpp` services loads and pending automation, retires old graphs by epoch and recomputes PDC on attach. A restart needs its own latency-dirty signal. Stopped transport can still mean an active instance.

[ProjectService](../../src/managed/Nota.Infrastructure/Persistence/ProjectService.cs) saves IDs and blobs. Missing effects are skipped and missing instruments get a Volt fallback. [AutomationLaneState](../../src/managed/Nota.Infrastructure/Persistence/AutomationLaneState.cs) preserves unresolved parameter lanes. Keep these policies and verify rebind after asynchronous load. Do not promise missing-product preservation on overwrite.
