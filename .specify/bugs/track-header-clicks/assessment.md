# Bug Assessment — Arrangement header double-clicks

- **Slug** track-header-clicks
- **Created** 2026-12-21
- **Source** pasted text, tracked in #1358
- **Verdict** valid
- **Severity** medium, common editing actions can be missed without data loss.

## Report
Double-clicking free space should show Devices. Double-clicking an instrument name should rename it. Both can fail intermittently.

## Symptom
A repeated gesture can fall through to selection.

## Reproduction
1. With automatic opening off, double-click a blank header, hide Detail and immediately repeat at the same position.
2. Rename an instrument, press Enter and immediately double-click its name again.

## Suspected Code Paths
ArrangementView.cs in Nota.App checks ClickCount in HeaderName and AttachHeaderGestures. Program.cs in Nota.ModularUiTest waits 550 ms before retrying rename.

## Root Cause Hypothesis
High confidence that limiting activation to count two misses later pairs in one multi-click sequence. The exact timing of the original report is unknown.

## Proposed Remediation
Handle each complete click pair in both handlers. Exercise immediate repeats in DetailSelectionChecks.cs and Program.cs, preserve single selection and document in CHANGELOG.md.

## Risks & Considerations
Odd presses must still allow selection and drag. Keep name edits separate from device requests.

## Open Questions
Does rapid repetition reproduce both missed gestures in headless Avalonia?
