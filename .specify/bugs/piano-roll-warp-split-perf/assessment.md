# Warp split performance assessment

- Scope [#1121](https://github.com/nota-daw/nota/issues/1121) and [#1122](https://github.com/nota-daw/nota/issues/1122)
- Verdict valid
- [Performance gate](https://github.com/nota-daw/nota/actions/runs/46428085221/job/141880210876)

The rebased PR fails the instruction gate by 0.24 percentage points on the shared warped split and undo benchmark. The measured wall time rounds to zero, so the instruction count is the useful signal. The result alone does not identify the cause.

Reduce work in the shared split path without changing the benchmark or the user-visible split, reversal, envelope or undo behavior.
