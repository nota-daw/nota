# Plan · Run managed checks without starting the DAW

**Prerequisites** — Agreed source baseline and open issue. Use a focused branch from integrated develop and reference #1247.

## Approach

Build separate .NET 10 test executables. Use xUnit v3 with the VSTest adapter and Microsoft.NET.Test.Sdk for discovery and execution. Reference Application and Presentation in the unit project. Run the suite after the Release build on each platform and fail empty selections. Use SDK Roslyn only in the architecture runner. Include an inventory seed but allow pending dispositions.

## Review boundary

- `tests/Nota.UnitTests/Nota.UnitTests.csproj`
- `tests/Nota.UnitTests/PianoRowMapTests.cs` and `tests/Nota.UnitTests/UnitTests.runsettings`
- `scripts/build.macos.sh`, `scripts/build-linux.sh` and `scripts/build-win.ps1`
- `tests/Nota.ArchitectureTests/Nota.ArchitectureTests.csproj`
- `tests/Nota.ArchitectureTests/Program.cs`
- `tests/Nota.ArchitectureTests/Inventory/`

Use the source and test touch points in the local task list. Do not verify unrelated areas.

## Checks and rollback

Follow [the verification guide](../../quickstart.md) and [quality rules](../../contracts/quality.md). Apply only this stage of the [activation protocol](../../contracts/ci.md). Do not depend on a later runner mode. If an outcome differs, isolate the reproduction, back out the affected change and reopen its evidence. No native, audio-thread or ABI edits. Keep the two-line SPDX header for source files and review any dependency before adoption. Preserve existing design tokens, translations and smoke coverage.
