# Tasks · Keep Twin controls bound to the intended parameter

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Characterize the current path in `src/managed/Nota.App/DeviceCards/Instruments/TwinInstrumentCard.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. Include linked assets and callers.
- [ ] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/TwinTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [ ] T003 [US1] Separate reusable section construction and device-specific parameter callbacks. Compare Build score before and after. Start at `src/managed/Nota.App/DeviceCards/Instruments/TwinInstrumentCard.cs`.
- [ ] T004 [US1] Replay both cases and verify all 1 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.

## Phase 2 · Review

- [ ] T005 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
