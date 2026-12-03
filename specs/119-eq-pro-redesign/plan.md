<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation Plan: Redesign Nota EQ-8 and Dynamic EQ-8

**Branch**: `feat/1151-eq-redesign` | **Date**: 2026-12-01 | **Spec**: [spec.md](spec.md)

[Approved issue #1151](https://github.com/nota-daw/nota/issues/1151) · [Research](research.md) · [Data Model](data-model.md) · [Contracts](contracts/eq-parameters-and-scope.md)

## Summary

Upgrade both `Nota EQ-8` (`kind 0`, pure EQ) and `Nota Dynamic EQ-8` (`kind 13`, dynamic EQ) onto a shared Pro-Q-class DSP filter bank (`EqFilterBank`, Vicanek matched zero-latency biquads, 10 filter shapes, slopes `6..96 dB/oct + Brickwall`, 2x `Oversampler` Natural Phase, `EqLinearPhase` FFT convolution with PDC for `EQ-8`, `St/M/S/L/R` routing and `Auto Threshold` for `Dynamic EQ-8`) and a shared Ableton-inspired bottom band/shape dock + Pro-Q interactive graph UI (`700 × 260` L card, `S`, `XL`, and `DeviceWindow`) following `DESIGN.md`.

## Nota: Read Before Planning

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): AR-4, AR-5, AR-6 (no alloc/lock/I/O on audio thread), AR-7 (pure C ABI), strict `PUBLIC include/` vs `PRIVATE src/` isolation, split `> 400`-line devices, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `clang-format -i` on all native files.
- **UI work** → [`DESIGN.md`](../../DESIGN.md) and `nota-design` skill: Studio palette, `Glyph.cs` geometry only, Geist tabular figures, `Loc.T` localization keys, `DesignTokenCheck`.
- **Devices** → `nota-instrument` skill: shared controls via `DeviceCardKit`, `CardLayout`, `ValueEntry`, `MidiLearn`.

## Technical Context

**Language/Version**: C++20 (`nota_devices`, `nota_dsp`, `nota_math`), C# / .NET 10 + Avalonia (`Nota.App`, `Nota.Application`, `Nota.Mcp`, `Nota.SmokeTest`)
**Primary Dependencies**: Existing `nota::dsp::BiquadCascade`, `nota::dsp::Oversampler`, `nota::dsp::SpectrumAnalyzer`, `nota::math::RealFft` / `Windowing`; zero new external dependencies.
**Storage**: Append-only parameters (`EQ-8` 0..74, `Dynamic EQ-8` 0..135) + existing `NEQ1` band text state (`ISlotAnnotationDevice` in `Eq`, optionally shared).
**Audio-Thread Impact**: All FIR buffers, oversampler stages, sidechain spectrum rings, and delay lines for lookahead/linear-phase are pre-allocated in `setSampleRate` / `ensureBlockCapacity` (AR-6). `PhaseMode`, `LinPhaseQuality`, and `Lookahead` report latency via `latencySamples()` and `isLatencyConfigurationParam()` so engine PDC updates safely.
**Testing**: `tests/Nota.SmokeTest` (`Program.cs`, `EqAnalyzerTests.cs`, `EqLabelTests.cs`, `FilterGlideTests.cs`, `DeviceXlTests.cs`, `DesignTokenCheck`) + `cmake --build` (`test_headers_compile` + strict warnings).
**Target Platform**: macOS, Linux, Windows (SIMD NEON / SSE2 / scalar paths preserved).
**Performance Goals**: Zero extra CPU over current `EQ-8` in steady-state `Zero Latency` Stereo mode (preserves `runFlatStereoChain` SIMD fast path); 60 Hz UI repaint without GC spikes.
**Constraints**: `L` card stays `700 × 260`; zero breakage for legacy 64-param `EQ-8` and 93-param `Dynamic EQ-8` sessions/presets.

## Constitution Check

- **0. Approved Issue First**: Issue `#1151` exists on `nota-daw/nota` and has `approved` label. PASS.
- **I. Real-Time Audio Safety**: Double-buffered FIR updates, pre-sized lookahead/analyzer rings, lock-free `scopeRead` snapshots (`mx_` used only on message-thread FFT analysis). PASS.
- **II. Boundary Discipline**: No changes needed to JUCE; existing pure C ABI (`nota_device_*`, `nota_eq_*`) carries all params, sidechain, PDC, annotations, and extended `scopeRead`. PASS.
- **III. Licensing Hygiene**: AGPL-3.0-only SPDX headers on all new files; zero new dependencies. PASS.
- **IV & VI & IX**: `clang-format -i`, strict builds, smoke tests, `DesignTokenCheck`, `en.json`, MCP tools, `CHANGELOG.md` / `FEATURES.md` / `nota-docs` covered in final tasks. PASS.

## Project Structure

### Documentation (this feature)

```text
specs/119-eq-pro-redesign/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── checklists/requirements.md
├── contracts/eq-parameters-and-scope.md
└── tasks.md
```

### Source Code (files touched / created)

```text
src/native/nota.engine/modules/devices/
├── CMakeLists.txt
└── src/effects/
    ├── common/
    │   ├── EqFilterBank.h / EqFilterBank.cpp
    │   └── EqLinearPhase.h / EqLinearPhase.cpp
    ├── eq/
    │   ├── Eq.h / Eq.cpp / EqDsp.cpp / EqParams.cpp
    └── dynamic_eq/
        ├── DynamicEq.h / DynamicEq.cpp / DynamicEqDsp.cpp / DynamicEqParams.cpp

src/managed/
├── Nota.App/
│   ├── Controls/Glyph.cs
│   ├── Controls/Eq8Views.cs           # Eq8 math + Eq8Curve (shared graph helpers)
│   ├── Controls/DynamicEqCurve.cs     # DynamicEqCurve (reusing shared math/graph helpers)
│   ├── Controls/EqBottomDock.cs       # Shared Ableton-style 8-band + 10-shape dock
│   ├── Controls/Eq8MatchHelper.cs     # EQ Match curve solver (message thread)
│   └── DeviceCards/Bodies/
│       ├── EqDeviceBody.cs            # 700×260 L + S + XL/Popout
│       └── DynamicEqDeviceBody.cs     # 700×260 L + S + XL/Popout
├── Nota.Application/
│   ├── Instruments/DeviceView.cs      # Snapshot exclusion for Solo Band / display params
│   ├── Controllers/DevicePages.json
│   └── Localization/en.json
└── Nota.Mcp/Tools/DeviceTools.cs     # Updated read/set EQ-8 & Dynamic EQ-8 descriptions/mappings

tests/Nota.SmokeTest/
├── Program.cs                         # Updated param counts + new DSP/LinearPhase/Solo/M-S checks
├── EqLabelTests.cs
├── EqAnalyzerTests.cs
├── FilterGlideTests.cs
└── LocalizationAllowList.txt
```

## Complexity Tracking

No constitution violations; splitting `DynamicEq` into `.h/.cpp/Dsp.cpp/Params.cpp` and factoring shared filter math into `EqFilterBank` keeps every native file well under the 400-line guideline.
