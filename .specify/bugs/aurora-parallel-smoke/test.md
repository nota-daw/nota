# Bug Verification: Aurora parallel smoke check on Windows

- **Slug**: aurora-parallel-smoke
- **Tested**: 2026-11-29
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: partial pending Windows CI

| Check | Command | Result | Notes |
|---|---|---|---|
| macOS build and smoke suite | `scripts/build.sh` | pass | Aurora reported sample-identical output and peak 0.618. The VST3 throughput check passed. |
| Rack and Grain presets | `dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --rack-presets` | pass | All five preset checks passed, including Grain inside a rack. |
| Native suite | `ctest --test-dir src/native/nota.engine/build --output-on-failure -j 4` | pass | All 11 tests passed. |
| Windows reproduction | GitHub Actions CI for PR #1104 | pending | The prior run had one failure in the Aurora check. |

An additional `--perf` run overlapped the full smoke suite. Aurora passed in both runs. The VST3 throughput measurement exceeded its threshold in the concurrent run and passed in the full suite.
