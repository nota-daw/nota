<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug verification for Windows VST3 render-pool headroom

- Slug — `windows-vst3-render-pool`
- Tested — 2026-12-02
- Assessment — [assessment.md](assessment.md)
- Fix — [fix.md](fix.md)
- Result — verified in Windows Release targeted and performance tests.

## Hosted VST3 reproduction

Windows 11 x64, Ryzen 9 7900X, MSVC Release. Each row uses 100 measured callbacks after warm-up. The original 1.6× limit was used throughout.

| Build | One-job median | Four-job median | Ratio | Four-job late blocks |
| --- | ---: | ---: | ---: | ---: |
| Develop, `3bb3b16d` | 2.974 ms | 5.821 ms | 1.96× | 0 |
| Fix, run 1 | 3.158 ms | 3.213 ms | 1.02× | 0 |
| Fix, run 2 | 3.129 ms | 3.527 ms | 1.13× | 1 |
| Fix, run 3 | 2.945 ms | 3.228 ms | 1.10× | 0 |

## Checks

| Check | Result | Notes |
| --- | --- | --- |
| Release native engine build | Pass | Built the `nota_engine` target in the issue worktree. |
| `--hosted-render-pool` | Pass in all three runs | Includes light-work parking, serial output parity, and the existing 128-frame device-deadline check. |
| `--perf` | Passed twice with corrected callback pacing | First run had zero late blocks and a peak burst of zero. Confirmation had 9 of 4,125 late blocks (0.22%) and a peak burst of three. Both passed the original limits of 1% and four. |
| Full build and other platforms | Not run | Verification focused on the Windows hosted fixture and render-pool suite. |

Before the pacing change, clean develop recorded 80 late blocks and a burst of seven. The scheduler fix with the old pacing recorded 68 late blocks and a burst of eight.
