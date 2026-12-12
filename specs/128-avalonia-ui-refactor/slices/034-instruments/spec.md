# Keep instrument factories and bindings independent

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 034 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to edit the current device without affecting another instance or losing parameter assignments.

## Acceptance scenarios

1. Known instrument kinds retain their editors and stored choices.
2. Fallback controls retain valid parameter identities after rebuild.

## Functional requirements

- **FR-001** — Keep instrument factories and bindings independent. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
