# Research: Nota Fusion — Real-Time Morphing Audio Effect

**Feature**: `140-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340` | **Date**: 2026-12-18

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

## R-03: Nine Morph Algorithms & Per-Algorithm Fine-Tuning

- **Decision**: Implement two complementary real-time topologies sharing a unified directional interface:
  1. **Sample-clocked WOLA STFT engine** (used by 7 algorithms, FFT window scaled by `srScale = clamp(round(sr / 44100), 1, 4)` up to `kMaxWindow = 16384`, handling `RealFft` packed bin 0 `{DC, Nyquist}` as two independent real bins):
     - **Spectral** tracks stereo-linked peaks from inter-frame phase differences. When a harmonic series fits both inputs, corresponding partials move together. Otherwise it matches local peaks by distance and strength. One phase rotation per peak region preserves the phase relationships within that region. Detail zero uses broadband amplitude transfer.
     - **Weave** applies a widening RMS envelope to a locally whitened carrier and preserves unvoiced consonants where the carrier lacks high frequencies.
     - **Braid** generates sum and difference frequencies by multiplying band-limited inputs and shaping the resulting sidebands with the guide.
     - **Pulse** uses 16–48 ERB bands and a short window to transfer attacks.
     - **Harmonic** emphasises dominant partials, with a leaky spectral mask controlled by Bleed and Bleed release.
     - **Resonate** uses two banks of rotating complex poles in a 1024-sample STFT at 48 kHz. Ring sets their decay.
     - **Clear** follows the upper envelope of both spectra across the full band and compensates the frame energy.
  2. **Zero-latency minimum-phase filter-bank engine** (used by **Shape Smooth** and **Shape Crisp**, reporting `0` samples of latency):
     - Splits `A` and `B` across 24 log-spaced minimum-phase TPT SVF band-pass filters. The centre frequencies span 45 Hz to 18 kHz, capped at 46% of the sample rate.
     - Each band tracks fast and slow envelope followers on `A` and `B`. `Crest` boosts fast-to-slow peak ratio (crest-factor emphasis); `Gamma` compresses modulator/carrier envelope ratio so quiet modulators still imprint cleanly.
     - **Shape Smooth** uses smooth attack/release constants (`8 ms / 60 ms`) for fluid timbral imprinting; **Shape Crisp** uses ultra-fast constants (`0.6 ms / 18 ms`) for drum/impact transient precision. At `m = 0` and `m = 1`, blends cleanly with raw time-domain `A` / `B` so pad corners are bit-exact pass-through with zero phase shift.
- **Sweep headroom (SC-003)**. A 100 ms sweep with 220 Hz and 440 Hz inputs exposed constructive interference between dry and resynthesized spectra. Interpolate those spectra linearly within each direction. Keep the equal-power mix between directions. Estimate the first-difference bound of each spectrum by summing the stereo magnitudes weighted by `sin(π k / N)`. The existing square-root Hann table supplies these weights. The ratio of the larger input bound to the synthesized bound sets a shared gain ceiling with headroom for coherent addition. Resonate retains its independent decay when both inputs stop. Shape compensates the overlap of its band-pass filters. The probe checks the actual sample differences through the engine. A spectral bound alone cannot prove this for arbitrary input phases.
- **Rationale**: Covers all nine requested sonic characters, guarantees exact 0-sample latency for Shape Smooth/Crisp, and guarantees exact `N`-sample impulse delay for all seven STFT algorithms.
- **Alternatives considered**:
  - Partitioned convolution for Shape: rejected because updating minimum-phase FIR partitions every control tick for two directions costs more CPU than a 24-band SIMD-friendly SVF filter bank and risks zippering without double-convolver crossfading.

## R-04: Parallel Transient Keep & Cepstral Formant Shift

