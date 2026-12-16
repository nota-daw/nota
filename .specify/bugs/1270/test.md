<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Articulation keyboard verification

- Slug 1270
- Tested 2026-12-15
- [Assessment](assessment.md) and [fix](fix.md)
- Result verified

## Summary

The headless editor reproduced both failures before the patch. Neither reproduced afterward.

## Checks performed

Run dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- followed by each option.

| Check | Result | Notes |
|---|---|---|
| --articulation-editor | Exit 0 | All 20 checks passed |
| --piano-roll-viewport | Exit 0 | Includes detached editing |
| --controller-redraw | Exit 0 | Includes undo |
| git diff --check | Exit 0 | No whitespace errors |

## Output excerpts

- [PASS] Escape dismisses help and restores C1
- [PASS] Leaving cancelled fields keeps the map clean
- [PASS] Space returns to the articulation list

## Residual risks and recommendation

The test simulates tab focus and sends headless key events. Physical keyboard traversal was not tested. Both findings are ready for review.
