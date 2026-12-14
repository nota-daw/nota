# Run managed checks without starting the DAW

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 001 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P1

Make the local runner useful before adding policy enforcement.

## Acceptance scenarios

1. An xUnit test for a pure rule runs by name through `dotnet test` with no window or engine. Failure and empty selection return nonzero.
2. The registry reconciles the 511 historical paths with the current tree. Each mixed file can record several decisions.
3. A clean Release solution build produces two separate test executables. The architecture entry point rejects unavailable inputs until its checker lands.

## Functional requirements

- **FR-001** — Run managed checks without starting the DAW. Verify the named positive and negative controls independently.
- **FR-002** — Only verification tooling and its documentation are in scope. Keep existing smoke and platform checks running.

## Success criteria

- **SC-001** — Each of the 3 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Execution produces auditable exit codes and verifies both successful and rejected inputs without changing the shipping runtime.

Parent traceability only · FR-006, FR-008, FR-011 / SC-006, SC-007, SC-010. The local cases define this change. Other packages remain outside its acceptance scope.
