# Detailed DSP Specification: Nota Fusion Morphing Algorithms

**Feature**: `140-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340` | **Status**: Detailed Algorithm Architecture

This document defines the exact real-time DSP mathematics, signal-flow architecture, perceptual design goals, and glitch/sound-design behavior of all **11 morphing algorithms** and shared spectral stages in **Nota Fusion**. Every algorithm uses published, standard DSP techniques (real-time iterative True Envelope cepstral analysis, 1D Optimal Transport / Wasserstein spectral transport, Laroche–Dolson identity phase locking, Levinson–Durbin all-pole LPC/LAR lattice synthesis, analytic-quadrature TPT SVF filter banks, exact-frequency modal resonator banks, and flux-triggered spectral atom micro-freeze), with zero third-party dependencies and zero audio-thread allocations (`AR-6`).

---

## 1. Acoustic Diagnosis & Design Principles

A professional structural audio morpher (in the class of Zynaptiq MORPH 3 Pro, capable of both seamless organic hybrids and aggressive, liquid, glitchy sound design such as vocal-into-FM-bass talking textures, cybernetic spectral shatters, and formant-shifted creatures) requires six structural properties that naive vocoders or dry-wet cross-faders fail to achieve:

1. **True Source–Filter Decoupling (Iterative Cepstral True Envelope)**
   Linear-domain boxcar RMS smoothing fills in the $-25\text{ to }-40\text{ dB}$ valleys between vocal/instrument formants and introduces rectangular frequency-domain ringing. Using **Iterative Cepstral True Envelope** estimation (Imai & Abe 1979; Röbel & Rodet 2005) in the log-magnitude domain hugs the upper peak contour tightly with zero Gibbs ringing, yielding razor-sharp formant contrast and flat, artifact-free fine-structure whitening $F[k] = X[k] / E[k]$.

2. **True Continuous Structural Parameterization Across $m \in [0, 1]$**
   Every algorithm computes a continuous structural morph as a function of `Morph` $m \in [0, 1]$, rather than dry-fading a static midpoint vocoder snapshot into the dry inputs. Across the interior $m \in [0.08, 0.92]$, the output is 100% unified hybrid synthesis with zero dual-layer ghosting. A narrow boundary taper ($m < 0.08$ and $m > 0.92$) guarantees exact bit-level WOLA pass-through at all four corners of the pad (`FR-009`).

3. **Tonal vs. Stochastic (Harmonic / Noise) Separation**
   Human speech, acoustic percussion, foley, and glitch textures contain both coherent pitched harmonics and broadband stochastic components (sibilants `"s"`, `"sh"`, `"f"`, breath air, snare wire, glass shatter). Separating bins via inter-frame phase predictability $\tau[k] \in [0, 1]$ allows pitched partials to fuse via phase-locked / optimal-transport synthesis while stochastic air and consonants pass cleanly without turning into buzzy vocoder artifacts.

4. **Per-Component Dynamic Equalization (`Gamma` / Amp Sense)**
   Rather than acting merely as a broadband scalar, `Gamma` shapes **per-bin / per-band spectral dynamic range** before recombination:
   $$E_{\text{eff}}[k] = E_{\text{rms}} \cdot \left(\frac{\max(E[k], \epsilon_{\text{floor}})}{E_{\text{rms}} + \epsilon}\right)^{\gamma}, \qquad \gamma = 0.25 + 0.90 \cdot \text{Gamma}$$
   - Low `Gamma` ($\gamma \to 0.25$): intense spectral upward compression (OTT-like lifting of quiet overtones, room air, foley micro-pings, and subtle vocal details) plus cross-input loudness equalization — essential for dense, aggressive, glitchy sound design.
   - High `Gamma` ($\gamma \to 1.15$): full natural dynamics with expanded peak contrast — surgical, clean, punchy transitions.

5. **Dual-Direction Geometry ($U = T(A \to B, m)$ and $V = T(B \to A, m)$)**
   Both directional transforms run simultaneously on every hop/sample and blend via equal-power horizontal `Direction` $d \in [0, 1]$:
   $$M = \cos\!\left(\tfrac{\pi}{2} d\right) U + \sin\!\left(\tfrac{\pi}{2} d\right) V$$
   In $U(A \to B)$, $A$ supplies the primary articulation/envelope trajectory as $m$ transforms $A$ into $B$; in $V(B \to A)$, roles reverse ($B$ transforms into $A$). Because $U(0)=A$, $U(1)=B$, $V(0)=B$, $V(1)=A$:
   - Corners are exact: $(0,0)\!=\!A$, $(0,1)\!=\!B$, $(1,0)\!=\!B$, $(1,1)\!=\!A$.
   - Bottom edge ($m=0$) is a pure equal-power $A \leftrightarrow B$ cross-fade.

6. **Perceptually Neutral Energy & Slew-Rate Control**
   Frame output energy is matched smoothly to the log-interpolated target energy of $A$ and $B$ without crushing broadband high-frequency transients or sibilants. An L2 spectral slew-rate guard prevents sweep-induced constructive-interference overshoots on pure tonal sweeps (`SC-003`) while preserving crisp upper-band air on dense broadband audio.

---

## 2. Shared STFT Analysis & Synthesis Framework

All STFT-based algorithms share one deterministic, sample-clocked (`uint64_t sample_`) WOLA frame:

