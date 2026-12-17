<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Verification: Template insertion marker

- **Slug**: template-drop-highlight
- **Tested**: 2026-12-17
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: verified

## Summary
Headless checks confirm that the insertion line and the row highlight are mutually exclusive.

## Checks Performed
Linux Release ModularUiTest --arrangement-clip-copy (58 passed), SmokeTest --track-templates (38 passed), ArchitectureTests --check and git diff --check passed.

## Output Excerpts
- [PASS] templates show an insertion boundary after the track
- [PASS] template marker follows the last visible descendant
- [PASS] leaving clears the template marker

## Residual Risks
The tests drive the view's feedback handler directly. Native Windows drag events and appearance have not been inspected interactively.

## Recommendation
Verify the marker visually on Windows during final feature review.
