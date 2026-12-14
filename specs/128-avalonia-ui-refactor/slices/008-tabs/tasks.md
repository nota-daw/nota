# Tasks · Share tab selection between Ceiling and Auto Filter

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [P] [US1] Write T1–T2 in `tests/Nota.UnitTests/Devices/DeviceTabsTests.cs` with per-instance selection, initial defaults, repeated selection, callback order, highlight and unchanged parameters.
- [ ] T002 [P] [US1] Capture Ceiling and Auto Filter behavior under all four themes, including extra controls, refresh registration and tab pointer behavior in `specs/128-avalonia-ui-refactor/evidence/tabs.md`.
- [ ] T003 [US1] Implement a small independent selection owner in `src/managed/Nota.Presentation/Devices/DeviceTabs.cs`. “Selection updates highlight, content and extras together.” Keep actual content factories in App.
- [ ] T004 [US1] Add `src/managed/Nota.App/DeviceCards/DeviceTabFrame.cs` using existing theme tokens and device-specific callbacks. “Destroying a card releases its handlers.” Preserve DeviceCardContext lifetime.
- [ ] T005 [P] [US1] Replace only the local TabFrame in `src/managed/Nota.App/DeviceCards/Bodies/CeilingDeviceBody.cs`. Check Level, Reduction and Loudness and their extra controls.
- [ ] T006 [P] [US1] Replace only the local TabFrame in `src/managed/Nota.App/DeviceCards/Bodies/AutoFilterDeviceBody.cs`. Check Filter, Envelope and LFO. Keep its panel updates in their original order.
- [ ] T007 [US1] Compare T1–T2 before and after for each theme, including rebuild and parameter edits. Record results in `specs/128-avalonia-ui-refactor/evidence/tabs.md`. Check the original COPY occurrences have disappeared.

## Phase 2 · Review

- [ ] T008 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