- **Decision**:
  - **Transient keep**: Dual-envelope differential onset detector per input (`A` and `B`) with reduced bass-band sensitivity (1st-order high-pass side-detector at `180 Hz` so sub-bass cycles do not false-trigger).
    - `Punch` mode uses a fast/medium detector (`0.5 ms` vs `18 ms`) with higher crest threshold for drum hits and plosives.
    - `Fine` mode uses a micro-transient detector (`0.3 ms` vs `5 ms`) catching fine internal texture events.
    - Extracted transient gate pulse has hold/decay shaped by `Transient length` (`2–80 ms`) and threshold scaled by `Transient sensitivity`.
    - When `Transient keep` is on, transient signal `trA`, `trB` is subtracted from the morph inputs (leaving sustained residual for the morph core), delayed by `activeLatencySamples` in a pre-allocated ring buffer so it stays sample-aligned with the morphed output (FR-016, `0` delay in Shape modes), mixed by the pad coordinates `(m, d)` using the same corner weights, and summed back scaled by `Transient amount` (`0–200 %`).
  - **Formant shift** (`±24 st`, scale factor `alpha = 2^(st / 12)`):
    - In STFT algorithms, warps the extracted spectral envelope `Env_shifted(f) = Env(f / alpha)` (clamped smoothly at DC and Nyquist) while keeping the fine harmonic/phase structure untouched: `Out(f) = Fine(f) · Env_shifted(f)`.
    - In zero-latency Shape algorithms, shifts the modulator envelope band mapping across the 24 log-spaced filter bands by fractional band offset `st / bandSpacingSemitones` (linear log-domain interpolation), keeping latency strictly `0`!
    - When `Shift transients` is on, the transient path passes through the formant shifter; when off (default), delayed raw transients are added *after* formant shifting so attacks keep their natural colour (FR-018).
- **Rationale**: Preserves zero latency in Shape modes, maintains exact phase/time alignment in STFT modes, and avoids pitch-shifting artifacts on harmonic material.

## R-05: Concatenative File Source, Built-in Factory Models & Persistence

- **Decision**:
  - **Built-in factory models + user files**: Provide `File bank` (`0 = User file`, `1..8` = 8 deterministic procedurally synthesized stereo factory models generated once per process in C++: *Glass shards*, *Metal impacts*, *Breath whisper*, *Bowed strings*, *Rain texture*, *Synth pulses*, *Creature growl*, *Drum hits*). Nota repositories carry zero binary `.wav` assets (matching `Chamber` and `GrainSourceLibrary`); built-in models make File-source factory presets instant and self-contained while leaving `User file` initially empty so an unloaded File source passes Input A through and prompts on the card (FR-004, Edge Case 1).
  - **Off-thread file loading & analysis (AR-5, AR-6)**:
    - `Fusion::loadFile(path)` runs off the audio thread, validates duration `<= 600 s` (10 min, refusing longer files with status `TooLong`), decodes via `media::decodeAudioFile(path)` (WAV, AIFF, FLAC, MP3, OGG), resamples to engine `sr_` via 4-point Hermite interpolation, and builds an immutable `FileModel` snapshot containing:
      - Stereo PCM at project rate and a 256-point peak overview. Auto tempo reads the WAV ACID tag, then a BPM marker in the name, then estimates a 1/2/4/8-bar loop.
      - Off-thread slice tables for five fixed lengths, the exact source tempo and whole BPM settings. Features use 5 ms RMS, peak and spectral centroid frames. Each table includes sorted indices for level, peak and each brightness range.
    - The audio thread pins the published slot. The control thread retires unused models.
  - **Concatenative playback**:
    - Both the input and file use windowed FFT magnitudes and their frequency-weighted sums to measure centroid in Wide, Speech and Full. Live analysis uses preallocated buffers.
    - At slice end (or host `TransportInfo::ppqPosition` 16th-note grid when `Slice size == 1/16`), selects target slice within `[Min slice, Max slice]` (excluding silent slices `< -60 dBFS` when `Skip silence` is on; holding current slice when Input A `< Trigger threshold`):
      - `Loop`: sequential loop across `[Min slice, Max slice]`.
      - `Level` / `Peak` / `Brightness`: choose the closest eligible slice with `Inertia` hysteresis penalty against jumping far from the current feature/slice.
      - `Zones`: checks Zones `1`, `2`, `3` in priority order (`1 > 2 > 3` on overlap, FR-021); first active zone whose `[pos, pos + width]` covers Input A's normalized `Zone input` feature maps linearly into `[first, last]` of the `Zone sort` table (or outputs silence if that zone is muted).
    - Joins slices with a dual-head equal-power cross-fade of length `Slice fade`.
  - **Persistence, Racks & Presets**:
    - Serialize user file state in `getState()` / `setState()` (`"FUSN"` v1 blob cached on `SourceFile` so capture copies the encoded bytes; empty `{}` when no user file is loaded and not missing). Includes missing-file flag + filename when a referenced path cannot be opened so the card displays the missing state and offers **Locate…** (FR-025).
    - Add `nota_rackdev_chain_device_load_file` (and Rhythm voice equivalent) + `ChainAudioEffect.LoadFile` so `EffectCardEditing.TryLoadFile` works inside Effect Racks as well as top-level tracks.
    - Extend `PresetService` to capture/restore `StateBase64` (`GetAudioEffectState` / `SetAudioEffectState`) for `builtinKind == 29` so saved user presets retain user files.

