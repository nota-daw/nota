# Bug Verification — Silent sections in warped streamed clips

- **Slug**: issue-1149
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: verified with generated sources

The same smoke tests failed for both Complex and RePitch on the base engine and passed with the fix. The base engine produced silent render blocks. With the fix, the WAV rendered identically whether the warp cache was built while playing or stopped.

| Check | Result |
|---|---|
| `CI=true scripts/build.sh`, macOS | Passed full smoke test and scanner checks. |
| Release CTest | Media, header compile, C++ engine and C ABI tests passed. |
| ASan media tests | Passed. |
| Native reproduction | Three-minute synthetic MP3 and WAV. Median silent windows went from 29 and 5 to zero while building during playback. |
| Formatting and include check | Formatted with `clang-format`. `clangd` emitted no include diagnostics. Its ExtractFunction self-test reported unsupported break extractions. |

The MP3 warp build during playback took 1.46 s after the fix, compared with 1.19 s for the base build that produced incomplete audio and 1.47 s for the base build with the transport stopped. WAV took 1.35 s during playback after the fix, compared with 1.33 s before. Each time is the median of three Release runs. The original track and reporting machine were unavailable.
