<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Feature Specification — Independent plug-in services

**Branch** `refactor/1596-plugin-services` · **Created** 2026-12-31 · **Status** Implemented (macOS verified; Linux/Windows CI pending)

**Input** [#1596](https://github.com/nota-daw/nota/issues/1596) and the request to isolate discovery, share format rules and simplify Engine.

## Nota Context

Native engine and plug-in hosting. Follow [architecture](../../ARCHITECTURE.md), [contribution rules](../../CONTRIBUTING.md) and [build checks](../../BUILD.md). Maintainers are the primary audience. Musicians should see identical results when scanning, reopening and playing projects.

## User Scenarios & Testing

### User Story 1 - Start the engine independently (Priority P1)

A maintainer can run a rendering test with a substitute host on a machine without installed plug-ins. Musicians can still scan before opening a project or start playback using the existing catalogue.

**Why this priority** The lifetime of the catalogue affects every existing project and all subsequent work.

**Independent test** Run a built-in-only session with a substitute host, then exercise a real catalogue before, during and after two engine lifetimes.

1. **Given** a fresh process, **when** a scan finishes before engine creation, **then** the engine can load that result without another scan.
2. **Given** two engines, **when** one is destroyed, **then** the survivor can still resolve a plug-in and service pending loads.
3. **Given** a test engine with a substitute host, **when** it renders a built-in track, **then** it starts no scanner and reads no plug-in cache.

### User Story 2 - Contain inspection failures (Priority P1)

A musician can scan unfamiliar plug-ins while an existing session stays available.

**Why this priority** Executing third-party inspection code in the application exposes the session to crashes.

**Independent test** Scan a controlled set with a crashing candidate, a hanging candidate and a valid candidate.

1. **Given** a bad candidate, **when** inspection crashes or times out, **then** the application survives, records the existing failure outcome and can scan a good candidate.
2. **Given** a missing worker, **when** scanning starts, **then** the existing failure policy applies and the application never probes locally.
3. **Given** a scan in progress, **when** stopped or retried, **then** progress, failure history and subsequent scans match the reference behaviour.

### User Story 3 - Keep format decisions consistent (Priority P2)

A maintainer can change a shared compatibility rule once. A musician opening an existing project gets the same instrument or effect, including when a bundle exposes several products.

**Why this priority** A changed identifier can make a saved device unreachable.

**Independent test** Compare reference and candidate builds using the same fixture paths, previously saved catalogue and project.

1. **Given** supported and unsupported LV2 fixtures, **when** inspected and subsequently checked by the host, **then** both agree on the shared compatibility checks.
2. **Given** an existing catalogue, **when** refreshed and reopened, **then** product identities, instrument classification, channel counts, removed paths and retry state match the reference.
3. **Given** a saved project, **when** reopened, **then** available devices recover state and missing devices follow the same fallback path as before.

### Edge Cases

Cover empty and multi-product results, malformed worker output, a removed bundle, an unavailable format on the current platform, and shutdown with queued loads. A successful scan cannot guarantee a later load if files or runtime conditions change.

## Requirements

### Functional Requirements

- **FR-001** The application must assemble one coherent set of plug-in services per process, independent of whether scanning or engine creation comes first.
- **FR-002** Engine must accept a substitute host and operate without the scanner, live host implementation or their global state in isolated tests.
- **FR-003** Hosting must be able to look up descriptors by ID and index. Only catalogue management and scanning may change scan settings, failures or entries.
- **FR-004** Only a separate worker may probe scan candidates. The coordinator uses catalogue and format services in the plug-in library. It must never create a live instance or editor. The worker must link independently of both application libraries. Hosting must remain independent of the scanner.
- **FR-005** Preserve discovery order, scan settings, progress, stop, retry and handling of crashes, timeouts, missing workers and malformed responses.
- **FR-006** Share format-specific identity and compatibility rules where both paths need them, starting with LV2. Preserve all supported formats and existing lookup fallbacks.
- **FR-007** Existing application calls, worker invocation, saved projects, catalogue and plug-in state must remain compatible without conversion.
- **FR-008** Preserve real-time processing, editor operation, loading and teardown. No discovery, catalogue access or new blocking work on the audio thread.

### Key Entities

A **candidate** identifies a location or system registration. Inspection yields zero or more **descriptors** with stable product IDs. The **catalogue** keeps descriptors and scan history. The **host** uses a descriptor to create a live device. A **scan** coordinates candidate inspections and records their results.

## Success Criteria

### Measurable Outcomes

- **SC-001** Both startup orders, a two-engine lifetime test and a substitute-host render pass with zero unintended scans.
- **SC-002** All controlled worker failures leave the application alive. No candidate is probed in the parent and a subsequent valid scan succeeds.
- **SC-003** Zero unexpected differences in IDs, descriptors, lookup, path configuration, failure history and saved-state round trips for the supported fixture matrix.
- **SC-004** Automated checks reject forbidden dependencies. The existing platform, audio performance, editor and interoperability checks pass without relaxed limits.

## Assumptions

Preserve the current process-wide application catalogue and host lifetime. Isolated engines explicitly supply their own services. No user interface, new formats, dependency, data migration, fixes for unrelated missing-device bugs or playback sandboxing ([#1312](https://github.com/nota-daw/nota/issues/1312)). Process separation here protects against probe crashes and hangs. It makes no claim of OS-level sandboxing.

## Nota Compliance Checklist

- [x] Plan for two-line AGPL headers on new sources and no additional external dependency.
- [x] Preserve queues, snapshots, transport and audio-thread restrictions (AR-4 through AR-6, AR-8 and AR-9).
- [x] Preserve the pure C ABI, JUCE confinement, hidden symbols and module isolation (AR-7).
- [x] Include standalone headers, size and readability limits, Objective-C++ placement, strict C++20 builds, sanitizers, clangd and mandatory formatting in the implementation gates.
- [x] Cover scanning, loading and interoperability with native and managed tests.
- [x] No changes to the UI, shortcuts, user manual or release notes expected.
