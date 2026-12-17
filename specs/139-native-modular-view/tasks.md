# Tasks — Native Modular View logic

## Setup and foundations

- [x] T001 Confirm #1301 and capture migration scope in `specs/139-native-modular-view/spec.md`.
- [x] T002 Trace existing mutation and evaluation paths in `EngineModulation.cpp` and `EngineModulationApply.cpp`.

## US1 — Edit CV cables consistently

- [x] T003 [US1] Cover stale inputs, invalid ports and undo in `tests/Nota.SmokeTest/CvRoutingTests.cs` and `tests/Nota.ModularUiTest/GlobalCvChecks.cs`.
- [x] T004 [US1] Implement checked Math/Scope edits in `src/native/nota.engine/modules/engine/src/automation/EngineModulation.cpp`, the C ABI, and `src/managed/Nota.Engine/ModulatorCollection.Routing.cs`.
- [x] T005 [US1] Migrate Track and Global gestures in `src/managed/Nota.App/ModularView.cs`, `src/managed/Nota.App/ModularView.GlobalCv.cs`, and `src/managed/Nota.App/ModularGlobalGraph.cs`.
- [x] T006 [US1] Verify the first increment with Global routing smoke, headless Modular UI, native headers and the engine boundary check.
- [x] T007 [US1] Migrate checked parameter CV edits in `ModularView.Picker.cs` and `ModularView.GlobalCv.cs`. Read coherent routing topology in `ModularGlobalGraph.cs`.

Track and Global parameter pickers and Global reconnection use the same checked
engine operation. Both views read CV links and modulator ports from one native topology.
The Track inspector addresses live settings and deletion by stable link ID. Parameter
menus and checked edits query the same native port eligibility rules.

## US2 — Read the engine's signal

- [x] T008 [US2] Move Scope trace preparation from `Nota.Application/Instruments/ScopeTrace.cs` into a native reader using the `ModulatorCollection` capability.
- [x] T009 [US2] Back device strip previews such as `Nota.App/Controls/AuroraLfoStrip.cs` with the corresponding native evaluator and test hidden polling and Freeze.

Aurora, Twin and Sampler use the native instrument preview capability on tracks
and in racks. Auto Filter reads raw and smoothed traces. Orbit, Flanger and Phaser
read stereo traces, Chorus reads delay and detune for each voice, and Keys and
Twin Mod FX read the instrument's preview. These reads use caller-owned buffers.
Headless checks cover hidden and detached views. Playback and export comparisons
confirm that reading a preview leaves the rendered signal identical.

## US3 — Reopen and render existing patches

- [x] T010 [US3] Capture and restore typed modulation state in `Nota.Infrastructure/Persistence/ProjectService.cs` and compare legacy round trips and rendered references.

## Integration

- [x] T011 Run the full Nota validation and convergence workflow against `specs/139-native-modular-view/spec.md`.

Converged. The macOS universal build, 61 native tests, 194 managed unit tests,
desktop architecture checks (`--self-test` and `--check`), Modular UI checks,
scanner checks, and `clang-format` passed. In the smoke suite, `RenderPoolTests`
(`overloaded` late-block threshold) failed on this host both in the full run and
isolated `--perf` run (no render-pool code was modified). The strict `dev`,
`dev-cpp`, `dev-asan` and `release` presets stopped in Custom Device on
existing compiler diagnostics.

T003–T006 are the first independently verifiable increment. T007 and T008 can proceed
independently afterwards. T010 and T011 integrate the completed stories.
