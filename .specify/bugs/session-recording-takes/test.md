# Bug Verification: Session recording loses or replaces recorded material

- **Slug**: session-recording-takes
- **Tested**: 2026-12-29
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: partial (#1052 and #1024 verified; #1026 verified only as "the running take is kept")

## Summary

The new checks failed on the untouched engine for all three issues and pass with the fix. Recording
hardware input and a Session slot at the same time (#1026) is still not possible.

## Checks Performed

| Check | Command / Action | Result | Notes |
|-------|------------------|--------|-------|
| Reproduction (pre-fix) | `Nota.SmokeTest --session-take-safety` on the old engine | fail, as expected | 22 of 30 fail, the 8 controls pass (11 more checks came with the review) |
| Reproduction (post-fix) | the same | pass | 41 of 41 |
| Interface | `Nota.ModularUiTest --session-grid` | pass | the refusal is said in the status line |
| Regression suite | the checks of `scripts/build-win.ps1` on Windows | pass except timing | see Residual Risks |
| Architecture | `Nota.ArchitectureTests --changed origin/develop` | pass | 0 above candidate limits |

## Residual Risks

- Timing checks of the full smoke test failed on a busy 6-core machine. The render-pool ones
  fail there on the engine without the fix too (two `--perf` runs each). CI decides.
- Real audio hardware was not used: takes were recorded from another track's output.

## Recommendation

Close #1052 and #1024. Keep #1026 open for simultaneous Arrangement and Session audio takes.
