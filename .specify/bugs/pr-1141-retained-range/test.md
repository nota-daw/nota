# Bug Verification: Range edits alter tempo-mapped audio

- **Slug** pr-1141-retained-range
- **Tested** 2026-12-01
- **Assessment** ./assessment.md
- **Fix** ./fix.md
- **Result** Partial

The automated reproduction passed for both operations. Rendered samples outside the edited interval, silence within it, and both retained timing boundaries matched expectations. The full Windows run failed in parallel render checks.

| Check | Command or action | Result |
| --- | --- | --- |
| Reproduction and tempo regression suite | `dotnet run --project tests/Nota.SmokeTest -c Release -- --tempo` | 614 checks passed |
| Public headers | `test_headers_compile.exe` | Passed |
| Formatting | `clang-format --dry-run --Werror` and `git diff --check` | Passed |
| Windows build and smoke test | `pwsh -NoProfile -File scripts/build-win.ps1` | Native and managed build and scanner self-test passed. Smoke suite failed and the script exited 1. |

The smoke output reported four counted failures across Aurora parallel voice batching, the isolated VST3 render pool, and two late-block limits in the overloaded render pool. Both range-edit regressions also passed in that run. The full-build gate remains open.
