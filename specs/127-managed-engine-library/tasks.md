<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation tasks — Standalone Nota.Engine

[Issue #1242](https://github.com/nota-daw/nota/issues/1242) · [Plan](plan.md) · [Validation](quickstart.md)

## Setup

- [x] T001 Record the current import/caller inventory and baseline verification for `src/managed/Nota.Infrastructure/Interop`, `src/managed/Nota.Application/Engine`, and external engine callers. Track wire layouts, thread/lifetime requirements and current app behavior by capability. (FR-002/003/007)
- [x] T002 Add `src/managed/Nota.Engine/Nota.Engine.csproj` to `Nota.sln`. Set up the first import-boundary and project-reference checks in `tests/Nota.SmokeTest/Program.cs` with a shrinking allowlist of legacy sources. (FR-001/006/007)

## Foundation

- [x] T003 Add private ABI bindings, managed runtime loading, process-wide setup and owned handles in `src/managed/Nota.Engine/`. Introduce the temporary single-handle compatibility bridge in `src/managed/Nota.Infrastructure/Interop/NotaEngine.cs`. (FR-001/004/006)

## US1 — Use the engine from a C# tool

A standalone client renders audible audio, reads transport and disposes resources with the engine as its sole managed Nota dependency.

- [x] T004 [US1] Create the independent consumer in `tests/Nota.Engine.SmokeTest/` from the [validation guide](quickstart.md), referencing only the engine library. (SC-001)
- [x] T005 [US1] Add transport, tracks, basic clips and offline render in `src/managed/Nota.Engine/`. Switch the corresponding production adapter calls in `src/managed/Nota.Infrastructure/Interop/NotaEngine*.cs` to these capabilities and run the standalone consumer and the adapter smoke tests. (FR-001/004/005)

## US2 — Keep working in the DAW during migration

The production adapter covers existing DAW features and a project/preset round trip preserves saved work.

- [x] T006 [US2] Move tracks/clips, mixer/routing, history and the remaining transport from `src/managed/Nota.Infrastructure/Interop/` into matching `src/managed/Nota.Engine/` capabilities. Cover reset/reorder/undo, slot addressing, note marshaling and offline buffers. (FR-002/003/004/005)
- [x] T007 [US2] Move session, recording/takes, automation and modulation from `src/managed/Nota.Infrastructure/Interop/` into `src/managed/Nota.Engine/`. Check snapshots and authoring-thread semantics. (FR-002/003/005)
- [ ] T008 [US2] Move devices, parameter APIs, racks and plugin instance operations into `src/managed/Nota.Engine/`. Update `tests/Nota.Engine.SmokeTest/` for retained audio effect identity and explicitly positional nested operations. (FR-002/003/004)
- [ ] T009 [US2] Move I/O, preview, audition, import, native export, diagnostics, media codecs and analysis into `src/managed/Nota.Engine/`. Replace direct imports in `src/managed/Nota.Infrastructure/Audio/NativeEncoder.cs` and `src/managed/Nota.Infrastructure/SampleStore/SampleLibraryIndex.cs`. Verify cancellation and cleanup. (FR-002/004/005)
- [ ] T010 [US2] Move plugin catalog/scanner, host pumping and device enumeration into `src/managed/Nota.Engine/`. Relocate the app adapters from `src/managed/Nota.Infrastructure/Interop/DeviceServices.cs` and `PluginCatalog.cs` to their corresponding infrastructure feature folders and reconnect production consumers. (FR-002/003/006)
- [ ] T011 [US2] Verify legacy project/preset round trips and shared-port regressions in `tests/Nota.SmokeTest/`. Verify lifetime edge cases in `tests/Nota.Engine.SmokeTest/`. (FR-003/004/005)

## US3 — Maintain one interop boundary

The migration inventory accounts for all consumed capabilities. A boundary check verifies the legacy folder is gone and the new managed dependency direction holds.

- [ ] T012 [US3] Complete the adapter in `src/managed/Nota.Infrastructure/`, remove the temporary bridge and delete `src/managed/Nota.Infrastructure/Interop/`. Replace the allowlist with the final boundary checks in `tests/Nota.SmokeTest/Program.cs`. Reconcile every baseline import against its migrated operation or recorded replacement. (FR-002/007)
- [ ] T013 [US3] Verify solution build, independent client, and packaged native loading on the supported desktop matrix. Finalize placement guidance in `ARCHITECTURE.md`, `BUILD.md`, `AGENTS.md`, `CLAUDE.md` and `.claude/skills/nota-instrument/SKILL.md`, then run `scripts/sync-agent-skills.sh`. (FR-006/007)

## Final acceptance

- [ ] T014 Run the full build/smoke gates and Spec Kit convergence against `specs/127-managed-engine-library/` before submission. (SC-001–004)

## Dependencies and delivery

T001–T003 establish the baseline and ownership model. T004 can develop the independent test harness while T005 implements the API once the first-slice signatures are fixed. Ship the US1 slice first. US2 follows with separate buildable capability changes. Once a capability has a stable API, its tests and caller migration can proceed alongside work on the next capability in different files. US3 removes the bridge after US2 proves parity. Cross-platform verification for T013 can run concurrently once the final layout is in place.

## Migration checkpoint

- All 1,197 baseline imports are declared once in `src/managed/Nota.Engine/Interop/`. The `src/managed/Nota.Infrastructure/Interop/` directory is retired. Architecture smoke checks enforce the new location and compare the compatibility wire layouts.
- The standalone library exposes transport, track and clip editing, mixer meters, history, Session, recording, automation, modulation, device chains, audio/MIDI I/O, plug-in catalog/scan, preview, import, analysis and encoding. The standalone smoke client exercises offline editing/rendering, Session, retained effect identity, rack chains, auditions and a FLAC round trip.
- The remaining app adapter operations use a temporary internal bridge to the library. Replace those accesses with capability APIs as their callers migrate. Remove the handle bridge and friend-assembly grant in T012 after the replacements.
