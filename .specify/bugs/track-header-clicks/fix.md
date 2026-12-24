# Bug Fix — Arrangement header double-clicks

- **Slug** track-header-clicks
- **Fixed** 2026-12-21
- **Assessment** [assessment](./assessment.md)
- **Status** applied

## Summary
Avalonia counts consecutive presses beyond two. Recognize each even left press as the end of a pair. Keep odd presses available for selection and reordering.

## Changes
| File | Change | Notes |
|---|---|---|
| ArrangementView.cs | Shared pair check | The name handles rename before the background can request Devices. |
| DetailSelectionChecks.cs | Repeat blank-space gesture | Resolve the current card after layout changes. |
| Program.cs | Remove artificial delay | Assert that the editor opens again without a Devices request. |
| CHANGELOG.md | Record #1358 | Document both targets. |
| Baseline.json | Lower limits | Share Devices handling with pinned headers. |

## Tests Added or Updated
Both headless UI scenarios now exercise two consecutive pairs in the same location.

## Local Verification
Before the fix, both repeat assertions failed. After the fix, both UI scenarios passed on macOS.

## Deviations from Assessment
The same condition occurred on Return and Master headers. Sharing the Devices handler removed duplicate branching and required lower architecture ceilings.

## Follow-ups
None planned.
