# Research: Nota Fusion — Real-Time Morphing Audio Effect

**Feature**: `141-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340` | **Date**: 2026-12-18

## DSP audit

**Baseline** · `f7e43f0f`, 20 December 2026, macOS arm64. An offline harness ran
`Fusion::process` with an AUX input, the device mixer and default limiter. This was
a device-level measurement. Full-engine switching, real-time load, natural stereo and
listener results are still open. The [validation guide](quickstart.md#dsp-quality-checks)
defines the repeatable checks for subsequent builds.

- **Levels.** Four-second dual-mono melody/synth inputs at −23 LUFS each, Balanced,
  X-fade 0%. Shape Smooth and Crisp fell to −33.2 LUFS at Morph 2%. Resonate reached
  −7.0 at 6% and −3.4 at 94%. Its 100 ms Morph and X-fade step ratios were 1.0228
  and 1.0716. Spectral and Voice also dipped by about 3 LU at 1%. Corners alone passed
  within 0.0000041 after settling. Check both the interior and its join to the source.
- **Switches.** In `FusionMorphDsp.cpp`, resetting a live window clears its input
  and overlap buffers. Smoothing a saved sample cannot fill the new window.
  Spectral → Weave on the Morph 0% probe fell below −150 dBFS in every 5 ms window
  from +5 to +40 ms. Both modes reported 2048 samples. Prefer two bounded paths.
  A global fixed delay would break the live Shape contract.
- **Clear.** On the original speech/pad pair, sample correlations at Morph
  0.499999 → 0.5 and 0.5 → 0.500001 were 0.152 and 0.999999. Both source phase
  and phase-lock reference switch at 0.5. This demonstrates sensitivity to tiny
  edits. Audibility during an actual sweep requires a separate check.
- **Braid.** The implemented sections have response `(a + z⁻¹)/(1 + a z⁻¹)`.
  At 96 kHz internal rate the two chains differ by 1.12° at 1 kHz and 11.52° at
  10 kHz. A 660 Hz component also occurs with ordinary 220 × 440 Hz ring modulation.
  Isolate single-sideband rejection before mixing the two effects.
- **Mosaic.** At 48 kHz a 512-sample window advances by 128 samples. The index
  wraps in `48 × 128 / 48000 = 0.128 s`. Increasing the audio buffer would leave
  the search unchanged. With Transient keep off, +12 st produced no sample change.
- **Convolve.** Neutral exponents and phase multiplication commute. On the matched
  percussion/resonance pair, RMS(U − V) relative to U was −144.6 dB. Changing
  direction should affect articulation even at neutral Tilt. Preserve phase product
  and differentiate the guide dynamics to meet US1 without adding another knob.
- **Listening risks.** Harmonic's waveform correlation with the plain mix was
  0.93–0.97 on three musical pairs. On the percussion pair, Pulse's median
  attack-to-body contrast fell from 18.0 to 15.3 dB with Transient keep. Both
  observations depend on the material. Probe Bleed and transient routing, and
  check Spectral on dense chords where split partials can share phase history.
  The isolated sine test leaves that case open.
- **Vowels and pitch.** At 50%, energy around 1430 Hz relative to the stronger F2
  endpoint was −10.8 dB (Weave), −12.3 dB (Lattice), +0.6 dB (Voice). At 75% it was
  −0.8 and −11.0 dB for Weave and Lattice. Requiring only nonzero intermediate
  energy can accept two stationary peaks. Keep the algorithm-specific trajectories.
  Spectral's stronger original was −43.3 / −35.0 dB relative to 311.127 Hz in U / V.
  Voice at Pitch 100% achieved −24.0 / −24.4 dB. At 65% it peaked at 351.2 / 275.6 Hz.
- **Code review follow-ups.** Resonate multiplies modal frequency by Formant scale.
  Fracture updates the common grid counter in the first direction. Transplant calls
  phase locking without running peak detection in `FusionEnvelope.cpp`. Verify
  these mechanisms independently before attributing audible defects to them.

**Commercial reference** · The [Releasetime MORPH 2 review](https://www.releasetime.de/test-zynaptiq-morph-2-0/)
provides a voice/pad example and a processed Classic example (clips 7 and 8). For
seconds 2–16, treating left/right in clip 7 as separate mono inputs, the power
centroid was 244 Hz for Classic and 239 Hz for Clear B → A. Correlations of 20 ms RMS
with Classic were 0.53 for Clear B → A and 0.57 for Weave B → A. These describe one
published MP3 pair with unknown settings. They do not measure perceived quality or
establish parity with MORPH 2 or 3. No commercial recording is required in CI.

## R-01: Built-in Audio Effect Kind & Registration Path

- **Decision**: Register Nota Fusion as a built-in `Device` (`AudioEffectKind::Fusion = 29`, slug `"fusion"`, display name `"Nota Fusion"`).
- **Rationale**: `DeviceIds.h` currently assigns `0..27` to built-in effects and `28` to `Custom`. Codebase inspection confirms every `Custom` check uses exact equality (`kind == 28`), `DeviceIds.cpp` uses linear lookup over `kAudioEffects`, `DeviceRegistry` uses `std::unordered_map`, and `DeviceSlugs.AudioEffects` is a zero-indexed array where index `29` appends cleanly after `"audio-effects/custom"`. Using the standard built-in `Device` path gives generic parameter persistence, automation block-slicing, rack hosting, undo/redo, and MCP parameter read/write for free.
- **Alternatives considered**:
  - Instrument track device: rejected because Fusion transforms an existing track's audio stream (`Input A`) against a second audio stream (`Input B`) and sits anywhere in an audio effect chain or Effect Rack.
  - Reordering `Custom = 28`: rejected because existing `.nota` project files and tests persist integer kinds (`28` must remain `Custom`).

## R-02: Dual-Direction Morph Geometry & Exact Corner Reconstruction

- **Decision**: Compute two simultaneous directional transforms per frame/sample — `U = T(A → B, m)` (A articulating carrier B as `m` moves `0 → 1`) and `V = T(B → A, m)` (B articulating carrier A as `m` moves `0 → 1`) — and combine them via an equal-power directional cross-fade `M = cos(π·d/2)·U + sin(π·d/2)·V`, where `m ∈ [0, 1]` is `Morph` (vertical Y axis, bottom `0` to top `1`) and `d ∈ [0, 1]` is `Direction` (horizontal X axis, left `0` to right `1`).
- **Rationale**:
  - At the four pad corners:
    - Bottom-left `(d=0, m=0)`: `M = U(0) = A`
    - Top-left `(d=0, m=1)`: `M = U(1) = B`
    - Bottom-right `(d=1, m=0)`: `M = V(0) = B`
    - Top-right `(d=1, m=1)`: `M = V(1) = A`
  - Along `m = 0` (bottom edge), `M = cos(π·d/2)·A + sin(π·d/2)·B`, a pure equal-power cross-fade.
  - At the midpoint U uses A's articulation and B's excitation. V reverses the roles. The nearest dry edge fades back in as the pad approaches that edge.
  - Using periodic `sqrt-Hann` dual windowing (`hop = N / 4`, 75 % overlap) with `RealFft::forwardPacked` / `inversePacked` and normalization `2 * hop / N^2` (`0.5 / N`) yields exact unity WOLA reconstruction (`sum w^2 = 2.0`), guaranteeing unaltered corner pass-through (FR-009) and sample-clock (`++sample_`) block-size determinism (FR-030, SC-004).
- **Alternatives considered**:
  - Single-direction spectral cross-synthesis: rejected because A-shaped-by-B and B-shaped-by-A sound fundamentally different; omitting the dual path loses half of the 2D pad's expressive space.
  - Block-aligned STFT buffering: rejected because output would depend on the host callback `frames` size, failing SC-004 (`32` vs `1024` sample block identity).

## R-03: Fifteen Morph Algorithms & Per-Algorithm Fine-Tuning

- **Decision**: Implement four complementary real-time topologies sharing a unified dual-direction interface, mathematical endpoint convergence (`2 %` corner snap), Envelope Glide, F0-adaptive True Envelope, HPR + Röbel transient phase reset, and zero audio-thread allocations (full equations in [`algorithms-dsp.md`](algorithms-dsp.md)):
  1. **Sample-clocked WOLA STFT engine** (11 algorithms: `Spectral`, `Weave`, `Braid`, `Pulse`, `Harmonic`, `Clear`, `Lattice`, `Fracture`, `Voice`, `Convolve` with 2N zero-padding, `Transplant`).
  2. **Zero-latency 16/32/48-band complex 2-stage Gammatone analytic filter bank** (`Shape Smooth` and `Shape Crisp`, reporting exact `0` samples of latency across all resolutions, with exact discrete unit-circle normalization and control-rate log-domain gain synthesis).
  3. **Look-ahead STFT-guided 48-mode cent-tracked modal resonator bank** (`Resonate`, exact `1024 * srScale` latency, birth/death partial tracking, whitened excitation, stereo spread).
  4. **Live rolling-buffer concatenative grain engine** (`Mosaic`, `512 * srScale` latency, 2.5 s stereo AUX ring buffer, 48 live feature-indexed grains, dual-head Hann crossfade).
- **Braid time-domain cross-mod**: Continuous 2× oversampled band-split Ring + Hilbert SSB modulation runs outside the STFT hop loop so there is zero non-COLA hop buzz.
- **Lattice warped LSF**: Frequency-warped autocorrelation + Levinson–Durbin + Line Spectral Frequency (LSF) geodesic interpolation + bidirectional LSF pair-contraction formant Q control.
- **Sweep headroom (SC-003)** & **Formant shift (R-04)**: Temporally smoothed frame energy control with sparsity-adaptive slew guard; F0-adaptive True-Envelope Catmull–Rom cubic formant warping with high-frequency shelf knee.

## R-04: Parallel Transient Keep & Cepstral Formant Shift

- **Decision**:
  - **Transient keep**: Dual-envelope differential onset detector per input (`A` and `B`) with reduced bass-band sensitivity (1st-order high-pass side-detector at `180 Hz` so sub-bass cycles do not false-trigger).
    - `Punch` mode uses a fast/medium detector (`0.5 ms` vs `18 ms`) with higher crest threshold for drum hits and plosives.
    - `Fine` mode uses a micro-transient detector (`0.3 ms` vs `5 ms`) catching fine internal texture events.
    - Extracted transient gate pulse has hold/decay shaped by `Transient length` (`2–80 ms`) and threshold scaled by `Transient sensitivity`.
    - When `Transient keep` is on, transient signal `trA`, `trB` is subtracted from the morph inputs (leaving sustained residual for the morph core), delayed by `activeLatencySamples` in a pre-allocated ring buffer so it stays sample-aligned with the morphed output (FR-016, `0` delay in Shape modes), mixed by the pad coordinates `(m, d)` using the same corner weights, and summed back scaled by `Transient amount` (`0–200 %`).
  - **Formant shift** (`±24 st`, scale factor `alpha = 2^(st / 12)`):
    - In STFT algorithms, warps the extracted spectral envelope `Env_shifted(f) = Env(f / alpha)` (clamped smoothly at DC and Nyquist) while keeping the fine harmonic/phase structure untouched: `Out(f) = Fine(f) · Env_shifted(f)`.
    - In zero-latency Shape algorithms, shifts the modulator envelope band mapping across the active `16/32/48` log-spaced complex Gammatone filter bands by fractional band offset `st / bandSpacingSemitones` (linear interpolation), keeping latency strictly `0`.
    - When `Shift transients` is on, the transient path passes through the formant shifter; when off (default), delayed raw transients are added *after* formant shifting so attacks keep their natural colour (FR-018).
- **Rationale**: Preserves zero latency in Shape modes, maintains exact phase/time alignment in STFT modes, and avoids pitch-shifting artifacts on harmonic material.

## R-05: AUX-Only Sidechain Scope & Live Mosaic History

- **Decision**: Per the 2026-12-19 scope simplification (`spec.md`), Fusion operates strictly on track audio (`Input A`) + routed sidechain (`AUX`, pre/post tap), with **39 stable parameters** and no external audio-file slicer or built-in reverb. Concatenative synthesis is provided live on the rolling 2.5 s AUX audio stream via the **Mosaic** algorithm (zero file I/O, zero audio-thread allocation).

## R-06: Phase-Aligned 3-Channel Mixer & Soft-Knee Limiter

- **Decision**:
  - Delay-compensate the direct `Input A` and `AUX` mixer taps by `activeLatencySamples` using pre-allocated circular delay lines so all three channels (`Morph`, `Input A`, `AUX`) arrive sample-aligned at the mixer summing node.
  - Per-channel 12 dB/oct TPT SVF high-pass (`Low cut`, `20 Hz – 2 kHz`, bypassed at `20 Hz`) and low-pass (`High cut`, `200 Hz – 20 kHz`, bypassed at `20 kHz`), solo-in-place logic (`anySolo ? ch.solo && !ch.mute : !ch.mute`), and smoothed linear gain (`-∞` below `0.1 %`, `-60 .. +12 dB`).
  - Post-mixer `Output` gain (`±24 dB`), soft-knee zero-latency **Limiter** (`ceiling = -0.1 dBFS`, `3 dB` soft knee, instant peak attack + `60 ms` smooth release, publishing gain reduction to `scopeRead`), and final `Dry/wet` blend against latency-aligned dry `Input A`.

## R-07: Latency Configuration, Parameter Flags & Auto-Sleep

- **Decision**:
  - `Algorithm` and `Resolution` carry `kParamConfig` and return `true` from `isLatencyConfigurationParam(index)`. `latencySamples()` computes latency directly from the atomic `Algorithm` and `Resolution` values and atomic `srScale_`, so `DeviceOps::deviceSetParam` triggers `recomputePdc(true)` immediately on the message thread. The current 8 ms reset ramp fails FR-013. The [switching plan](plan.md#first-increment--keep-playback-continuous) supersedes it.
  - `View` (`0 = L`, `1 = S`) carries `kParamEditorView`. Active tab index is stored per `(trackId, deviceIndex / rackIdentity)` in card UI state (mirroring `AutoFilterDeviceBody` / `VocoderDeviceBody`) so tab switches never dirty the project or presets (FR-033).
  - Auto-sleep (`hasTail() = true`, `isIdle()`, `wake()`): Mirrors `Color`'s sample-exact wake pattern — enters `idle_ = true` only after inputs and output (including resonator tails) stay below `-90 dBFS` for `max(latencySamples() + maxWindow, 0.5 s)`, and on mid-block wake advances `sample_` across leading silent frames so STFT hop alignment and master-bus PDC nulling remain sample-exact.

## R-08: Card UI Architecture & Maintainability Gates

- **Decision**:
  - Follow `DESIGN.md` § *Card layout: graph, tabs and output* (`700 × 260` L via `CardLayout.Large`, `260 × 260` S via `CardLayout.Mini`, shared header shell via `DeviceChainView.Shell.cs`).
  - Split UI code into focused `< 350`-token-line classes with `< 20` `FLOW` decision score per method and zero 20-line token clones (`specs/128-avalonia-ui-refactor/contracts/quality.md`):
    - `src/managed/Nota.App/Controls/FusionPadControl.cs` (`FusionPadControl`: custom 2D Morph pad inside `NotaGraph.Window`, corner labels `B / A / A / B` with click-to-jump, Shift fine-drag, double-click reset, hover/drag coordinate readout, recent position trail, live automation dot, `ValueEntry` ⌥-click handles).
    - `src/managed/Nota.App/Controls/FusionWaveControl.cs` (`FusionWaveControl` + `FusionContourControl`: File-source waveform/slice/trim/zone view with file drag-and-drop, and Transients/Formant contour view).
    - `src/managed/Nota.App/DeviceCards/Bodies/FusionDeviceBody.cs` + `FusionDevicePanels.cs` (stateless `IDeviceBody` + per-tab panel builders keeping every method's `FLOW <= 15` and every class's `SIZE < 400`).
  - Register all new UI types in `tests/Nota.ArchitectureTests/Inventory/devices.tsv` and `shared.tsv`, localize all user-facing labels/tooltips in `en.json`, and increment `DesignTokenCheck.Browser.cs` audio effect count `29 → 30`.
