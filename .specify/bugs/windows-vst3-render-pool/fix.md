<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug fix for Windows VST3 render-pool headroom

- Slug — `windows-vst3-render-pool`
- Issue — [#1155](https://github.com/nota-daw/nota/issues/1155)
- Assessment — [assessment.md](assessment.md)

The real-time scheduler already measures total leaf work while running in parallel. For an independent wave that fits into the available lanes, assign a lane per leaf when average measured task cost exceeds half the per-lane target. This avoids packing two similarly heavy jobs onto one lane simply because the callback can still meet its deadline.

The new sizing rule runs only inside the existing real-time parallel mode. The admission checks, idle parking, worker limit, dependency-staged waves, offline rendering, and the existing 1.6× hosted regression assertion keep their existing behavior.

A trial based on the smoothed sizing estimate and peak job cost still reproduced the issue. Using the measured parallel task total passed the same isolated test without modifying its workload or threshold.

## Overload callback pacing

The 64-frame test uses 1.333 ms callback periods. After a callback completes, the old pacer can hand a positive but sub-millisecond remainder to Thread.Sleep. That does not wait for the intended deadline. The harness now sleeps for most of longer waits and uses the existing monotonic stopwatch to wait out the remainder. The overload test still measures wall time inside each render and uses the same block count, warm-up and failure limits.
