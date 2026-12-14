# Enforce approved limits on all three platforms

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 004 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P1

Prevent unapproved increases while allowing legacy classes to shrink.

## Acceptance scenarios

1. The same unapproved increase that produced a report now blocks. A reduction must lower the stored limit.
2. Shared policy and agent instructions agree. Clean runs pass on each OS. A downgrade fails.

## Functional requirements

- **FR-001** — Enforce approved limits on all three platforms. Verify the named positive and negative controls independently.
- **FR-002** — Only verification tooling and its documentation are in scope. Keep existing smoke and platform checks running.

## Success criteria

- **SC-001** — Each of the 2 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Execution produces auditable exit codes and verifies both successful and rejected inputs without changing the shipping runtime.

Parent traceability only · FR-011, FR-012 / SC-010, SC-011. The local cases define this change. Other packages remain outside its acceptance scope.
