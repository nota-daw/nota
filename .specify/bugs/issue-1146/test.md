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

## Window responsiveness follow-up, 2026-12-01

The Release library's Arrangement waveform query for a synthetic 130-second MP3 went from 59.91 ms to 0.53 ms and from 736 synchronous page reads to zero. A cached import's decode went from 104.36 ms to 59.19 ms. These are medians of three interleaved native API runs per build on an Apple M2.

- The five focused disk-streaming and hybrid smoke checks passed. Streamed Arrangement, clip-editor and Session waveform queries produced levels with no increase in synchronous page reads.
- Native media, public header, C++ engine and C ABI tests passed on macOS. The media test passed under ASan and verified that a cached preview is replaced with measured peaks and RMS.
- The full smoke suite confirmed that the first completed warp poll publishes the same audio as a synchronous render. Earlier full runs failed timing-sensitive rendering and spectrum tests, including a VST3 render-pool timeout.
- The final revision's strict macOS build passed the VST3, import and warp checks. The smoke suite exited with two render-pool timing failures: 137 late blocks out of 4125 and a burst of 17 late blocks within 50 ms.
- `CI=true scripts/build.sh` passed on macOS with a scratch data directory. Both render-pool checks were within budget on this run, with 6 late blocks out of 4125 and a maximum burst of 3 blocks in 50 ms.
- The exact reported window hang was not reproduced in an interactive session.
