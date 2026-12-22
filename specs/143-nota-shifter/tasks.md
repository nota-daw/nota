# Tasks · Nota Shifter

## Phase 1 · Setup
- [x] T001 Confirm #1376, device ID and panel contract in contracts/panel.md.

## Phase 2 · Foundation
- [x] T002 Add tests/Nota.SmokeTest/ShifterTests.cs and wire Program.cs.
- [x] T003 Define devices/src/effects/shifter/ShifterParams.h and register in devices/src/Registration.cpp.

## Phase 3 · US1
- [x] T004 [US1] Implement devices/src/effects/shifter/Shifter.cpp and share common/AllpassHilbert.h.
- [x] T005 [US1] Add catalog and controller entries in Nota.Application and presets in Nota.Infrastructure/Persistence/FactoryPresetCatalog.cs.

## Phase 4 · US2
- [x] T006 [US2] Implement delay, modulation, stereo preview and envelope in Shifter.cpp and ShifterLfo.h.

## Phase 5 · US3
- [x] T007 [US3] Carry bend through dsp/MidiTypes.h and engine/src/render to Shifter.cpp and verify MIDI.
- [x] T008 [US3] Bind all controls in Nota.App/DeviceCards/Bodies/ShifterDeviceBody.cs and check both panel states.

## Phase 6 · Verification
- [x] T009 Update CHANGELOG.md, FEATURES.md and user manual.
- [x] T010 Format native changes, check strict builds, scripts/build.sh, architecture and convergence.

Native paths start at src/native/nota.engine/modules, managed at src/managed.
T002 precedes audio work. T005 and T006 can follow registration independently.
T008 depends on T005 through T007. Verify all stories after integration.

## Phase 7 · Panel usability
- [x] T011 [US4] Exercise mode, source and inactive gestures in tests/Nota.ModularUiTest.
- [x] T012 [US4] Refresh header, S knobs, value sizes, modulation and mode guidance in ShifterDeviceBody.cs.
- [x] T013 [US4] Gate inactive controls and ShifterWave gestures without changing parameter storage.
- [x] T014 [US4] Check headless cards, smoke, documentation and captures against SC-004.

## Phase 8: Convergence

- [ ] T015 CRITICAL Recheck all strict native configurations once existing signedness diagnostics in Sf2Inspect.cpp and CustomDeviceCore.cpp are resolved per Constitution IX and T010 (partial)
