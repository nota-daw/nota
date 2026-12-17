# Stretch notes across clips and undo reliably

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 010 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to stretch notes across clips and restore the original timing with one Undo.

## Acceptance scenarios

1. Given selected notes across clips, when stretching and cancelling, then positions, lengths and clip ownership return to their original values. Committing matches the last preview and one Undo restores the originals.
2. Normal macOS release commits. Focus loss cancels. Compare stopped and playing against the same project and machine.

## Functional requirements

- **FR-001** — Stretch notes across clips and undo reliably. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare Piano Roll note stretch in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-005, FR-007 / SC-005, SC-006. The local cases define this change. Other packages remain outside its acceptance scope.
