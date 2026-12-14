# Bind step edits to the active target

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 045 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want the active clip and its editor to remain synchronized.

## Acceptance scenarios

1. A resolution change preserves intended step timing.
2. An empty slot disables edits to the former pattern.

## Functional requirements

- **FR-001** — Bind step edits to the active target. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
