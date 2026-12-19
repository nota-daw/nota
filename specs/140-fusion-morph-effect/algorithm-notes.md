# Algorithm notes — Nota Fusion (input to `research.md`)

Background for the plan phase of [spec.md](spec.md). These are initial candidate DSP notes;
`research.md` settles architectural choices, and **[`algorithms-dsp.md`](algorithms-dsp.md)**
contains the full, authoritative mathematical DSP specification for all **11 algorithms**
(including Iterative Cepstral True Envelope, 1D Optimal Transport, All-Pole LPC/LAR `Lattice`,
Flux-Triggered Spectral-Atom Micro-Freeze `Fracture`, 32-band Analytic SVF `Shape`, and
48-mode Exact-Frequency `Resonate`). Everything below is standard, published DSP.

## Building blocks already in the engine

- `nota/math/Fft.h` + `RealFft.cpp`, `Windowing.cpp`, `ComplexOps.h` — real FFT, windows,
  complex helpers.
- `nota/dsp/primitives/` — `Convolution` (zero-latency partitioned), `SvfFilter`,
  `BiquadCascade`, `CompensationDelay`, `DelayLine`, `Oversampler`, `Envelope`,
  `SpectrumAnalyzer`.
- `Device` already has sidechain feed (`feedSidechain`, `acceptsSidechain`), `loadFile`,
  `latencySamples()` and `isLatencyConfigurationParam()`.

## Common frame

Most algorithms share one short-time Fourier (STFT) analysis / overlap-add resynthesis frame:

- Analyse A and B with the same window, size `N` and hop `H` (e.g. Hann, 75 % overlap).
  Resolution Fast / Balanced / Fine ≈ `N` = 512 / 2048 / 4096 at 44.1 kHz, scaled with the
  sample rate so the character does not change with Fs. Latency ≈ `N` (analysis) — report it.
- Split each frame into a **spectral envelope** (tone colour / formants) and a **fine
  structure** (harmonics, pitch, noise): cepstral smoothing (low-quefrency lifter) or a
  "true envelope" iteration; LPC as a cheaper alternative.
- **Directional transforms.** `U = T(A → B, m)` with `U(0) = A`, `U(1) = B`; `V = T(B → A, m)`
  with `V(0) = B`, `V(1) = A`. Output `M = cos(πd/2)·U + sin(πd/2)·V` (equal power on
  `d` = Direction). This gives the pad's corners: bottom-left A, top-left B, bottom-right B,
  top-right A; the bottom edge is a plain cross-fade. Because `U` and `V` keep different
  carriers (phase / fine structure of A for `U`, of B for `V`), Direction changes rhythm and
  timbre even at fixed Morph. To make the corners exact, the transforms must reduce to the
  identity at `m = 0` and to the other input's spectrum at `m = 1` (perfect-reconstruction
  window / overlap).
- Interpolate magnitudes in the log domain (dB) to avoid the "two sounds at once" effect of a
  linear magnitude mix; take phase from the dominant carrier, with phase locking around peaks
  (identity phase locking) to avoid phasiness.
- Smooth Morph / Direction per frame and per sample (one-pole) to avoid zipper noise.
- Fixed internal hop independent of host block size → bit-identical renders at any block size.

## Per algorithm (candidates)

