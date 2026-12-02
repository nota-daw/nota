# Fix for retained warp caches

- Status applied
- Scope [#1129](https://github.com/nota-daw/nota/issues/1129)
- [Assessment](assessment.md)

Both the incremental and background warp builders use the retained tempo map, original start beat and flat tempo when selecting work, counting frames, building caches and validating completion. The warp planner uses the original start for both elapsed time and tempo breakpoints.

The Windows tempo smoke suite now reopens deferred projects retained from flat tempo and an automated lane. It drives both builders to completion and compares rebuilt PCM with the original render across a tempo breakpoint.
