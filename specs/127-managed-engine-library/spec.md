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

## Requirements

- **FR-001** Expose the engine as an independently usable managed library. Its public surface groups operations by capability and represents engine-owned objects, identity, and snapshots explicitly.
- **FR-002** Migrate all currently consumed managed engine capabilities and remove the legacy `Nota.Infrastructure/Interop` directory. Keep application ports and app-specific project, settings, UI, and export policies in the app modules.
- **FR-003** Preserve compatibility for existing callers and saved projects and presets, including device identifiers, note expression and articulation, undo boundaries, and plugin load states.
- **FR-004** Define how disposal, project reset, object deletion, index changes, cancellation and native failures affect managed calls. An expired object cannot change a different object.
- **FR-005** Preserve the ability to read snapshots and transfer audio, MIDI and other bulk data efficiently. Native real-time operations continue to follow the existing audio-thread rules.
- **FR-006** Support the existing runtime distribution paths on macOS, Windows and Linux and document how standalone callers supply the matching native runtime.
- **FR-007** Keep bindings and managed feature code readable through focused ownership, explicit conversions, and documented operation semantics.

## Measurable outcomes

- **SC-001** A standalone program references one managed Nota library and completes engine create, track/clip setup, transport control, offline render with audible output, and disposal.
- **SC-002** The migration accounts for all managed engine imports. A source check finds engine imports only in the binding library and finds zero legacy `Infrastructure/Interop` sources.
- **SC-003** Existing smoke, project/preset round-trip, plugin and scanner scenarios pass on the supported desktop CI matrix, including packaged runtime loading.
- **SC-004** Tests exercise discarded references, changing positions, partial failures and in-flight job cancellation, and verify that none can target a different entity or free the same resource twice.

## Assumptions

- The first delivery is a library in this repository with documented project-reference and runtime-file deployment. Public package publishing and a cross-version native compatibility policy are separate decisions.
- The full extraction retains the existing application engine port as an adapter boundary. Consumer-by-consumer migration away from that broad port can proceed independently.
- The native interface is extended only for a demonstrated parity or validity requirement during design review. The C ABI remains the sole native boundary.

## Nota compliance

- Use the repository SPDX header on new sources, the .NET base libraries for the binding, and the engine's existing native runtime dependencies.
- Apply AR-4/5/6/7/9, preserve project and preset schema compatibility, and verify each implementation slice with the smoke suite. Apply all native build and formatting gates to any native edits.