| Algorithm | Candidate technique | Controls |
|---|---|---|
| **Spectral** | Envelope and fine structure separated (cepstral); envelope interpolated in log domain, fine-structure / feature weights moved by `m`; locked phases. At Detail = 0 the envelope collapses to broadband energy → plain amplitude modulation. | Detail = lifter order; Gamma = exponent on magnitudes before recombination (dynamic range of components). |
| **Weave** | Complex-domain interlacing: per bin, magnitude `|A|^(1−m)·|B|^m` (log interpolation) with phase from the carrier, plus band-wise envelope correction to keep harmonic distortion low. | Detail = smoothing bandwidth of the correction; Gamma. |
| **Braid** | Plain complex interpolation of the spectra (real / imaginary weighted by `m`) with only partial magnitude normalisation; keeps more of the originals, more distortion. | Detail; Gamma. |
| **Pulse** | Short window; ~40 ERB-band compact magnitudes interpolated, applied as band gains to the carrier's own STFT (timing kept). | Detail = band count; Gamma. |
| **Shape Smooth** | Zero latency: the other input's smoothed spectral envelope (side-path STFT) drives a minimum-phase filter bank (e.g. 32–48 SVF band-pass / peaking bands) on the carrier in the time domain. Smooth = slower envelope. | Gamma; Crest = peak emphasis of the envelope (crest-factor expansion). |
| **Shape Crisp** | Same as Smooth with a fast envelope (short attack) and a transient-favouring detector. | Gamma; Crest. |
| **Harmonic** | Peak picking on both spectra; keep the louder peak / partial at each frequency region (weighted by `m`), resynthesise; Bleed passes a share of each original spectrum where it differs from the hybrid, decaying with Bleed release. | Bleed; Bleed release. |
| **Resonate** | Two banks (A → B, B → A) of high-Q minimum-phase band-pass resonators tuned to the dominant peaks of one input, excited by the other. | Ring = Q / decay; Gamma. |
| **Clear** | Large `N` with zero padding, full-band magnitude fusion up to Nyquist, window-RMS compensation. | Detail; Gamma. |

**Detail** ≈ cepstral lifter cut-off / band count (per algorithm).
**Gamma** ≈ exponent applied to component magnitudes: 1 = follow dynamics fully, lower =
compress the components' dynamic range (a quiet input stays represented).

## Transient keep

- Detect onsets on A and B (spectral flux or a fast / slow envelope-follower difference, with a
  lower sensitivity in the bass band), split each input into a transient and a residual part
  (time-domain gate with smooth fades of length **Length**, or per-bin transient / stationary
  separation).
- Feed the residuals to the morph; delay the transient parts by the morph's latency and add
  them back, balanced by the pad, scaled by **Amount** (0–2).
- **Punch** = sharp onset detection with high threshold; **Fine** = lower threshold and
  shorter events, catching small events inside sustained sounds.

## Formant shift

- Warp the spectral envelope along frequency by `2^(s/12)` (s = semitones, ±24 → ×4 / ÷4)
  while keeping the fine structure: divide the frame by its envelope, multiply by the warped
  envelope. Clamp at Nyquist and DC. Shift transients optionally (their own envelope).

## File source (concatenative synthesis / audio mosaicing)

- Off-thread: decode, resample to project rate, cut into slices (size from Slice size, or
  16th notes from the file tempo), measure per slice: RMS, peak, spectral centroid (over the
  Spectral range: Wide / Speech ≈ 100 Hz–8 kHz / Full 0–20 kHz), time position. Hand over an
  immutable snapshot to the audio thread.
- Audio thread: measure the same feature on Input A over an analysis window; at each trigger
  (slice end or 16th grid) choose the nearest slice in feature space (pre-sorted table →
  binary search, no allocation); **Inertia** = hysteresis / switching cost; **Skip silence**
  excludes slices under a floor; **Trigger threshold** holds the current slice on quiet input;
  **Slice fade** = equal-power crossfade at joins.
- Zones: each zone maps a range of A's feature to a range of slices sorted by its own feature;
  lower-numbered zone wins on overlap.
- Tempo guess without metadata: choose the bar count in {1, 2, 4, 8} whose implied tempo is
  closest to the 70–180 BPM range.

## Mixer, reverb, limiter

- Delay-compensate the Input A, Input B and File-source channels by the morph latency so all
  four channels line up.
- Low / high cut: 12 dB/oct SVF high-pass / low-pass per channel.
- Reverb: a small FDN (`Hadamard.h` exists) with size / damping.
- Limiter: soft knee, short look-ahead (its latency included in the report) or zero-latency
  clipper-style — decide in research.
