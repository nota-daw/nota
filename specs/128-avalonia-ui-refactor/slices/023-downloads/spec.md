# Keep scans and downloads scoped to their owner

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 023 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want each preference applied at the expected time and kept when I reopen the window.

## Acceptance scenarios

1. A completed scan updates the list once.
2. Closing and reopening during a download cannot duplicate callbacks.

## Functional requirements

- **FR-001** — Keep scans and downloads scoped to their owner. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011. The local cases define this change. Other packages remain outside its acceptance scope.
