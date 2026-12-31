<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Design decisions for #1596

Evidence comes from `e420c63a` on develop. Paths below are relative to [native modules](../../src/native/nota.engine/modules/) unless specified.

On macOS, `otool -L` on the existing local universal build confirmed that both slices of the engine core load host and scanner, and the worker loads the scanner. All eight checks in that build's `nota-scanner-selftest` passed. The binaries predate the planning revision. Repeat against a clean reference build before implementation.

## 1. Compose once, allow explicit injection

**Decision.** Put the process-wide application services in a small shared `nota_plugins` library. Both C++ and C entry points use it. Construct the catalogue once, with the current lazy read policy. Create the host on demand. The separate scanner module requests the same catalogue on demand. A dedicated test engine can instead receive a fake host without loading this library.

**Evidence.** `engine/src/api/EngineCoreApi.cpp`, `c_abi/src/nota_engine_core.cpp` and `c_abi/src/abi_pluginscanner.cpp` all bind the catalogue. Scans and settings have no engine handle. The default C++ constructor is tested against plugins.xml in [test_engine_cpp.cpp](../../src/native/nota.engine/tests/engine_cpp/test_engine_cpp.cpp). The isolated `createCatalog` factory currently disables automatic loading. Substituting it directly would change startup behaviour.

**Alternatives.** A composition root solely in C ABI breaks the C++-only build. Per-engine catalogues could race on the same files. Statically linking a process singleton into two libraries risks two instances. The agreed design folds the host into this library, keeping the shipped count at two. The scanner can use its catalogue without calling any host function. Validate packaging explicitly.

## 2. Narrow the dependency that crosses each boundary

**Decision.** Reuse the host capability in DSP for live devices and load servicing. Move scan policy, catalogue management and metadata out of the DSP umbrella. Introduce a two-method read-only lookup in a small SDK-free contracts target. Keep the concrete catalogue in the plugins library behind that interface.

**Evidence.** `pluginhost/src/hosting/PluginCommon.cpp` only uses `descriptorAt` and `descriptorOfId`. Device adapters keep weak catalogue references. `dsp/src/Capabilities.cpp` anchors the old interface destructors. Removing declarations alone leaves export and link errors. The C adapter also needs filtered scanning, default paths, host format queries, test-window and message-pump operations outside the existing abstract APIs.

**Alternatives.** Extracting a separately shipped catalogue library adds no current consumer. A common base class for the scanner and host would expose load, audio and editor operations to the scanning path.

## 3. Preserve a host-free engine and default construction

**Decision.** Bind the production default at the C++ call site and inject the resulting host into the runtime. Keep default and explicit-host consumers in separate link tests. Pass a restore factory down the rack hierarchy.

**Evidence.** `engine/src/devices/EngineRack.cpp` sets callbacks on a static factory from `engine/src/core/EngineLifecycle.cpp`. `devices/src/racks/RackState.cpp` uses that factory for both instrument and effect restoration. A lambda capturing the latest engine would silently redirect the first engine's racks. The live loader is process-wide. The loader, editor and device workgroup have lifetimes beyond a single scan.

**Alternatives.** Switching the default to an empty host breaks the catalogue test. A global mutable host provider would let tests affect other engines. Moving just the constructor definition between DLLs is fragile with the class-wide import/export annotation in `engine/include/nota/engine/Engine.h`.

## 4. Separate discovery from inspection in the build

**Decision.** Split each scanner backend into discovery and private probe code. Compile the wire codec for both sides. Link probes only to the worker in production.

**Evidence.** The current executable delegates to `pluginscanner/src/PluginScannerModule.cpp` inside the same library used by the app. A public virtual method permits an in-process probe. VST2 and CLAP open modules, LV2 loads bundles and JUCE enumerates types. JUCE is also used for path and AudioUnit discovery. The worker needs its existing GUI initialization for VST3/AU. The [scanner self-test](../../src/native/nota.engine/modules/pluginscanner/tests/ScannerSelfTest.cpp) exercises subprocess failure and cleanup.

**Alternatives.** Keeping the shared virtual probe method would rely on call-site discipline. Moving all discovery out of process would require a new protocol for folder and registry queries. A JUCE-free worker would lose existing format support.

## 5. Share format rules within existing isolation rules

**Decision.** Consolidate hosting, catalog, format registries, and shared format rules into one `modules/plugins/` module (`libnota_plugins`), removing `modules/pluginhost/` and `modules/lv2shared/`. Keep JUCE confined to private `modules/plugins/src/` and `modules/pluginscanner/src/backends/juce/` with zero exported symbols. Give the LV2 implementation a private build target for the common model and lilv usage. Keep separate adapters for worker and host. Share only rules with two real consumers.

**Evidence.** The 145-line `lv2shared/Lv2/Lv2Model.h` owns lilv RAII, identifiers, port checks and required feature support. Both sides use `hostable`. Its third include path belongs to a test. It is not a standalone library.

**Alternatives.** A physical move of all backends into one source tree would violate the current JUCE confinement rules. A single binary containing every format, probe and editor would defeat the worker boundary. [Rule 4](../116-modular-engine/contracts/module-dag.md) remains in force.
