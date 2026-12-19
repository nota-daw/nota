<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Offline read eviction verification (#1050)

## Summary
Passed locally on macOS in Release.

## Checks performed and results
- Before the fix the expanded test reported 5 wrong stereo reads and 3 wrong channel reads.
- After the fix catch2_test_media passed all 99,519 assertions in 5 cases.
- CTest --repeat until-fail:10 passed all ten runs of the pinned-slot test (400,000 offline comparisons).
- test_headers_compile and git diff --check passed. Applied clang-format to all edited C++ files.

## Residual risks and recommendation
Scheduling varies by host. Verify the Windows job on the updated PR.
