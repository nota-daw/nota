# Nota Constitution

Nota is a real-time audio application: a C++20 engine behind a pure C ABI, driven by a
.NET/Avalonia app, licensed AGPL-3.0-only. These principles bind every contribution —
human or AI agent. Each one points at its source of truth rather than restating it, so
this file stays small and the authoritative docs stay authoritative.

## Core Principles

### 0. Issue First (NON-NEGOTIABLE)

Work starts with a GitHub issue and stays within its scope. Reference the issue in the
pull request or direct commit. Very small changes — a colour, a label or other text, a
typo, a minor bug with an obvious local fix — and release pull requests cut by core
contributors are exempt. See [Start with an issue](../../CONTRIBUTING.md#start-with-an-issue)
and [How much process a change needs](../../CONTRIBUTING.md#how-much-process-a-change-needs).

### I. Real-Time Audio Safety (NON-NEGOTIABLE)

The audio thread never allocates, locks, or does I/O (AR-6); data crosses into it through
the lock-free command queue (AR-4); structural edits publish a new immutable graph
snapshot (AR-5). A change that looks harmless in most codebases produces audible
dropouts here. The full rules: [`ARCHITECTURE.md`](../../ARCHITECTURE.md#architecture-rules-ar-).

### II. Boundary Discipline (NON-NEGOTIABLE)

Only a pure C ABI crosses the managed/native boundary (AR-7) — no C++ types, no
exceptions; extend `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` rather than working around
it. Inside the native engine, modules enforce `PUBLIC include/` vs `PRIVATE src/` isolation
across an acyclic DAG (`ARCHITECTURE.md`). JUCE stays confined to `modules/plugins/` (private `src/` only) and
`modules/pluginscanner/src/worker/probes/JuceProbe.cpp` (`nota-scanworker` only) with hidden visibility and `0` exported `juce::*`
symbols; Objective-C++ bridges live exclusively in `*_mac.mm`. The core engine's JUCE-freedom
is an architectural and licensing constraint.

### III. Licensing Hygiene (NON-NEGOTIABLE)

Every contribution is AGPL-3.0-only. Every new source file carries the standard two-line
SPDX header. No dependency is added without a license check and a row in
[`LICENSES/third-party.md`](../../LICENSES/third-party.md). See
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) § Licensing and § Adding a dependency.

### IV. Verification Gate

The smoke test (`tests/Nota.SmokeTest`, run by `scripts/build.sh` and siblings) drives
the engine end-to-end through the C ABI and must pass before any pull request. Changes
to engine behaviour extend the smoke test to cover them.

### V. One Logical Change per Pull Request

Small, single-purpose pull requests. Comment headers explain *why* a file exists, not
what each line does. Match the style of the code around you.

### VI. Documentation Stays in Sync

User-visible changes get a `CHANGELOG.md` `[Unreleased]` entry. When working in this
repository with an agent that has the Nota skills, run `nota-features` (FEATURES.md),
`nota-docs` (user manual), and `nota-shortcuts` (keyboard bindings) as applicable. UI
work follows [`DESIGN.md`](../../DESIGN.md) (the Studio design language).

### VII. Spec-First for Non-Trivial Work, Mockup-First for UI

Every feature or behaviour change, and every bugfix with regression risk or an unclear
cause, goes through the spec-driven workflow — specification, plan, and tasks exist and
are agreed before implementation. Specs stay small and are committed under `specs/`. A
feature with UI starts one step earlier: an HTML mockup in the Studio design language is
agreed before the spec, then committed as `specs/<slug>/mockup.html` and linked from
`spec.md`. Very small changes and ordinary low-risk fixes skip the spec (ordinary fixes
still need principle 0).

### VIII. Safety Rules Are Never Weakened to Unblock a Feature

If principles I–III seem to stand in the way of a feature, the feature changes course or
escalates to a human maintainer. The rules themselves are not bent, even "temporarily",
even with a comment explaining why.

### IX. Native Code Readability, Architecture & Formatting Gates

Native engine code (`src/native/nota.engine/`, `tests/perf/`, `scripts/bench/`) must preserve
the modular decomposition, self-contained headers, strict C++20 safety, and formatting gates
defined in [`ARCHITECTURE.md`](../../ARCHITECTURE.md#native-module-readability-and-formatting-gates)
(no raw `new`/`delete` in `modules/*` domain/API code, `< 180`-line public `Engine::*` headers,
`> 400`-line devices split into focused files with no `> 1,000`-line monoliths, OOP registries over
`switch` factories, and zero leaked third-party/OS headers in public `include/**`).

## Quality Gates

- `scripts/build.sh` (macOS and Linux) or `scripts/build-win.ps1` (Windows) must exit
  green — it builds native + managed and runs the smoke test.
- Native engine edit gates ([`ARCHITECTURE.md`](../../ARCHITECTURE.md#native-module-readability-and-formatting-gates),
  [`.clangd`](../../.clangd)):
  - **Mandatory `clang-format`**: before concluding any edit to native engine, perf, or benchmark
    code (`src/native/nota.engine/`, `tests/perf/`, `scripts/bench/`), unconditionally run
    `clang-format -i` (using root [`.clang-format`](../../.clang-format)) on every modified
    C/C++/ObjC++ file.
  - Strict C++20 builds (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON` across `dev`/`dev-cpp`/`dev-asan`/
    `release`), `test_headers_compile` standalone header verification, zero exported `juce::*`
    symbols from `nota_plugins`/`nota_pluginscanner`, and zero `clangd` missing/unused-include
    diagnostics must pass.
- `/speckit-converge` must report **Converged** before a spec-driven change is submitted.
- New public API surface at the C ABI boundary is reflected in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` and
  covered by the smoke test.

## Governance

This constitution governs AI agents working in this repository;
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) remains canonical for humans, and
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) is the authority for the AR rules referenced
above. Amendments update the source-of-truth doc first, then this file, and must not
weaken principles I–III. Follow the branch workflow in
[`CONTRIBUTING.md`](../../CONTRIBUTING.md#branches).

**Version**: 1.4.0 | **Ratified**: 2026-10-11 | **Last Amended**: 2026-12-21
