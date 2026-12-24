# Tasks · Keep instrument factories and bindings independent

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [x] T001 [US1] Characterize the current path in `src/managed/Nota.App/DeviceCards/InstrumentCardFactory.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. Include linked assets and callers.
- [x] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/InstrumentsTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [x] T003 [US1] Check per-kind registration and generic fallback. Start at `src/managed/Nota.App/DeviceCards/InstrumentCardFactory.cs`.
- [x] T004 [US1] Separate programmatic tab selection from body construction. Start at `src/managed/Nota.App/DeviceCards/Instruments/ConsortInstrumentCard.cs`.
- [x] T005 [US1] Replay both cases and verify all 17 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/devices.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.

## Phase 2 · Review

- [x] T006 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
