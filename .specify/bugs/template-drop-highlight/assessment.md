<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Assessment: Track template drag suggests replacement

- **Slug**: template-drop-highlight
- **Created**: 2026-12-17
- **Source**: pasted text, #1290
- **Verdict**: valid
- **Severity**: low

## Report
Dragging a template over the arrangement highlights existing tracks.

## Symptom
The wash and header ring suggest replacement.

## Reproduction
Drag a saved template over a populated arrangement. The hovered row lights up although the drop adds tracks after it.

## Suspected Code Paths
ArrangementView.OnLaneDragOver, SetDropTrack, LaneControl.Render and TemplateRestore.Position.

## Root Cause Hypothesis
Every accepted Browser drag sets a row target. Template placement uses a gap instead.

## Proposed Remediation
Show the actual insertion boundary across the header and lanes. Preserve drop placement.
- **Files likely to change**: ArrangementView.cs, ArrangementView.LaneControl.cs and a feedback helper.
- **Tests to add or update**: modular UI checks for normal rows, groups, empty space and clearing feedback.

## Risks & Considerations
Preserve other Browser drags, track reordering and folded group geometry.

## Open Questions
None.
