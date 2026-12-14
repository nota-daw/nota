# Bug Verification · Stale Pattern after track selection

- **Slug** detail-stale-pattern
- **Tested** 2026-12-14
- **Assessment** [assessment.md](assessment.md)
- **Fix** [fix.md](fix.md)
- **Result** verified

## Summary

The two track-header cases fail against the proposed refactor and pass on both develop and the fix.

## Checks Performed

| Check | Result |
|---|---|
| ModularUiTest `--detail-selection` on 757cd1c9 with the expanded fixture | 21 passed |
| Same command on 8fccd80ff (same runtime as 7b54122f) | Both replacement checks failed, nonzero exit |
| Same command on 0a9475b4f | 21 passed, ordered PASS labels matched develop |
| `dotnet test tests/Nota.UnitTests -c Release --no-build` | 44 passed |
| `git diff 7b54122f --check` and Bash syntax checks | Passed |

## Output Excerpts

    [PASS] Track header replaces a reset Pattern (Track mode False)
    [PASS] Track header replaces a reset Pattern (Track mode True)

## Residual Risks

Verified with Avalonia Headless on macOS arm64. Each platform build now runs the same host switch.
