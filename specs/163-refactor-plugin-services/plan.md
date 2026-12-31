<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation plan — Independent plug-in services

**Issue** [#1596](https://github.com/nota-daw/nota/issues/1596) · **Base** `develop` at `e420c63a` · **Date** 2026-12-31 · **Status** Implemented (macOS verified; Linux/Windows CI pending)

[Specification](spec.md) · [Decisions](research.md) · [Data and lifetime](data-model.md) · [Contracts](contracts/boundaries.md) · [Validation](quickstart.md) · [Tasks](tasks.md)

## Summary

The agreed refinement keeps two shared libraries and one worker. Replace the old host binary with `nota_plugins`, which owns the catalogue, format registry and live host. The separately built `nota_pluginscanner` consumes catalogue services. It supplies discovery backends and manages worker processes. The live host has no scanner dependency. The coordinator never calls a live host API.

## Nota references

[Architecture and AR rules](../../ARCHITECTURE.md) · [Dependency rule 4](../116-modular-engine/contracts/module-dag.md) · [Constitution](../../.specify/memory/constitution.md) · [Build](../../BUILD.md) · [Contributing](../../CONTRIBUTING.md)

## Technical context

| Area | Constraint |
|---|---|
| Platforms | C++20, CMake, macOS including AU, Windows and Linux. Preserve C++-only builds and the .NET 10 app's C ABI. |
| Dependencies | Existing JUCE, VST2 SDK, CLAP headers and lilv. Two existing library roles, with the host binary renamed. No new external dependency. |
| Storage | Existing project and device blobs, catalogue XML, scan paths, failure files and worker wire format. No migration. |
| Audio thread | No new code in render or callback loops. Resolve lookups, create devices and restore racks off the audio thread. Publish edits through existing snapshots and queues. Hold the host for the lifetime of the runtime, without taking ownership per block. |
| Performance | Preserve worker concurrency and timeouts. Keep the existing scan-scale checks and engine performance budgets, including idle CPU. |
| Verification | Catch2, CTest, scanner self-test, standalone headers, symbol and link checks, managed smoke fixtures and packaged launches. |

## Constitution check

| Gate | Before research | After design |
|---|---|---|
| 0, V, VII | Assigned issue, internal refactor | Separate reviewable steps under #1596. No UI or mockup. |
| I, VIII | AR-4/5/6/8/9 binding | Composition, probing and rack restore stay off the callback. Timing, MIDI and graph semantics stay intact. |
| II, III | C ABI, JUCE paths, DAG and AGPL binding | No new imports, SDK types or vendor paths in public headers. Preserve both JUCE roots and hidden exports. New sources carry standard headers. |
| IV, VI, IX | Verification and documentation required | Update architecture and build maps, enforce boundaries, formatting, strict builds and smoke tests. No user-visible change planned. |

Design review passes without an exception. All implementation checks are pending. A need to break compatibility or expand JUCE access requires revisiting this plan before the affected change.

## Project structure

Arrows below mean a dependency on a target or an interface. The catalogue implements the lookup contract. The worker receives a format and candidate through the existing child-process protocol.

```text
C ABI / default C++ application
    ├── nota_engine_core ──> IPluginHost (injected)
    ├── nota_plugins (host + catalogue + format contracts)
    └── nota_pluginscanner ──> nota_plugins (catalogue services)
             └── launches nota-scanworker ──> private format probes

LV2 host adapter ──> private LV2 model <── LV2 probe
```

| Path under src/native/nota.engine | Responsibility after migration |
|---|---|
| `modules/plugins/include/nota/plugins/` | Standalone, SDK-free contracts (`PluginDescriptor`, `IPluginLookup`, `IPluginCatalog`, `IPluginFormatBackend`, `IHostedPluginInstance`, `IPluginHostBackend`, `DefaultPluginHost`) plus the unified `PluginSystem`, `PluginCatalogImpl`, `PluginHostImpl`, and registry APIs |
| `modules/plugins/src/` | Unified implementation of `nota_plugins`: catalog (`src/catalog/SimpleXml.*`), unified filesystem discovery (`src/discovery/FileFormatDiscovery.*`), format registries, `PluginSystem`, live hosting (`hosting/`, `ara/`), and private format backends (`backends/{juce,vst2,clap,lv2}`, including `backends/lv2/Lv2Model.h` and `backends/juce/JuceFormatDiscovery.*`) |
| `modules/pluginscanner/` | JUCE-free scan coordinator and wire codec (`nota_pluginscanner`), plus the separately built `nota-scanworker` executable with private probes under `src/worker/probes/` |
| `modules/engine/`, `modules/devices/` | Injected runtime capability and per-instance rack restoration |
| `modules/dsp/` | Device and instrument contracts, load and residency, timed MIDI, host capability |
| `modules/c_abi/` | Translate existing C calls, results and string lifetimes |
| `tests/` | Boundary checks plus separate runtime, integration, probe and format tests |

`modules/pluginhost/`, `modules/lv2shared/`, `modules/plugins/formats/`, and `modules/pluginscanner/src/backends/` are removed. JUCE stays confined to `modules/plugins/` (private `src/` only) and `modules/pluginscanner/src/worker/probes/JuceProbe.cpp` (`nota-scanworker` only) with hidden visibility and zero exported symbols; `libnota_pluginscanner` is JUCE-free. Do not edit historical specs. Record the updated target graph in ARCHITECTURE.md, BUILD.md, AGENTS.md, and `.specify/memory/constitution.md`.

## Migration and review order

### A. Establish the baseline

Build a reference on the implementation branch's base. Capture exported C symbols, fixture descriptors, scan files and successful and failing worker outcomes. Add tests for both startup orders in separate processes, a catalogue loaded from disk, direct C++ construction, a project with nested hosted rack children and progress during retries. Run before changing production code. Separate any pre-existing failures from changes introduced here.

### B. Narrow lookup and compose the application once (US1)

1. Extract the read-only lookup and metadata. Move scanner and catalogue management interfaces and their destructor definitions to their owning libraries. Keep the DSP load types and host interface available independently. Expose catalogue management through plugins.
2. Construct the host with a read-only lookup. Update weak references held by instruments and effects. Remove rebinding after all callers migrate. Provide one lazy, process-wide `PluginSystem` for standard application calls. Preserve the data-directory override and lazy loading on first read.
3. Route handle-free scans, catalogue queries, host format queries, autoload, editor test and pump calls through focused service accessors. Use the same host when creating a C engine. Replace the three catalogue assignments with constructor-only binding in plugins. Register discovery backends when scanner services are requested. Keep startup free of an automatic scan.

**Exit.** Scan before engine creation and engine before scan see the same catalogue. No public host operation can mutate scan settings. Real C++ construction still works when the C ABI is disabled.

### C. Remove runtime dependencies on concrete plug-in modules (US1)

1. Thread the host through `Engine::Impl` into `EngineRuntime`. Use it for device creation, missing effects, rack additions, pending load polling, abandonment and audio workgroup lifecycle. Keep the existing loader and editor thread model.
2. Replace the static rack factory with explicit per-rack restore context. Carry it through nested deserialization, copying, undo and recreation. Keep it out of saved bytes. Preserve sample rate and block arguments for each path. Prevent cycles and references to a destroyed runtime.
3. Expose the link split in [the contract](contracts/boundaries.md). Build a test executable with only the runtime and a fake host. Keep live catalogue and mock-backend integration tests separate.

**Exit and MVP.** Render a built-in session with no host or scanner binaries loaded. Two distinct fake hosts restore the same rack IDs independently. Default production loading, workgroups, editor pumping and residency pass regression tests. This is the first point at which the engine is independently usable.

### D. Make candidate inspection worker-only (US2)

1. Extract the wire and XML implementation for private use on both sides. Start with a worker-local registry keyed by the existing format ID. Switch all adapters together with the worker link graph. Never retry by loading in the parent.
2. Split CLAP, VST2, LV2 and then VST3/AU. Keep folder enumeration, registry lookup, existence, timestamps and display names on the discovery side. Move module loading, instance probing and result conversion to worker sources. Keep the requested-format filter ahead of JUCE initialization.
3. Migrate tests that call `probeInWorker` directly. Remove the fallback, the public probe method and the shared worker entry point. Remove the worker's link to the scanner library. Check both dependencies and actual probe process IDs.

**Exit.** The worker cannot reach the live host or catalogue. The application scanner owns no probe implementation. Failure, stop, retry and multi-product tests pass, including the standalone scanner resilience suite.

### E. Consolidate common format rules (US3)

Keep LV2 metadata and validation in one private implementation shared by the host and worker. Retire the three loose include paths. Check the other formats for duplicate identity rules, extracting only identical rules used on both sides. Keep JUCE conversion inside the authorised adapters. Preserve identifiers, legacy lookup, ARA flags, XML and all supported file and registry semantics.

**Exit.** The old directory is gone. An unchanged supported LV2 bundle yields the same classification and port decision on both sides. Existing projects and cache fixtures reopen without conversion.

### F. Enforce and release

Add build checks for the final dependencies and forbidden includes, including a deliberately invalid graph in a test. Validate packaged binaries and the unchanged C export set on each platform. Run [the validation guide](quickstart.md), update documentation and record actual results. Keep review units buildable, referencing #1596 until the last closes it.

## Rollback and risk

Keep the adapter until its callers and tests have migrated in each stage. Revert a failed review unit together with its build wiring. Ship the worker and native siblings from the same build. No project rewrite or cache deletion is part of rollback. Treat a changed product ID, lost rack state, unexpected probe in the parent, new real-time work or a missing packaged dependency as a release blocker. Keep unrelated fixes separate.