- **Windowing**: Periodic `sqrt-Hann` analysis and synthesis windows of length $N$ with hop $H = N/4$ (75% overlap). Because $\sum_{r=0}^{3} w^2[n + rH] = 2.0$ identically, unscaled `RealFft::forwardPacked` + `inversePacked` multiplied by $0.5 / N$ gives exact unity reconstruction (`< 1e-6` error) independent of host callback buffer size (`SC-004`).
- **Sample-Rate Scaling**: `srScale = 1` ($\le 75\text{ kHz}$), `2` ($75\text{–}150\text{ kHz}$), `4` ($\ge 150\text{ kHz}$), capped at `kMaxWindow = 16384`.
- **Packed Bin 0 Handling**: `RealFft` packs `{DC, Nyquist}` as `{real, imag}` in bin 0; all spectral algorithms process bins $k \in [1, N/2 - 1]$ as complex frequency bins and handle real DC and Nyquist separately.

### 2.1 Iterative Cepstral True Envelope (`computeTrueEnvelope`)

For a stereo-linked magnitude spectrum $M[k] = \sqrt{|X_L[k]|^2 + |X_R[k]|^2}$:

1. Compute clamped log-magnitude $L_0[k] = \ln(\max(M[k], 10^{-5} \cdot M_{\text{rms}} + 10^{-10}))$ for $k = 0 \dots N/2$.
2. Map `Detail` $\in [0, 1]$ to cepstral quefrency order $Q$:
   - `Detail` $\le 0.005$: $Q = 1$ (DC bin only $\implies$ flat broadband envelope $\implies$ pure amplitude modulation, satisfying US3-7).
   - `Detail` $> 0.005$: $\tau_q = 0.00025 \cdot 26^{\text{Detail}}\text{ s}$ ($0.25\text{ ms} \dots 6.5\text{ ms}$), $Q = \text{clamp}(\text{round}(\tau_q \cdot f_s), 2, N/4)$.
3. Define a raised-cosine cepstral lowpass operator $\mathcal{L}_Q(A)$ using the prepared `RealFft`:
   - Pack real even spectrum $\{A[0], A[N/2]\}, \{A[1], 0\}, \dots, \{A[N/2-1], 0\}$.
   - Compute `inversePacked` $\to c[0 \dots N-1]$.
   - Multiply $c[0]$ by $1/N$; for $1 \le q < Q$, multiply $c[q]$ and $c[N-q]$ by $\frac{1}{2N}(1 + \cos(\pi q / Q))$; zero $c[Q \dots N-Q]$.
   - Compute `forwardPacked` $\to$ smoothed log-envelope $C[0 \dots N/2]$.
4. Iterate $R = 3$ peak-hugging passes with over-relaxation ($\lambda = 0.45$):
   $$C^{(r)} = \mathcal{L}_Q\!\left(A^{(r-1)}\right), \qquad A^{(r)}[k] = \max\!\left(L_0[k],\, C^{(r)}[k]\right) + \lambda \max\!\left(0,\, L_0[k] - C^{(r)}[k]\right)$$
   followed by a final smoothing pass $C_{\text{final}} = \mathcal{L}_Q(\max(L_0, C^{(R)}))$.
5. Output linear True Envelope $E[k] = \exp(\text{clamp}(C_{\text{final}}[k], -24, 12))$ and log-envelope $\ell[k] = C_{\text{final}}[k]$.

### 2.2 Per-Bin Instantaneous Frequency & Tonal/Stochastic Confidence

For every bin $k \in [1, N/2 - 1]$:
- Stereo-linked cross-spectrum across hop $H = N/4$:
  $$P[k] = X_L[k] X_{L,\text{prev}}^*[k] + X_R[k] X_{R,\text{prev}}^*[k]$$
- Expected hop phase undo $u_k = e^{-j \pi k / 2} \in \{1, -j, -1, j\}$ yields fractional bin offset:
  $$\Delta\omega[k] = \frac{\arg(P[k]\, u_k)}{\pi/2} \in [-2, +2], \qquad \hat{f}[k] = k + \Delta\omega[k]$$
- Stationarity / phase coherence:
  $$\text{coh}[k] = \frac{|P[k]|}{M[k]\, M_{\text{prev}}[k] + \epsilon} \cdot \frac{1}{1 + 3.5\,(\Delta\omega[k] - \Delta\omega_{\text{prev}}[k])^2}$$
- Tonal confidence $\tau[k] = \text{smoothStep}\!\left(\frac{\text{coh}[k] - 0.22}{0.48}\right) \in [0, 1]$:
  - $\tau \approx 1$: harmonic partials, pitched instruments, synth oscillators.
  - $\tau \approx 0$: breath, sibilants (`s/sh/f/t`), snare noise, glass/rain stochastic textures.

### 2.3 Studio-Grade Formant Shift ($\pm 24$ Semitones)

Applied to the synthesized hybrid spectrum $Y[k]$ when `Formant on` is active (`scale` $= 2^{-s / 12}$):

1. Extract the hybrid's True Envelope $\ell_Y[k] = \ln E_Y[k]$ at fixed vocal-tract quefrency ($\tau_q = 1.6\text{ ms}$).
2. For each bin $k \in [1, N/2 - 1]$, evaluate source bin $u = k \cdot \text{scale}$:
   - Inside $u < 0.84 \cdot (N/2)$: evaluate $\ell_{\text{warp}}[k]$ via **Catmull–Rom cubic interpolation** on $\ell_Y$ (zero spectral kinks).
   - Above the high-frequency knee ($u \ge 0.84 \cdot (N/2)$ when shifting down, up to $-24\text{ st}$): smoothly blend toward a gentle $-6\text{ dB}$ high-shelf tracking $\ell_Y[k]$ instead of clamping to the dead Nyquist bin. This prevents the classic "brick-wall lowpass mud" at $-12\text{ to }-24\text{ st}$ and preserves crisp top-end consonant/cybernetic air.
