<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Assessment: Jump to after scene edits

- **Slug**: session-jump-scene
- **Created**: 2026-12-20
- **Source**: https://github.com/nota-daw/nota/issues/679
- **Verdict**: valid
- **Severity**: medium

## Report

Editing rows can redirect a clip to a different scene.

## Symptom

Jump should keep its destination or turn off if the destination disappears.

## Reproduction

Point a clip at scene three, insert and duplicate rows above it, move the target, then delete it.

## Suspected Code Paths

EngineSession.cpp and EngineSessionScenes.cpp call remapLandingScenes in EngineSessionSlots.cpp, declared in SessionOps.h.

## Root Cause Hypothesis

Row edits remap landing rules but leave the shared Jump index unchanged. Confidence is high.

## Proposed Remediation

Extend the existing row mapping to both Follow actions. Exercise each edit in TakeLandedFollowTests.cs.

## Risks & Considerations

Preserve the other action, its weights and landing rules when removing a destination.

## Open Questions

None.
