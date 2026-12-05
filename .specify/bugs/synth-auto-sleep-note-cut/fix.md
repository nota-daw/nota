<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Fix: Sustained notes cut after synth auto-sleep

- **Slug:** synth-auto-sleep-note-cut
- **Fixed:** 2026-12-04
- **Assessment:** [assessment.md](./assessment.md)
- **Issue:** [#1176](https://github.com/nota-daw/nota/issues/1176)
- **Status:** applied

## Changes

- Consort and Pentad count skipped silent frames before returning from render. An intra-block note-on can then continue into the next block without a false transport jump.
- The smoke suite drives the Arrangement one 64-frame block at a time for each instrument. The test verifies voice continuity and audible output after the late note-on, then checks that the scheduled note-off releases the held pitch.

- The benchmark harness includes sparse 64-frame Consort and Pentad scenarios so performance evidence covers the affected render path.

## Local Verification

The new assertions failed on the pre-fix binary for both instruments exactly one block after note-on. The changed C++ files were formatted with clang-format. Post-fix results are recorded in the verification report.

## Deviations from Assessment

None.
