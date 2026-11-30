# Verification of retained warp caches

- Tested 2026-11-30 on Windows
- Result verified for the two reported failures
- [Assessment](assessment.md)
- [Fix](fix.md)

| Check | Result |
| --- | --- |
| Focused smoke suite via `dotnet run --project tests/Nota.SmokeTest -c Release -- --tempo` | Passed. Both builders settled and preserved playback samples for both timing sources. |
| Same tests against the previous PR's native libraries at `1045cbe` | Reproduced. Six new assertions failed, including both tempo-lane convergence checks and all four sample comparisons. |
| Native CTest targets `nota_media`, `headers_compile`, `nota_engine_cpp` and `nota_c_abi` | Four passed. |
| Native formatting and `git diff --check` | Passed. |

Verification covered the affected Windows paths and native interfaces. The PR's cross-platform checks cover the pushed revision separately.
