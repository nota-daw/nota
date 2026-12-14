# Separate launch state from grid rendering

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 047 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to launch and inspect a slot without unintentionally switching editors.

## Acceptance scenarios

1. Launching and selecting a slot update distinct state once.
2. Empty slots and repeated detach do not duplicate polling. Repeat D1–D2.

## Functional requirements

- **FR-001** — Separate launch state from grid rendering. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare session launch and grid refresh in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011, SC-005. The local cases define this change. Other packages remain outside its acceptance scope.