## R-06: Phase-Aligned 4-Channel Mixer, Reverb & Soft-Knee Limiter

- **Decision**:
  - Delay-compensate the direct `Input A`, `Input B`, and `File source` mixer taps by `activeLatencySamples` using pre-allocated circular delay lines so all four channels (`Morph`, `Input A`, `Input B`, `File source`) arrive sample-aligned at the mixer summing node (FR-027).
  - Per-channel 12 dB/oct TPT SVF high-pass (`Low cut`, `20 Hz – 2 kHz`, bypassed at `20 Hz`) and low-pass (`High cut`, `200 Hz – 20 kHz`, bypassed at `20 kHz`), solo-in-place logic (`anySolo ? ch.solo && !ch.mute : !ch.mute`), and smoothed linear gain (`-∞` below `0.1 %`, `-60 .. +12 dB`).
  - Post-mixer stereo **4-line Hadamard FDN Reverb** (`nota/dsp/primitives/Hadamard.h`, prime delay lengths scaled by `sr` and `Reverb size`, one-pole feedback damping from `Reverb damping`, dry/wet blend by `Reverb mix`; completely bypassed when `Reverb mix == 0`).
  - Post-reverb `Output` gain (`±24 dB`), soft-knee zero-latency **Limiter** (`ceiling = -0.1 dBFS`, `3 dB` soft knee, instant peak attack + `60 ms` smooth release, publishing gain reduction to `scopeRead` so the `"limiting"` indicator lights whenever reduction `> 0.1 dB`), and final `Dry/wet` blend against latency-aligned dry `Input A`.

## R-07: Latency Configuration, Parameter Flags & Auto-Sleep

- **Decision**:
  - `Algorithm` and `Resolution` carry `kParamConfig` and return `true` from `isLatencyConfigurationParam(index)`. `latencySamples()` computes latency directly from the atomic `Algorithm` and `Resolution` values and atomic `srScale_`, so `DeviceOps::deviceSetParam` triggers `recomputePdc(true)` immediately on the message thread. When the audio thread observes a requested config change (or continuous algorithm cross-fade within equal-latency modes), it cross-fades across a short 8 ms de-click ramp while resetting STFT ring state cleanly (FR-013, FR-039, FR-040).
  - `View` (`0 = L`, `1 = S`) carries `kParamEditorView`. Active tab index is stored per `(trackId, deviceIndex / rackIdentity)` in card UI state (mirroring `AutoFilterDeviceBody` / `VocoderDeviceBody`) so tab switches never dirty the project or presets (FR-033).
  - Auto-sleep (`hasTail() = true`, `isIdle()`, `wake()`): Mirrors `Color`'s sample-exact wake pattern — enters `idle_ = true` only after inputs and output (including reverb/resonator tails) stay below `-90 dBFS` for `latencySamples() + maxWindow + reverbTailSamples`, and on mid-block wake advances `sample_` across leading silent frames so STFT hop alignment and master-bus PDC nulling remain sample-exact.

## R-08: Card UI Architecture & Maintainability Gates

- **Decision**:
  - Follow `DESIGN.md` § *Card layout: graph, tabs and output* (`700 × 260` L via `CardLayout.Large`, `260 × 260` S via `CardLayout.Mini`, shared header shell via `DeviceChainView.Shell.cs`).
  - Split UI code into focused `< 350`-token-line classes with `< 20` `FLOW` decision score per method and zero 20-line token clones (`specs/128-avalonia-ui-refactor/contracts/quality.md`):
    - `src/managed/Nota.App/Controls/FusionPadControl.cs` (`FusionPadControl`: custom 2D Morph pad inside `NotaGraph.Window`, corner labels `B / A / A / B` with click-to-jump, Shift fine-drag, double-click reset, hover/drag coordinate readout, recent position trail, live automation dot, `ValueEntry` ⌥-click handles).
    - `src/managed/Nota.App/Controls/FusionWaveControl.cs` (`FusionWaveControl` + `FusionContourControl`: File-source waveform/slice/trim/zone view with file drag-and-drop, and Transients/Formant contour view).
    - `src/managed/Nota.App/DeviceCards/Bodies/FusionDeviceBody.cs` + `FusionDevicePanels.cs` (stateless `IDeviceBody` + per-tab panel builders keeping every method's `FLOW <= 15` and every class's `SIZE < 400`).
  - Register all new UI types in `tests/Nota.ArchitectureTests/Inventory/devices.tsv` and `shared.tsv`, localize all user-facing labels/tooltips in `en.json`, and increment `DesignTokenCheck.Browser.cs` audio effect count `29 → 30`.
