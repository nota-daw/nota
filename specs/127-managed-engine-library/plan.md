<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation plan — Standalone Nota.Engine

[Specification](spec.md) · [Issue #1242](https://github.com/nota-daw/nota/issues/1242) · 2026-12-10

## Architecture

Create `src/managed/Nota.Engine/Nota.Engine.csproj`, targeting .NET 10 with zero managed Nota project dependencies. It owns every managed import of the `nota_engine` ABI, native layouts and resource lifetimes. Public entry point `Nota.Engine.Engine` exposes focused capability objects, informed by the C++ public API. The only required native components are the matching engine runtime and the native components needed by the requested capability. See [public API contract](contracts/managed-engine.md) and [ownership model](data-model.md).

The DAW continues to use `Nota.Application.IAudioEngine` through an `Infrastructure` adapter. During the migration the adapter keeps the current `Nota.Infrastructure.NotaEngine` name so callers and test entry points can switch by capability. Once extraction is complete, the adapter is still the compatibility boundary and contains delegation, app-specific policies, and conversion between engine and application contracts. A later consumer can use the engine directly or adopt a narrower app port as that feature changes. The full extraction does not depend on changing all current `IAudioEngine` callers.

## Technical constraints and constitution check

- **Boundary and readability.** Map imports, wire types and native errors once within `Nota.Engine`. Organize internal bindings and public methods by capability. Keep resource lifetime and conversion next to their owner. Avoid a flat public mirror, a second managed project model and blanket forwarding layers. Keep per-device specializations where the existing ABI requires them and prefer existing generic parameter operations elsewhere.
- **Real-time behavior.** Retain native command queues, authoring-thread mutations, snapshots, transport clock, offline render, and poll cadence. Keep the existing bulk reads and caller-owned buffers across the binding. Managed work runs on the control or worker paths already permitted by the C ABI. Preserve `Span` operations without per-frame or per-event wrapper construction.
- **Compatibility.** Keep project, preset and settings formats, IDs and parameter values. Check managed return conventions at the compatibility adapter and project wire format at persistence. Use the existing native shipping matrix and matching native runtime from the same build. Keep plugin pumping on the required thread and preserve in-process versus worker behavior.
- **Verification.** Use the standalone consumer, full smoke and packaging checks in [quickstart.md](quickstart.md). Preserve the pure C ABI and current native module rules. Any targeted native edits must pass the native header/strict-build/sanitizer/formatting gates. New sources carry the Nota license header. No new dependency is required.

## Implementation sequence

1. **Record the baseline and build the library skeleton.** Inventory the union of existing `nota_*` imports, direct consumers, and relevant entry point semantics before changing any declarations. Record caller-visible return codes, ownership, affinity, and bulk data for each capability. Add the project to `Nota.sln`. Set up internal bindings, wire types, ownership helpers, engine version and process configuration. Establish source and project-reference tests for the final import boundary with a migration allowlist of existing sites that only shrinks.
2. **Prove create → edit → render.** Move engine lifetime, transport and track creation, minimum clip authoring and offline render. Wire the existing application constructor and the migrated methods to the new library. Use one owned engine handle across both code paths during migration, with only one create/destroy owner and internal call-scoped leases while legacy imports remain. Exercise a standalone consumer and the existing app adapter for this slice before extending the surface.
3. **Migrate all instance capabilities in working slices.** Move the rest of tracks/clips and mixer/routing, then session/recording and automation/modulation, then devices/parameters/racks/plug-in instance behavior. Move audio/MIDI/gamepad I/O, rendering/export primitives, preview/audition and audio import. Include editing history, takes, diagnostics and the native features exposed today, including mixed `[LibraryImport]` declarations inside wrapper partials. Each slice removes or transfers its original imports and verifies that the app adapter preserves its behavioral contracts.
4. **Finish process-level services and their consumers.** Move native plugin scanner/catalog/host pumping, device enumeration, audio codecs, sample decode and analysis behind `Nota.Engine` APIs. Relocate application `DeviceServices` and `PluginCatalog` to infrastructure feature folders. Adapt `NativeEncoder`, `SampleLibraryIndex`, settings/bootstrap, project and preset services, recovery and the skin preview scene through their appropriate wrappers. Preserve source-path/provenance filtering and preview sequencing in the application modules. Keep platform and ONNX imports with their existing owners.
5. **Remove the migration bridge to legacy interop.** Delete `Infrastructure/Interop`, the temporary handle borrow bridge, and the migration allowlist. Verify zero `nota_engine` imports outside `Nota.Engine`, zero raw native handles in its public API, and zero references from it to DAW projects. Finalize architecture/build docs and agent skill instructions for the new location. Run the full desktop CI and packaged-library checks before merging the extraction.

## Review checkpoints

Each slice lists the imports and behaviors it replaces and carries a buildable app. Match the baseline imports against the final implementation, allowing a removed entry point only when its existing behavior is covered through an equivalent implementation. Review guards and marshaling as a separate concern from C# API ergonomics. Project file preservation, desktop native loading, standalone use, and disappearance of the legacy directory are final acceptance gates.

The binding and the existing compatibility adapter may share an internal handle bridge only during extraction. Use a scoped lease with a temporary friend-assembly grant to the adapter. The bridge exposes only the borrowed address for the duration of a call. Remove the grant with the bridge. The final library owns all raw ABI access.
