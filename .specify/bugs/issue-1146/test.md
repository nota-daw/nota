# Bug Verification: Slow Arrangement audio import

- **Slug**: issue-1146
- **Tested**: 2026-11-30
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: partial

## Summary

The native MP3 reproduction is substantially faster and the streaming, decoder and background-warp checks pass. An end-to-end interactive Arrangement import was not exercised, and unrelated render-pool overload checks failed in the full smoke run and in an isolated performance rerun.

## Checks Performed

| Check | Result | Notes |
|-------|--------|-------|
| Native MP3 reproduction | pass | 65 s: peaks 39 ms, analysis 144 ms, warp 528 ms. 130 s: 51 ms, 927 ms, 2954 ms. |
| Media, C ABI and engine C++ CTest | pass | 3/3 tests, including gapless MP3 sequential and random seek comparisons. |
| Release application build | pass | Existing compiler warnings. |
| Full smoke test | fail | All import, streaming and background warp checks passed. Render-pool overload exceeded the late-block threshold. |
| Standalone performance rerun | fail | Render-pool overload exceeded late-block and burst thresholds. Streaming tests passed. |
| `scripts/build.sh` | pass | Full rebuild and smoke test passed on a subsequent run, including render-pool overload checks. |
| Interactive Arrangement import | not run | Native API reproduction exercised the affected code paths. |

## Residual Risks

- The reported indefinite hang was not reproduced.
- Render-pool failures require separate investigation; they are outside the changed import and warp code paths.
- Debug application build reports an existing missing `WithDeveloperTools` extension in `Program.cs`.
