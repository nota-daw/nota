# Plan · Measure architecture debt on a pinned base

**Prerequisites** — [001](../001-runners/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Collect evaluated compiler inputs. Measure symbols, partial types, branch density and repeated token windows. Separate generated sources from measured code. Execute fixtures before freezing the first reviewed reference.

## Review boundary

- `tests/Nota.ArchitectureTests/Fixtures/DependencyCases.cs`
- `tests/Nota.ArchitectureTests/Fixtures/MetricCases.cs`
- `tests/Nota.ArchitectureTests/Fixtures/CopyCases.cs`
- `tests/Nota.ArchitectureTests/Fixtures/PolicyCases.cs`
- `tests/Nota.ArchitectureTests/Fixtures/FinalModeCases.cs`
- `tests/Nota.ArchitectureTests/CompilerInputs.targets`
- `tests/Nota.ArchitectureTests/DependencyRules.cs`
- `tests/Nota.ArchitectureTests/AllowedAdapters.json`
- `tests/Nota.ArchitectureTests/TypeMetrics.cs`
- `tests/Nota.ArchitectureTests/CopyRule.cs`
- `tests/Nota.ArchitectureTests/InventoryCheck.cs`
- `tests/Nota.ArchitectureTests/BaselinePolicy.cs`
- `tests/Nota.ArchitectureTests/Exceptions.json`
- `tests/Nota.ArchitectureTests/ExceptionPolicy.cs`
- `tests/Nota.ArchitectureTests/Program.cs`
- `tests/Nota.ArchitectureTests/Baseline.json`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Apply only this stage of the [activation protocol](../../contracts/ci.md). Do not depend on a later runner mode. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
