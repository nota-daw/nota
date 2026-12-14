# Plan · Follow selection without losing the active editor

**Prerequisites** — [004](../004-quality-enforce/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Compute one decision from workspace and selection data. Apply effects once behind the existing reentrancy guard, including pop-out transfer. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `tests/Nota.UnitTests/Detail/DetailSelectionTests.cs`
- `src/managed/Nota.Presentation/Detail/DetailSelection.cs`
- `src/managed/Nota.Presentation/Detail/DetailDecision.cs`
- `tests/Nota.UnitTests/Detail/DetailCoordinatorTests.cs`
- `src/managed/Nota.Presentation/Detail/DetailCoordinator.cs`
- `src/managed/Nota.App/MainWindow.Detail.cs`
- `src/managed/Nota.App/MainWindow.DetailWindow.cs`
- `src/managed/Nota.App/Shell/DetailHost.cs`
- `tests/Nota.ArchitectureTests/Inventory/detail.tsv`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
