<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation plan — Independent CLAP hosting

**Refs** [#75](https://github.com/nota-daw/nota/issues/75) · **Base** develop · **Date** 2026-12-27 · [Specification](spec.md) · [Task list](tasks.md)

## Summary

Register **CLAP** twice in Nota's existing architecture. `ClapScanBackend` discovers installed products in `nota-scanworker`. `ClapHostBackend` creates a `ClapPluginInstance` directly through the CLAP factory in the DAW. Both use private SDK headers. The project, browser, device adapters and automation keep using Nota's existing format-neutral contracts.

```text
Settings → PluginFormatRegistry → ClapScanBackend → nota-scanworker → catalog
Browser / project → PluginHostBackendRegistry → ClapHostBackend → ClapPluginInstance
                                                                  ├─ audio + events
                                                                  ├─ params + state
                                                                  └─ clap.gui → OS parent
```

The scanner and host each depend on core and DSP. Neither links to the other. The shipped libraries still contain JUCE for existing formats. CLAP has no JUCE includes, wrapper, factory, event loop or editor dependency. Prove this with isolated build targets and runtime routing tests.

## Technical context

- C++20 and CMake on macOS, Windows and Linux. Pin the [MIT CLAP headers](research.md) via CPM. Keep the existing .NET 10 API, C ABI and project schema.
- The active catalog drives `PreferencesWindow.Plugins.cs`, `PluginStoreScanPaths.cs` and `BrowserViewModel.cs`. Reuse format visibility, priority, existing device cards and the editor button. No new Nota view, control or installer.
- **Audio-thread impact** Every active instance converts audio, transport and bounded event lists on the render path. Preallocate all storage, publish immutable metadata, use lock-free queues and atomic flags. No host allocation, locking, logging, file operations, GUI calls or final ownership release during render.
- **Performance** Enforce the repository gate on existing scenarios (+1% instructions, +15% elapsed limits, no idle CPU regression). Measure a separate CLAP stress case for callback allocations, event loss, wake latency and repeated restarts.
- [Research](research.md) records code findings. [Data model](data-model.md), [backend contract](contracts/backend.md) and [validation](quickstart.md) define handoffs.

## Constitution check

Reviewed before design and again against the proposed boundaries. [Contribution rules](../../CONTRIBUTING.md), [constitution](../../.specify/memory/constitution.md), [architecture](../../ARCHITECTURE.md) and [build rules](../../BUILD.md) apply.

| Gate | Design decision | Implementation evidence required |
| --- | --- | --- |
| 0, V, VII | Assigned #75, backend scope, existing screens | One logical change, agreed scope before coding |
| I, VIII | AR-4/5/6 queues, graph epochs and preallocation, AR-9 Transport | Stress, race and PDC tests |
| II, IX | Private SDK, RAII, acyclic modules, AR-7 unchanged | Strict builds, headers, symbols and no-JUCE tests |
| III | MIT headers, CPM pin, no helper library | SPDX, third-party row, notice and Nix update |
| IV, VI | Probe, C ABI smoke, existing format regression suites | Three-platform builds, docs, screenshots and convergence |

No exception is requested. These checks assess the design. Build and runtime verification remain implementation work.

## Project structure and sequence

Paths below start in [src/native/nota.engine](../../src/native/nota.engine/).

### 1. Establish isolation before registering CLAP

- Add CPM headers in `cmake/dependencies.cmake` and dependency accounting in `CMakeLists.txt`. Compile each `modules/{pluginscanner,pluginhost}/src/backends/clap/` subtree as a private target with no JUCE link or include path. Share only private entry/ID helpers via a hidden header target scoped to these two backends. Use `core::DynamicModule` for files and macOS bundles. Keep SDK and OS types outside public headers.
- Add `clapFormatDescriptor()` to `modules/dsp/include/nota/dsp/PluginContracts.h`. Reuse enum value 3, format key `CLAP` and file-based, worker-only flags.
- Build a loadable two-product probe and isolated harness first. Register both production factories together once a scanned entry can actually play. Use injected registries for earlier checkpoints.

### 2. Scan and resolve one product per ID

- Implement `IPluginFormatBackend` in `modules/pluginscanner/src/backends/clap/` and register in `PluginScannerModule.cpp`. Resolve [standard paths and CLAP_PATH](https://github.com/free-audio/clap/blob/1.2.11/include/clap/entry.h) with existing removal, restore and folder restrictions. Recurse without symlink cycles. Treat macOS bundles as single candidates.
- The parent enumerates paths and stamps only. The worker resolves `clap_entry`, validates compatibility, initializes the entry, enumerates the factory, copies descriptors and releases the module. Inspect ports in temporary worker instances when role metadata is ambiguous. Exclude unsupported products without discarding valid siblings.
- Address duplicate and updated installations in `PluginCatalogImpl.cpp` and `PluginScannerImpl.cpp` per the [identity rules](data-model.md). Exercise the XML worker and disk paths. Keep retry, timeout, cancellation and failure reporting.

### 3. Deliver the first playable slice

- Register `IPluginHostBackend` in `modules/pluginhost/src/PluginHostBackendRegistry.cpp`. Make GUI initialization a backend capability in `PluginHostImpl.cpp`, covering index, ID, clone and restore. Keep existing formats' initialization behaviour. CLAP never uses `nativeJuceInstance()` or the JUCE format manager.
- Use `PluginLoader` for preloading and main-thread completion. Resolve the exact product, configure audio and note ports, allocate buffers, activate and publish only on success. Today `PluginEffect` and `PluginInstrument` can ignore a failed `prepare`. Propagate failure before setting `live_`. Handle offline clones and release after graph retirement on the correct thread.
- Bridge `HostedProcessBuffer` to CLAP per the [contract](contracts/backend.md). Test the full range from 1 frame through the existing 64-frame quantum. Translate note offsets and `TransportInfo`. Keep the adapter's 64-sample buffering delay separate from the plug-in's reported latency.
- Drain host requests through the regular main-thread service even when no loads are pending. Coordinate restart, wake, parameter invalidation and latency changes with `modules/engine/src/devices/EnginePluginLoads.cpp`. Add an internal dirty signal to `PluginLoadsServiced` for PDC recomputation independent of attachment.

**Checkpoint** The probe is visible and plays both products, including offline export. A crash during scanning is contained. This is a development milestone. Ship after the next two stages.

### 4. Preserve sessions and automation

Implement `ClapParams` and `ClapState` beside the instance. Use the existing ID, state blob and listener contracts. Restore queued state before making audio live. Refresh cached values, port layout and delay when requested. Rebind existing as well as pending automation lanes by ID after a structural rescan. Honour the SDK distinction between processing, active flush and inactive flush. Verify project reload, duplication, track off/on and recovery from missing installations.

### 5. Integrate the publisher's editor without JUCE

Split `hosting/PluginEditorWindow.*` at `EditorHost`. Dispatch through a neutral editor capability before any JUCE message-manager check. The existing editor stays available to existing backends. CLAP uses its own platform parent, or a negotiated floating editor. Supply Cocoa (`*_mac.mm`), Win32 and X11/XWayland bridges. Respect native handles, scale, focus, resize, open/close state, held-key cleanup and the device's awake flag. Preserve the existing card fallback when no preview is available. If embedding fails, unwind and keep parameter access via Nota. No generic JUCE editor fallback.

### 6. Qualify and document

Run [quickstart.md](quickstart.md) and the [closing tasks](tasks.md). Keep probe builds out of release packaging. Record platform-specific editor results, unsupported capabilities and manual checks with a real installed instrument and effect.

## Complexity and boundaries

The primary risks are lifetime across restart and deferred destruction, identity across multi-product updates, and native window ownership. Validate each with a failing probe before broad compatibility testing. Per-note expression, modulation, the CLAP thread pool, extra routing, Downloads and new UI remain separate work.
