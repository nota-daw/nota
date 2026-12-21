<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Verification: Jump to after scene edits

- **Slug**: session-jump-scene
- **Tested**: 2026-12-20
- **Assessment**: [assessment](assessment.md)
- **Fix**: [fix](fix.md)
- **Result**: verified

## Summary

Both copies retain the original target. Playback reaches it. Moving the target updates both actions and deleting it preserves the unrelated Stop action.

## Checks Performed

| Check | Command or action | Result |
| --- | --- | --- |
| Reproduction | Offline playback through the C ABI on 04980ec35 | Failed as expected |
| Regression | `dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --take-landed` | Passed, exit 0 |
| Adjacent cases | Same runner with `--retry-take` and `--multi-input` separately | Passed, exit 0 |
| Native | Engine C++ and C ABI tests in dev-asan with warnings as errors off | 14 passed, exit 0 |
| Formatting | `clang-format --dry-run -Werror` on changed native files | Passed, exit 0 |

## Output Excerpts

```text
TAKE LANDED PASSED
100% tests passed out of 14
```

## Residual Risks

Tested on macOS arm64. Strict compilation fails on existing warnings. The changed translation units produced identical diagnostics against the base and the fix.

## Recommendation

Close with the Session fixes after cross-platform CI.
