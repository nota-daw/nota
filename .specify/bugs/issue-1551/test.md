<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Verification: One grouped edit drops several old undo steps when the history is full

- **Slug**: issue-1551
- **Tested**: 2026-12-28, Windows 10 x64 only
- **Assessment**: [assessment](assessment.md)
- **Fix**: [fix](fix.md)
- **Result**: verified, with one timing check over its limit on this machine

## Checks Performed

| Check | Result | Notes |
| --- | --- | --- |
| New native tests, before the fix | fail | 113, 125, 124, 120, 111 and 0 steps, see the assessment. The gesture test was added with the fix and not run without it |
| Gesture tests added in review, before the gesture part of the fix | fail | 125, 125 and 126 steps left, expected 127 |
| Arp check, before the fix | fail | 128 -> 113 |
| New native tests and Arp check, after the fix | pass | Arp: 16 steps moved, one Undo, 128 -> 128 |
| Native tests (`ctest`), with develop merged in | pass | 140, none failed; one measurement test is skipped by default |
| `scripts/build-win.ps1` | one failure | Stops at the smoke test, below. The scan checks after it and part 2 were run separately and pass |
| Smoke test, two runs | one failure | "renders stay quick": `fusion/Glass impact` 1703 and 1563 ms of CPU time, limit 1500 |
| That preset alone, engine with and without the fix | same | About 1500 to 1650 ms after the first render, on both. "Without" is the build of the ARA2 branch (7323f05b) |
| `clang-format` 19.1.5 | done | All changed native files |
| Strict warnings as errors (`dev` preset, MSVC) | not possible | Existing headers of the math, media and engine modules stop it. The changed files themselves give no warning |

## Not Run

macOS, Linux, `dev-asan`, the clangd include check and the performance gate.

## Recommendation

Close the bug once CI is green on the three systems.
