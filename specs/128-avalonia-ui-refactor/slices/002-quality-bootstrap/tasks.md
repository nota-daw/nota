# Tasks · Measure architecture debt on a pinned base

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [X] T001 [P] [US1] Add dependency controls in `tests/Nota.ArchitectureTests/Fixtures/DependencyCases.cs` for forbidden aliases, fully qualified uses, an unused project reference, a legitimate composition edge and hidden App.Services access.
- [X] T002 [P] [US1] Add SIZE and FLOW controls in `tests/Nota.ArchitectureTests/Fixtures/MetricCases.cs` for 260 + 260 partial lines, independent nested types, generic arity, 500/501 lines, scores 20/21, accessors, lambdas and local functions.
- [X] T003 [P] [US1] Add COPY controls in `tests/Nota.ArchitectureTests/Fixtures/CopyCases.cs` for 19/20 lines, same-file overlap, identical disjoint windows, literal changes and a third occurrence.
- [X] T004 [P] [US1] Cover missing inputs, widened baselines, owner changes, expiry, unused or broad exceptions and uncovered paths in `tests/Nota.ArchitectureTests/Fixtures/PolicyCases.cs`.
- [X] T005 [US1] Add ordinary versus final exit cases in `tests/Nota.ArchitectureTests/Fixtures/FinalModeCases.cs`. Include complete, unowned, mixed, retired, unverified, stale and nonempty-debt fixtures.
- [X] T006 [US1] Capture evaluated sources, defines, references and generated inputs through `tests/Nota.ArchitectureTests/CompilerInputs.targets` with an explicit test-only MSBuild invocation. Verify semantic resolution against the Release build without launching Nota.
- [X] T007 [P] [US1] Implement the project, assembly and symbol matrix in `tests/Nota.ArchitectureTests/DependencyRules.cs` and named adapters in `tests/Nota.ArchitectureTests/AllowedAdapters.json`. Reject prohibited layer crossings and track service lookups by member and count.
- [X] T008 [P] [US1] Implement the exact own-line and decision algorithms from contracts/quality.md in `tests/Nota.ArchitectureTests/TypeMetrics.cs`. Report fully qualified owners, contributing parts and source ranges.
- [X] T009 [P] [US1] Implement COPY in `tests/Nota.ArchitectureTests/CopyRule.cs` with verified token matches, ordinal comparison, owner counts and merged display ranges. Exclude generated code from source metrics.
- [X] T010 [P] [US1] Implement tracked path and decision reconciliation in `tests/Nota.ArchitectureTests/InventoryCheck.cs`. Require dispositions for removed paths, symbol mappings for moved decisions and evidence for verified entries. Permit pending entries only before final closure. Add explicit --check --final validation for missing owners, pending decisions, unreviewed paths, missing evidence, unresolved debt and invalid exceptions.
- [X] T011 [US1] Implement comparison and reduction in `tests/Nota.ArchitectureTests/BaselinePolicy.cs`. Require reviewed rename mappings, disallow growth or silent rebaselining, and support offline local checks plus CI merge-base comparison.
- [X] T012 [US1] Validate `tests/Nota.ArchitectureTests/Exceptions.json` via `tests/Nota.ArchitectureTests/ExceptionPolicy.cs`. Require rule, exact target, bound, reason, issue, reviewer and expiry or next target edit, whichever comes first. Reject expired, stale and prohibited exemptions.
- [X] T013 [US1] Connect all checks in `tests/Nota.ArchitectureTests/Program.cs`. Assert fixture diagnostic owner, location and rule, fail on checker errors and produce readable plus stable JSON results. Confirm repeated runs match.
- [X] T014 [US1] Implement report, ordinary and final validation with consistent success and failure exits in `tests/Nota.ArchitectureTests/Program.cs` per contracts/ci.md. Exercise the final-mode controls without activating final validation on the desktop tree.
- [ ] T015 [US1] Generate `tests/Nota.ArchitectureTests/Baseline.json` on the approved clean base in Bootstrap mode. Include the approved Report policy with the reviewed baseline for the next package. Keep required platform checks off until promotion. Explain differences from the planning probe in `specs/128-avalonia-ui-refactor/evidence/baseline.md`. Separate platform-dependent findings from common counts. Use the Bootstrap procedure in contracts/ci.md, pin the clean tree and compare two runs on each OS before approving the snapshot.

## Phase 2 · Review

- [ ] T016 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.

## Phase 3: Convergence

- [ ] T017 Compare the three bootstrap artifacts for `8943e3d5`, record shared findings and OS-specific deltas with checksums in `evidence/baseline.md`, and remove the one-time measurement workflow after the initial snapshot review per US1/AC1 and T015 (partial).
