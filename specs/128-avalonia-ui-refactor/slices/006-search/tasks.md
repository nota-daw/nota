# Tasks · Publish only the current sample search

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Inject a controllable fake of `src/managed/Nota.Application/Ports/ISampleIndex.cs` in `tests/Nota.UnitTests/Browser/ControlledSampleIndex.cs` using the existing BrowserViewModel constructor. Signal start and release per path with bounded waits and cleanup. Do not add a production query wrapper.
- [ ] T002 [P] [US1] Create controlled completion tests for B1–B4 in `tests/Nota.UnitTests/Browser/SimilarSearchTests.cs`. Include superseded empty and failed results, disposal, current failure and independent folder navigation.
- [ ] T003 [US1] Trace existing ShowSimilarAsync, ClearSimilar and status publication from `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs` and `src/managed/Nota.App/BrowserView.cs` in `specs/128-avalonia-ui-refactor/evidence/browser.md`. Record whether the suspected race reproduces.
- [ ] T004 [US1] Exercise B4 with both late success and late failure in `tests/Nota.UnitTests/Browser/SimilarSearchTests.cs`. Include failed reveal and unrelated folder listing controls.
- [ ] T005 [US1] If confirmed, fix stale publication in `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs` and `src/managed/Nota.App/BrowserView.cs` with the failing regression test in a separate commit. Otherwise record the passing baseline and skip the correction.
- [ ] T006 [US1] Extract `src/managed/Nota.Presentation/Browser/SimilarSearchState.cs`. “Clear, replacement and disposal invalidate pending generations before any early return.” “Folder listing has an independent generation.” Keep current empty-result feedback. Characterize active errors first. Handle a confirmed failure according to the separate defect policy. Invalidate on ApplySampleTree and successful RevealSample before clearing state. Failed reveal and independent folder listing must not cancel the current generation.
- [ ] T007 [US1] Publish one result on the UI thread through `src/managed/Nota.App/BrowserView.cs`. Remove stale count-based status updates and retain batch updates and folder restoration in `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`.
- [ ] T008 [US1] Run B1–B4 per contracts/workflows.md. Record model-only first clear, visible-chip clear, disposal, failure and desktop results in `specs/128-avalonia-ui-refactor/evidence/browser.md`.

## Phase 2 · Review

- [ ] T009 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
