# Tasks — Prism dynamics

## Phase 1 — Setup
- [X] T001 Confirm #70, the controls in specs/151-prism-dynamics/mockup.html and the stable parameter contract in data-model.md.

## Phase 2 — Foundations
- [X] T002 Review src/native/nota.engine/modules/devices/src/effects/prism, device binding, legacy preset loading and architecture limits.
- [X] T003 [P] Capture base views with the manual's shots/scripting harness and save Release libraries for comparison.

## Phase 3 — US1 Direct editing
- [X] T004 [P] [US1] Test the pointer mapping and boundaries in tests/Nota.UnitTests, then implement the pure math in src/managed/Nota.Presentation.
- [X] T005 [P] [US1] Test and publish band input and wet peaks in the native prism module and tests/Nota.SmokeTest/Program.cs.
- [X] T006 [US1] Build the two ratio regions, readouts, solo, meters, crossovers and tabs in Nota.App/Controls and DeviceCards/Bodies. Verify against the mockup.

## Phase 4 — US2 OTT
- [X] T007 [P] [US2] Test macros and level changes in tests/Nota.SmokeTest/Program.cs. Add smoothed Input and block parameters in the native prism module.
- [X] T008 [P] [US2] Test search and add the OTT sound in Nota.Infrastructure/Persistence/FactoryPresetCatalog.cs. Verify the browser and preset menu.
- [X] T009 [US2] Bind macros, trim and clip in Nota.App/DeviceCards/Bodies/PrismDeviceBody.cs. Check the original values survive macro edits.

## Phase 5 — US3 Refinement and recall
- [X] T010 [P] [US3] Preserve the curve, times, sidechain, spectrum and mini card in Nota.App. Update Nota.Application/Localization/en.json.
- [X] T011 [P] [US3] Test positional and named preset recall in Nota.Infrastructure and project compatibility in tests/Nota.SmokeTest.

## Phase 6 — Verification
- [X] T012 [P] Extend scripts/bench/engine-bench.cpp (prism scenario added; baseline vs branch Release benchmark run still pending if needed for PR).
- [X] T013 [P] Update CHANGELOG.md, FEATURES.md and the manual with real Prism screenshots.
- [ ] T014 Run format, strict native, headers, sanitizer, clangd, scripts/build.sh, architecture and convergence checks. Inspect before and after shots.

## Dependencies and implementation strategy

Start with T001–T002. Independent work can proceed concurrently by file. For US1 pair T004 and T005, for US2 pair T007 and T008, and for US3 pair T010 and T011. Verify each story with quickstart.md and the automated tests. Keep all edits to Program.cs with one owner. Complete integration before T014.