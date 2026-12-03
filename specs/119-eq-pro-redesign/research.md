<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Research: Redesign Nota EQ-8 and Dynamic EQ-8 (#1151)

## Decision 1: Shared Filter Bank (`EqFilterBank`) with Vicanek Analog-Matched Biquads

- **Decision**: Implement Vicanek matched 2nd-order digital filter formulas for Bell, Low Shelf, High Shelf, Low Pass, High Pass, and Band Pass alongside 1st-order `6 dB/oct` sections, `TiltShelf`, `FlatTilt`, `AllPass`, `Notch`, and higher-order Butterworth/Chebyshev cascades up to 8 sections (`96 dB/oct` + `Brickwall`) in `src/native/nota.engine/modules/devices/src/effects/common/EqFilterBank.{h,cpp}`.
- **Rationale**: Standard bilinear RBJ biquads cramp magnitude and Q near Nyquist (`10–20 kHz` at 44.1/48 kHz). Vicanek matched biquads maintain analog magnitude symmetry up to Nyquist with zero latency and the exact same 5-coefficient DF2T biquad execution, preserving the SIMD `runFlatStereoChain` fast path.
- **Alternatives considered**: Permanent 2x oversampling in Zero Latency mode (rejected: adds 2x CPU and HIIR allpass phase shift even when not requested; kept instead for explicit `Natural Phase` mode).

## Decision 2: Three Phase Modes (`Zero Latency`, `Natural Phase`, `Linear Phase`) & PDC

- **Decision**:
  - `Zero Latency`: Vicanek matched biquads (`latencySamples() == 0`).
  - `Natural Phase`: `2x` HIIR polyphase oversampling via existing `nota::dsp::Oversampler` (`latencySamples() == 0`).
  - `Linear Phase` (for `EQ-8`): pre-allocated double-buffered Overlap-Save FFT FIR processor (`EqLinearPhase`) using `nota::math::RealFft` and `Windowing::fillKaiser`, across 4 quality tiers (`Low=2048`, `Med=4096`, `High=8192`, `Max=16384` FFT size; latency = `(N/2)` or kernel half-length), with smooth crossfade during live coefficient updates. `PhaseMode` and `LinPhaseQuality` return `true` from `isLatencyConfigurationParam()`, triggering `DeviceOps::recomputePdc(true)` automatically.
- **Rationale**: Uses existing `nota::math::RealFft` and `nota::dsp::Oversampler` with zero new dependencies, zero audio-thread allocations (`AR-6`), and full integration with Nota's existing PDC engine.
- **Alternatives considered**: Separate worker thread for FIR kernel design (deferred: small fast magnitude sampling + pre-allocated `RealFft` inverse transform on control update with crossfade avoids thread sync complexity and guarantees immediate sample-accurate response).

## Decision 3: Backward-Compatible Append-Only Parameter & Slope Mapping

- **Decision**:
  - Keep `EQ-8` indices `0..63` and `Dynamic EQ-8` indices `0..92` identical.
  - Keep legacy `Slope` enum indices `0=12 dB/oct, 1=24 dB/oct, 2=48 dB/oct` and map new slopes to `3=6, 4=18, 5=36, 6=72, 7=96, 8=Brickwall` while sorting UI presentation `[3, 0, 4, 1, 5, 2, 6, 7, 8]`.
  - Keep `DynamicEq::paramsRestored(count)` defaulting `Auto Thresh` (`109..116`) to `0` (`Manual`) when loading legacy 93-param sessions, and `1` or selectable on new instances, while `Knee` (`117..124`) defaults to `6.0 dB` (matching existing `kKneeDb = 6.0`).
- **Rationale**: Zero migration breakage on saved `.nota` projects, user presets, `FactoryPresetCatalog`, and existing MCP calls (`set_eq8_band` with `slope: 12/24/48`).

## Decision 4: `700 × 260` L Card Budget & Shared Bottom Dock (`EqBottomDock`)

- **Decision**: Retain `Width => 700` (`CardH = 260`, body `690 × 228 px` inside `Margin(5)`):
  - Left `RuleSection` (`499 × 228 px`): Graph (`~491 × 176 px` including `13 px` `FilterAxis`) + `1 px` divider + `51 px` 2-row Ableton-style `EqBottomDock` (`22 px` 8 band slots at `~61 px` each + `3 px` gap + `22 px` row with 10 shape glyphs `10×19 px = 203 px`, `Slope ~46 px`, `St/M/S/L/R ~128 px`, `Solo 20 px`, `Note 20 px` = `~439 px <= 495 px`).
  - Right `RuleSection` (`186 × 228 px`): Band header (`20 px`) + 3× `34 px` knobs (`Freq, Gain, Q`) + `EQ-8` (`Phase/Qual/AdaptQ/Char/Scale/AutoGain/Output`) or `Dynamic EQ-8` (`Mode/DynMaster/Thresh+Auto/Range/Timing…+Key/Output`).
- **Rationale**: Preserves chain compactness (`700 px`), moves type/slope/channel/note out of the cramped right column into a clean Ableton-inspired bottom dock, and expands naturally in `XL` (`DeviceChainView.Xl.cs`) and `DeviceWindow`.