3. Apply per-bin formant ratio $g[k] = \text{clamp}(\exp(\ell_{\text{warp}}[k] - \ell_Y[k]), 0.05, 16.0)$ and normalize frame RMS back toward the pre-shift hybrid RMS (clamped to $[0.55, 1.85]$) so $\pm 24\text{ st}$ sweeps stay level-stable.

---

## 3. The 11 Morph Algorithms

### Algorithm 0 — **Spectral** *(1D Optimal Transport + True Envelope + Tonal/Stochastic Morph)*

- **Role**: Flagship all-round organic & tonal morpher (voice $\leftrightarrow$ cello, creature growl $\leftrightarrow$ lion roar, polyphonic pads & chords, vocal $\leftrightarrow$ FM bass).
- **Latency**: `512` (Fast) / `2048` (Balanced) / `4096` (Fine) $\times \text{srScale}$.
- **Controls**: `Detail` (True-Envelope order & transport cluster sharpness; at `0.0` collapses to broadband AM), `Gamma` (per-component dynamic equalization & spectral upward compression).
- **DSP Pipeline** (for $U = T(A \to B, m)$ with guide $G = A$, carrier $C = B$; reversed for $V$):
  1. **Peak-Basin Decomposition**: Detect stereo-linked spectral maxima in $G$ and $C$, refine sub-bin frequencies $\hat{f}_i$ via phase-vocoder $\Delta\omega$ (with parabolic fallback on transients), and assign each peak its **region of influence (basin)** $[l_i, r_i]$ bounded by adjacent local spectral valleys. Each basin $i$ carries probability mass $w_i = \sum_{k \in [l_i, r_i]} \tau[k] \cdot M[k]^2$ (normalized to $\sum w_i = 1$).
  2. **Harmonic Series Lock & Exact 1D Optimal Transport (Henderson & Solomon, DAFx-19)**:
     - First check if both $G$ and $C$ exhibit clean harmonic series ($f_{0,G}, f_{0,C}$): when both are strongly harmonic, lock harmonic order $n \leftrightarrow n$ so corresponding overtones travel in lockstep.
     - For general polyphonic, inharmonic, chordal, or complex sound-design material, run an **exact $O(K_G + K_C)$ two-pointer 1D Optimal Transport merge** over the sorted cumulative mass distributions of $G$'s and $C$'s peak basins:
       - While both pointers remain valid, transport mass $\delta = \min(\text{rem}_G[i], \text{rem}_C[j])$ from peak $i$ at $f_G[i]$ to peak $j$ at $f_C[j]$ to interpolated frequency:
         $$f_{\text{target}} = (1 - m_{\text{eff}})\, f_G[i] + m_{\text{eff}}\, f_C[j]$$
         where $m_{\text{eff}} = \min(1, 2 \cdot \text{Detail}) \cdot m$ (at `Detail = 0`, no frequency transport occurs — pure broadband AM!).
       - Keep persistent phase-rotation oscillators per tracked peak across hops so transported partials glide smoothly with continuous instantaneous phase (`Identity Phase Locking` across the entire basin $[l, r]$, preserving stereo phase difference $L/R$ inside every partial!).
       - Distribute fractional bin displacement $\Delta = f_{\text{target}} - f_{\text{src}}$ onto adjacent synthesis bins with opposite-sign half-window parity so fractional-bin pitch glides are free of AM flutter.
  3. **True-Envelope Geodesic + Stochastic Residual Transfer**:
     - Interpolate `Gamma`-shaped True Envelopes in the log domain:
       $$\ell_m[k] = (1 - m)\,\ell_{G,\gamma}[k] + m\,\ell_{C,\gamma}[k]$$
       Wait: to make $U(A\to B)$ and $V(B\to A)$ audibly distinct at the same $m$, weight the envelope contour toward the guide ($w_G = (1 - m)^{0.75}$) while taking fine carrier structure from the carrier's transported basins as $m$ rises!
     - For low-tonality / diffuse bins ($1 - \tau[k]$), transfer stochastic noise energy using the interpolated True Envelope so unvoiced consonants (`s`, `sh`, `f`), breath, and transient air remain intact rather than vanishing.

---

### Algorithm 1 — **Weave** *(True-Envelope Whitened Complex Interlacing + Sibilant Preservation)*

