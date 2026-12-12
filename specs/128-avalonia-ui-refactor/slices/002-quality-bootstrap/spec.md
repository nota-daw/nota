# Measure architecture debt on a pinned base

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 002 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P1

Distinguish existing findings from changes without changing application behavior.

## Acceptance scenarios

1. A clean reference produces identical sorted findings twice on each platform. Separate common and conditional results.
2. DEP, SIZE, FLOW and COPY reject only the intended negative examples with correct owner and location. Scope exceptions to one target.
3. Normal checks permit registered pending entries. Final checks reject pending, missing owner, missing evidence, temporary debt or expired exception. Complete fixtures pass both.

## Functional requirements

- **FR-001** — Measure architecture debt on a pinned base. Verify the named positive and negative controls independently.
- **FR-002** — Only verification tooling and its documentation are in scope. Keep existing smoke and platform checks running.

## Success criteria

- **SC-001** — Each of the 3 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Execution produces auditable exit codes and verifies both successful and rejected inputs without changing the shipping runtime.

Parent traceability only · FR-008, FR-011, FR-012 / SC-007, SC-010, SC-011. The local cases define this change. Other packages remain outside its acceptance scope.
