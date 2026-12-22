# Implementation Plan: Nota Fusion — Real-Time Morphing Audio Effect

**Branch**: `141-fusion-morph-effect` | **Date**: 2026-12-18 | **Spec**: [`spec.md`](spec.md)

**Input**: Feature specification from `/specs/141-fusion-morph-effect/spec.md` (`nota-daw/nota#1340`)

## DSP quality plan

**20 December 2026 · Planned on `feat/nota-fusion`** · [Scope and targets](spec.md#dsp-quality-revision) ·
[Evidence](research.md#dsp-audit) · [Test protocol](quickstart.md#dsp-quality-checks) · [Tasks T050 onward](tasks.md#dsp-quality-tasks)

Improve the existing AUX device in place. Preserve kind 29, all 39 slots, the
[15-mode latency matrix](algorithms-dsp.md#4-latency--control-matrix), preset meanings
and the existing C ABI. Work lives in the private C++20 Fusion module and native tests,
with .NET 10 smoke coverage through the public engine. No new dependency or UI control.
The original design below records the earlier file-source prototype. Its task counts,
parameter layout and PASS rows cannot establish readiness for this revision.

### First increment · Keep playback continuous

1. **Capture failures first.** Generate deterministic stereo inputs in the test suite.
   Log revision, sample rate, exact edit sample, block size, algorithm, pad, levels and
   raw versus limited measurements. Keep the existing corner, impulse and buffer tests.
   Local listening renders and published MP3s are optional diagnostics.
2. **US3 · Live switching (SC-014).** Replace the reset of the sounding path in
   `FusionMorphDsp.cpp` with the warm-up and fade pattern used by Color. Prepare two
   bounded sets of mutable DSP state off the audio thread. Share immutable tables,
   keep FFT workspaces safe for sequential use, and never clear the active rings.
   Feed both from the same clock, input and transport. Start an 8 ms complementary
   fade only once the destination has valid output. At equal delay the corner must
   null throughout. Coalesce rapid edits into one latest pending configuration.
   Bound state clearing per callback, including Mosaic history invalidation.
3. **Latency changes (SC-004, SC-007).** Keep the requested latency visible to
   `EngineDeviceParams.cpp` and `EngineRackControls.cpp` for compensation updates.
   Read each path's dry, direct and transient taps at its own compensated time.
   Align both to the longer delay for overlap, then transition to the final read
   position without dropping a live block. In `FusionTransientOut.cpp` advance
   input history, mixer smoothing and limiter once per sample. Exercise both latency
   directions, short edits, sleep and wake. Test uninterrupted Fusion output directly
   and check parallel-track nulling after the engine's changed compensation taps refill.
4. **US1 · Levels (SC-010, SC-013).** In `FusionShapeBank.cpp` measure the complex
   sum of bands per resolution. Calibrate reconstruction and fade the processed
   difference from the direct path near corners to avoid cancellation. Preserve
   zero latency. In `FusionResonateBank.cpp` normalize excitation for pole decay,
   modal density and correlated modes. Smooth a bounded stereo-linked correction
   relative to the source during excitation, preserving Ring tails through silence.
   Recheck the shared spectral gain and edge blend for Spectral, Voice and Lattice.
   A wider dry fade or stronger limiter alone cannot demonstrate continuity.
5. **US2 · Moving controls (SC-003, SC-016).** In `FusionSpectralMorph.cpp` remove
   both hard Clear reference changes. Interpolate phase differences on the unit circle,
   handle weak or opposed bins deterministically, and transition the peak-lock
   reference with the same weights in L/R. Keep noise seeds independent of Morph.
   Recheck Resonate's 100 ms sweeps with the level changes in place.

**Exit** · Pass the first increment's automated probes, including repeat edits on a
PDC-enabled rack. Compare callback time and memory at steady state and during the
two-path overlap. Investigate spikes before expanding the change to other modes.

### Second increment · Make the controls musically distinct

| Story and check | Proposed change and design constraint |
|---|---|
| US3 · Braid, SC-015 | In `FusionBraidTime.cpp` pair all-pass sections with their intended order and relative sample delay. Verify quadrature at the oversampled rate before restoring ring blend, nonlinear drive and downsampling. Check alias energy alongside image rejection. |
| US3 · Mosaic, SC-017 | Keep hop-rate analysis. Retain 48 time-spaced descriptors per direction across 2.5 s using a sample-clock accumulator. Aggregate transient maxima between writes. Use absolute recording times for selection and Inertia. Reject expired, incomplete or soon-to-be-overwritten reads. Preserve a bounded two-head fade and fallback to delayed live audio. |
| US3 · Convolve, SC-018 | Preserve 2N padding, phase product and centring. Apply a bounded, smoothed guide onset envelope to the convolved result, strongest at mid-pad and zero at corners. Exchange guide/carrier roles for the other direction. Check both raw contrast and matched listening. |
| US3 · Fracture and Transplant, SC-020/021 | Compute one transport event per hop before either direction. Keep independent freeze decisions. Run partial detection for Transplant before phase locking, handle silence and avoid a new hard phase handoff. |
| US4 · Voice, Weave and Lattice, SC-011/012 | Keep the two-stage talking-synth path. Track F2 over the sweep and count failed LSF conversions in tests. Refine the root search near closely spaced pairs and check envelope interpolation where peaks stall. Preserve Voice's Pitch law. Test octave errors and voiced/unvoiced transitions before adjusting F0 confidence or smoothing. |
| US4 · Formants, SC-019 | Map the envelope over Mosaic's grain audio with a preallocated causal band bank. Weight Resonate modal gains from a shifted envelope while leaving pole frequencies intact. Bypass at zero shift. Maintain dry corners, transient routing and the latency table. |

**Listening follow-up** · Compare the baseline and candidate on the same musical
excerpts. For confirmed problems, trace Harmonic's mask and Bleed, Pulse's attack
alignment and Spectral's split-partial phases before tuning. Preserve the default
trial results and repeat the affected tests after any adjustment.

### Verification and constitution review

- Follow [AR-4 through AR-9](../../ARCHITECTURE.md) and the [constitution](../../.specify/memory/constitution.md).
  No allocation, locks, logging, bulk history copies or file access in the callback.
  Keep diagnostics in tests. Split focused helpers before growing large translation units.
  Use existing transport timing and private headers. No public test hooks.
- Run the [validation guide](quickstart.md) for each affected mode and the complete matrix
  at integration. Repeat the eight-instance 48 kHz / 256-frame test with AUX and
  Transient keep. Report overloads, including during simultaneous switches.
  Record matched listening separately from the optional commercial reference.
- Acceptance is pending. Recheck strict native builds, smoke, architecture and
  documentation gates on implementation. Preserve all earlier open items.

## Original implementation plan · 18 December 2026

## Summary

Add **Nota Fusion** (`AudioEffectKind::Fusion = 29`, slug `"fusion"`), a built-in real-time morphing audio effect that computes dual directional structural transformations (`A → B` and `B → A`) between the host track (`Input A`) and either a sidechain track or a built-in concatenative file-driven source (`Input B`), controlled via a 4-corner X·Y Morph pad (`Morph` × `Direction`). The native C++20 implementation decomposes cleanly into focused `< 400`-line DSP modules covering **eleven morph algorithms** (8 sample-clocked WOLA STFT modes sharing Iterative Cepstral True Envelope, Tonal/Stochastic separation, 1D Optimal Transport, All-Pole LPC/LAR Lattice synthesis, and Flux-Triggered Spectral-Atom Micro-Freeze Fracture; 2 zero-latency 32-band cascaded analytic TPT SVF filter-bank modes; and 1 look-ahead STFT-guided 48-mode exact-frequency modal resonator bank; full math in [`algorithms-dsp.md`](algorithms-dsp.md)), parallel transient extraction/recombination, True-Envelope cubic formant shifting (`±24 st`), off-thread file decoding/slicing/feature analysis with 8 deterministic built-in factory models and 3-zone mapping, a latency-aligned 4-channel mixer with low/high cuts, a 4-line Hadamard FDN reverb, and a soft-knee limiter. On the managed `.NET 10` / Avalonia side, Fusion registers across the device catalog, browser categories, hardware controller pages, LED displays, rack menus, MCP guides, 16 factory presets, and a Studio-themed `700 × 260` L / `260 × 260` S device card.

## Nota: Read Before Planning

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): AR-4..AR-9, module `PUBLIC include/` vs `PRIVATE src/` isolation, `< 400`-line device file decomposition, RAII without raw `new`/`delete`, `<nota/math/Constants.h>`, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, and mandatory `clang-format -i`.
- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill (Studio design tokens, Geist tabular numbers, sentence-case localized labels via `Loc.T` + `en.json`, `CardLayout` L/S pattern, and desktop architecture gates `DEP` / `SIZE <= 500` / `FLOW <= 20` / `COPY == 0`).
- **Built-in effect registration** → the `nota-instrument` skill.
- **Licensing & workflow** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md) (`AGPL-3.0-only` headers, zero new third-party dependencies, smoke-test gate).

## Technical Context

**Language/Version**: C++20 (native audio engine `nota_devices`, `nota_c_abi`, `nota_engine_core`), C# / .NET 10 (managed desktop app & tests)

**Primary Dependencies**: Existing internal modules only — `nota_math` (`RealFft`, `Windowing`, `ComplexOps`, `Constants`), `nota_media` (`decodeAudioFile`), `nota_dsp` (`Device`, `SvfFilter`, `Hadamard`, `TransportInfo`), and Avalonia (`Nota.App` `DeviceCardKit`, `CardLayout`, `NotaGraph`). Zero new third-party dependencies.

**Storage**: `.nota` project bundles (`ProjectService` `GetAudioEffectState` / `SetAudioEffectState` content-addressed `states/<sha256>.bin`, plus `PresetService` state round-trip for user presets with loaded audio files).

**Audio-Thread Impact**:
- Zero heap allocation, zero mutex locking, zero file I/O, and zero string formatting on the audio thread (AR-6). All STFT rings (`kMaxWindow = 16384`), 24-band SVF banks, transient/mixer alignment delays, FDN delay lines, and slice cross-fade buffers are pre-allocated in `setSampleRate`.
- Parameters live in `std::atomic<float> p_[79]` updated lock-free; `Algorithm` and `Resolution` use `isLatencyConfigurationParam` (`kParamConfig`) so `latencySamples()` triggers graph PDC recomputation on the message thread.
- User audio file decoding, resampling, and slice feature sorting run off the audio thread in `loadFile` / `setState`, publishing an immutable `FileModel` snapshot via atomic pointer exchange with off-thread retirement (AR-5, AR-6).
- Musical 16th-note slice triggering reads `TransportInfo` delivered via `setTransportInfo` (AR-9).

**Testing**: `tests/Nota.SmokeTest` (`FusionTests.cs` + `--engine-boundary` + localization/palette/controller/display/design guards), `tests/Nota.ArchitectureTests` (`--check`), and CMake `test_headers_compile` + native build with strict warnings.

**Target Platform**: Cross-platform desktop (macOS ARM64/x64, Windows x64, Linux x64) at `44.1 – 192 kHz`.

**Project Type**: Native C++20 DSP engine + .NET 10 / Avalonia desktop DAW application.

**Morph v2 upgrade (Zynaptiq-class structural & glitch DSP — [`algorithms-dsp.md`](algorithms-dsp.md))**: Replace linear boxcar RMS envelopes with Iterative Cepstral True Envelopes, add per-bin Tonal/Stochastic coherence & `Gamma` dynamic shaping, parameterize all algorithms continuously across `m ∈ [0, 1]` with narrow edge tapers, upgrade `Spectral` to exact $O(K)$ 1D Optimal Transport of peak basins, upgrade `Shape Smooth/Crisp` to 32-band cascaded analytic-quadrature TPT SVFs, upgrade `Resonate` to 48 exact-frequency time-domain modal resonators, upgrade Formant Shift to cubic True-Envelope warping with preserved top-end air, and add `Lattice` (all-pole LPC/LAR vocal-tract morph) and `Fracture` (flux-triggered spectral-atom micro-freeze glitch morph). Keep all 79 parameter indices, dual-direction pad corners, determinism, and latency contracts intact.

**Performance Goals**: 8 simultaneous active Fusion instances (Spectral Balanced + Transient keep + File source) at `48 kHz` / `256` frames run without dropouts on Apple M1-class hardware (SC-005); 3-minute stereo file loads & analyzes in `< 3 s` (SC-006); idle instances sleep cleanly after tail decay.

**Constraints**: Exact `0`-sample latency in `Shape Smooth` / `Shape Crisp` and exact `N`-sample impulse latency in STFT modes (SC-007); bit-identical output across arbitrary host block sizes (`32` vs `1024`, SC-004); `SIZE <= 500` token lines and `FLOW <= 20` per C# member; `< 400`-line decomposed C++ device files.

**Scale/Scope**: 1 new built-in `AudioEffectKind` (`29`), 79 normalized parameters, 11 morph algorithms, 8 synthesized factory file models + user file loader, 4-tab L / S Avalonia card, 16 factory presets, smoke tests, and docs (`CHANGELOG.md`, `FEATURES.md`, `../nota-docs` EN + RU).

## Constitution Check

*GATE: Evaluated before Phase 0 research and re-verified after Phase 1 design.*

| Principle | Status | Verification |
|---|---|---|
| **0. Issue First** | PASS | Tracked by [`nota-daw/nota#1340`](https://github.com/nota-daw/nota/issues/1340). |
| **I. Real-Time Audio Safety** | PASS | Pre-allocated buffers in `setSampleRate`; off-thread `loadFile` publishing immutable `FileModel` snapshots with lock-free retirement ring; atomic parameter reads (AR-4, AR-5, AR-6). |
| **II. Boundary Discipline** | PASS | Pure C ABI in `nota_engine.h` (`nota_rackdev_chain_device_load_file`, `nota_rhythm_voice_device_load_file` wrapped only in `Nota.Engine/Interop`); zero JUCE touches; `Fusion` headers stay `PRIVATE` to `nota_devices`. |
| **III. Licensing Hygiene** | PASS | Two-line `AGPL-3.0-only` SPDX header on every new `.h`, `.cpp`, and `.cs` file; zero new third-party dependencies; factory file models synthesized in code. |
| **IV. Verification Gate** | PASS | Dedicated `tests/Nota.SmokeTest/FusionTests.cs` wired into `Program.cs` and verified via `./scripts/build.sh`. |
| **V. One Logical Change** | PASS | Scoped strictly to Nota Fusion (#1340). |
| **VI. Documentation in Sync** | PASS | `CHANGELOG.md`, `FEATURES.md`, `NotaDocs.cs`, and `../nota-docs` (EN + RU) included in tasks. |
| **VII. Spec-First** | PASS | `spec.md`, `research.md`, `data-model.md`, `contracts/device-contract.md`, `quickstart.md`, `plan.md`, and `tasks.md` completed prior to code. |
| **IX. Native Readability & Formatting** | PASS | Decomposed into focused `< 400`-line files under `modules/devices/src/effects/fusion/`, `<nota/math/Constants.h>`, zero raw `new`/`delete`, strict warnings clean, and mandatory `clang-format -i`. |

## Project Structure

### Documentation (this feature)

```text
specs/141-fusion-morph-effect/
├── spec.md                      # Feature specification
├── algorithm-notes.md           # Candidate DSP background
├── plan.md                      # This implementation plan
├── research.md                  # Phase 0 technical decisions
├── data-model.md                # Phase 1 parameter, latency, telemetry & state schema
├── quickstart.md                # Phase 1 build & verification guide
├── checklists/
│   └── requirements.md          # Spec quality validation checklist
├── contracts/
│   └── device-contract.md       # Native Device, C ABI & managed UI contracts
└── tasks.md                     # Phase 2 dependency-ordered tasks (/speckit-tasks)
```

### Source Code (repository root)

```text
src/
├── native/nota.engine/
│   ├── modules/devices/
│   │   ├── include/nota/devices/DeviceIds.h          # AudioEffectKind::Fusion = 29
│   │   ├── src/DeviceIds.cpp                         # {29, "fusion"}
│   │   ├── src/Registration.cpp                      # regFx(AudioEffectKind::Fusion, ...)
│   │   ├── CMakeLists.txt                            # NOTA_DEVICES_SOURCES += fusion/*.cpp
│   │   └── src/effects/fusion/
│   │       ├── FusionParams.h                        # Param enum, defaults, ranges, latency table
│   │       ├── FusionMorphDsp.h                      # STFT WOLA + True Envelope + LPC + Fracture + 32-band SVF + 48-mode Resonate
│   │       ├── FusionMorphDsp.cpp                    # WOLA clock, prepare/reset, and sample routing
│   │       ├── FusionEnvelope.cpp                    # Iterative Cepstral True Envelope, tonality, Gamma & Formant warp
│   │       ├── FusionPartials.cpp                    # Peak/basin analysis, F0 lock, 1D Optimal Transport & IPL
│   │       ├── FusionSpectralMorph.cpp               # Weave, Braid, Pulse, Harmonic, Clear & Fracture synthesis
│   │       ├── FusionLattice.cpp                     # All-pole LPC/LAR vocal-tract morph (Lattice)
│   │       ├── FusionBanks.cpp                       # 32-band analytic SVF (Shape) & 48-mode modal bank (Resonate)
│   │       ├── FusionTransientOut.h                  # Transient detector/split + Mixer + FDN + Limiter
│   │       ├── FusionTransientOut.cpp                # Parallel transients, 4-ch mixer, reverb, limiter
│   │       ├── FusionFileSource.h                    # Immutable FileModel, factory bank, slicer state
│   │       ├── FusionFileSource.cpp                  # Playback and zones
│   │       ├── FusionFileAnalysis.cpp                # Feature extraction and factory sounds
│   │       ├── FusionFileSlices.cpp                  # Sorted slice tables
│   │       ├── FusionFileState.cpp                   # Load and persist audio
│   │       ├── FusionProcess.cpp                     # Routing, smoothing and rendering
│   │       ├── Fusion.h                              # Fusion final : public dsp::Device declaration
│   │       └── Fusion.cpp                            # Lifecycle, params, state blob, process orchestration
│   ├── modules/engine/
│   │   ├── include/nota/engine/{DeviceChain,RackChain}.h
│   │   └── src/api/{DeviceChainApi,RackChainDeviceApi}.cpp
│   └── modules/c_abi/
│       ├── include/nota/nota_engine.h                # nota_rackdev_chain_device_load_file (+ rhythm)
│       └── src/nota_engine_{rack_device,track}.cpp    # C ABI implementation
└── managed/
    ├── Nota.Engine/
    │   ├── Interop/NativeMethods.*.cs                # P/Invoke for chain device load_file
    │   └── ChainAudioEffect.cs                       # LoadFile and TrySetState
    ├── Nota.Application/
    │   ├── Palette/BuiltinDeviceCatalog.cs           # Nota Fusion descriptor (kind 29)
    │   ├── Palette/DeviceCategories.cs               # Modulation shelf
    │   ├── Controllers/DevicePageCatalog.cs          # (Audio, 29, "fusion")
    │   ├── Controllers/DevicePages.json              # builtin:fx:fusion (4 pages × 8 params)
    │   ├── Displays/DeviceDisplays.Effects.cs        # LED display renderers for 4 pages
    │   └── Localization/en.json                      # palette.devices.fusion* & device.fusion.*
    ├── Nota.Presentation/
    │   ├── Assistant/DeviceSlugs.cs                  # [29] = "audio-effects/fusion"
    │   └── Racks/RackKeyParams.cs                    # [29] = ["Morph", "Direction", "Dry/wet"]
    ├── Nota.Infrastructure/
    │   ├── Audition/PresetAudition.cs                # [29] = "Nota Fusion"
    │   ├── Persistence/PresetService.cs              # State blob capture/apply for kind 29
    │   └── Persistence/FactoryPresetCatalog.cs       # >= 12 factory presets across all algorithms/modes
    ├── Nota.Mcp/
    │   ├── Tools/DeviceTools.cs                      # (29, "Nota Fusion") + sidechain doc
    │   └── DeviceGuides.cs                           # Kind 29 MCP usage guide
    └── Nota.App/
        ├── NotaDocs.cs                               # AudioEffects slug map
        ├── Controls/FusionPadControl.cs              # 4-corner Morph X·Y pad + trail + readout
        ├── Controls/FusionWaveControl.cs             # File waveform/slices/zones + Transient contour view
        ├── DeviceCards/EffectCardEditing.cs          # Route TryLoadFile through ChainEffect
        ├── DeviceCards/DeviceCardFactory.cs          # [29] = new FusionDeviceBody()
        ├── DeviceCards/Rack/RackCardView.cs          # Add Nota Fusion to rack + Device menu
        └── DeviceCards/Bodies/
            ├── FusionDeviceBody.cs                   # IDeviceBody entry, S/L shell, shared controls
            └── FusionDevicePanels.cs                 # Per-tab centre & right-panel builders (FLOW <= 20)

tests/
├── Nota.ArchitectureTests/Inventory/
│   ├── devices.tsv                                   # FusionDeviceBody, FusionDevicePanels
│   └── shared.tsv                                    # FusionPadControl, FusionWaveControl, FusionContourControl
└── Nota.SmokeTest/
    ├── DesignTokenCheck.Browser.cs                   # AudioEffect count 29 -> 30
    ├── LocalizationAllowList.txt                     # Proper noun & LED display entries
    ├── FusionTests.cs                                # End-to-end C ABI + DSP + persistence + UI checks
    └── Program.cs                                    # Register FusionTests & --fusion flag
```

**Structure Decision**: Splits the native DSP engine across four focused implementation pairs (`FusionParams`, `FusionMorphDsp`, `FusionTransientOut`, `FusionFileSource`, plus `Fusion.{h,cpp}`) so every translation unit stays under 400 lines, and splits the Avalonia card across two controls (`FusionPadControl`, `FusionWaveControl`) and two body files (`FusionDeviceBody`, `FusionDevicePanels`) so every C# type stays well under the 500-line `SIZE` ceiling and every method stays under the `FLOW <= 20` complexity ceiling.

## Complexity Tracking

No Constitution or Architecture violations require justification or exceptions.
