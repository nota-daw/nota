# Implementation Plan — Nota Sampler slicing, stretch and modulation

**Issue** [#1210](https://github.com/nota-daw/nota/issues/1210) · **Branch** `feat/sampler-slicing-stretch`

## Summary

Extend Nota Sampler (`kind 1`) across Phase 1 (non-destructive slicing, `Stretch`/`Sync`, MIDI clip generation, persistence) and Phase 2 (`Thru` policy, `Fade In`/`Fade Out`, `Slice Loop`, configurable `VoiceLimit`, Warp modes with `Complex Pro` formants, Warp Markers & clip import, `Slice to Drum Rack`, and LFO / Pitch Env / Filter Drive / Stereo Spread / Pan Random modulation) while keeping `SLC1` / `30`-param backward compatibility and the `700 × 260` `DeviceCardKit` card.

## Technical Context

**Language/Version**: C++20 (`src/native/nota.engine`), C# / .NET 10 / Avalonia (`src/managed/*`)
**Primary Dependencies**: Existing `signalsmith-stretch` + `signalsmith-linear` (no new dependencies)
**Audio-Thread Impact**: All `SignalsmithStretch` window configurations (`configure` / `presetDefault`) happen off the audio thread (`publishProgram` / `setSampleRate`). Per-voice LFO, Pitch Envelope, Filter Drive, Spread, Pan Random, Slice Fades, and Warp Marker piecewise-linear lookup use fixed-size preallocated structs/arrays inside `Sampler` with zero locks, zero heap allocation, and zero I/O in `render()` (`AR-6`).
**Testing**: `Nota.SmokeTest` (`--sampler-slicing`, `--sampler-perf`, `--shortcuts`, `--palette`, `--localization`, full `scripts/build.sh`), strict native builds (`dev`, `dev-cpp`, `dev-asan`, `release`), `test_headers_compile`, `clangd`, `clang-format`.

## Constitution Check

- Approved issue `#1210` confirmed (`approved` label + Phase 2 scope approved).
- Every new source file carries the AGPL-3.0-only SPDX two-line header.
- Zero new third-party dependencies.
- `Sampler` `.cpp` files stay `< 400` lines each (`Sampler.cpp`, `SamplerParams.cpp`, `SamplerVoices.cpp`, `SamplerStretch.cpp`, `SamplerProgram.cpp`, `SamplerState.cpp`).
- Appended `Sampler::Param` indices (`30..43`) preserve `0..29` semantics and legacy preset/project compatibility.

## Implementation

### Phase 1 (Completed)
- `SamplerProgram` (`SLC1`), bounded region slicing, `Repitch`/`Stretch`/`Sync`, `SamplerSlicePanel` + `SamplerSliceWave` + `SamplerWaveView` scroll-zoom, project/preset/rack persistence, and smoke tests.

### Phase 2 (Planned)
1. **Foundation (`SLC2` + Parameter/DSP Split)**:
   - Extract `SamplerParams.cpp` (keep every file `< 400` lines).
   - Upgrade `SamplerProgram` (`SamplerProgram.h`/`.cpp` + `SamplerSliceProgram.cs`) with `SLC2` encoding/decoding (preserving `SLC1` and shorter `30`-float parameter arrays), adding `SamplerSlicePolicy` (`Trigger`/`Gate`/`Thru`), `voiceLimit`, `fadeInSec`, `fadeOutSec`, `sliceLoop`, `warpMode`, `formantShift`, and `warpMarkers`.
   - Append `Sampler::Param` indices `30..43` (`lforate`, `lfosync`, `lfoshape`, `lforetrig`, `lfopitch`, `lfocutoff`, `lfovol`, `lfopan`, `penvatt`, `penvdec`, `penvamt`, `filterdrive`, `spread`, `panrandom`) and update `SamplerModel.cs` + `DevicePages.json`.
2. **US4 — Thru, Fades, Slice Loop & Voice Cap**:
   - Implement `Thru` (starts at slice start, continues to active `End`), per-voice `Fade In` / `Fade Out` envelopes, bounded `Slice Loop` (`Off`/`Fwd`/`Ping`) in `Repitch` and `Stretch`/`Sync`, and `VoiceLimit` enforcement in `SamplerVoices.cpp` / `Sampler.cpp`.
   - Wire controls in `SamplerSlicePanel.cs` and `Voices` rail in `SamplerInstrumentCard.cs`.
3. **US5 — Warp Algorithms, Formants & Warp Markers**:
   - Reconfigure preallocated `SamplerStretchBank` off the audio thread per `SamplerWarpMode` (`Complex`, `ComplexPro`, `Beats`, `Tones`, `Texture`), switch pitch shifting to `setTransposeFactor` + `setFormantFactor` (enabling live Pitch Env/LFO/Glide and `ComplexPro` formant control), and add piecewise-linear `beat -> sourceFrame` lookup for `WarpMarkers`.
   - Add warp algorithm + formant UI to `SamplerSlicePanel.cs`, interactive Warp Marker editing on `SamplerWaveView`, and clip-to-Sampler warp marker import on drop.
4. **US6 — Slice to Drum Rack**:
   - Add `SliceToDrumRack` in `ISamplerAccess.cs` / `SamplerSlicePanel.cs` sharing the original sample path across `DrumRack` Sampler pads (via `start`/`end` params + program state) and creating the ordered MIDI clip at the edit cursor in one undo group.
5. **US7 — Modulation Tab & Filter Drive**:
   - Implement per-voice/global LFO, Pitch Envelope, pre-SVF Filter Drive, Stereo Spread, and Pan Random in `Sampler.cpp` / `SamplerVoices.cpp`.
   - Add `Mod` tab (`SamplerModView` / `SamplerInstrumentCard.cs`) and `Drive` control on the `Filter` tab, using only `DeviceCardKit` controls (`Knob`, `Segments`, `Switch`, `NotaGraph`).
6. **Verification & Documentation (Phase 2)**:
   - Extend `tests/Nota.SmokeTest/SamplerSliceTests.cs` for `Thru`, `Fade In`/`Fade Out`, `Slice Loop`, `VoiceLimit`, `ComplexPro` formants, `WarpMarkers`, `Slice to Drum Rack`, LFO/PitchEnv/Drive/Spread/PanRandom, and legacy `30`-param parity.
   - Update `CHANGELOG.md`, `FEATURES.md`, `en.json`, `ShortcutLayout.cs`, `DevicePages.json`, and `../nota-docs-sampler-slicing`.

### Phase 3 (Live Expression, Filter Depth & Start Modulation)
1. **Milestone 3a — Pitch Bend & Mod Wheel (US8)**:
   - Reuse `dsp::GlobalExpr`, `dsp::VoiceExpr`, and `dsp::exprSmoothCoef` from `<nota/dsp/rt/ExpressionTypes.h>` inside `Sampler` (`Sampler.h`, `Sampler.cpp`, `SamplerVoices.cpp`, `SamplerState.cpp`).
   - Append `Bend` (`44`), `BendRange` (`45`), `ModWheel` (`46`), `WheelLfo` (`47`), `WheelCutoff` (`48`) to `Sampler::Param` (`SamplerParams.cpp`) and mirror helpers in `SamplerModel.cs`.
   - Override `Sampler::controller` (syncing `kCtlModWheel` → `pn_[ModWheel]`, forwarding `Instrument::controller`) and `Sampler::noteExpression` (handling global `pitch < 0` `ExprBend` plus syncing `pn_[Bend]`).
   - Add a `WHEELS` panel (`WheelsW = 52`, `PerformWheel` Pitch + Mod wheels, card width `760`) to `SamplerInstrumentCard.cs`, plus `BendRange` selector on `Pitch` / right rail and `Wheel → LFO` / `Wheel → Cutoff` knobs on `Mod` / `Filter`, localized in `en.json`, mapped in `DevicePages.json` & `DeviceDisplays.Instruments.cs`.
2. **Milestone 3b — Sustain Pedal CC64, Aftertouch & MPE (US9)**:
   - Append `Pedal` (`49`), `MpePressure` (`50`), `PressureLevel` (`51`), `MpeSlide` (`52`); override `handlesSustain()` & `supportsMpe()` returning `true`; handle `ExprSustain` / `cc64_` across `Poly`/`Mono` in `SamplerVoices.cpp` & `Sampler.cpp`, and per-note `ExprBend`/`ExprPressure`/`ExprSlide` in `Sampler::noteExpression` + `Sampler::render`.
3. **Milestone 3c — Dedicated Filter Env, 24 dB/oct + Notch Filter & Vel → Cutoff (US10)**:
   - Append `FAttack`, `FDecay`, `FSustain`, `FRelease`, `FilterSlope`, `FilterNotch`, `VelFilter` (`53..59`); decouple `Env → Cutoff` from amp ADSR using a per-voice SVF envelope, cascade two SVF stages for `24 dB/oct`, add Notch output (`v3 + a...` / `x - k * bp`), and wire Filter ADSR + `12/24 dB` + `Notch` + `Vel → Cutoff` in `SamplerInstrumentCard.cs` / `SamplerViews.cs`.
4. **Milestone 3d — Vel → Start & Random Start (US11)**:
   - Append `VelStart` (`60`) and `RandStart` (`61`) shifting entry frame cleanly inside active bounds on `SamplerVoices.cpp` (`Repitch` + `Stretch`/`Sync`), exposed in `Sample` / `Mod` UI + tests + docs.

See [research](research.md), [data model](data-model.md), [UI and ABI contract](contracts/sampler.md) and [verification guide](quickstart.md).
