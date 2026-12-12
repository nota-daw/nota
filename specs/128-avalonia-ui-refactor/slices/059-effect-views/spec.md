# Keep effect visualizers isolated

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 059 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want a control to behave consistently when I encounter it in another part of Nota.

## Acceptance scenarios

1. Changing one device updates only its own visualizer.
2. Removing a device stops its visual updates.

## Functional requirements

- **FR-001** — Keep effect visualizers isolated. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare effect redraw while switching cards in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011, SC-005. The local cases define this change. Other packages remain outside its acceptance scope.
