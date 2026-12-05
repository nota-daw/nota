# Bug fix for CC redraw spikes

- Slug `cc-redraw-spikes`
- Fixed 2026-12-05
- Assessment [assessment.md](assessment.md)
- Status applied

The Piano Roll resolves intersecting samples in pointer order before previewing or thinning the stroke. The newest part of the gesture replaces the samples it crosses. The pointer can change value at the same beat while turning around.

The splice also retains an existing point exactly on its right junction. The regression showed that a separate swipe over the same range lost that point and changed the curve until the next original point.

The Windows build runs the new headless regression. It covers upward and downward redraws, with and without releasing the pointer between passes, and checks the stored curve and native undo.

## PR review follow-up

A partial return pins the prior value just outside the swept interval, so the untouched segment retains its slope. The gesture keeps its samples in beat order with a cursor at the last pointer position. Updating a sample visits only the points it overwrites and avoids replaying the gesture on each pointer move.
