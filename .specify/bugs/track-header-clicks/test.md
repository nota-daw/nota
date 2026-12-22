# Bug Verification — Arrangement header double-clicks

- **Slug** track-header-clicks
- **Tested** 2026-12-21
- **Assessment** [assessment](./assessment.md)
- **Fix** [fix](./fix.md)
- **Result** verified

## Summary
Both immediate repeats failed on unpatched develop and passed after the change. The third press alone still leaves the dock closed when automatic opening is disabled.

## Checks Performed
The macOS arm64 tests used the existing native engine build via DYLD_LIBRARY_PATH. Each UI mode ran with the Release build of Nota.ModularUiTest.

| Check | Command or mode | Result |
|---|---|---|
| Devices and selection | --detail-selection | pass, exit 0 |
| Inline editor, Enter, Shift+Enter and undo | --arrangement-track-rename | pass, exit 0 |
| Row sizing and selection | --arrangement-track-zoom | pass, exit 0 |
| Unit suite | dotnet test tests/Nota.UnitTests -c Release --no-build | pass, 300 tests |
| Compilation | dotnet build Nota.sln -c Release --no-restore | pass with warnings |
| Architecture | dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --changed origin/develop | pass, zero above limits |

## Output Excerpts
- [PASS] Arrangement immediate repeat blank header double-click opens the track's devices
- [PASS] an immediate second double-click reopens inline rename

## Residual Risks
Headless pointer events only. Physical mouse timing and other platforms were not tested.

## Recommendation
The reproduced double-click failures are covered by regression tests.
