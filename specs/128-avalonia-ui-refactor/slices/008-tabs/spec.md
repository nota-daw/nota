# Share tab selection between Ceiling and Auto Filter

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 008 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want to inspect another page without changing the sound.

## Acceptance scenarios

1. Given both devices, when one changes pages, then exactly one tab in that card is highlighted, its content and extra controls agree, and the other card is unchanged.
2. Given adjusted parameters, when switching pages, then the values persist and navigation creates no parameter edits.

## Functional requirements

- **FR-001** — Share tab selection between Ceiling and Auto Filter. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-004 / SC-004. The local cases define this change. Other packages remain outside its acceptance scope.
