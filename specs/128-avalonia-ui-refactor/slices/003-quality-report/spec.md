# Compare candidate findings against trusted history

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 003 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P1

Predict CI outcomes from trusted revisions before switching to required enforcement.

## Acceptance scenarios

1. PR, push, manual and local references resolve to the expected commits even with shallow history. Invalid bases fail closed.
2. Report shows a controlled new metric finding without blocking solely on that delta. Missing inputs, checker failures and unapproved growth remain blocking.

## Functional requirements

- **FR-001** — Compare candidate findings against trusted history. Verify the named positive and negative controls independently.
- **FR-002** — Only verification tooling and its documentation are in scope. Keep existing smoke and platform checks running.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Execution produces auditable exit codes and verifies both successful and rejected inputs without changing the shipping runtime.

Parent traceability only · FR-011, FR-012 / SC-010, SC-011. The local cases define this change. Other packages remain outside its acceptance scope.
