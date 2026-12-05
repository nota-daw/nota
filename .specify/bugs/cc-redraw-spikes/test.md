# Bug verification for CC redraw spikes

- Slug `cc-redraw-spikes`
- Tested 2026-12-05
- Assessment [assessment.md](assessment.md)
- Fix [fix.md](fix.md)
- Result verified in the headless Piano Roll

The original code failed the overlap checks for swipes that changed direction and the outside-range checks for repeated swipes. With the fix, all four higher and lower redraw scenarios passed. One undo restored the curve present before each redraw.

| Check | Result |
| --- | --- |
| `Nota.ModularUiTest --controller-redraw` | 16 assertions passed |
| `Nota.ModularUiTest --piano-roll-viewport` | Passed |
| `Nota.ModularUiTest --piano-roll-recording-drags` | Passed |
| `Nota.SmokeTest --controller-stroke` | Passed |

The checks used the managed source build with the installed Windows engine binaries. The full native Windows build and a manual desktop redraw were not run.

## PR review follow-up

The headless regression also checks upward and downward partial returns, including values immediately outside the swept interval and native undo. The controller stroke suite checks partial returns in both directions and a 32,769-point leftward swipe.
