# Tasks · Run managed checks without starting the DAW

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [X] T001 [US1] Record base SHA, SDK, representative project, desktop settings and results of the existing baseline checks available before package 001 from `specs/128-avalonia-ui-refactor/quickstart.md` in `specs/128-avalonia-ui-refactor/evidence/baseline.md`. Use isolated profile data and project copies.
- [X] T002 [P] [US1] Create `tests/Nota.UnitTests/Nota.UnitTests.csproj` and `tests/Nota.UnitTests/PianoRowMapTests.cs` as a .NET 10 xUnit project referencing Application and Presentation. Provide named discovery, case counts, nonzero failure and empty-suite exits. Prove the runner with a real pure rule.
- [X] T003 [P] [US1] Create `tests/Nota.ArchitectureTests/Nota.ArchitectureTests.csproj` and `tests/Nota.ArchitectureTests/Program.cs` with SDK-only compiler references, deterministic diagnostics and --self-test / --check dispatch. Reject unsupported arguments and unavailable inputs.
- [X] T004 [P] [US1] Seed one live registry per area named after the area key with a .tsv extension in `tests/Nota.ArchitectureTests/Inventory/` from `specs/128-avalonia-ui-refactor/inventory.tsv`. Record every path, split mixed symbols by decision and mark each unreviewed. Reconcile new, retired and moved paths against the selected base.
- [X] T005 [US1] Add both runners to `Nota.sln`, build Release and verify independent execution of the runners from the repository root. Keep them outside the shipped application.
- [X] T006 [US1] Exercise valid, failing and empty selections with `dotnet test tests/Nota.UnitTests` and invalid arguments in `tests/Nota.ArchitectureTests/Program.cs`. Record exit codes.

## Phase 2 · Review

- [X] T007 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
