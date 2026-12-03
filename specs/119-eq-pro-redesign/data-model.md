<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Data Model: EQ-8 & Dynamic EQ-8 (#1151)

## Shared Entities

### `EqFilterShape` (0..9)
- `0`: `LowCut` (HPF) — Gain unused; Q = resonance (`0.71` Butterworth flat)
- `1`: `LowShelf` — Gain `±30 dB`; variable Slope (`6..48 dB/oct`)
- `2`: `Bell` — Gain `±30 dB`; Q `0.025..40`; variable Slope (`6..48 dB/oct`, flat-top cascade when >12)
- `3`: `Notch` — Gain unused; Q `0.025..40`
- `4`: `HighShelf` — Gain `±30 dB`; variable Slope (`6..48 dB/oct`)
- `5`: `HighCut` (LPF) — Gain unused; Q = resonance (`0.71` Butterworth flat)
- `6`: `BandPass` — Gain unused; Q `0.025..40`
- `7`: `TiltShelf` — Gain `±30 dB` (pivots symmetrically `-G/2` below / `+G/2` above `f0`)
- `8`: `FlatTilt` — Gain `±30 dB` (wide log-linear spectral tilt around `f0`)
- `9`: `AllPass` — Gain unused; Q `0.025..40` (phase rotation around `f0`)

### `EqSlopeId` (stored param value -> dB/oct, preserving legacy 0/1/2)
- `0` → `12 dB/oct` (legacy default)
- `1` → `24 dB/oct` (legacy)
- `2` → `48 dB/oct` (legacy)
- `3` → `6 dB/oct` (1st order)
- `4` → `18 dB/oct`
- `5` → `36 dB/oct`
- `6` → `72 dB/oct`
- `7` → `96 dB/oct`
- `8` → `Brickwall` (steep multi-pole in IIR / Kaiser-windowed brickwall mask in Linear Phase)

UI presentation order: `[3 (6), 0 (12), 4 (18), 1 (24), 5 (36), 2 (48), 6 (72), 7 (96), 8 (Brickwall)]`.

### `EqChannel` (0..4)
- `0`: `Stereo` · `1`: `Mid` · `2`: `Side` · `3`: `Left` · `4`: `Right`

### `EqPhaseMode`
- `0`: `ZeroLatency` (Vicanek analog-matched biquads, 0 samples latency)
- `1`: `NaturalPhase` (2x HIIR polyphase oversampling, 0 samples HIIR latency)
- `2`: `LinearPhase` (`EQ-8` only; FFT overlap-save FIR, `LinPhaseQuality` 0..3 -> 512..4096 latency samples depending on quality tier)

### `GraphDisplayRange`
- `0`: `±3 dB` · `1`: `±6 dB` · `2`: `±12 dB` · `3`: `±18 dB` (default) · `4`: `±30 dB`

## State & Persistence Constraints
- Band annotations (`NEQ1` state in `Eq`, extensible to `DynamicEq` if enabled) remain UTF-8 label (≤24 code points) + multiline note (≤2000 code points), undoable per edit.
- `SoloBand` (`0..8`) and `View` (`0=L, 1=S, 2=XL`) are excluded from factory presets and A/B snapshots (`DeviceView.IsSnapshotExcludedParam`).
- `PhaseMode`, `LinPhaseQuality`, and `Lookahead` return `true` from `Device::isLatencyConfigurationParam()`.
