# Quickstart & Validation Guide: Nota Fusion

**Feature**: `141-fusion-morph-effect` | **Issue**: `nota-daw/nota#1340`

## Prerequisites

- macOS (Xcode CLI tools, CMake >= 3.24, Ninja, `clang-format`) or Linux/Windows per [`BUILD.md`](../../BUILD.md).
- .NET 10 SDK (`dotnet --version`).

## 1. Build Native Engine & Format Check

```bash
clang-format -i src/native/nota.engine/modules/devices/src/effects/fusion/*.h \
                src/native/nota.engine/modules/devices/src/effects/fusion/*.cpp
cmake --build src/native/nota.engine/build --target nota_devices nota_engine test_headers_compile
```

## 2. Build Managed App & Run Fast Fusion Smoke Tests

```bash
dotnet build src/managed/Nota.App -c Release
dotnet run --project tests/Nota.SmokeTest -- --fusion
```

The current `FusionTests.cs` covers kind 29, 39 slots, the pre-FX AUX tap,
duplication, all 15 modes, latency at a dry corner, selected corner reconstructions,
32/1024-frame agreement, live/export comparisons, one freeze case, the mixer, limiter
and 18 factory presets. An audible render only verifies that a signal was produced.
The [new checks](#dsp-quality-checks) are planned work in [tasks.md](tasks.md#dsp-quality-tasks).

## 3. Run Full Verification & Desktop Architecture Gates

```bash
./scripts/build.sh
dotnet run --project tests/Nota.SmokeTest -- --engine-boundary
dotnet build Nota.sln -c Release
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check
```

All commands must exit `0` with zero new architecture findings, zero missing localization keys, and 100 % passing smoke tests.

## DSP quality checks

Use the [acceptance criteria](spec.md#measurable-outcomes) and compare with the
[20 December baseline](research.md#dsp-audit). Start at 48 kHz, stereo, 256 frames,
120 BPM, Balanced, Morph 50%, X-fade 0%, 100% wet, only Morph at unity, open cuts,
Transient keep and Formant off. Repeat in reverse at X-fade 100%. Compensate declared
latency, flush the last window and measure the same time range. Keep unnormalized
outputs. Repeat with the limiter off to expose hidden level errors. Repeat timing
checks at 44.1/88.2/96/192 kHz, applicable resolutions and blocks 32/1024, splitting
blocks at identical event samples. Generate fixtures in tests, independent of local
build folders. The measurements below are proposed tests until their tasks pass.

After T050 registers the native target, use a build configured with `NOTA_BUILD_TESTS=ON`
as in [Building the parts by hand](../../BUILD.md#building-the-parts-by-hand).

```bash
cmake --build src/native/nota.engine/build --target catch2_test_devices_fusion
ctest --test-dir src/native/nota.engine/build -R '^devices_fusion[.]' --no-tests=error --output-on-failure
```

### Playback and levels

1. **SC-014, SC-007.** Use 3 s of continuous 220/440 Hz sines at 0.24 peak.
   Switch Spectral → Weave at 1 s with Morph 0% and 50%, once per run. Compare
   every 5 ms window from the edit through settling against uninterrupted renders
   of both modes. Keep the edit itself in the dry null test. Repeat with resolution
   changes, Shape ↔ Spectral, and three changes 10 ms apart. Check the last request
   settles within two warm-up/fade cycles. Inspect each channel for silence,
   discontinuities and repeated attacks. Measure impulse latency before and after.
   Repeat through a track and a rack with PDC enabled. Test cancellation against an
   inverted parallel track after the compensation buffers have refilled.
2. **SC-010.** Use four seconds each of a harmonic melody against a steady synth,
   a synthetic vowel train against a pad, and 120 BPM percussion against ringing
   partials. Match each input to −23 LUFS. At each integer percentage in 0–6 and
   94–100 render from the same state. Compare LUFS to each neighbour and corner.
   Also sweep both ranges out and back over 4 s. On a stationary broadband pair
   compare aligned 20 ms RMS and one-third-octave levels from 100 Hz to 10 kHz.
   Flag adjacent changes over 3 dB RMS or an isolated dip over 6 dB in a band
   active within 40 dB of the strongest band at both neighbours. Check all four
   corners to 0.0001 peak error after initial gain settling. Include all Shape
   resolutions, Ring minimum/default/maximum and a separate decay into silence.
3. **SC-003, SC-013.** Sweep each axis over 100 ms on the sine pair starting at
   400 ms with 32-sample edits. Include the following 200 ms. Compare maximum
   absolute sample step in each channel to the larger input step with 0.000001
   tolerance. For Resonate step 225 → 750 Hz at 1 s, first alone and then with a
   held 1 kHz partial. Inspect peaks every 10 ms in 40 ms windows. Reject a ridge
   moving between the pitches through 300–675 Hz above −30 dB relative to the
   stronger source peak for three consecutive frames. Check the held mode stays
   within 10 cents using interpolated peak estimates.
4. **SC-016.** Run Clear from identical initial state at 0.499999, 0.5 and 0.500001.
   For each neighbour compute `20 log10(RMS(neighbour − centre) / RMS(centre))`
   after warm-up, without phase or time fitting. Use dual mono, delayed stereo
   and opposing phases. Also sweep through 50% in both directions and audition
   in stereo and mono. Repeat with rapid reversals around the midpoint.
5. **SC-005.** At 48 kHz and 256 frames, play eight Spectral instances with
   active AUX, Balanced and Transient keep on. Record steady callback times and
   peak memory, then switch all eight to Weave and back together. Report hardware,
   duration, peak callback time, missed 5.333 ms deadlines and audible dropouts
   separately for steady playback and switches. Require zero missed deadlines.
   The native harness for this check (`test_devices_fusion.cpp`) runs in
   measurement mode by default: it asserts only that all samples stay finite.
   Run it as a Release build with `NOTA_FUSION_SC005_REFERENCE=1` on the
   reference runner to also enforce the 5.333 ms deadline budgets for steady
   playback and switches.

### Algorithm probes

- **SC-015.** Measure Braid quadrature at 220, 1000, 5000 and 10000 Hz at the
  internal rate. Feed 700/1100 Hz to the isolated analytic product. Compare
  400 Hz against 1800 Hz before DSB mix and drive. Retain the end-to-end
  220 + 440 → 660 Hz smoke check and a high-frequency alias comparison.
- **SC-017.** Feed a 200 ms identifiable bright burst among low sustained tones,
  then match its features from the opposite input 2 s later. With Grain 80 ms
  and Inertia zero, verify the winning recording time and recovered burst.
  Query again after expiry. Exercise cold start, wrap, maximum grain, high
  Inertia, silent AUX and reset. Reject stale, future or overwritten reads.
- **SC-018.** A is an impact every 500 ms with a 10 ms attack and 80 ms decay.
  B is a sustained harmonic chord. After warm-up use the median RMS contrast
  of 0–12 ms versus 60–120 ms per hit. Match output loudness first. Repeat
  with inputs exchanged, then with A = B. Verify no pre-impact wrap on impulses.
- **SC-020.** With steady material at 120 BPM expect one sixteenth every 125 ms
  on the first hop crossing each boundary. Count grid events separately from
  onset triggers and selected atoms. Test a tempo change, stop, restart and seek.
- **SC-021.** Use detuned harmonic stacks with off-bin peaks. On sustained
  frames at 50%, require nonempty peak basins in both directions. Compare
  each strong tonal bin's phase relative to its peak with the corresponding
  carrier offset before and after locking. For bins within 12 dB of the peak,
  target median absolute wrapped error ≤15°. Exclude attacks and silent bins.
  Check the guide's dominant formant is still stronger than the carrier's.

### Pitch and formants

- **SC-012.** Measure the last second of 1.5 s of the sine pair with a Hann
  window. Find the dominant peak by interpolation and project onto 220,
  311.127 and 440 Hz. Report both source levels relative to the target in dB.
  Spectral at 25/50/75% follows 261.63/311.13/369.99 Hz in A → B and the reverse
  in B → A. Test Voice separately at Pitch 100% and the default 65% (midpoint
  351.2/275.6 Hz, ±1 Hz). Retain the 180/300 Hz harmonic midpoint at 232.38 Hz.
- **SC-011.** Reuse the 130 Hz, 24-harmonic vowels in `FusionTests.cs` with
  formants 400/900 and 350/2200 Hz. Locate the strongest three-harmonic power
  sum centred between 780 and 2340 Hz at 5 percentage point intervals.
  At the imprint position require the peak within one harmonic of guide F2.
  At the glide position require the winner in 1170–1690 Hz with more power
  than the groups centred at 910 and 2210 Hz. Reject reversals larger than one
  harmonic during the glide. Repeat with other fundamentals and inspect voicing
  boundaries for octave jumps.
- **SC-019.** Use sustained 100 Hz harmonic stacks with a dominant 800 Hz
  envelope peak. Keep both inputs voiced and Grain at 100 ms. Test ±12 st
  against off, with the envelope peak moving at least half an octave in the
  requested direction. Measure fundamental from harmonic spacing, excluding
  startup. Zero shift must null within 0.0001 peak error. Repeat with Transient
  keep, both Shift transients settings and isolated attacks to check FR-016–018.

### Listening and commercial comparison

For SC-001 randomize matched, latency-aligned renders of speech with a sustained
instrument and percussion with a ringing texture. At least five listeners mark
each trial as one sound or two. Include all 15 algorithms at Morph 50%, X-fade
0%, plus hidden 50/50 mixes. Record votes, denominators and percentages per
algorithm and for controls separately. Require ≥80% “one” per algorithm and
≥80% “two” for controls. Retain failures, including any modes close to a mix.

Run these diagnostic trials separately from the default SC-001 votes.

- Compare Harmonic at default and minimum Bleed against the hidden mix on
  speech, melody and drums. Record whether the sources remain separately audible.
- Compare Pulse with Transient keep off, Punch and Fine on drums and consonants.
  Use the SC-018 attack windows on regular hits. Check for doubled or softened
  attacks, pre-echo and timing shifts. Include Transplant as a second reference.
- Sweep Spectral on sustained chords with crossing notes. Listen for dropouts,
  beating and pitch jumps as partials split. Check Weave on sibilants and Mosaic
  on speech with default and shorter grains at low Inertia.

Separately, when MORPH is available, compare both products blind using the same
sources, direction, time range and matched loudness. Disable unrelated effects,
log version, settings and latency, and score articulation, attacks, artifacts,
stereo stability and preference separately. Report absence of reference renders
explicitly. Spectral centroid and RMS correlation cannot establish listening parity.

## Verification record, 20 December 2026 (DSP quality revision)

Executed on Apple Silicon (macOS arm64), Release build (`NOTA_BUILD_TESTS=ON`, `CMAKE_BUILD_TYPE=Release`, `NOTA_STRICT_WARNINGS_AS_ERRORS` clean across all Fusion translation units, `test_headers_compile` green, zero exported Fusion symbols in `libnota_devices.dylib`), preserving `AudioEffectKind::Fusion = 29`, all 39 parameter slots, the 15-mode latency matrix, and all 18 factory presets.

| Criterion | Baseline (20 Dec audit) | Post-fix measurement (integrated build) | Status |
| --- | --- | --- | --- |
| **SC-014 / SC-007** live switching | Reset/zero-out dropout on algorithm & resolution edits; latency jump clicks | Dual-path warm-up + correlation-aware 8 ms complementary fade + fractional delay slew; dry-corner null `< 0.0001`, worst morphed drop `> -3 dB`, track & PDC-enabled rack post-refill null `<= 1.06e-6` / `0`, 32 vs 1024-frame identical-offset switch `max err = 0` | Pass |
| **SC-010** levels & edges (limiter off) | Shape `-12.3 dB` cliff; Resonate `+16.7 LU` spike & `-4.4 LU` Ring=1 dip; Spectral `-4.2 LU` dir=1 dip | All 15 modes × both directions across `0–6%` and `94–100%` within `<= 3 LU` (adjacent and from corner); Shape 16/32/48 broadband RMS step `< 3 dB` and 1/3-oct dip `< 6 dB` at 0 latency; Resonate Ring 0.0/0.6/1.0 bounded with clean silence tail; all 60 corner reconstructions `< 0.0001` | Pass |
| **SC-003** 100 ms pad sweeps | Extended 400 ms start + 200 ms tail; Shape & sparse sweeps exceeded input step | All 15 algorithms stay `<= 0.0097754` input step across both Morph and X-fade 100 ms sweeps at 32-frame edits | Pass |
| **SC-004** block/live/freeze/export | 32/1024, live, freeze, export agreement | All 15 modes agree bit-for-bit across 32/1024 frames, `<= 1e-6` live/export, freeze `max err = 9.31e-10` | Pass |
| **SC-005** 8-instance AUX budget | Simultaneous switch overrun (`6.27 ms > 5.333 ms` before analysis reuse) | 48 kHz, 256 frames (`5.333 ms` budget): steady `avg 1.164 ms / peak 2.352 ms / 0 overruns`; 8 simultaneous Spectral ↔ Weave switches `avg 1.131 ms / peak 2.550 ms / 0 overruns` (`NOTA_FUSION_SC005_REFERENCE=1` harness run) | Pass (offline harness; hardware audio interface check T040 remains open) |
| **SC-008** randomized soak | — | 15 modes + resolution switches + random pad/control edits + silent gaps: 100% finite, peak `<= 1.05`, DC `< -60 dBFS` | Pass |
| **SC-009** identity, slots & presets | 39 slots, 18 presets | Kind 29, 39 slots, duplication, mixer/solo/mute/low-cut, and all 18 factory presets pass round-trip and AUX render | Pass |
| **SC-011** vowel F2 formant glide | Static two-hump ghosting; Lattice LSF fallback & F2 stall | Weave, Lattice (`lsfFallbackCount = 0`), and Voice imprint guide F2 at 50% and move dominant F2 into `1170–1690 Hz` (`1300–1690 Hz`) monotonically in 5% steps in both directions | Pass |
| **SC-012** log-frequency pitch & leakage | High-formant vowel F0 octave miss | Spectral 25/50/75% and Voice Pitch 100% (`311.1 Hz`, both source leakages `<= -20 dB`) + saved Pitch 65% (`351.2 / 275.6 Hz`) + 180/300 Hz harmonic series (`232.4 Hz`) + voiced/unvoiced/voiced recovery | Pass |
| **SC-013** Resonate modal tracking | — | Stepped `225 -> 750 Hz` alone and with held `1 kHz`: zero intermediate chirp ridge `> -30 dB`, held partial within `10 cents` | Pass |
| **SC-015** Braid Hilbert quadrature | 1st-order sections (`6.7°–13.0°` phase error) | True 2nd-order Niemitalo allpass + `z^-1` delay at 2× rate: `90° ± 0.5°` across `220/1k/5k/10k Hz`, SSB image rejection `>= 30 dB`, 660 Hz sum partial intact | Pass |
| **SC-016** Clear midpoint continuity | Hard `m < 0.5` phase & IPL flip | Continuous unit-circle phase + zero-alloc blended IPL: `0.499999 / 0.5 / 0.500001` diff `< -60 dB` on dual-mono, delayed stereo, opposed phase at 32 & 1024 blocks + rapid reversals | Pass |
| **SC-017** Mosaic 2.5 s history | Clustered slots / wrap aliasing | 48 descriptors distributed across 2.5 s with absolute `recordSample` + generation identity, strict `<= 2.5 s` expiry, cold-start fallback, Inertia, and wrap headroom | Pass |
| **SC-018** Convolve directional attack | Flat RMS normalization removed guide attack | 2N linear phase product preserved + slow guide RMS tracker transfers bounded directional attack dynamics in both directions; zero pre-impact wrap; dry corners null | Pass |
| **SC-019 / FR-016–018** Mosaic & Resonate Formant + Transients | Formant retuned Resonate poles / ignored Mosaic | Pitch-preserving formant shift (`0 st` err `0.0`, `±12 st` moves envelope `800 -> 1600/300 Hz` in Resonate and `800 -> 1700/500 Hz` in Mosaic with F0 drift `<= 10 cents`); `Transient keep` Punch/Fine and `Shift transients` off/on verified | Pass |
| **SC-020** Fracture sixteenth-note grid | Only direction 0 consumed grid edge | One per-hop sixteenth-note pulse shared across both directions; stop/restart, backward seek, and tempo edits verified | Pass |
| **SC-021** Transplant peak-lock | Peak detection skipped for Transplant | `detectPartials` enabled for Transplant + magnitude-preserving blended IPL; nonempty peak basins, median wrapped phase error `<= 15°`, guide formant stronger than carrier | Pass |

- **Automated repository gates**: `ctest` **77/77 native tests passed** (including **16/16 `devices_fusion.*`** tests); `Nota.SmokeTest -- --fusion` **100% passed**; `Nota.SmokeTest -- --engine-boundary` **passed**; `dotnet build Nota.sln -c Release` **0 errors**; `Nota.ArchitectureTests --check` **passed**.
- **Automated T074 musical diagnostics**: Harmonic winner-take-all suppresses losing overlapping partial at minimum Bleed and leaks controllably at high Bleed; Pulse `Transient keep` Punch/Fine preserves `>= 8 dB` attack-to-body contrast with both `Shift transients` settings; Spectral crossing 3-note chords stay finite within `±3.5 LU`.
- **Remaining human / hardware verification (cannot be automated)**:
  - **SC-001 (T037 / T039 / T074)**: Blind listening panel with `>= 5` human participants rating all 15 modes + hidden 50/50 mixes.
  - **SC-002 (T041)**: First-time user usability timing (`<= 120 s` to audible AUX morph).
  - **SC-005 / SC-006 hardware run (T040)**: Sustained playback on a physical audio interface.
  - **Commercial MORPH reference comparison (T074)**: Optional; no commercial reference renders were available in this environment.

## Historical verification record, 18 December 2026

These figures describe the earlier nine-mode file-source prototype. The current AUX checks above supersede its test expectations.

- The macOS arm64 run of `scripts/build.sh` with `NOTA_UNIVERSAL_BINARY=OFF` passed 61 native tests, 233 xUnit tests, the headless checks, smoke tests and plugin scan checks. The Fusion section passed 88 checks. The architecture check reported zero keys above candidate limits.
- With 220 and 440 Hz probes at the midpoint, the 330 Hz amplitude was 0.148 and the stronger original component was 0.00012 in the A to B direction. Reversing direction gave 0.149 and 0.000052. All nine algorithms passed both 100 ms sweeps on this pair.
- A separate 48 kHz stereo test processed 400 seconds per algorithm with noise, sine sweeps and silence. The test randomized the pad, shaping, transient, formant, reverb and output parameters every 4096 samples. Across 172,800,000 frames the peak was 0.988553, all samples were finite and the largest absolute channel mean for a mode was 0.000213.
- On an Apple M2, eight Spectral instances with Balanced resolution, Transient keep and File source ran through the engine device callback at 48 kHz in 256-frame blocks. A three-minute stereo WAV loaded during playback in 0.317–0.324 seconds. Across three short runs after the build, the longest measured block after warm-up was 4.908 ms against a budget of 5.333 ms. One run concurrent with other build and test work reached 19.088 ms. The native SC-005 test enforces its budgets only when run with `NOTA_FUSION_SC005_REFERENCE=1` on the reference hardware; otherwise it runs in measurement mode and skips the deadline assertions. Verify sustained playback with an audio interface before signing off SC-005 and SC-006.
- A separate save and reopen check retained all 79 slot values. The last slot held its default editor view.
- The strict build compiled Fusion and the WAV codec. The full warnings-as-errors build remains blocked by diagnostics in unrelated custom device and engine code, including `CustomDeviceCore.cpp`, `MidiFanIn.h` and `MidiNoteBook.h`. No compiler or test threshold was relaxed.
- SC-001 and SC-002 still require human participants. No commercial reference recording was used in these measurements.
