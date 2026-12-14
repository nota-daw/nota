# Keep shared control semantics and localization stable

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 063 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want a control to behave consistently when I encounter it in another part of Nota.

## Acceptance scenarios

1. Keyboard and pointer activation update the current choice exactly once.
2. A theme or locale change does not reset the choice. Verify design and localization checks.

## Functional requirements

- **FR-001** — Keep shared control semantics and localization stable. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
