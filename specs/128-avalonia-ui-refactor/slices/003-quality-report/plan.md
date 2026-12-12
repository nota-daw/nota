# Plan · Compare candidate findings against trusted history

**Prerequisites** — [002](../002-quality-bootstrap/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Select the trusted base using event metadata. Propagate exit status from platform entry points after the solution build and before smoke. Retain the candidate comparison output for promotion.

## Review boundary

- `tests/Nota.ArchitectureTests/Fixtures/ReferenceCases.cs`
- `tests/Nota.ArchitectureTests/ReferenceResolver.cs`
- `scripts/build.macos.sh`
- `scripts/build-linux.sh`
- `scripts/build-win.ps1`
- `.github/workflows/ci.yml`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Apply only this stage of the [activation protocol](../../contracts/ci.md). Do not depend on a later runner mode. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
