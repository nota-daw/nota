<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Tasks: Redesign Nota EQ-8 and Dynamic EQ-8 (#1151)

**Input**: Design documents from `/specs/119-eq-pro-redesign/`
**Prerequisites**: `plan.md`, `spec.md`, `research.md`, `data-model.md`, `contracts/eq-parameters-and-scope.md`

## Phase 1: Setup & Shared Foundations

- [X] T001 [P] Create shared 10-shape, Vicanek zero-latency, 8-section cascade (`6..96 dB/oct + Brickwall`), and band-solo DSP library in `src/native/nota.engine/modules/devices/src/common/EqFilterBank.h` and `EqFilterBank.cpp`
- [X] T002 [P] Create pre-allocated double-buffered Overlap-Save FFT linear-phase processor in `src/native/nota.engine/modules/devices/src/common/EqLinearPhase.h` and `EqLinearPhase.cpp`
- [X] T003 [P] Extend vector filter-shape geometry (`BandPass`, `TiltShelf`, `FlatTilt`, `AllPass`) in `src/managed/Nota.App/Controls/Glyph.cs`
- [X] T004 Register new native effect source files in `src/native/nota.engine/modules/devices/CMakeLists.txt`

## Phase 2: Native DSP Engine Upgrades (US2 & US4)

- [X] T005 [US2] [US4] Extend `Eq` (`kind 0`) append-only params (`0..74`), legacy slope mapping (`0/1/2` -> `12/24/48`, `3..8` -> `6/18/36/72/96/Brick`), sidechain analyzer ring, and `latencySamples` / `isLatencyConfigurationParam` in `src/native/nota.engine/modules/devices/src/effects/eq/Eq.h`, `Eq.cpp`, and `EqParams.cpp`
- [X] T006 [US2] Implement `Zero Latency` (Vicanek SIMD fast path), `Natural Phase` (`2x` `Oversampler`), `Linear Phase` (`EqLinearPhase` + PDC), `SoloBand`, perceptual `AutoGain`, `Adaptive Q`, and `Character` in `src/native/nota.engine/modules/devices/src/effects/eq/EqDsp.cpp`
- [X] T007 [US2] [US4] Split and upgrade `DynamicEq` (`kind 13`) append-only params (`0..135`), legacy `paramsRestored` defaults, `Slope` (`93..100`), `Channel` (`101..108`), `Auto Thresh` (`109..116`), `Knee` (`117..124`), 256-pt `Pre/Post/Peak/Sidechain` analyzer (`125..133`), `Phase Mode` (`134`), and `Lookahead` (`135` + PDC) in `src/native/nota.engine/modules/devices/src/effects/dynamic_eq/DynamicEq.h`, `DynamicEq.cpp`, `DynamicEqDsp.cpp`, and `DynamicEqParams.cpp`

## Phase 3: Shared UI Dock, Pro-Q Graph & Card Bodies (US1 & US3)

- [X] T008 [US4] Update `DeviceView.IsSnapshotExcludedParam` / `IsSoundParam` for `Solo Band` and display-only analyzer/graph params in `src/managed/Nota.Application/Instruments/DeviceView.cs`
- [X] T009 [P] [US1] Build shared Ableton-style 2-row bottom band & shape dock (`8` band slots + `10` shape glyph strip + Slope + `St/M/S/L/R` + Solo + Note) in `src/managed/Nota.App/Controls/EqBottomDock.cs`
- [X] T010 [P] [US3] Build offline/message-thread `EQ Match` solver (`Sidechain` or snapshot reference -> 8-band undoable fit) in `src/managed/Nota.App/Controls/Eq8MatchHelper.cs`
- [X] T011 [US1] [US3] Upgrade shared filter math (10 shapes, slopes `6..96 + Brick`) in `EqProCore.cs`, multi-select, smart double-click, `Ctrl+drag` Q, `Shift+drag` fine, dB scale zoom (`±3..±30 dB`), Piano ruler with note snap, Spectrum Grab, and Sidechain Collision in `src/managed/Nota.App/Controls/Eq8Views.cs` and `src/managed/Nota.App/Controls/DynamicEqCurve.cs`
- [X] T012 [US1] [US3] Rebuild `Nota EQ-8` card body (`700 × 260` L + S + XL + Pop-out Window) using `EqBottomDock` and clean right-column controls in `src/managed/Nota.App/DeviceCards/Bodies/EqDeviceBody.cs`
- [X] T013 [US1] [US3] Rebuild `Nota Dynamic EQ-8` card body (`700 × 260` L + S + XL + Pop-out Window) using `EqBottomDock`, dynamics controls (`Auto Thresh`, `Timing…` popover in L / inline in XL), and external key routing in `src/managed/Nota.App/DeviceCards/Bodies/DynamicEqDeviceBody.cs`

## Phase 4: Integration, MCP, Localization & Verification (US4)

- [X] T014 [P] Add localization strings for all new controls and tooltips in `src/managed/Nota.Application/Localization/en.json`
- [X] T015 [P] Update MCP tools (`read_eq8`, `set_eq8_band`, `set_eq8`, `read_dynamic_eq`, `set_dynamic_eq_band`) in `src/managed/Nota.Mcp/Tools/DeviceTools.cs`
- [X] T016 Extend smoke tests for new param counts, 10 shapes, `6..96 dB/oct + Brickwall` slopes, Vicanek Nyquist symmetry, `Linear Phase` PDC, `Band Solo`, `Dynamic EQ-8` M/S/L/R & `Auto Thresh`, and legacy compatibility in `tests/Nota.SmokeTest/Program.cs`, `tests/Nota.SmokeTest/EqLabelTests.cs`, `tests/Nota.SmokeTest/TrackSnapshotArenaSimdTests.cs`, `tests/Nota.SmokeTest/Milestone0602Tests.cs`, and `src/native/nota.engine/modules/devices/src/SelfTests.cpp`

## Phase 5: Polish & Nota Closing Gates

- [X] T017 Unconditionally run `clang-format -i` on all modified C/C++ files under `src/native/nota.engine/`
- [X] T018 Verify strict native build (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`), `nota_header_check_nota_devices`, and full `./scripts/build.sh` (including `DesignTokenCheck`) pass green
- [X] T019 Update `CHANGELOG.md` `[Unreleased]`, `FEATURES.md`, and sibling `../nota-docs` (EN + RU `eq-8.mdx` & `dynamic-eq.mdx`, regenerated shortcuts, retaken shots, clean site build & check)
- [X] T020 Complete EQ-8 `Warm` harmonic waveshaper with ~10 Hz DC blocker and Dynamic EQ-8 `AnaSpeed` (`136`, `Slow/Med/Fast`) native parameters and self-tests
- [X] T021 Persist UTF-8 `BandText` on `Dynamic EQ-8` presets (`PresetService`), exclude display/analyzer params from A/B sound compare (`DeviceView`), fix `RackChainDeviceEngineProxy` sidechain reset, and update `RackKeyParams` & `set_dynamic_eq` / `set_eq8` MCP tools
- [X] T022 Upgrade `EQ Match` (multi-frame averaging, cross-track `Eq8MatchBank`, `Pink −4.5 dB` target, `0–200 %` `Amount`, `Balanced/Adaptive` fit, dashed ref curve preview, `SC` picker), graph `Range` handle, `Split mid / side` & `Split L / R`, and `Settings → Shortcuts` graph gestures
- [X] T023 Implement true responsive `228 px` right inspector panel for `XL` and `Pop-out` views on both `EQ-8` and `Dynamic EQ-8`
- [X] T024 Replace string-based parameter filtering with native `nota::dsp::DeviceParamFlag` (`kParamEditorView`, `kParamDisplayState`, `kParamConfig`, `kParamNoPreset`) exposed via Engine API, C ABI, `IAudioEngine`, and `DeviceView`, fix spectrum window border clipping (`NotaGraph.Window`) and `XL`/`Pop-out` band-panel reparenting, and verify with `ModularUiTest` and all native presets
