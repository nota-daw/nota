# Preserve global graph routes and hidden polling

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 049 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P3

I want the graph to show my current connections without polling hidden views.

## Acceptance scenarios

1. A legal connection survives local and global view changes.
2. An invalid edge is rejected and hidden graphs stop redundant polling.

## Functional requirements

- **FR-001** — Preserve global graph routes and hidden polling. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test. Compare local and global graphs with scopes shown and hidden in matched stopped and playing runs before accepting the change.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-006–012 / SC-006–011, SC-005. The local cases define this change. Other packages remain outside its acceptance scope.