- **Role**: Clean, hyper-articulate "talking" cross-synthesis (voice on FM/wavetable bass, choir on strings, speech on pad) with low harmonic distortion.
- **Latency**: `512` / `2048` / `4096` $\times \text{srScale}$.
- **Controls**: `Detail` (True-Envelope formant resolution), `Gamma` (per-bin spectral compression & dynamic leveling).
- **DSP Pipeline**:
  1. Extract `Gamma`-shaped True Envelopes $E_G[k], E_C[k]$ and locally whitened complex fine structures:
     $$F_G[k] = \frac{G[k]}{E_G[k] + \epsilon}, \qquad F_C[k] = \frac{C[k]}{E_C[k] + \epsilon}$$
  2. Compute the continuous directional envelope geodesic (biased so $U$ imprints $A$'s vocal/rhythmic articulation strongly onto $B$, while $V$ imprints $B$ onto $A$):
     $$E_{\text{weave}}[k] = E_G[k]^{\alpha(m)} \cdot E_C[k]^{1 - \alpha(m)}, \qquad \alpha(m) = \sin\!\left(\tfrac{\pi}{2}(1 - m)\right)^{0.85} \cdot (1 - m)^{0.15} + \tfrac{1}{2}\sin(\pi m) \cdot 0.35$$
     (Notice $\alpha(0)=1 \implies E_G$, $\alpha(1)=0 \implies E_C$, and at $m=0.5$, $\alpha \approx 0.72$ so the guide's vowel formants slice deeply and cleanly through the carrier!).
  3. **Phase-Coherent Complex Fine-Structure Interlacing**:
     - Lock carrier phases around local carrier peaks (Identity Phase Locking) to eliminate phasiness.
     - Compute geometric fine-structure magnitude $|F_{\text{int}}[k]| = |F_G[k]|^{(1-m)\cdot 0.55} \cdot |F_C[k]|^{1 - (1-m)\cdot 0.55}$ mapped onto the dominant carrier phase vector $\hat{u}_C[k] = C[k]/(|C[k]|+\epsilon)$ (transitioning smoothly to $\hat{u}_G[k]$ near $m \to 0$).
  4. **Unvoiced Sibilant & Breath Preservation**:
     - Above $2.2\text{ kHz}$, compute unvoiced consonant weight $s[k] = (1 - \tau_G[k]) \cdot \text{smoothStep}\!\left(\frac{f_k - 2200}{2600}\right) \cdot \frac{E_G[k]}{E_G[k] + E_C[k] + \epsilon}$.
     - Blend guide's natural unvoiced spectrum proportionally to $s[k] \cdot \sin(\pi m)$ so `"s"`, `"t"`, `"k"`, `"ch"`, and breath remain crisp even when the carrier is a dark low-passed sub/FM bass.

---

### Algorithm 2 — **Braid** *(Clustered Complex Interleaving + Sub-Band Cross-Modulation — Glitch / Neuro)*

- **Role**: Raw, gritty, cybernetic, glitchy interlacing that retains aggressive fragments of both sources with rich harmonic & intermodulation distortion — built for Au5-style bass design, robotic speech, sci-fi weapons, and IDM percussion.
- **Latency**: `512` / `2048` / `4096` $\times \text{srScale}$.
- **Controls**: `Detail` (interleaving cluster granularity & nonlinear cross-mod drive), `Gamma` (aggressive spectral upward compression & harmonic grit).
- **DSP Pipeline**:
  1. **Perceptual Log-Frequency Cluster Interleaving**:
     - Divide the log-frequency axis into $N_{\text{cl}} = 6 + \text{round}(58 \cdot \text{Detail})$ perceptual clusters (`6` huge chunky slabs at low `Detail` $\to$ `64` razor-sharp metallic teeth at high `Detail`).
     - Alternate cluster ownership between $G$ and $C$ modulated continuously by $m$ and local energy dominance: even clusters bias toward $G$-imprinted-by-$C$, odd clusters bias toward $C$-imprinted-by-$G$, creating unmistakable raw spectral weaving with partial magnitude normalization (retaining phase interference character!).
  2. **Localized Sub-Band Cross-Modulation (Clean Sum/Difference Sidebands)**:
     - Band-limit $A$ and $B$ below $f_s / 4$ and split into 2 coarse time-domain bands (low-mid `< 900 Hz` and high-mid `900 Hz .. Fs/4`) before time-domain multiplication, then re-transform to frequency domain (`product_[ch]`).
     - Splitting low-mid vs high-mid prevents sub-bass fundamentals from muddying high frequencies while still synthesizing crystal-clear **sum and difference sidebands** $f_A \pm f_B$ (e.g., $220 + 440 \to 660\text{ Hz}$).
     - Shape the sideband spectrum with the `Gamma`-compressed True Envelope of the guide and inject scaled by $\sin(\pi m) \cdot (0.35 + 1.35 \cdot \text{Detail})$.
  3. **Spectral Soft-Clip / Upward Grit (`Gamma`)**:
     - At low `Gamma`, upward-compress quiet interleaved bins and apply gentle complex soft-saturation $z \mapsto z / (1 + \beta |z|)$ on overdriven peaks so the hybrid stays thick, aggressive, and controlled.

---

### Algorithm 3 — **Pulse** *(Short-Window Flux-Locked Perceptual ERB Morph)*

- **Role**: Tightest STFT algorithm for drums, percussive loops, plucks, and glitch rhythm transfer.
- **Latency**: `256` (Fast) / `512` (Balanced) / `1024` (Fine) $\times \text{srScale}$.
- **Controls**: `Detail` (ERB band count `8..64`; low = chunky rhythmic gating, high = surgical drum-to-synth articulation), `Gamma` (per-band dynamic compression).
- **DSP Pipeline**:
  1. Compute compact ERB-band RMS magnitudes $E_G[b], E_C[b]$ across $B = 8 + \text{round}(56 \cdot \text{Detail})$ perceptual ERB bands (precomputed ERB warp table in `StftPlan`).
  2. Compute **band-wise positive spectral flux**:
     $$\Phi_G[b] = \max\!\left(0,\, \frac{E_G[b] - E_{G,\text{prev}}[b]}{E_G[b] + \epsilon}\right), \qquad \Phi_C[b] = \max\!\left(0,\, \frac{E_C[b] - E_{C,\text{prev}}[b]}{E_C[b] + \epsilon}\right)$$
  3. Interpolate `Gamma`-shaped band envelopes in log-dB continuously with $m$, boosted by transient flux emphasis $(1 + 0.85 \max(\Phi_G[b], \Phi_C[b]))$:
     $$E_{\text{pulse}}[b] = E_{G,\gamma}[b]^{(1-m)} \cdot E_{C,\gamma}[b]^{m} \cdot \left(1 + 0.65\,\Phi_{\text{dom}}[b]\right)$$
  4. **Flux Phase Lock**: Whenever band $b$ exhibits a sharp attack ($\Phi_G[b] > 0.35$ or $\Phi_C[b] > 0.35$), dynamically route that band's fine-structure phase toward the attacking source (weighted by $m$) instead of blindly forcing the non-attacking carrier's phase. Result: snare snaps, kick punches, and hi-hat ticks land with zero pre-echo smearing!

---

### Algorithms 4 & 5 — **Shape Smooth** & **Shape Crisp** *(Zero-Latency 32-Band Analytic TPT SVF Filter Bank)*

- **Role**: Strictly **0-sample latency** minimum-phase spectral imprinting for live tracking, drums, breaking objects, and punchy sound design.
- **Latency**: **`0` samples** (guaranteed exact `SC-007`).
- **Controls**: `Gamma` (per-band envelope dynamic compression `0.25..1.15`), `Crest` (per-band fast-to-slow peak/attack emphasis).
- **DSP Pipeline**:
  1. **32-Band Flat-Normalized Cascaded TPT SVF Bank**:
     - 32 logarithmically spaced bands from $42\text{ Hz}$ to $\min(18000\text{ Hz}, 0.45 f_s)$ (~3.65 bands/octave, $Q = 3.2$).
     - Each band runs a 2-stage cascaded Zavalishin TPT SVF (`svf1 -> svf2`) with unity-peak bandpass normalization $y_1 = k \cdot \text{bp}_1$, followed by `svf2.processAll(y_1, lp_2, bp_2, hp_2, notch_2)`:
       - Band output: $b_i[n] = k \cdot \text{bp}_2$ (4th-order bandpass, $-12\text{ dB/oct}$ skirts on both sides, cleanly separating vocal F1/F2/F3 formants!).
       - Exact 90° band-limited quadrature partner: $q_i[n] = \frac{1}{2} k (\text{hp}_2 - \text{lp}_2)$.
       - **Zero-Latency Ripple-Free Analytic Envelope**:
         $$a_i[n] = \sqrt{b_i[n]^2 + q_i[n]^2}$$
         Because $b_i$ and $q_i$ are in exact quadrature at $f_{c,i}$ and band-limited by stage 1, $a_i[n]$ has **zero $2 f_c$ rectifier ripple**!
     - During `prepare()`, compute exact analytical bank frequency response $H_{\text{sum}}(f_{c,i}) = \left|\sum_j (-1)^j H_j(j 2\pi f_{c,i})\right|$ and store per-band reconstruction weights $w_i = (-1)^i / |H_{\text{sum}}(f_{c,i})|$ so the unmodulated bank reconstructs flat within $\pm 0.5\text{ dB}$ across the full audio band.
  2. **Smooth vs. Crisp Envelope Dynamics**:
     - **Shape Smooth**: Asymmetric silky smoothing (`6 ms` attack / `55 ms` release, `140 ms` slow reference) plus 3-tap `[0.15, 0.70, 0.15]` inter-band envelope diffusion for creamy, fluid vocal/pad imprinting.
     - **Shape Crisp**: Exploits the ripple-free analytic envelope for sub-millisecond tracking (`0.25 ms` attack / `14 ms` release, `40 ms` slow reference) with zero AM-buzz artifacts! `Crest` drives nonlinear peak expansion:
       $$e_i = e_{\text{fast},i} \cdot \left(1 + 1.8 \cdot \text{Crest} \cdot \text{clamp}\!\left(\frac{e_{\text{fast},i}}{e_{\text{slow},i} + 10^{-5}} - 1.15,\, 0,\, 3.0\right)\right)$$
  3. **Continuous Per-Band Morph & Zero-Latency Formant Shift**:
     - Formant shift warps band index continuously by $\Delta b = -s / \Delta_{\text{st}}$ (cubic/linear interpolation across the 32 log bands).
     - Inside every band, compute continuous log-geodesic target envelope $e_{U,i} = e_{A,i}^{(1-m)} e_{B,i}^{m}$ shaped by `Gamma`, scale normalized carrier band $b_{\text{car},i} / (e_{\text{car},i} + \epsilon)$ with adaptive silence floor, and blend cleanly to exact unaltered raw $A$/$B$ within the narrow edge taper ($m < 0.08$ or $m > 0.92$).

---

### Algorithm 6 — **Harmonic** *(Peak-Lobe Winner-Take-All Harmonic Competition + Leaky Bleed)*

- **Role**: Instant musical mash-ups, clean multi-instrument harmonic interlock, photo-real SFX combinations, and spectral-ducking glitch textures.
- **Latency**: `2048` $\times \text{srScale}$.
- **Controls**: `Bleed` (how much non-winning spectral excess passes through), `Bleed release` (`10..1000 ms` leaky hold decay).
- **DSP Pipeline**:
  1. Partition the spectrum into coherent local peak basins (using detected spectral peaks and intervening valleys on the composite spectrum $M_G[k] + M_C[k]$) so an entire partial lobe (main lobe + side bins) is decided as a single atomic unit — eliminating garbled split-lobe beating!
  2. Within each basin $p$, compute $m$-weighted basin energy:
     $$S_G(p) = (1 - m_{\text{dir}}) \sum_{k \in p} M_G[k]^2, \qquad S_C(p) = m_{\text{dir}} \sum_{k \in p} M_C[k]^2$$
     (with slight directional bias between $U$ and $V$ so `Direction` selects which input holds advantage at equal loudness).
  3. Compute sharp soft-max winner weights ($T = 6.0$ competition sharpness):
     $$w_G(p) = \frac{S_G(p)^3}{S_G(p)^3 + S_C(p)^3 + \epsilon}, \qquad w_C(p) = 1 - w_G(p)$$
     The winning input supplies the coherent complex lobe intact!
  4. **Leaky Spectral Bleed**: Where the *losing* source carries excess energy above a threshold, update a per-bin leaky envelope `bleedState_[d][k] = max(bleedState_[d][k] * release, excess[k])`, letting shimmering ghosts of the losing sound pass through scaled by `Bleed` and lingering for `Bleed release` ms.

---

### Algorithm 7 — **Resonate** *(Look-Ahead STFT-Guided 48-Mode Exact-Frequency Resonator Bank)*

- **Role**: Lush, musical, cavernous tuned-string / crystal-bell / singing-pipe sympathetic resonances — completely free of metallic FFT-bin quantization!
- **Latency**: `1024` $\times \text{srScale}$ (matching look-ahead analysis window; exact latency alignment with dry corners).
- **Controls**: `Ring` (modal Q / RT60 decay from `20 ms` tight woody/glass body up to `3.2 s` shimmering cathedral of tuned strings), `Gamma` (modal amplitude compression — low `Gamma` makes quiet upper harmonics ring loudly alongside fundamentals).
- **DSP Pipeline**:
  1. **Look-Ahead Exact Sub-Bin Peak Tracking (STFT $N=1024, H=256$)**:
     - Detect up to $M = 48$ strongest stereo-linked spectral peaks per frame in $A$ and $B$ with exact sub-bin frequency $f_p \in [40\text{ Hz}, 0.44 f_s]$ via phase-vocoder instantaneous frequency (parabolic fallback on transients) and `Gamma`-compressed amplitude weight $g_p$.
     - Match incoming peaks to the 48 persistent resonator slots by nearest log-frequency so resonator pitches glide smoothly frame-to-frame (one-pole frequency smoothing over `12 ms`) with zero clicks.
  2. **Continuous Modal Morphing**:
     - For $U(A \to B)$: as $m$ moves $0 \to 1$, resonator frequencies glide smoothly between $A$'s and $B$'s matched modes while excitation cross-blends from $A$-shaping-$B$ to $B$-exciting-$A$'s modes (and vice-versa for $V$).
  3. **Time-Domain Complex 1-Pole Modal Resonator Bank (Stereo, Exact Latency Aligned)**:
     - For each mode $p \in [0, 47]$ and channel $c \in \{L, R\}$, maintain complex state $z_{p,c}[n]$ with exact per-sample pole:
       $$r_p = \exp\!\left(\frac{-6.9078}{f_s \cdot \text{RT}_{60}(f_p, \text{Ring})}\right), \qquad \theta_p = \frac{2\pi f_p}{f_s}$$
       with frequency-dependent natural damping $\text{RT}_{60}(f_p) = \text{RT}_{\text{base}}(\text{Ring}) / (1 + (f_p / 5500)^{1.2})$ so high partials decay organically like real strings/crystal rather than harsh digital whistles!
       $$z_{p,c}[n] = r_p\, e^{j\theta_p}\, z_{p,c}[n-1] + (1 - r_p)\, g_p\, x_{\text{exc},c}[n]$$
       $$\text{out}_c[n] = \sum_{p=0}^{47} \text{Re}(z_{p,c}[n])$$
     - Because the excitation $x_{\text{exc}}$ is read from the `1024`-sample look-ahead delay line, the modal frequencies are already tuned *before* the transient reaches the resonators, dry corners align at exact `1024 * srScale` samples, and resonant tails decay naturally even after inputs stop!
     - When `Formant on` is active, resonator target frequencies warp by $2^{s/12}$ directly (or modal amplitude weights sample the warped envelope), shifting the resonant body size with zero extra latency!

---

### Algorithm 8 — **Clear** *(Flagship Full-Band Nyquist True-Envelope + Identity Phase-Locked Fusion)*

- **Role**: Cleanest, highest-focus, hyper-real full-band fusion up to Nyquist ($20\text{ kHz}$) with zero hollow phasiness.
- **Latency**: `1024` (Fast) / `2048` (Balanced) / `4096` (Fine) $\times \text{srScale}$.
- **Controls**: `Detail` (full-band True-Envelope resolution), `Gamma` (per-component dynamic range & balance).
- **DSP Pipeline**:
  1. Compute high-resolution True Envelopes $E_A[k], E_B[k]$ across the full spectrum up to Nyquist.
  2. Split bins into **Tonal** ($\tau[k]$) and **Stochastic** ($1 - \tau[k]$).
  3. **Tonal Fusion with Laroche–Dolson Identity Phase Locking**:
     - Fuse magnitudes geometrically in log-dB with `Gamma` dynamic shaping:
       $$M_{\text{tonal}}[k] = M_{G,\gamma}[k]^{(1-m)} \cdot M_{C,\gamma}[k]^{m}$$
     - Propagate exact peak instantaneous phase at each dominant local peak $k_p$, and lock every bin $k$ in peak $k_p$'s basin to the rigid rotation $\Delta\phi_p = \phi_{\text{synth}}[k_p] - \phi_{\text{orig}}[k_p]$, preserving exact inter-bin phase relationships and stereo width!
  4. **Stochastic Air Fusion (Up to Nyquist)**:
     - For stochastic / high-frequency air bins ($1 - \tau[k]$), fuse log-envelopes cleanly without perturbing phase decorrelation, preserving crystalline vocal breath, strings rosin, and cymbal sheen all the way to Nyquist.
  5. **Perceptual Band-Wise Energy Compensation**: Match output ERB-band energy smoothly to the geometric mean of $A$ and $B$ so the hybrid never thins out or loses presence.

---

### Algorithm 9 — **Lattice** *(All-Pole LPC / Log-Area-Ratio Vocal-Tract Morph — Liquid Talking Bass & Zero-Phasiness Voice)*

- **Role**: Ultra-liquid, physical-vocal-tract cross-synthesis with **zero phase-vocoder metallic wash** — purpose-built for Au5-style talking FM/wavetable basses, robotic speech, creature voices, and acid/formant synth morphing!
- **Latency**: `512` (Fast) / `1024` (Balanced) / `2048` (Fine) $\times \text{srScale}$.
- **Controls**: `Detail` (LPC all-pole filter order $P = 8 \dots 48$ — low = thick squelchy acid vowel formants, high = hyper-articulate vocal/crystalline resonances), `Gamma` (pole-radius emphasis & residual whitening — low `Gamma` pushes poles closer to the unit circle for resonant, aggressive neuro-bass vocal talk!).
- **DSP Pipeline** (runs inside the WOLA STFT frame for exact block-size determinism and corner identity, using exact frequency-domain evaluation of the minimum-phase all-pole filter $1 / A_m(e^{j\omega})$!):
  1. **Autocorrelation & Levinson–Durbin Recursion**:
     - From the power spectrum $|X[k]|^2$ of $A$ and $B$ (stereo-linked, pre-emphasized lightly with $1 - 0.85 z^{-1}$ so high vocal formants F2/F3/F4 get full pole accuracy!), compute exact lags $r[0 \dots P]$ via one `inversePacked` of the power spectrum (Wiener–Khinchin theorem — $O(N \log N)$ instead of $O(N \cdot P)$!!).
     - Add tiny white-noise lag regularization $r[0] \leftarrow r[0] \cdot (1 + 10^{-4}) + 10^{-10}$ for guaranteed numerical conditioning.
     - Run Levinson–Durbin recursion up to order $P = 8 + \text{round}(40 \cdot \text{Detail})$ to obtain **reflection coefficients (PARCOR)** $\kappa_A[1 \dots P], \kappa_B[1 \dots P] \in (-0.985, 0.985)$ and prediction residual gains $\sigma_A, \sigma_B$.
  2. **Guaranteed-Stable Log-Area-Ratio (LAR) Geodesic Morph**:
     - Transform reflection coefficients to acoustic tube **Log-Area Ratios**:
       $$\text{LAR}[p] = \ln\!\left(\frac{1 + \kappa[p]}{1 - \kappa[p]}\right)$$
     - Interpolate linearly in LAR space (physically equivalent to smoothly morphing the cross-sectional geometry of a vocal tract / acoustic tube, with 100% mathematical guarantee that all poles stay strictly inside the unit circle!):
       $$\text{LAR}_m[p] = (1 - \alpha_{\text{dir}}(m))\,\text{LAR}_G[p] + \alpha_{\text{dir}}(m)\,\text{LAR}_C[p]$$
     - Convert back $\kappa_m[p] = \tanh(\text{LAR}_m[p] / 2)$ and run the inverse Levinson step-up recursion to get polynomial coefficients $a_m[0 \dots P]$.
     - **Pole-Radius Shaping (`Gamma`)**: Apply bandwidth expansion/contraction $a_m[p] \leftarrow \rho^p\, a_m[p]$ where $\rho = 0.995 - 0.045 \cdot \text{Gamma}$ (clamped safely below stability limit) — lower `Gamma` sharpens formant Q for intense, liquid, squelchy Au5 neuro-bass resonance!
  3. **Minimum-Phase All-Pole Synthesis with Whitened Carrier Excitation**:
     - Evaluate $A_G(e^{j\omega_k}), A_C(e^{j\omega_k}), A_m(e^{j\omega_k})$ across all FFT bins via a single zero-padded `RealFft::forwardPacked` of $a[0 \dots P]$!
     - Extract the carrier's exact minimum-phase whitened excitation (prediction error spectrum) $R_C[k] = C[k] \cdot A_C(e^{j\omega_k})$ (with `Gamma` compression on the residual envelope) and filter it through the morphed vocal-tract transfer function $1 / A_m(e^{j\omega_k})$ (de-emphasized by $1 / (1 - 0.85 e^{-j\omega_k})$).
     - Because $A_C(z)$ and $1/A_m(z)$ are **strictly minimum-phase** and $C[k]$'s harmonic phase structure is never destroyed by phase-vocoder warping, the output has **ZERO metallic phasiness** and **liquid, physical vocal-tract articulation**!

---

### Algorithm 10 — **Fracture** *(Flux-Triggered Spectral Atom Interleave & Phase-Locked Micro-Freeze — Cybernetic Glitch Morph)*

- **Role**: Purpose-built for **glitch, IDM, Au5 / Zynaptiq MORPH 3 cybernetic sound design, liquid-metal stutters, and futuristic sci-fi transitions**!
- **Latency**: `512` (Fast) / `2048` (Balanced) / `4096` (Fine) $\times \text{srScale}$.
- **Controls**: `Detail` (spectral atom granularity: low = huge chunky glitch blocks, high = fine crystalline spectral shards), `Gamma` (micro-freeze hold sensitivity + OTT-style spectral upward compression).
- **DSP Pipeline**:
  1. **Perceptual Spectral-Atom Partitioning**:
     - Partition bins $k \in [1, N/2 - 1]$ along the ERB axis into $K_{\text{atoms}} = 8 + \text{round}(88 \cdot \text{Detail})$ discrete spectral atoms (from 8 coarse glitch bands up to 96 razor-sharp harmonic shards).
  2. **Flux-Driven Atom Routing & Phase-Locked Micro-Freeze**:
     - For each atom $a$, compute per-atom energy $E_G[a], E_C[a]$ and positive spectral flux $\Phi_G[a] = \max(0, E_G[a] - E_{G,\text{prev}}[a]) / (E_G[a] + \epsilon)$.
     - Maintain a per-bin **phase-advancing freeze buffer** (`freezeSpec_[d][ch][k]` and latched instantaneous frequency `freezeFreq_[d][k]`):
       - When the guide triggers a sharp micro-transient/flux spike in atom $a$ ($\Phi_G[a] > \theta_{\text{trig}}(\text{Gamma})$), atom $a$ **latches** the carrier's complex spectrum + instantaneous frequencies into the freeze buffer with hold envelope $h[a] = 1.0$.
       - On subsequent hops while $h[a]$ decays (decay time $35\text{ ms} \dots 380\text{ ms}$ inversely scaled by `Gamma`), each frozen bin **advances its phase cleanly by its exact latched instantaneous frequency**:
         $$Z_{\text{freeze}}[k] \leftarrow Z_{\text{freeze}}[k] \cdot \exp\!\left(j\,\frac{2\pi H}{N}\,\hat{f}_{\text{freeze}}[k]\right)$$
         so frozen spectral shards shimmer like **liquid glass / cybernetic crystalline tones** instead of buzzing crudely at the STFT hop rate!
  3. **Interleaved Atom Exchange + Spectral OTT Compression**:
     - Deterministically route each atom $a$ using an interleaved hash/contrast selector modulated by $m$: some atoms carry **True-Envelope-shaped frozen carrier shards**, others carry **sharp raw guide consonant/transient shards**, and others carry **cross-imprinted harmonic hybrids** — creating living, breathing, reactive glitch fractals driven directly by the rhythm & articulation of Input A!
     - Apply `Gamma`-driven per-bin upward compression (`γ = 0.22..1.05`) and soft peak limiting so faint glitch details explode forward with studio polish.

---

## 4. Latency, Telemetry, and Determinism Contract

Let `srScale = 1` ($\le 75\text{ kHz}$), `2` ($75\text{–}150\text{ kHz}$), `4` ($\ge 150\text{ kHz}$):

| Index | Algorithm | Fast (`0`) | Balanced (`1`) | Fine (`2`) | Resolution Applies | Control 1 | Control 2 |
|---:|---|---:|---:|---:|:---:|---|---|
| 0 | **Spectral** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 1 | **Weave** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 2 | **Braid** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 3 | **Pulse** | `256 * s` | `512 * s` | `1024 * s` | Yes | `Detail` | `Gamma` |
| 4 | **Shape Smooth** | `0` | `0` | `0` | No | `Gamma` | `Crest` |
| 5 | **Shape Crisp** | `0` | `0` | `0` | No | `Gamma` | `Crest` |
| 6 | **Harmonic** | `2048 * s` | `2048 * s` | `2048 * s` | No | `Bleed` | `Bleed release` |
| 7 | **Resonate** | `1024 * s` | `1024 * s` | `1024 * s` | No | `Ring` | `Gamma` |
| 8 | **Clear** | `1024 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |
| 9 | **Lattice** | `512 * s` | `1024 * s` | `2048 * s` | Yes | `Detail` | `Gamma` |
| 10 | **Fracture** | `512 * s` | `2048 * s` | `4096 * s` | Yes | `Detail` | `Gamma` |

All 11 algorithms preserve:
- **Zero audio-thread allocations / locks / I/O** (`AR-6`): all FFT plans, True-Envelope scratch buffers, LPC lag/reflection buffers, 48-mode complex resonator arrays, 32-band SVF banks, and freeze buffers are pre-allocated in `FusionMorphDsp::prepare(sr)`.
- **Exact block-size determinism** (`SC-004`): all STFT hops, modal updates, and SVF updates run strictly on `uint64_t sample_`.
- **Exact 4-corner identity** (`FR-009`): error $< 10^{-4}$ at all four corners of the Morph pad.
- **Exact impulse latency** (`SC-007`): measured impulse delay at `m = 0` matches `latencySamples()` to the exact sample for all 11 algorithms.
- **Sweep smoothness** (`SC-003`): 100 ms full-range `Morph` and `Direction` sweeps stay click-free within the input slew bound.
- **8-instance real-time CPU budget** (`SC-005`): comfortably within budget on Apple M1-class CPUs at `48 kHz / 256` frames.

---

## 5. Native Code Decomposition (`< 400` Lines per File, Constitution IX)

To satisfy Nota's native modularity and readability gates (`< 400` lines per translation unit, zero monoliths, zero raw `new`/`delete`, strict C++20 warnings clean):

- `FusionMorphDsp.h` — Shared STFT frame state, `MorphControls`, pre-allocated workspace declarations (True Envelope, Optimal Transport basins, LPC/LAR scratch, Fracture freeze buffers, 32-band Shape bank, 48-mode Resonate bank).
- `FusionMorphDsp.cpp` — `prepare()`, `reset()`, WOLA sample clock, `reconfigureWindow()`, and `processSample()` orchestration.
- `FusionEnvelope.cpp` — Iterative Cepstral True Envelope (`computeTrueEnvelope`), ERB envelope, Tonal/Stochastic coherence analysis, `Gamma` spectral shaping, and studio-grade cubic True-Envelope `warpFormants()`.
- `FusionPartials.cpp` — Peak/basin detection, harmonic F0 lock, exact $O(K)$ **1D Optimal Transport** (`movePartials` for `Spectral`), and Laroche–Dolson Identity Phase Locking helper.
- `FusionSpectralMorph.cpp` — `Weave`, `Braid`, `Pulse`, `Harmonic`, `Clear`, and `Fracture` directional synthesis + frame energy & slew guard + narrow corner taper.
- `FusionLattice.cpp` — `Lattice` (Wiener–Khinchin autocorrelation, Levinson–Durbin PARCOR, Log-Area-Ratio geodesic interpolation, pole-radius shaping, minimum-phase all-pole synthesis).
- `FusionBanks.cpp` — Zero-latency 32-band cascaded analytic TPT SVF filter bank (`Shape Smooth`, `Shape Crisp`) + Look-ahead STFT-guided 48-mode exact-frequency complex modal resonator bank (`Resonate`).
