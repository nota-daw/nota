<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Fix: Jump to after scene edits

- **Slug**: session-jump-scene
- **Fixed**: 2026-12-20
- **Assessment**: [assessment](assessment.md)
- **Status**: applied

## Summary

Apply the existing scene map to the shared Jump destination once per clip. Clear only Jump actions when their target is removed.

## Changes

| Session source | Change |
| --- | --- |
| EngineSessionSlots.cpp | Map destinations on the cloned slots |
| SessionOps.h, EngineSession.cpp and EngineSessionScenes.cpp | Rename the helper at declaration and all row edits |

## Tests Added or Updated

TakeLandedFollowTests.cs checks insert, duplication, playback, move and deletion with Jump in either action.

## Local Verification

The initial regression checks failed on 04980ec35. The extended smoke suite passed with `--take-landed` on macOS arm64.

## Deviations from Assessment

None.

## Follow-ups

Check other platforms in CI.
