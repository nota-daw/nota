# Tasks · Compare candidate findings against trusted history

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Create disposable Git histories for each context, missing references and downgrade attempts in `tests/Nota.ArchitectureTests/Fixtures/ReferenceCases.cs`.
- [ ] T002 [US1] Implement the reference resolver in `tests/Nota.ArchitectureTests/ReferenceResolver.cs` and reject fallback to the candidate snapshot.
- [ ] T003 [US1] Wire both runners after solution build and before smoke in `scripts/build.macos.sh`, `scripts/build-linux.sh` and `scripts/build-win.ps1`. Retain existing platform checks and propagate failures.
- [ ] T004 [US1] Activate the approved Report policy in `.github/workflows/ci.yml` per contracts/ci.md for PR, push and manual runs. Test all reference-selection failures, shallow history and offline local checks. Preserve read-only permissions.
- [ ] T005 [US1] Collect three OS reports for controlled and clean comparisons in `specs/128-avalonia-ui-refactor/evidence/report.md`. Confirm existing smoke execution.

## Phase 2 · Review

- [ ] T006 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
