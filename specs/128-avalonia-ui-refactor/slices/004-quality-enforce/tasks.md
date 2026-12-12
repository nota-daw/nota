# Tasks · Enforce approved limits on all three platforms

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Extend `tests/Nota.ArchitectureTests/Fixtures/PolicyCases.cs` with strict promotion, downgrade and reduced-ceiling cases. Inspect the three reports before promotion.
- [ ] T002 [US1] Document policy, responsibility boundaries, test commands and the exception workflow in `ARCHITECTURE.md` and `AGENTS.md`. Use one authoritative rule definition and link from the other.
- [ ] T003 [US1] Promote Report to Enforce in `.github/workflows/ci.yml` and the three platform scripts only after three clean platform comparisons and all negative controls. Reject downgrade and log evidence in `specs/128-avalonia-ui-refactor/evidence/foundation.md`.

## Phase 2 · Review

- [ ] T004 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
