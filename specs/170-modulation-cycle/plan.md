# Implementation Plan: Modulation foundation and cycle modulators

**Branch**: `feat/170-modulation-cycle` | **Date**: 2027-01-01 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/170-modulation-cycle/spec.md`

## Summary

A CV cable gets two new kinds of target, a modulator's field and another cable's depth, and a response curve. Cables on one target are compiled into one group whose changes are summed. Every modulator is worked out once per 64-sample control step from values of the step before, so a loop needs no special case. LFO, Random and Steps share one cycle (rate, phase, retrigger, limits), and Random and Steps are two new modulator kinds.

## Technical Context

**Language/Version**: C++20 (engine, C ABI), C# / .NET 10 (wrapper, persistence, Avalonia UI)

**Primary Dependencies**: none new

**Storage**: project format v43: cable ids and curves, cycle settings, shape, steps and wavetables (as `samples/` files, like Nota Aurora)

**Audio-Thread Impact**: no allocation, lock or I/O. Scalars are relaxed atomics. Shapes, steps, warps, curves and wavetables are immutable data in the published graph snapshot (AR-5). Running state is allocated when a modulator or cable is made and shared by its snapshots, as the Scope history is.

**Testing**: Catch2 (`tests/engine_cpp`), `Nota.SmokeTest`, `Nota.UnitTests` (migration, units), `Nota.ModularUiTest` (headless UI)

**Target Platform**: macOS, Windows, Linux

**Performance Goals**: SC-004: no measurable cost without the new features; 64 modulators and 128 cables play at a 64-sample buffer

**Constraints**: older projects export the same within −120 dBFS; two exports are identical

**Scale/Scope**: up to 16 warps, 64 shape points, 32 curve points and 32 steps

## Constitution Check

| Principle | Status |
|---|---|
| 0 Issue first | [nota-daw/nota#1539](https://github.com/nota-daw/nota/issues/1539), #1249, #1250 |
| I Real-time safety | Pass: see Audio-Thread Impact |
| II Boundary | Pass: additions to `nota_engine.h` only; P/Invoke in `Nota.Engine/Interop` |
| III Licensing | Pass: SPDX on new files, no dependency |
| IV Verification | Smoke test extended |
| V One logical change | One pull request, one commit per layer. The foundation alone would raise the format version twice and ship cables that few sources need |
| VI Docs | CHANGELOG, FEATURES.md, the manual |
| VII Spec first | Mockup and spec agreed |
| IX Readability | New code in files of its own under 400 lines; `EngineModulation.cpp` does not grow past 1,000 |

Re-checked after design: no violations.

## Order with #1607

Automation in Modular is in progress elsewhere and not committed. This branch starts from `develop` and:

- leaves every existing field, kind and enum number as it is and appends; the new fields start at 19;
- leaves `AutomationTarget` 8 and `MixKind` 11 to #1607's meaning: `MixKind::ModulatorParam` here has the same number and the same address (modulator id, field);
- keeps a modulator's own value apart from its value now, so a lane can set the first while cables move around it.

Whoever lands second takes the next format version and moves automated rates onto the cycle clock described in [research.md](research.md) § 3.

## Project Structure

```text
src/native/nota.engine/modules/
├── engine/src/automation/
│   ├── ModFields.{h,cpp}            # what can be modulated, and its range
│   ├── ModCycle.{h,cpp}             # clock, random, steps, limits
│   ├── ModShape.{h,cpp}             # LFO shapes, warps, wavetable frame
│   ├── CvCurve.h                    # response curves
│   ├── Modulation.{h,cpp}           # kinds and fields, running state
│   ├── EngineModulationTick.cpp     # one control step
│   ├── EngineModulationShape.cpp    # replace, shape, curve, table, live reads
│   └── EngineModulation*.cpp        # new target kinds, summing
├── engine/src/render/RenderRoutingPlan.*   # cables grouped by target
└── c_abi/                           # contracts/c-abi.md
src/managed/
├── Nota.Engine/                     # ModulatorCollection.Cycle.cs, Interop
├── Nota.Application/Modulation/     # units and rates
├── Nota.Infrastructure/Persistence/ # v43
└── Nota.App/                        # ModularView.Cycle/.Cable/.Targets, ModulatorShapeWindow
tests/                               # engine_cpp, SmokeTest, UnitTests, ModularUiTest
```

**Structure Decision**: extend the existing modulation files; new behaviour goes to the new files above.
