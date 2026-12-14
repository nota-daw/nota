# Separate effect layouts from parameter refresh

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 037 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to edit the current device without affecting another instance or losing parameter assignments.

## Acceptance scenarios

1. Each effect keeps its parameter order and display units.
2. Switching effects releases the previous refresh list. Repeat T1–T2.

## Functional requirements

- **FR-001** — Separate effect layouts from parameter refresh. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
