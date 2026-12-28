<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Verification: Fixed-length Session retry

- **Slug**: session-fixed-retry
- **Tested**: 2026-12-20
- **Assessment**: [assessment](assessment.md)
- **Fix**: [fix](fix.md)
- **Result**: verified

## Summary

The new take waits with zero elapsed beats, records through the last beat and retains a note. Both global and slot lengths pass.

## Checks Performed

| Check | Command or action | Result |
| --- | --- | --- |
| Reproduction | Offline playback through the C ABI on 04980ec35 | Failed as expected |
| Regression | `dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --slot-take-length` | Passed, exit 0 |
| Adjacent cases | Same runner with `--retry-take` and `--multi-input` separately | Passed, exit 0 |
| Native | Engine C++ and C ABI tests in dev-asan with warnings as errors off | 14 passed, exit 0 |
| Formatting | `clang-format --dry-run -Werror` on changed native files | Passed, exit 0 |

## Output Excerpts

```text
SLOT TAKE LENGTH PASSED
100% tests passed out of 14
```

## Residual Risks

Tested on macOS arm64. Strict compilation fails on existing warnings. The changed translation units produced identical diagnostics against the base and the fix.

## Recommendation

Close with the Session fixes after cross-platform CI.
