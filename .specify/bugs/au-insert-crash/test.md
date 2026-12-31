# Bug Verification: Audio Unit insert crash

- **Slug**: au-insert-crash
- **Tested**: 2026-12-30
- **Assessment**: [assessment.md](assessment.md)
- **Fix**: [fix.md](fix.md)
- **Result**: verified

## Summary

The regression probe failed on the previous macOS library and passed on the fixed host.
Real instruments loaded through the engine in isolated processes on macOS arm64.

## Checks performed

| Check | Result |
|---|---|
| Process-local AU probe against old library | Failed as expected. Preload entered the factory. |
| ctest -R '^pluginhost' | Passed all seven tests. |
| Nota.SmokeTest --hosted-au-pool | Passed system AU insertion, rendering, editor activity and automation. |
| Temporary Nota.Engine harness | Massive, Reaktor 6 and Splice Sounds each returned Loaded with reason 0. Each process pumped events for two seconds and exited normally. |
| clang-format and clangd --check | Formatted edited native files. No clangd errors. |
| Strict catch2_test_pluginhost and test_headers_compile | Passed dev, dev-cpp, dev-asan and release after marking the external VST3 SDK include directory SYSTEM in local CMake configuration. Unmodified strict settings report non-virtual destructors in SDK headers. |
| LANG=en_US.UTF-8 LC_ALL=en_US.UTF-8 NOTA_UNIVERSAL_BINARY=OFF scripts/build.sh | Passed including 858 unit tests, smoke, scanner and headless UI checks. The first run used a decimal comma and failed an unrelated MetersTests string comparison. |
| Full strict native build | Blocked by existing signed conversion in Sf2Inspect.cpp:39. |

## Residual risks

The test exercised the engine insertion path without manual desktop interaction.
Splice Sounds logged a panic in its own update task during teardown. The separate
Splice message bus crash was not reproduced. Windows and Linux were not tested locally.

## Recommendation

Merge after CI and review. Investigate separately if the Splice crash recurs.
