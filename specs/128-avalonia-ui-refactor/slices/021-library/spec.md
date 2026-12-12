# Preserve browser library filters and expansion

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 021 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want the displayed library to follow my latest selection.

## Acceptance scenarios

1. Reindex preserves expansion and eligible filters.
2. Rebuild and successful reveal invalidate stale results. Re-run B1–B4.

## Functional requirements

- **FR-001** — Preserve browser library filters and expansion. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
