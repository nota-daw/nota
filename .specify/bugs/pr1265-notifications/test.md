# Test report for PR #1265, learned MIDI notifications

## Summary
The three failing regression cases now pass.

## Checks performed
- Ran Nota.ModularUiTest with `--minilab` before and after the fix. All nine checks now pass, including single-event reporting for two mappings and the OLED readback.
- Ran the Release unit suite. All 28 tests passed.
- Ran the architecture comparison against origin/develop. It passed in report mode with the existing ArrangementView and MainWindow size warnings.

## Output excerpts
- A learned CC reaches scripts and Recent Controls once
- A zero CC applies both mappings once and reports one movement
- Note releases reach scripts without adding discovery hits

## Residual risks
The headless test observes the Incoming event used by scripts. It simulates controller messages and the OLED.

## Recommendation
Review the CI results for the updated branch.
