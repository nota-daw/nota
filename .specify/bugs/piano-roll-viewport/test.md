# Piano roll viewport verification

- Issue — [#1160](https://github.com/nota-daw/nota/issues/1160)
- Verified — 2026-12-03
- Assessment — [assessment.md](assessment.md)
- Fix — [fix.md](fix.md)

## Results

- The headless viewport regression passed in a docked ClipEditorView fixture and in the actual detached DetailWindow with 125% render scaling.
- In both hosts, the keyboard and note grid reached the Event Lane boundary with no extra scroll extent at the zoom floor. Shortening, hiding, and restoring the lane recomputed the viewport. Hit-testing reached both supported pitch extremes, and bottom scrolling kept the grid aligned with the keyboard.
- Resizing the Event Lane while zoomed in preserved the pitch at the center of the viewport. Vertical zoom left the lane height unchanged.
- Folded drum racks filled the viewport, and unfolding restored the keyboard zoom.
- All four existing Arrangement and Session recording-drag checks passed.
- The documentation built successfully. The consistency checker reported no errors after normalizing Windows path separators in a temporary copy. The checker in the documentation checkout uses platform-relative paths as URL slugs and fails on Windows.

The UI tests passed headlessly with the freshly built Windows Release engine. Manual desktop gesture and appearance checks were not performed.

## Full smoke suite

The Windows build script passed with a fresh native build, including the scanner self-test, the full managed smoke suite, and both plug-in scan checks.

The review follow-up passed 36 headless checks. The docked and detached tests zoomed a fitted three-pad rack above 36 pixels per row, returned to the fit, and restored the previous keyboard zoom after unfolding.

A second review regression shrinks the viewport while a folded rack is above its new zoom ceiling. The old build failed both directional checks in each host. The fixed build passed all 42 viewport checks, preserving the current height on zoom-in and stepping down normally on zoom-out.
