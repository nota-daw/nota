<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Verification: Missing template media

- **Slug**: template-missing-media
- **Tested**: 2026-12-17
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: verified

## Summary
Cancellation leaves track count unchanged. Continuing preserves available content and one undo removes the whole insertion.

## Checks Performed
Linux Release build, 45 template checks, 575 Browser checks, 156 unit tests, engine boundary and desktop architecture passed. Headless Avalonia showed a 60-file list with both actions visible under all four themes.

## Output Excerpts
- [PASS] templates: missing vocal leaves sampler and MIDI Session content intact
- [PASS] templates: returning originals restores saved media content=True
- Architecture: 1832 keys, 0 above candidate limits

## Residual Risks
Interactive Windows drag and drop remains unverified. Missing embedded files and changed hashes still block insertion.

## Recommendation
Include both confirmation choices in the Windows acceptance pass.
