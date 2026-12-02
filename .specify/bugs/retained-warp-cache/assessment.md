# Bug assessment for retained warp caches

- Issue [#1129](https://github.com/nota-daw/nota/issues/1129)
- Verdict valid, high severity
- Reviewed on 2026-11-30

## Findings

- Deferred warp jobs use the project map and displayed clip start to select, build and validate caches. Retained clips use their original map, start and flat tempo, so polling can repeatedly select a clip or build the wrong cache type. [Review thread](https://github.com/nota-daw/nota/pull/1141#discussion_r4739368041)
- The warp planner computes elapsed time from the retained clip start but offsets tempo breakpoints from its displayed start. A shifted clip can lose an interior tempo breakpoint during reconstruction. [Review thread](https://github.com/nota-daw/nota/pull/1141#discussion_r4739368050)

## Remediation

Use the clip's effective timing throughout the incremental and background build paths. Derive breakpoint offsets from the same retained start used for elapsed time. Exercise deferred project reopen after mapping from both a flat tempo and a tempo lane, and compare playback samples across an interior tempo breakpoint.
