# Keep linked clip movement consistent

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 009 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to know where a group will land before releasing the pointer.

## Acceptance scenarios

1. Given a group move, when a required destination is out of range or incompatible, then the entire vertical shift is zero. A valid shift matches the preview.
2. Given linked partners, when moving, then the linked partners that stay on their tracks do not constrain the shift. Copying checks their destinations and rejects group rows.
3. Normal macOS release commits. Focus loss cancels. Compare stopped and playing against the same project and machine.

## Functional requirements

- **FR-001** — Keep linked clip movement consistent. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare Arrangement group move and copy in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 3 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-005, FR-007 / SC-005, SC-006. The local cases define this change. Other packages remain outside its acceptance scope.
