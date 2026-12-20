# Detailed DSP Specification: Nota Fusion Morphing Algorithms

**Feature**: `141-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340` | **Status**: Authoritative DSP Architecture (15 Algorithms)

This document specifies the real-time DSP mathematics, signal-flow architecture, latency contracts, and objective quality guarantees for all **15 morphing algorithms** and shared spectral stages in **Nota Fusion**. All algorithms use published, standard DSP methods with zero third-party dependencies, zero audio-thread allocations (`AR-6`), and exact sample-clocked block-size determinism (`SC-004`).

---

The [quality plan](plan.md#dsp-quality-plan) describes the changes still needed
to meet these targets. See the [audit](research.md#dsp-audit) for measured behaviour.

## 1. Core Architectural Principles

1. **Mathematical Endpoint Convergence ($T(0) = \text{id}$)**
   Each transform must converge to the labelled source. Test corner error below
   `1e-4` and continuity out to 6% from each edge (SC-010). The prototype uses a
   2% blend in spectral and Shape modes and 6% in Resonate. These widths alone
   cannot guarantee matching gain or phase.

2. **Envelope Glide (1D Optimal-Transport Formant Warping)**
   Interpolating two log-envelopes linearly in frequency creates two static cross-fading formants rather than a moving vocal tract. Shared `computeEnvelopeGlide` computes the exact $O(M)$ monotonic 1D Optimal Transport warping map $\phi(u)$ between guide and carrier True Envelopes sampled on a 64-point perceptual ERB grid and applies McCann displacement interpolation so formant peaks translate smoothly across frequency as $m$ moves $0 \to 1$.

3. **F0-Adaptive Iterative Cepstral True Envelope**
   `computeTrueEnvelope` uses iterative over-relaxed cepstral peak-hugging (Imai & Abe 1979; Röbel & Rodet 2005) with up to 6 iterations and an early-exit convergence check (`max peak deficit < 2 dB`). When the input has a confident harmonic fundamental $f_0$, the cepstral order $Q$ is bounded below $0.75 \cdot N / (2 f_{0,\text{bins}})$ so high-pitched voices do not leak harmonic ripples into the formant envelope.

4. **Harmonic / Percussive / Residual (HPR) Decomposition & Transient Phase Reset**
   Each STFT frame combines inter-frame phase coherence with a 5-frame horizontal vs. 7-bin vertical median filter (Fitzgerald 2010; Driedger et al. 2014) to estimate per-bin harmonic confidence $\tau[k]$, percussive confidence $\pi[k]$, and stochastic residual $\rho[k]$. When a broadband onset is detected (`frame.transientStrength > 0.35`), STFT phase-vocoder states perform a **Röbel-style transient phase reset**, aligning phases to the attacking source to minimize pre-echo smearing.

5. **Two-Stage Cross-Synthesis Trajectory & Smoothed Energy Control**
   Cross-synthesis algorithms (`Weave`, `Lattice`, `Shape Smooth/Crisp`, `Pulse`, `Transplant`) use a two-stage directional curve so `m ∈ [0, 0.5]` transitions carrier `A → B` while holding **100 %** of guide A's spectral envelope (`m = 0.5` = zero-bleed robotic / talking-synth imprint), and `m ∈ [0.5, 1.0]` glides the envelope `A → B` via Envelope Glide / LSF on 100 % carrier B. Symmetric pitch+formant morphers (`Spectral`, `Clear`, `Voice`) use `directionalWeight(m)`. Frame makeup gain is smoothed across hops (one-pole attack/release per direction), while a sparsity-adaptive slew guard protects sparse sinusoidal sweeps (`SC-003`).

6. **Per-Component Dynamic Equalization (`Gamma`)**
   `Gamma` $\in [0, 1]$ shapes per-bin / per-band spectral dynamic range via $\gamma = 0.25 + 1.45 \cdot \text{Gamma}$ (`0.25` = OTT upward compression at 0 %, `~1.0` = undiluted natural formants at 50 %, `1.70` = deep 30+ dB robotic formant carving at 100 %) with a smooth silence floor protector (`-64 dB`).

---

## 2. Shared STFT Analysis & Synthesis Framework

- **Windowing**: Periodic `sqrt-Hann` analysis/synthesis windows of length $N$ with hop $H = N/4$ (75 % overlap). Normalization `0.5 / N` yields exact unity WOLA reconstruction (`< 1e-6` error) clocked strictly on `uint64_t sample_`.
- **Sample-Rate Scaling**: `srScale = 1` ($\le 75\text{ kHz}$), `2` ($75\text{–}150\text{ kHz}$), `4` ($\ge 150\text{ kHz}$), capped at `kMaxWindow = 16384`.
- **Packed Bin 0**: `RealFft` packs `{DC, Nyquist}` as `{real, imag}` in bin 0; spectral bins $k \in [1, N/2 - 1]$ are processed independently of DC/Nyquist.
- **Deterministic PRNG**: Any algorithm requiring stochastic noise substitution or evolving atom permutations (`Clear`, `Voice`, `Fracture`) derives pseudo-random phase/seed values strictly from `uint64_t sample_` so renders remain 100 % block-size deterministic (`SC-004`).

### 2.1 Studio-Grade Formant Shift ($\pm 24$ Semitones)
Applied to the synthesized hybrid spectrum $Y[k]$ when `Formant on` is active (`scale` $= 2^{-s/12}$):
1. Compute F0-adaptive True Envelope $\ell_Y[k]$ at vocal-tract quefrency ($\tau_q \approx 1.55\text{ ms}$).
2. Warp $\ell_Y$ via Catmull–Rom cubic interpolation for $u = k \cdot \text{scale} < 0.84 (N/2)$, smoothly blending into a $-5.6\text{ dB}$ high-shelf knee above $0.84 (N/2)$ to avoid brick-wall low-passing on $-12\dots -24\text{ st}$ shifts.
3. Clamp per-bin ratio to $[0.05, 16.0]$ and normalize broadband RMS back toward pre-shift RMS (clamped $[0.55, 1.85]$).

---

## 3. The 15 Morph Algorithms

### 0 — **Spectral** *(SMS Sinusoidal + Noise, Mass-Splitting Log-Frequency 1D OT, Window-Kernel Resynthesis)*
- **Role**: Flagship organic & musical morpher (voice $\leftrightarrow$ cello, pads, chords, pitched instruments).
- **Latency**: `512 / 2048 / 4096 * srScale`. **Controls**: `Detail`, `Gamma`.
- **DSP**:
  1. Peak-basin sinusoidal analysis with refined sub-bin frequency $\hat{f}_i$ and persistent partial phase tracking.
  2. When both inputs are confidently harmonic ($f_{0,G}, f_{0,C} > 0$), match harmonic orders $n \leftrightarrow n$ with smooth log-frequency interpolation $f_{\text{target}} = f_G^{(1-m)} f_C^{m}$ (semitone-linear glides).
  3. For polyphonic / inharmonic material, run **mass-splitting 1D Optimal Transport** (Henderson & Solomon, DAFx-19): every transported mass chunk $\delta = \min(\text{rem}_G, \text{rem}_C)$ is emitted individually at its log-interpolated target frequency $f_G^{(1-m_{\text{eff}})} f_C^{m_{\text{eff}}}$, allowing a single partial to split cleanly into two destinations (or two partials to merge).
  4. Synthesize each transported partial with a **5-bin Hann-window mainlobe kernel** (Rodet & Depalle `FFT⁻¹`) at its fractional bin position with continuous accumulated phase rotation — eliminating 2-bin linear-interpolation AM flutter.
  5. Morph the stochastic residual $(1 - \tau[k])$ using **Envelope Glide** + transient phase reset. At `Detail <= 0.005`, collapses cleanly to broadband amplitude modulation.

### 1 — **Weave** *(Envelope Glide + True-Envelope Whitening + Frame-Voicing Sibilants)*
- **Role**: Clean, hyper-articulate cross-synthesis (voice on FM/wavetable synth, speech on pads/strings).
- **Latency**: `512 / 2048 / 4096 * srScale`. **Controls**: `Detail`, `Gamma`.
- **DSP**:
  1. Compute glided target envelope $E_{\text{glide}}[k]$ via 1D OT formant warping (`Detail` scales formant resolution and glide sharpness).
  2. Locally whiten guide and carrier fine structures $F_G, F_C$ by their True Envelopes and interpolate fine-structure magnitude and phase continuously from guide ($m=0$) to carrier ($m=1$) with Laroche–Dolson IPL and transient phase reset.
  3. Compute a temporally smoothed **frame-level unvoiced score** (spectral flatness + HF/LF ratio above 2.2 kHz) to transfer consonants (`s/sh/f/t`) smoothly without per-bin flickering.

### 2 — **Braid** *(Time-Domain 2× Oversampled Band-Split Ring / Hilbert SSB + Clustered Interleaving)*
- **Role**: Gritty, metallic, cybernetic intermodulation and sci-fi sound design.
- **Latency**: `512 / 2048 / 4096 * srScale`. **Controls**: `Detail` (cluster density & DSB/SSB blend), `Gamma` (drive & upward grit).
- **DSP**:
  1. Run a continuous **time-domain 2× oversampled cross-modulator** outside the STFT hop loop (eliminating WOLA non-COLA hop-rate buzz): split $A$ and $B$ at `900 Hz`, compute both DSB ring-modulation ($A \cdot B$, yielding crisp $f_A \pm f_B$ sum/difference sidebands) and Hilbert allpass **SSB single-sideband** frequency modulation ($\text{Re}(\hat{A}\hat{B})$), soft-clip gently at 2× rate, decimate, and feed into the STFT window aligned with inputs.
  2. Verify the isolated analytic product at the oversampled rate against SC-015 before adding the double-sideband component.
  3. Combine with log-frequency clustered complex interleaving (`6..64` clusters) converging cleanly to guide at $m=0$ and carrier at $m=1$.

### 3 — **Pulse** *(Short-Window ERB Morph + Noise-Floor-Gated Flux + Transient Phase Reset)*
- **Role**: Tightest STFT morpher for drums, plucks, and rhythmic loop transfer.
- **Latency**: `256 / 512 / 1024 * srScale`. **Controls**: `Detail` (8..64 ERB bands), `Gamma`.
- **DSP**:
  1. Compute `8..64` perceptual ERB band envelopes with an absolute `-58 dBFS` noise floor and attack/hold hysteresis on positive spectral flux $\Phi[b]$.
  2. Morph band envelopes via log-domain geodesic + flux accent; on strong band attacks, perform clean transient phase reset toward the attacking source weighted smoothly by $m$.

### 4 & 5 — **Shape Smooth** & **Shape Crisp** *(Zero-Latency 16/32/48-Band Complex 2-Stage Gammatone Analytic Bank)*
- **Role**: Strictly **0-sample latency** minimum-phase spectral imprinting for live tracking, drums, and impacts.
- **Latency**: **`0` samples** across all resolutions (`SC-007`). **Resolution**: `16` (Fast) / `32` (Balanced) / `48` (Fine) bands. **Controls**: `Gamma`, `Crest`.
- **DSP**:
  1. Log-spaced (`42 Hz – 18 kHz`) 2-stage cascaded complex 1-pole gammatone filters ($z_1 = p z_1 + (1-r) x$, $z_2 = p z_2 + (1-r) z_1$). Each band output $z_2$ is strictly analytic, giving a truly ripple-free instantaneous envelope $|z_2| = \sqrt{\text{Re}^2 + \text{Im}^2}$.
  2. Exact discrete-time (unit-circle $e^{j\omega}$) pre-normalization in `prepare()` across active band count.
  3. Log-domain gain synthesis computed at control rate (every 8 samples) with linear per-sample gain interpolation (zero per-sample `pow`).
  4. **Smooth**: `6 ms / 55 ms` envelope with 3-tap inter-band diffusion. **Crisp**: `0.25 ms / 14 ms` analytic envelope with `Crest` peak expansion. Calibrate the summed bank magnitude and phase against the direct signal at each resolution (SC-010).

### 6 — **Harmonic** *(Temporally Smoothed Composite-Basin Winner-Take-All + True Excess Bleed)*
- **Role**: Clean musical mash-ups, harmonic interlock, spectral ducking.
- **Latency**: `2048 * srScale`. **Controls**: `Bleed`, `Bleed release` (`10..1000 ms`).
- **DSP**:
  1. Detect peak basins on the **composite magnitude spectrum** $M_G[k] + M_C[k]$ so every partial lobe is assigned atomically with no sequential overwrite bias.
  2. Compute winner weight via sharpness $T = 6.0$ ($S_G^6 / (S_G^6 + S_C^6)$) with **per-bin temporal mask smoothing** (fast attack, smooth release) to suppress frame-to-frame musical noise.
  3. Compute **true spectral excess** of the losing input above the winning mask ($\max(0, M_{\text{lose}} - w_{\text{win}} M_{\text{win}})$) held by a leaky peak follower decaying at `Bleed release`.

### 7 — **Resonate** *(Cent-Tracked 48-Mode Birth/Death Resonator Bank + Whitened Excitation + Stereo Spread)*
- **Role**: Tuned strings, bells, glass harmonics, sympathetic ambient cavities.
- **Latency**: `1024 * srScale`. **Controls**: `Ring`, `Gamma`.
- **DSP**:
  1. Extract up to 48 exact sub-bin peaks per frame and match them to persistent resonator slots via **greedy nearest-neighbor matching in cents** ($\pm 150\text{ cents}$ capture window): matched modes glide smoothly; unmatched old modes decay cleanly to silence (**death**); unmatched new peaks spawn at zero gain and fade in at their exact frequency (**birth**) — zero cross-pitch chirping.
  2. **Whitened excitation**: flatten excitation spectral tilt with a high-shelf/pre-emphasis conditioner so upper crystal modes ring clearly alongside fundamentals.
  3. **Stereo spread**: subtle alternating per-mode micro-detune ($\pm 1.5\text{ cents}$) and complementary stereo pan weights across modes, with frequency-dependent natural RT60 damping (`20 ms .. 3.2 s`).
  4. Account for modal density and decay in excitation gain. Apply Formant by moving the gain envelope across tuned modes while preserving their pitch (SC-019).

### 8 — **Clear** *(Full-Band Nyquist Phase-Vocoder IPL + Envelope Glide + Shaped Noise Residual + ERB Loudness)*
- **Role**: Transparent, wide-bandwidth studio fusion up to Nyquist with airy stochastic top-end.
- **Latency**: `1024 / 2048 / 4096 * srScale`. **Controls**: `Detail`, `Gamma`.
- **DSP**:
  1. Fuse tonal bins via **Envelope Glide** + log-geometric fine-structure magnitude and genuine **phase-vocoder peak phase accumulation** with Laroche–Dolson Identity Phase Locking across each peak basin.
  2. Synthesize stochastic bins ($1 - \tau[k]$) using deterministic sample-clocked **decorrelated noise substitution** blended smoothly with source air and shaped by the glided True Envelope up to Nyquist.
  3. Apply **temporally smoothed ERB-band loudness compensation** across 32 ERB bands so the hybrid preserves balanced presence from sub-bass to 20 kHz.
  4. Transition both the tonal phase reference and the peak-lock reference continuously across 50%, sharing stereo weights (SC-016).

### 9 — **Lattice** *(Frequency-Warped LPC + LSF Geodesic Morph + Bidirectional Formant Q + True-Envelope Excitation)*
- **Role**: Liquid vocal-tract cross-synthesis, talking FM/wavetable basses, creature voices.
- **Latency**: `512 / 1024 / 2048 * srScale`. **Controls**: `Detail` (warped order `8..30`), `Gamma` (bidirectional LSF formant contrast).
- **DSP**:
  1. Warp the stereo-linked power spectrum along a Bark/mel bilinear all-pass axis ($\lambda = 0.55$) before inverse FFT autocorrelation + Levinson–Durbin (`P = 8..30`, capped safely for Fast window), giving high perceptual formant resolution in F1–F4 without tracking high-frequency pitch harmonics.
  2. Convert $A_G(z), A_C(z)$ into strictly interlaced **Line Spectral Frequencies (LSF)** $\omega_1 < \dots < \omega_P \in (0, \pi)$ via symmetric/antisymmetric Chebyshev polynomials $P(z), Q(z)$.
  3. Interpolate linearly in **LSF space** (guaranteed minimum-phase and linear formant frequency glide!).
  4. **Bidirectional `Gamma` Formant Contrast**: low `Gamma` pulls adjacent LSF pairs closer together (true formant Q sharpening for liquid neuro-bass talk); high `Gamma` relaxes LSF spacing for natural smooth tubes.
  5. Reconstruct $A_m(z)$ from morphed LSFs, evaluate on the unwarped frequency grid, and excite with **True-Envelope-whitened carrier** (plus unvoiced sibilant transfer).

### 10 — **Fracture** *(IPL-Coherent Blur-Freeze + Deterministic Evolving Hash + Tempo-Grid Sync)*
- **Role**: Reactive cybernetic glitch, liquid-crystal stutters, IDM spectral shards.
- **Latency**: `512 / 2048 / 4096 * srScale`. **Controls**: `Detail` (`8..96` ERB atoms), `Gamma` (hold decay & trigger sensitivity).
- **DSP**:
  1. Compute the transport sixteenth event once per hop for both directions. Each direction may also retrigger on its own guide flux (SC-020).
  2. **IPL-coherent blur-freeze**: smoothly average frozen magnitudes over latch hops and rotate frozen peak basins rigidly around their peak instantaneous frequency (phase-coherent shimmer).
  3. On each strong onset trigger, advance the deterministic atom-routing hash seed from `sample_` so the spectral shard pattern evolves organically while remaining 100 % block-size deterministic.

### 11 — **Voice** *(WORLD/STRAIGHT-Class F0 + Envelope Glide + Aperiodicity Morph)*
- **Role**: Dedicated voice $\leftrightarrow$ voice, voice $\leftrightarrow$ instrument, and creature morphing with independent pitch glide and breath control.
- **Latency**: `1024 / 2048 / 4096 * srScale`. **Controls**: `Detail` (`Pitch follow`: how strongly harmonic pitch glides between $f_{0,G}$ and $f_{0,C}$), `Gamma` (`Breath`: aperiodic breath/noise transfer & formant contrast).
- **DSP**:
  1. Estimate fundamentals $f_{0,G}, f_{0,C}$, F0-adaptive True Envelopes, and per-band **aperiodicity** $a_G[b], a_C[b] \in [0, 1]$ from HPR residual energy.
  2. Let `p` be Pitch and `t = clamp(4m, 0, 1)`. The current pitch exponent is
     `(1 − p) × t²(3 − 2t) + p × m`. Multiply guide F0 by the carrier/guide F0 ratio raised
     to this exponent. Full Pitch gives the semitone-linear trajectory. Preserve the
     65% default separately (SC-012). Use `computeEnvelopeGlide` for spectral colour.
  3. Synthesize harmonic series via 5-bin Hann window-kernel synthesis (when voiced) combined with deterministic shaped aperiodic noise weighted by the morphed aperiodicity and `Breath`, smoothly converging to exact guide/carrier at endpoints.

### 12 — **Convolve** *(Zero-Padded 2N Linear Cross-Convolution)*
- **Role**: Impact $\times$ texture hybrids, glassy metal-from-voice resonances, cinematic trailer sound design (SoundHack / Kyma class).
- **Latency**: `512 / 1024 / 2048 * srScale`. **Controls**: `Detail` (`Smear`: spectral magnitude whitening/smoothing), `Gamma` (`Tilt`: A/B spectral balance & contrast).
- **DSP**:
  1. Zero-pad both $N$-sample windowed inputs $A, B$ to $2N$ and transform with the pre-allocated `2N` FFT plan (zero circular wrap-around aliasing!).
  2. Smooth magnitudes with a `Detail`-controlled spectral kernel and form $|Y[k]| = |A_{\text{sm}}[k]|^{\alpha} |B_{\text{sm}}[k]|^{\beta}$ with cross-convolved phase smoothly transitioning from $\angle G$ ($m=0$) through $\angle A + \angle B$ ($m=0.5$) to $\angle C$ ($m=1$).
  3. Inverse `2N` FFT, take the centered $N$-sample linear overlap-add segment with bounded RMS normalization. At neutral Tilt, shape the interior result with guide onset dynamics so exchanging roles changes articulation (SC-018).

### 13 — **Mosaic** *(Live Concatenative Grain-Matcher on Rolling 2.5 s AUX Buffer)*
- **Role**: Real-time audio mosaicing — talking drums, foley re-triggered by track rhythm, live glitch re-sequencing from AUX history (CataRT class).
- **Latency**: `512 * srScale`. **Controls**: `Detail` (`Grain`: `20..180 ms` grain size), `Gamma` (`Inertia`: feature switching hysteresis).
- **DSP**:
  1. Continuously record stereo AUX into a pre-allocated 2.5 s rolling ring buffer indexed by 48 time-spaced descriptors spanning the buffer. Aggregate hop features between writes and store absolute recording identity with log-RMS, normalized spectral centroid, HF brightness/flatness, and onset flux.
  2. Every grain trigger (or sharp Input A onset), search the 48 live descriptors for the closest feature match to Input A with a `Gamma`-scaled switching penalty (`Inertia`) against jumping from the current recording. Reject expired or unavailable reads (SC-017).
  3. Play matched grains through a dual-head equal-power Hann cross-fader and blend continuously from Input A ($m=0$) through matched AUX grains ($m=0.5$) to live AUX ($m=1$).
  4. Apply the Formant envelope to the grain stream without retuning its playback speed or changing its declared delay (SC-019).

### 14 — **Transplant** *(Decoupled Magnitude / Phase Morph)*
- **Role**: Surgical sound design — borrow one source's exact rhythm, pitch-phase, and transients while wearing the other source's exact spectral colour.
- **Latency**: `512 / 2048 / 4096 * srScale`. **Controls**: `Detail` (`Smooth`: bin-exact magnitude vs. smoothed envelope transplant), `Gamma` (dynamic range).
- **DSP**:
  1. Interpolate spectral magnitude continuously in log-dB between guide and carrier (blending raw bin magnitude with True Envelope according to `Detail`).
  2. Detect tonal peak basins before phase locking (SC-021). Transplant the carrier's intact phase structure onto guide-shaped magnitudes in $U(A \to B)$ and vice versa in $V(B \to A)$, transitioning phase smoothly via transient-aware phase reset near $m \to 0$ so all 4 pad corners remain exact and click-free.

---

## 4. Latency & Control Matrix

Let `s = srScale` (`1` $\le 75\text{ kHz}$, `2` $75\text{–}150\text{ kHz}$, `4` $\ge 150\text{ kHz}$):

| Index | Algorithm | Fast (`0`) | Balanced (`1`) | Fine (`2`) | Resolution Applies | Control 1 (Param) | Control 2 (Param) |
|---:|---|---:|---:|---:|:---:|---|---|
| 0 | **Spectral** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 1 | **Weave** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 2 | **Braid** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 3 | **Pulse** | `256 * s` | `512 * s` | `1024 * s` | Yes | `Detail` | `Gamma` |
| 4 | **Shape Smooth** | `0` | `0` | `0` | Yes (`16/32/48` bands) | `Gamma` | `Crest` |
| 5 | **Shape Crisp** | `0` | `0` | `0` | Yes (`16/32/48` bands) | `Gamma` | `Crest` |
| 6 | **Harmonic** | `2048 * s` | `2048 * s` | `2048 * s` | No | `Bleed` | `Bleed release` |
| 7 | **Resonate** | `1024 * s` | `1024 * s` | `1024 * s` | No | `Ring` | `Gamma` |
| 8 | **Clear** | `1024 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 9 | **Lattice** | `512 * s` | `1024 * s` | `2048 * s` | Yes | `Detail` | `Gamma` |
| 10 | **Fracture** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 11 | **Voice** | `1024 * s` | `2048 * s` | `4096 * s` | Yes | `Pitch` (`Detail`) | `Breath` (`Gamma`) |
| 12 | **Convolve** | `512 * s` | `1024 * s` | `2048 * s` | Yes | `Smear` (`Detail`) | `Tilt` (`Gamma`) |
| 13 | **Mosaic** | `512 * s` | `512 * s` | `512 * s` | No | `Grain` (`Detail`) | `Inertia` (`Gamma`) |
| 14 | **Transplant** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Smooth` (`Detail`) | `Gamma` |

---

## 5. Native Code Decomposition (`< 400` Lines per File, Constitution IX)

- `FusionMorphDsp.h` — Shared state, `MorphControls`, pre-allocated workspace declarations.
- `FusionMorphDsp.cpp` — `prepare()`, `reset()`, WOLA sample clock, `reconfigureWindow()`, `processSample()` orchestration.
- `FusionEnvelope.cpp` — F0-adaptive Iterative Cepstral True Envelope, ERB & atom features, `Gamma` shaping, cubic `warpFormants()`.
- `FusionEnvelopeGlide.cpp` — 1D OT **Envelope Glide** formant warping, 5-frame HPR median decomposition, ERB loudness compensation, transient phase reset.
- `FusionPartials.cpp` — Peak-basin analysis, F0 estimator, mass-splitting log-frequency 1D OT + 5-bin Hann window-kernel `Spectral` synthesis, Laroche–Dolson IPL.
- `FusionSpectralMorph.cpp` — `Weave`, `Braid`, `Pulse`, `Harmonic`, `Clear`, `Fracture` + smoothed frame energy/slew guard + minimal 2 % corner snap.
- `FusionLattice.cpp` — Frequency-warped LPC, symmetric/antisymmetric Chebyshev **LSF** conversion & geodesic morph, bidirectional LSF formant Q sharpening.
- `FusionVoiceConvolve.cpp` — `Voice` (F0 + Envelope Glide + Aperiodicity), `Convolve` (zero-padded 2N linear cross-convolution), `Transplant` (decoupled mag/phase).
- `FusionBraidTime.cpp` — Continuous time-domain 2× oversampled band-split Ring + Hilbert SSB modulator (`Braid`) & live rolling-buffer `Mosaic` concatenative grain engine.
- `FusionShapeBank.cpp` — Zero-latency 16/32/48-band complex 2-stage Gammatone analytic filter bank (`Shape Smooth` & `Shape Crisp`) with discrete unit-circle normalization and control-rate log gains.
- `FusionResonateBank.cpp` — Cent-tracked 48-mode birth/death modal resonator bank (`Resonate`) with whitened excitation and stereo spread.
