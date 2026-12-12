# Plan · Publish only the current sample search

**Prerequisites** — [005](../005-detail/spec.md). Use a focused branch from integrated develop and reference #1247.

## Approach

Keep search generation and folder generation independent. Guard all UI publication, including errors. Reproduce with the injected index before moving responsibilities. Use explicit inputs in Presentation for screen rules and Application for shared business decisions. Keep rendering, pointer capture and host lifetime in App. Preserve existing conforming logic when evidence justifies retention.

## Review boundary

- `src/managed/Nota.Application/Ports/ISampleIndex.cs`
- `tests/Nota.UnitTests/Browser/ControlledSampleIndex.cs`
- `tests/Nota.UnitTests/Browser/SimilarSearchTests.cs`
- `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`
- `src/managed/Nota.App/BrowserView.cs`
- `src/managed/Nota.Presentation/Browser/SimilarSearchState.cs`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Use the [state model](../../data-model.md) and relevant [interaction cases](../../contracts/workflows.md). Check the clean base first. Verify dependency direction, matching desktop behavior and the active policy before review. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
