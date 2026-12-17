# Keep the selected nested rack target

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 027 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to edit the current device without affecting another instance or losing parameter assignments.

## Acceptance scenarios

1. A macro edit changes only the selected nested chain.
2. A deleted pad cannot receive an edit intended for a new pad.

## Functional requirements

- **FR-001** — Keep the selected nested rack target. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
