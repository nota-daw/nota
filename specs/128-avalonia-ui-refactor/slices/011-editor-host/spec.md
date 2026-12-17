# Transfer editor ownership between hosts

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 011 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to move editors between windows without losing my selection.

## Acceptance scenarios

1. Docking retains the selected editor and its target.
2. Closing a detached host leaves the application services alive. Repeat D1–D6.

## Functional requirements

- **FR-001** — Transfer editor ownership between hosts. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
