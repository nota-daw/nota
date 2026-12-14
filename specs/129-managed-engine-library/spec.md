<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Feature Specification — Standalone managed engine library

**Created** 2026-12-10 · **Status** In progress · **Issue** [#1242](https://github.com/nota-daw/nota/issues/1242)

## Nota context

Managed engine integration and desktop build/packaging. The native engine remains the authority for audio, MIDI, the editable engine graph, and musical time. The native boundary follows [AR-7](../../ARCHITECTURE.md#architecture-rules-ar-).

## User scenarios and testing

### P1 — Use the engine from a C# tool

A developer can create an engine, add a track and clip, operate the transport, and render audio offline from a console program using the managed engine library and matching native runtime files. APIs are discoverable by engine capability and describe the lifetime of tracks, snapshots, and acquired resources. The program can close the engine and release resources even when an operation fails.

### P1 — Keep working in the DAW during migration

A user can edit, play, record, route, host plug-ins, save and reopen the same projects and presets as before. Desktop UI, the assistant/MCP, and Remote can continue using their current services while the bindings are moved in stages. An existing project with warped audio, expressive MIDI, nested devices and automation produces the same result after a save/open round trip.

### P2 — Maintain one interop boundary

A contributor tracing an engine call can find its managed declaration, conversion and public wrapper in one library. An audit accounts for every engine entry point previously used from managed code and identifies app-specific policy at its existing app boundary. Builds and packaging locate the matching native libraries on all supported desktop targets.

### P1 — Use the public engine API throughout the DAW (US4)

The desktop UI, application workflows, MCP, Remote and persistence operate on the capability objects in `Nota.Engine`. The DAW preserves its current editing, recording, save/open, preview and export behavior. Contributors can trace an operation directly from the feature that owns it to the engine capability it calls. The migration finishes with deletion of the broad application engine port, its implementation, and the compatibility machinery that existed to support it.

## Requirements

- **FR-001** Expose the engine as an independently usable managed library. Its public surface groups operations by capability and represents engine-owned objects, identity, and snapshots explicitly.
- **FR-002** Migrate all currently consumed managed engine capabilities and remove the legacy `Nota.Infrastructure/Interop` directory. Keep application ports and app-specific project, settings, UI, and export policies in the app modules.
- **FR-003** Preserve compatibility for existing callers and saved projects and presets, including device identifiers, note expression and articulation, undo boundaries, and plugin load states.
- **FR-004** Define how disposal, project reset, object deletion, index changes, cancellation and native failures affect managed calls. An expired object cannot change a different object.
- **FR-005** Preserve the ability to read snapshots and transfer audio, MIDI and other bulk data efficiently. Native real-time operations continue to follow the existing audio-thread rules.
- **FR-006** Support the existing runtime distribution paths on macOS, Windows and Linux and document how standalone callers supply the matching native runtime.
- **FR-007** Keep bindings and managed feature code readable through focused ownership, explicit conversions, and documented operation semantics.
- **FR-008** Migrate all production and test consumers of `IAudioEngine` and `Nota.Infrastructure.NotaEngine` to the public engine API or to their owning application workflow. Remove the port, the `EngineAdapter` directory, flat forwarding wrappers, compatibility-only types and reflection proxies. Keep independent application ports that express workflows or boundaries the engine does not own.
- **FR-009** Give each hosted engine an explicit lifetime owner. Preserve existing control-thread dispatch, block snapshots, caller-owned buffers, undo boundaries and detached-job cancellation. A stale UI, MCP or Remote request must never mutate a replacement object after reset or reorder.
- **FR-010** Preserve saved project, preset, settings, MCP and Remote wire contracts. Keep source-file selection, bundle provenance, project restoration and view state in their app features. Services map serialized values at I/O boundaries and use shared engine types in working code.
- **FR-011** Outside the composition root and DAW workflows that explicitly coordinate several capabilities, consumers accept the narrowest engine capability or entity they operate on. The `Engine` root is not a generic service locator, and architecture checks enforce the dependency rule. Standalone library callers may use `Engine` as their entry point.
- **FR-012** Device-card, rack, controller and nested-device editing use one explicit target that identifies the owning engine, project generation and track/chain/device address. Final code contains no engine reflection proxies, no proxy type checks, and no synthetic-address arithmetic spread through UI, MCP or persistence consumers.
- **FR-013** Preserve the behavioral contract while moving declarations: thread affinity, control-thread serialization, UI-safe reads, tempo-automation no-ops, count-in, gesture and undo boundaries, and absence/failure results stay documented on the owning capability.
- **FR-014** The migration is slice-by-slice and monotonic. Each slice removes its legacy call sites, and the migration allowlist for `IAudioEngine`, concrete `Nota.Infrastructure.NotaEngine` and the `Engine` root only shrinks. Dual dependencies are transitional and absent at final cutover. A future need for an engine-independent seam gets a narrow workflow port, not a replacement for the broad facade.
- **FR-015** Project and preset persistence keeps an application-owned document boundary. Serialization maps DTOs to engine capabilities inside the workflow and does not accept the `Engine` root as its editing contract.

## Measurable outcomes

- **SC-001** A standalone program references one managed Nota library and completes engine create, track/clip setup, transport control, offline render with audible output, and disposal.
- **SC-002** The migration accounts for all managed engine imports. A source check finds engine imports only in the binding library and finds zero legacy `Infrastructure/Interop` sources.
- **SC-003** Existing smoke, project/preset round-trip, plugin and scanner scenarios pass on the supported desktop CI matrix, including packaged runtime loading.
- **SC-004** Tests exercise discarded references, changing positions, partial failures and in-flight job cancellation, and verify that none can target a different entity or free the same resource twice.
- **SC-005** Source and assembly checks find zero references to the retired facade, adapters and proxies in production and test code. They enforce the final managed dependency graph and keep all managed engine ABI imports private to `Nota.Engine`.
- **SC-006** Desktop, MCP and Remote tests exercise the same capability paths as production. Legacy fixtures open and save with equivalent content and identifiers. Mixer drags continue to allocate zero bytes after warmup, bulk reads reuse their buffers, and shutdown and cancelled jobs release resources once. Full builds and packaged runtime loading pass on macOS, Windows and Linux.
- **SC-007** Architecture checks reject new `IAudioEngine` call sites and reject `Engine` as a DAW dependency outside the composition root and a named list of multi-capability workflows. The allowlist shrinks with every slice and is empty at cutover.
- **SC-008** Device cards, racks and controllers use one explicit target model. Source checks find no `DispatchProxy`-based engine proxies, no proxy type checks and no synthetic nested-address arithmetic in UI, MCP or persistence consumers.
- **SC-009** Persistence compiles and tests against an application-owned document boundary; project and preset DTOs, legacy fixtures and wire contracts round-trip without exposing the `Engine` root to serialization code.
- **SC-010** The migrated capabilities carry the behavioral documentation of the retired interface, and review finds no lost thread, count-in, tempo-automation or undo semantics.

## Assumptions

- The first delivery is a library in this repository with documented project-reference and runtime-file deployment. Public package publishing and a cross-version native compatibility policy are separate decisions.
- Delivery A extracts the standalone library and retains `IAudioEngine` while the DAW still depends on it. Delivery B completes US4 under this specification and removes the bridge after the last consumers migrate. Each delivery keeps its own acceptance gates. The implementation of Delivery B will be tracked separately from the approved extraction in #1242.
- The native interface is extended only for a demonstrated parity or validity requirement during design review. The C ABI remains the sole native boundary.

## Nota compliance

- Use the repository SPDX header on new sources, the .NET base libraries for the binding, and the engine's existing native runtime dependencies.
- Apply AR-4/5/6/7/9, preserve project and preset schema compatibility, and verify each implementation slice with the smoke suite. Apply all native build and formatting gates to any native edits.
