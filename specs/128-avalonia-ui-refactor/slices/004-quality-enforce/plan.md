# Plan · Enforce approved limits on all three platforms

**Prerequisites** — [003](../003-quality-report/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Promote only after representative report runs. Lock policy direction and enforce reductions per finding. Do not require an empty debt snapshot during migration.

## Review boundary

- `scripts/build.macos.sh`
- `scripts/build-linux.sh`
- `scripts/build-win.ps1`
- `ARCHITECTURE.md`
- `AGENTS.md`

- `tests/Nota.ArchitectureTests/Fixtures/PolicyCases.cs`
- `.github/workflows/ci.yml`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Apply only this stage of the [activation protocol](../../contracts/ci.md). Do not depend on a later runner mode. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
