# Tasks: Nota Fusion — Real-Time Morphing Audio Effect

**Input**: Design documents from `/specs/141-fusion-morph-effect/` (`spec.md`, `plan.md`, `research.md`, `data-model.md`, `contracts/device-contract.md`, `quickstart.md`)

**Prerequisites**: `plan.md` (required), `spec.md` (required for user stories), `research.md`, `data-model.md`, `contracts/device-contract.md`

**Organization**: Tasks are grouped by user story (`US1`–`US7`) to enable independent implementation and end-to-end verification of each story.

**Current work** · [DSP quality tasks T050–T075](#dsp-quality-tasks) follow the 15-mode AUX revision.
T001–T049 preserve earlier milestones and outstanding work. Their completed items do
not establish acceptance of the new probes. T040's file-load scenario remains separate.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: User story label (`[US1]` .. `[US7]`)
- Every task includes exact repository file paths

---

## Phase 1: Setup (Shared Structure & Kind Registration)

**Purpose**: Reserve `AudioEffectKind::Fusion = 29` (`slug = "fusion"`) and wire CMake + C ABI chain file-loading plumbing.

- [X] T001 Register `AudioEffectKind::Fusion = 29` and `{29, "fusion"}` in `src/native/nota.engine/modules/devices/include/nota/devices/DeviceIds.h` and `src/native/nota.engine/modules/devices/src/DeviceIds.cpp`
- [X] T002 Add `FusionParams.h` declaring all 79 append-only normalized `[0.0f, 1.0f]` parameters (`SourceB = 0` .. `View = 78`), unit mappings, defaults, `DeviceParamFlag` masks (`kParamConfig` on `Algorithm=5` and `Resolution=6`; `kParamEditorView` on `View=78`), telemetry indices (`S_PeakAL = 0` .. `S_LatencyMs = 15`), and latency table (`0` for `Shape Smooth`/`Shape Crisp`, `256..4096 * srScale` up to `kMaxWindow = 16384`) in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionParams.h`
- [X] T003 [P] Add `nota_rackdev_chain_device_load_file` and `nota_rhythm_voice_device_load_file` pure C ABI declarations and implementations in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h`, `src/native/nota.engine/modules/c_abi/src/nota_engine_rack_device.cpp`, `src/native/nota.engine/modules/c_abi/src/nota_engine_track.cpp`, `src/native/nota.engine/modules/engine/src/api/RackChainDeviceApi.cpp`, and `src/native/nota.engine/modules/engine/src/api/DeviceChainApi.cpp`
- [X] T004 [P] Wire managed P/Invoke and `ChainAudioEffect.LoadFile(string path)` in `src/managed/Nota.Engine/Interop/` and `src/managed/Nota.Engine/ChainAudioEffect.cs`, and update `EffectCardEditing.TryLoadFile(string path)` in `src/managed/Nota.App/DeviceCards/EffectCardEditing.cs`

---

## Phase 2: Foundational (Device Shell, Lifecycle & Managed Registration Skeleton)

**Purpose**: Core `Fusion` `Device` subclass, CMake registration, and managed catalog/architecture inventory wiring required by all user stories.

- [X] T005 Declare `Fusion final : public nota::dsp::Device` (`builtinKind() == 29`, `displayName() == "Nota Fusion"`, `acceptsSidechain() == true`, `setSidechainTapPre(1)` default, atomic `p_[79]`, `latencySamples()`, `isLatencyConfigurationParam()`, `paramFlags()`, `hasTail()`, `isIdle()`, `wake()`, `clone()`, `getState()`, `setState()`, `scopeRead()`, `layerWave()`, `deviceText()`, `deviceAction()`) in `src/native/nota.engine/modules/devices/src/effects/fusion/Fusion.h`
- [X] T006 Register `src/effects/fusion/*.cpp` in `src/native/nota.engine/modules/devices/CMakeLists.txt` and `regFx(AudioEffectKind::Fusion, ...)` in `src/native/nota.engine/modules/devices/src/Registration.cpp`
- [X] T007 [P] Register architecture inventory rows for `FusionDeviceBody`, `FusionDevicePanels`, `FusionPadControl`, `FusionWaveControl`, and `FusionContourControl` in `tests/Nota.ArchitectureTests/Inventory/devices.tsv` and `tests/Nota.ArchitectureTests/Inventory/shared.tsv`
- [X] T008 [P] Add localization keys (`palette.devices.fusion*` and `device.fusion.*`) in `src/managed/Nota.Application/Localization/en.json` and non-localized proper noun / LED display entries in `tests/Nota.SmokeTest/LocalizationAllowList.txt`

**Checkpoint**: Foundation ready — user story DSP and UI slices can now be built and verified.

---

## Phase 3: User Story 1 — Morph the Track into Another Track (Priority: P1) 🎯 MVP

**Goal**: Two-input morphing between Input A (track) and Input B (Sidechain track, Pre/Post tap, `A gain` / `B gain` `±24 dB`), 4-corner Morph pad (`Morph` `0–100 %` × `Direction` `0–100 %` equal-power `A → B` / `B → A`), exact unaltered corner reconstruction (`A / B / B / A`), unity pass-through when Input B is absent, and live input/output meters.

**Independent Test**: Insert Nota Fusion on a track; verify unity pass-through with no Input B; connect a sidechain track and verify all 4 pad corners reproduce their labelled source unaltered while `(Morph=0.5)` produces a distinct single hybrid across `A → B` and `B → A`.

- [X] T009 [US1] Implement sample-clocked (`uint64_t sample_`) dual-direction WOLA STFT (`periodic sqrt-Hann`, `hop = N/4`, `RealFft::forwardPacked`/`inversePacked` with separate bin-0 DC/Nyquist scaling, exact unity corner reconstruction) and default `Spectral` morph transform (`U = T(A → B, m)`, `V = T(B → A, m)`, `M = cos(π·d/2)·U + sin(π·d/2)·V`) in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.h` and `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.cpp`
- [X] T010 [US1] Implement `Fusion::process` input routing (`SourceB` `None`/`Sidechain`/`File source`, unity pass-through + `S_NoBReason` when Input B is unavailable, `A gain`/`B gain` `-24..+24 dB`, decaying stereo peak telemetry `S_PeakA*`, `S_PeakB*`, `S_PeakOut*`) in `src/native/nota.engine/modules/devices/src/effects/fusion/Fusion.cpp`
- [X] T011 [P] [US1] Implement `FusionPadControl` (4-corner `B / A / A / B` labels with click-to-jump, vertical `Morph` / horizontal `Direction`, Shift fine-drag, double-click reset to `(Direction=0, Morph=0.5)`, hover/drag readout, recent position trail, live automation dot, `ValueEntry` ⌥-click handles) in `src/managed/Nota.App/Controls/FusionPadControl.cs`
- [X] T012 [US1] Implement `FusionDeviceBody` (`IDeviceBody`, `700 × 260` L / `260 × 260` S) and Tab 0 (`Morph` view + `Inputs` right panel with `Source B` segments, loop-safe Sidechain track/part picker, `Pre`/`Post` tap, `Morph`/`Direction`/`A gain`/`B gain` value bars, and `A · B · latency` live header readout) in `src/managed/Nota.App/DeviceCards/Bodies/FusionDeviceBody.cs`, `src/managed/Nota.App/DeviceCards/Bodies/FusionDevicePanels.cs`, and `src/managed/Nota.App/DeviceCards/DeviceCardFactory.cs`

---

## Phase 4: User Story 2 — Automate a Transformation Over Time (Priority: P1)

**Goal**: Smooth click-free automation of `Morph`, `Direction`, and all sound parameters, live pad dot follow, arbitrary block-size determinism (`32` vs `1024` frames), live = freeze = export equivalence, auto-sleep/wake, and grouped/clean automation parameter flags.

**Independent Test**: Automate `Morph` `0 → 1` and `Direction` `0 → 1`; verify click-free sweeps (`100 ms`), identical renders at block sizes `32` and `1024`, identical live/frozen/exported output, and exclusion of `View` (`kParamEditorView`) and `Algorithm`/`Resolution` (`kParamConfig`) from continuous automation lanes.

- [X] T013 [US2] Add per-sample one-pole parameter smoothing on `Morph`, `Direction`, gains, and mixer controls plus sample-exact `isIdle()` / `wake()` silence draining (`< -90 dBFS` settle across latency + tail, mid-block `sample_` advance on wake) in `src/native/nota.engine/modules/devices/src/effects/fusion/Fusion.cpp` and `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.cpp`
- [X] T014 [US2] Wire 60 Hz live-follow refreshers (skipping active drags) and `Begin`/`End` automation gesture brackets across `FusionPadControl`, knobs, and value bars in `src/managed/Nota.App/DeviceCards/Bodies/FusionDeviceBody.cs`

---

## Phase 5: User Story 3 — Choose the Character of the Morph (Priority: P2)

**Goal**: All 9 morph algorithms (`Spectral`, `Weave`, `Braid`, `Pulse`, `Shape Smooth`, `Shape Crisp`, `Harmonic`, `Resonate`, `Clear`), `Resolution` (`Fast` / `Balanced` / `Fine`), dynamic PDC latency reporting (`0` samples for `Shape Smooth` and `Shape Crisp`), click-free algorithm/resolution cross-fade, and dynamic 2-knob per-algorithm fine-tuning (`Detail`, `Gamma`, `Crest`, `Bleed`, `Bleed release`, `Ring`).

**Independent Test**: Render all 9 algorithms and 3 resolutions; verify distinct audible/finite hybrids, exact `0`-sample latency for `Shape Smooth`/`Shape Crisp`, exact `N`-sample impulse delay for all 7 STFT algorithms, click-free switching, and dynamic 2-knob relabeling on the card.

- [X] T015 [US3] Implement `Weave`, `Braid`, `Pulse` (ERB band interpolation, `256/512/1024 * srScale`), `Harmonic` (dominant harmonic peak selection + `Bleed` / `Bleed release` `10..1000 ms` leaky envelope), `Resonate` (tuned high-Q modal spectral resonators with `Ring` decay + `Gamma`), and `Clear` (full-band `1024/2048/4096 * srScale` true-envelope magnitude fusion with RMS window compensation) in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.cpp`
- [X] T016 [US3] Implement zero-latency 24-band minimum-phase TPT SVF filter-bank engine for `Shape Smooth` (`8 ms / 60 ms`) and `Shape Crisp` (`0.6 ms / 18 ms`) with `Gamma` ratio compression, `Crest` peak emphasis, control-rate (16-sample) coefficient updates, and 8 ms de-click cross-fade on algorithm/resolution switches in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.cpp`
- [X] T017 [US3] Add the 9-algorithm flyout selector (with one-line localized descriptions), conditional `Resolution` segments (`Fast` · `Balanced` · `Fine`), and dynamic 2-knob fine-tuning column next to the Morph pad in `src/managed/Nota.App/DeviceCards/Bodies/FusionDevicePanels.cs`

---

## Phase 6: User Story 4 — Keep the Attacks and Shift the Formants (Priority: P2)

**Goal**: Parallel `Transient keep` (`Punch` / `Fine`, `Length` `2–80 ms`, `Sensitivity` with reduced bass sensitivity, `Amount` `0–200 %`) sample-aligned with morph latency, and `Formant shift` (`±24 st` without pitch change) with optional `Shift transients`.

**Independent Test**: Process percussive + tonal inputs with `Transient keep` on (`Punch` vs `Fine`, `Amount` up to `200 %`) and `Formant shift` at `-12 / 0 / +12 st` (`0 st` matches Formant off; fundamental pitch invariant; `Shift transients` toggles transient colour).

- [X] T018 [US4] Implement bass-de-emphasized (`180 Hz` HP side-detector) dual-envelope onset splitter (`Punch` and `Fine` modes, `Length` `2..80 ms`, `Sensitivity`, latency-compensating circular delay ring, pad-weighted `A/B` transient recombination scaled `0..200 %`) in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionTransientOut.h` and `src/native/nota.engine/modules/devices/src/effects/fusion/FusionTransientOut.cpp`
- [X] T019 [US4] Implement `±24 st` (`2^(st/12)`) spectral-envelope warping (for STFT modes) and fractional log-band envelope shifting (for zero-latency `Shape` modes), plus optional transient formant shifting (`Shift transients`) in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionMorphDsp.cpp` and `src/native/nota.engine/modules/devices/src/effects/fusion/FusionTransientOut.cpp`
- [X] T020 [US4] Implement `FusionContourControl` and Tab 1 (`Transients & formant` view + right panel) in `src/managed/Nota.App/Controls/FusionWaveControl.cs` and `src/managed/Nota.App/DeviceCards/Bodies/FusionDevicePanels.cs`

---

## Phase 7: User Story 5 — Morph with a Sound Built from an Audio File (Priority: P2)

**Goal**: Off-thread audio file decoding/resampling (`<= 10 min`), 8 deterministic built-in factory models (`File bank` `1..8`) + `User file` (`0`), 5 modes (`Loop`, `Level`, `Peak`, `Brightness`, `Zones` with 3 zones and `1 > 2 > 3` priority), `Slice size` (`Min`..`Max`, `1/16` tempo-synced to `TransportInfo` with metadata/typed/1-2-4-8-bar loop BPM), `Min/Max slice`, `Inertia`, `Slice fade`, `Skip silence`, `Trigger threshold`, `Spectral range` (`Wide`/`Speech`/`Full`), `"FUSN"` state persistence in `.nota` projects/racks/presets, and missing-file UI recovery.

**Independent Test**: Load a multi-feature WAV file and test `Loop`, `Level`, `Peak`, `Brightness`, `Zones` (`1 > 2 > 3`), and `1/16` tempo sync; save/reload project, rack, and user preset; verify missing-file state and `> 10 min` rejection.

- [X] T021 [US5] Implement `FusionFileSource` off-thread decoder/resampler (Hermite 4-point, `<= 600 s` guard), 8 synthesized factory stereo models, 5 ms frame feature cache (RMS, Peak, Wide/Speech/Full Spectral Centroid), sorted slice tables, 5 playback modes (`Loop`, `Level`, `Peak`, `Brightness`, 3-zone `Zones` with `Zone 1 > 2 > 3`), `1/16` `TransportInfo` grid sync, equal-power `Slice fade`, and `"FUSN"` v1 state serialization in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionFileSource.h` and `src/native/nota.engine/modules/devices/src/effects/fusion/FusionFileSource.cpp`
- [X] T022 [P] [US5] Extend `PresetService` (`Capture`, `Apply`, `ApplyInPlace`, `ApplyRackEffectInPlace`, `ResetInPlace`) to persist and restore `GetAudioEffectState` / `SetAudioEffectState` for `builtinKind == 29` in `src/managed/Nota.Infrastructure/Persistence/PresetService.cs`
- [X] T023 [US5] Implement `FusionWaveControl` (waveform envelope, slice ticks, playing slice highlight, draggable `Min slice`/`Max slice` handles with darkened trimmed regions, 3-zone overlay & `"Zone 1 > 2 > 3"` badge, drag-and-drop file loading, missing-file `"Locate…"` prompt) and Tab 2 (`File source`) in `src/managed/Nota.App/Controls/FusionWaveControl.cs` and `src/managed/Nota.App/DeviceCards/Bodies/FusionDevicePanels.cs`

---

## Phase 8: User Story 6 — Mix the Result (Priority: P3)

**Goal**: Latency-aligned 4-channel mixer (`Morph`, `Input A`, `Input B`, `File source` with `-∞ .. +12 dB` level, mute, solo, `20 Hz–2 kHz` low cut, `200 Hz–20 kHz` high cut), 4-line Hadamard FDN reverb (`Mix`, `Size`, `Damping`), `Output` gain (`±24 dB`), `Dry/wet`, and soft-knee `Limiter` (`-0.1 dBFS` ceiling) with `"limiting"` indicator.

**Independent Test**: Verify time alignment across all 4 mixer channels, solo/mute/cut filter isolation, reverb wet/dry response, and no output sample exceeding ceiling when driven hot with `Limiter` on.

- [X] T024 [US6] Implement latency-compensating direct-channel delay lines (`Input A`, `Input B`, `File source`), per-channel 12 dB/oct TPT SVF low/high cuts + mute/solo/gain summing, 4-line Hadamard FDN stereo reverb, soft-knee limiter (`-0.1 dBFS`, `S_LimitingGrDb` telemetry), `Output` gain, and `Dry/wet` blend in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionTransientOut.cpp`
- [X] T025 [US6] Implement Tab 3 (`Mixer` 4-channel strips with `Mute`/`Solo` semantic buttons + `Low cut`/`High cut` knobs, right-panel `Reverb size`/`Reverb damping` + `A`/`B`/`Out` stereo meters) and shared right-panel `Output` strip (`Reverb mix` 34 · `Dry/wet` 44 · `Output` 34 + `Limiter` switch & limiting indicator) in `src/managed/Nota.App/DeviceCards/Bodies/FusionDevicePanels.cs` and `src/managed/Nota.App/DeviceCards/Bodies/FusionDeviceBody.cs`

---

## Phase 9: User Story 7 — Find and Recall Sounds Quickly (Priority: P3)

**Goal**: Browser/palette/category discovery (`"fusion"`, `"morph"`, `"hybrid"`, `"cross-synthesis"`), rack `+ Device` menu, 4 hardware controller pages + LED displays, MCP guide & device list, documentation slug, and `>= 12` factory presets covering every algorithm, Transient keep, Formant shift, and File source.

**Independent Test**: Search palette for `"morph"` / `"hybrid"` / `"cross-synthesis"`; verify controller pages (`--controllers`), LED displays (`--displays`), browser shelf (`--design`), MCP device guide, and render all factory presets in L and S card sizes.

- [X] T026 [P] [US7] Register `"Nota Fusion"` (`kind = 29`) in `src/managed/Nota.Application/Palette/BuiltinDeviceCatalog.cs`, `src/managed/Nota.Application/Palette/DeviceCategories.cs`, `src/managed/Nota.Presentation/Assistant/DeviceSlugs.cs`, `src/managed/Nota.Presentation/Racks/RackKeyParams.cs`, `src/managed/Nota.App/DeviceCards/Rack/RackCardView.cs`, `src/managed/Nota.App/NotaDocs.cs`, `src/managed/Nota.Infrastructure/Audition/PresetAudition.cs`, and increment audio effect count `29 → 30` in `tests/Nota.SmokeTest/DesignTokenCheck.Browser.cs`
- [X] T027 [P] [US7] Register `"builtin:fx:fusion"` 4-page hardware controller mapping and 4 LED display renderers in `src/managed/Nota.Application/Controllers/DevicePageCatalog.cs`, `src/managed/Nota.Application/Controllers/DevicePages.json`, and `src/managed/Nota.Application/Displays/DeviceDisplays.Effects.cs`
- [X] T028 [P] [US7] Register `(29, "Nota Fusion")`, sidechain tool doc update, and kind `29` usage guide in `src/managed/Nota.Mcp/Tools/DeviceTools.cs` and `src/managed/Nota.Mcp/DeviceGuides.cs`
- [X] T029 [US7] Add 14 factory presets covering all 9 algorithms, Transient keep, Formant shift, File-source factory models (`Loop`, `Level`, `Peak`, `Brightness`, `Zones`, `1/16`), and Mixer/Reverb textures in `src/managed/Nota.Infrastructure/Persistence/FactoryPresetCatalog.cs`

---

## Phase 10: Polish, End-to-End Smoke Suite & Nota Closing Gates

**Purpose**: End-to-end verification, formatting, desktop architecture checks, and user documentation sync.

- [X] T030 Add comprehensive end-to-end smoke test suite `tests/Nota.SmokeTest/FusionTests.cs` (covering US1–US7, all 9 algorithms, exact pad corners, impulse latency, block-size determinism, live/freeze/export, file load/missing/zones/1-16th sync, rack file load, mixer/reverb/limiter ceiling, and all 14 factory presets) and wire `--fusion` in `tests/Nota.SmokeTest/Program.cs`
- [ ] T031 Unconditionally run `clang-format -i` (root `.clang-format`) on all modified C/C++ files and verify `test_headers_compile` and strict C++20 native build
- [X] T032 Run `scripts/build.sh` until native + xUnit + `Nota.SmokeTest` are 100 % green, and run `Nota.ArchitectureTests` (`--check`) verifying zero `DEP`, `SIZE`, `FLOW`, `COPY`, or inventory findings
- [X] T033 Verify AGPL-3.0-only SPDX two-line header on every new source file and confirm zero new third-party dependencies (`LICENSES/third-party.md` N/A)
- [X] T034 Add `CHANGELOG.md` `[Unreleased]` entry, update `FEATURES.md` (`nota-features`), and update user docs EN + RU in `../nota-docs` (`nota-docs`)

---

## Phase 11: Audition feedback (US1, US3)

- [X] T035 [US1] Move pitched partials with phase continuity and test two-tone displacement in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionPartials.cpp` and `tests/Nota.SmokeTest/FusionTests.cs`.
- [X] T036 [US3] Rework directional excitation, envelope transfer and resonance across the other modes in `src/native/nota.engine/modules/devices/src/effects/fusion/FusionSpectralMorph.cpp` and `FusionMorphDsp.cpp`. Compare matched renders with the initial build.
- [ ] T037 [US3] Record SC-001 listening results with five participants per `specs/141-fusion-morph-effect/quickstart.md`.

## Dependencies & Execution Order

- **Phase 1 (Setup)** → **Phase 2 (Foundational)** → **Phases 3–9 (US1–US7)** → **Phase 10 (Polish & Gates)**.
- **US1 (P1)** establishes the morph STFT frame, sidechain Input B, and Morph pad card; **US2 (P1)** hardens smoothing, block-size determinism, and sleep/wake; **US3–US6 (P2–P3)** extend the DSP blocks and tabs cleanly without breaking earlier stories; **US7 (P3)** adds catalog, controller, MCP, and factory presets.

## Parallel Opportunities

- `T003` + `T004` (C ABI rack file load) can run in parallel with `T001` + `T002`.
- `T007` + `T008` (inventory + localization) can run in parallel with `T005` + `T006`.
- `T011` (`FusionPadControl.cs`) can be written in parallel with `T009` + `T010` (native morph core).
- `T026`, `T027`, `T028` (catalog, controllers/displays, MCP) touch disjoint managed files and run in parallel.

## Implementation Strategy

- **Incremental delivery**: Build and compile the complete decomposed native `Fusion` DSP module first (`T001`–`T006`, `T009`, `T010`, `T013`, `T015`, `T016`, `T018`, `T019`, `T021`, `T024`), verify native build + `clang-format -i`, then wire all managed registration, controls, card tabs, presets, and `FusionTests.cs`, and run full `scripts/build.sh` + `Nota.ArchitectureTests`.

## Phase 12: Convergence

- [ ] T038 CRITICAL Recheck the full strict build matrix once the unrelated custom device and engine diagnostics recorded in `quickstart.md` are resolved, per Constitution IX and T031 (partial).
- [ ] T039 Complete T037 with at least five listeners and report each algorithm and the matched control separately, per SC-001 (partial).
- [ ] T040 Verify sustained playback and simultaneous file loading with a physical audio interface at 48 kHz and 256 frames, including a run under background load, per SC-005 and SC-006 (partial).
- [ ] T041 Time a first-time user selecting a sidechain and hearing the hybrid with only the device card for guidance, per SC-002 (partial).

## Phase 13: Next-Gen Morph Algorithms & Glitch Sound-Design DSP (`algorithms-dsp.md`)

- [X] T042 [US1/US3] Author full mathematical DSP specification in `specs/141-fusion-morph-effect/algorithms-dsp.md` and sync `spec.md`, `research.md`, `data-model.md`, `plan.md`, and `tasks.md` for all 11 algorithms (`Spectral`, `Weave`, `Braid`, `Pulse`, `Shape Smooth`, `Shape Crisp`, `Harmonic`, `Resonate`, `Clear`, `Lattice`, `Fracture`).
- [X] T043 [US1/US3/US4] Implement shared Iterative Cepstral True Envelope, per-bin tonal/stochastic coherence, per-bin `Gamma` dynamic shaping, and True-Envelope cubic Formant Shift (with high-frequency knee preservation) in `FusionEnvelope.cpp`.
- [X] T044 [US1/US3] Upgrade `Spectral` to exact $O(K)$ 1D Optimal Transport of peak basins + harmonic-series lock + Identity Phase Locking in `FusionPartials.cpp`.
- [X] T045 [US3] Upgrade `Weave`, `Braid` (clustered complex interleaving + 2-band nonlinear cross-modulation), `Pulse` (flux-locked ERB morph), `Harmonic` (peak-basin winner-take-all + leaky bleed), `Clear` (full-band Nyquist IPL fusion), and implement `Fracture` (flux-triggered spectral-atom micro-freeze glitch morph) in `FusionSpectralMorph.cpp` and `FusionLattice.cpp`.
- [X] T046 [US3] Implement `Lattice` (Wiener–Khinchin autocorrelation, Levinson–Durbin PARCOR, Log-Area-Ratio geodesic morph, pole-radius shaping, minimum-phase all-pole synthesis) in `FusionLattice.cpp`.
- [X] T047 [US3] Upgrade `Shape Smooth`/`Shape Crisp` to a 32-band flat-normalized cascaded analytic-quadrature TPT SVF bank (exact `0` latency) and `Resonate` to a look-ahead STFT-guided 48-mode exact-frequency modal resonator bank in `FusionBanks.cpp`.
- [X] T048 [US3/US7] Wire `Lattice` and `Fracture` in `FusionParams.h`, `CMakeLists.txt`, `FusionDevicePanels.cs`, `en.json`, `FactoryPresetCatalog.cs` (adding Lattice & Fracture glitch/vocal presets), and extend `FusionTests.cs` to cover all 11 algorithms.
- [X] T049 [US1/US3] Run `clang-format -i`, full native + managed build, `Nota.SmokeTest`, `Nota.ArchitectureTests`, 8-instance real-time CPU benchmark, and audition rendered musical/glitch pairs (Voice+FM Bass, Drums+Glass/Bell, Chords, Formant Sweeps, Fracture Glitch).

## DSP quality tasks

**20 December 2026 · [#1340](https://github.com/nota-daw/nota/issues/1340)** ·
[Plan](plan.md#dsp-quality-plan) · [Baseline](research.md#dsp-audit) ·
[Probe definitions and limits](quickstart.md#dsp-quality-checks)

Paths below use `fusion/` for `src/native/nota.engine/modules/devices/src/effects/fusion/`
and `native-tests/` for `src/native/nota.engine/tests/devices/`. Preserve kind 29,
39 slots, the 15-mode latency matrix and the existing public ABI. Each test task
captures the original failure or records an already passing control before tuning.

### Phase 14 · Reproduce the baseline

- [X] T050 Register `native-tests/test_devices_fusion.cpp` in `native-tests/CMakeLists.txt` with `nota_add_catch2_test`, target `catch2_test_devices_fusion` and prefix `devices_fusion`. Use `native-tests/fixtures/BuiltinDevices.h` and the registry for device tests. Keep stage probes local to the test build.
- [X] T051 Add deterministic stereo fixtures and aligned measurement helpers in `native-tests/fixtures/FusionProbes.h`. Cover the sine, vowel, melody, impact, burst, broadband and delayed stereo pairs in `specs/141-fusion-morph-effect/quickstart.md`. Record fixture settings and baseline outputs without a dependency on local WAVs or proprietary software.

### Phase 15 · US3 live switching (first priority)

**Independent check** · A held note survives the edit, the dry corner nulls without discarding the transition, and final delay matches the last selection.

- [X] T052 [US3] Reproduce SC-014 and SC-007 in `native-tests/test_devices_fusion.cpp`. Include Spectral → Weave at 1 s, same-mode resolution changes, zero-latency transitions, rapid reselection, idle/wake and silent inputs.
- [X] T053 [US3] Add track and PDC-enabled rack switch tests to `tests/Nota.SmokeTest/FusionTests.cs`, using `tests/Nota.SmokeTest/ColorTests.cs` as a reference. Check configuration flags, post-refill cancellation and the same edits at 32/1024 frames (SC-004).
- [X] T054 [US3] Prepare two bounded render paths in `fusion/FusionMorphDsp.h` and `fusion/FusionMorphDsp.cpp`. Keep the old path running until the new path is warm. Fade with complementary weights and retain only the latest pending request. Budget reset work per callback.
- [X] T055 [US3] Align per-path dry, direct and transient reads during handover in `fusion/FusionProcess.cpp` and `fusion/FusionTransientOut.h` / `fusion/FusionTransientOut.cpp`. Advance the shared mixer and limiter once. Keep the requested latency visible in `fusion/Fusion.cpp`. Pass T052–T053 for increasing and decreasing delay.

### Phase 16 · US1 predictable levels

**Independent check** · SC-010 passes at both edges in both directions. Shape stays at zero latency and Resonate retains its decay.

- [X] T056 [US1] Add SC-010 and SC-013 to `native-tests/test_devices_fusion.cpp`. Cover all 15 modes, adjacent positions, dry reconstruction, spectral dips, stepped modes and a Ring tail with the limiter disabled and enabled.
- [X] T057 [P] [US1] Calibrate the 16/32/48-band reconstruction and phase-aware edge blend in `fusion/FusionShapeBank.cpp`. Verify both attack characters and zero added delay.
- [X] T058 [P] [US1] Bound gain across pole decay, excitation and modal density in `fusion/FusionResonateBank.cpp`. Check Ring extremes, stereo spread, SC-003 step limits and SC-013.
- [X] T059 [US1] Use T056 results to correct remaining spectral edge dips in `fusion/FusionSpectralMorph.cpp`, including Spectral, Voice and Lattice. Recheck all corners, the plain bottom cross-fade and SC-012.

### Phase 17 · US2 continuous pad automation

**Independent check** · SC-003 holds in both axes and Clear changes continuously through 50% in SC-016.

- [X] T060 [US2] Add the SC-016 midpoint perturbation, stereo phase and rapid reversal cases to `native-tests/test_devices_fusion.cpp`. Extend the SC-003 sweeps in `tests/Nota.SmokeTest/FusionTests.cs` with the later start and post-sweep tail.
- [X] T061 [US2] Interpolate Clear's tonal and peak-lock references together in `fusion/FusionSpectralMorph.cpp` and `fusion/FusionPartials.cpp`. Handle opposed and silent bins deterministically, then repeat T060 at both block sizes.
- [X] T062 [US2] Measure CPU peaks and memory during steady playback and eight simultaneous switches under the AUX version of SC-005. Record callback budget, overruns and SC-004 live/freeze/export results in `specs/141-fusion-morph-effect/quickstart.md` before proceeding. The native SC-005 test runs in measurement mode by default; set `NOTA_FUSION_SC005_REFERENCE=1` for the enforced run on the reference runner.

### Phase 18 · US3 algorithm behaviour

**Independent check** · SC-015, SC-017, SC-018, SC-020 and SC-021 pass without changing slots, mode order or latency.

- [X] T063 [US3] Add isolated quadrature, historical match/expiry, directional attack, grid event and peak-lock probes in `native-tests/test_devices_fusion.cpp`. Pair internal assertions with output checks including both directions, identical inputs and silence.
- [X] T064 [US3] Correct the Hilbert section order and relative delay at 2× rate in `fusion/FusionBraidTime.cpp`. Measure SC-015 before DSB mix and drive, then verify the mixed effect and alias spectrum.
- [X] T065 [US3] Distribute 48 descriptors per direction across 2.5 s in `fusion/FusionBraidTime.cpp` and `fusion/FusionMorphDsp.h`. Track absolute sample identity through wrap, expiry and Inertia. Exercise both grain heads and the cold-start fallback (SC-017).
- [X] T066 [US3] Preserve Convolve's 2N phase product while transferring bounded guide attack dynamics at neutral Tilt in `fusion/FusionVoiceConvolve.cpp`. Verify SC-018, impulse wrap, swapped inputs and corner identity.
- [X] T067 [US3] Derive one sixteenth event per hop in `fusion/FusionMorphDsp.cpp` and consume it in both Fracture directions in `fusion/FusionVoiceConvolve.cpp`. Verify stop, seek and tempo edits (SC-020).
- [X] T068 [US3] Run peak detection for Transplant in `fusion/FusionEnvelope.cpp` and verify the applied phase lock in `fusion/FusionVoiceConvolve.cpp` and `fusion/FusionPartials.cpp` against SC-021. Preserve magnitude transfer and recheck Clear.

### Phase 19 · US4 pitch, articulation and formants

**Independent check** · SC-011, SC-012 and SC-019 pass with default presets intact, including zero-shift identity and transient alignment.

- [X] T069 [US4] Strengthen `tests/Nota.SmokeTest/FusionTests.cs` to check dominant moving F2, Voice at Pitch 65% and 100%, both source leakages, and Mosaic/Resonate formant response. Cover voiced transitions and both transient-shift settings in `native-tests/test_devices_fusion.cpp`.
- [X] T070 [P] [US4] Check LSF fallback frequency and refine root bracketing where F2 stalls in `fusion/FusionLattice.cpp`. Validate the two-stage trajectory in Weave and tune `fusion/FusionEnvelopeGlide.cpp` against SC-011 without losing the guide imprint.
- [X] T071 [P] [US4] Check pitch confidence on sustained notes and voiced/unvoiced transitions in `fusion/FusionPartials.cpp` and `fusion/FusionVoiceConvolve.cpp`. Fix confirmed octave errors while preserving saved Pitch 65% and the full-follow midpoint (SC-012).
- [X] T072 [US4] Implement pitch-preserving envelope motion for Mosaic grains in `fusion/FusionBraidTime.cpp` and modal gains in `fusion/FusionResonateBank.cpp`. Verify SC-019 with Formant off, zero and ±12 st. Repeat SC-010, SC-013, SC-017 and FR-016–018.

### Phase 20 · Integrated verification

- [X] T073 Run the complete native probes and `tests/Nota.SmokeTest/FusionTests.cs` after integration. Record before/after values, 39-slot and 18-preset round trips, SC-004/007 timing, SC-008 soak, SC-009 and final AUX performance in `specs/141-fusion-morph-effect/quickstart.md`.
- [ ] T074 Complete T037/T039 once on the integrated build. Record SC-001 per-mode and control counts in `specs/141-fusion-morph-effect/quickstart.md`. Run the additional musical trials there, isolate any confirmed failures and repeat affected checks after tuning. Keep any matched commercial comparison separate and identify unavailable evidence. *(Automated Harmonic/Pulse/Spectral diagnostics passed and are recorded in `quickstart.md`; blind listening panel SC-001 with >=5 human participants, T040 hardware interface run, and optional commercial MORPH renders remain open human-verification items.)*
- [X] T075 Update `CHANGELOG.md`, `FEATURES.md` and affected user documentation. Run `clang-format -i` on all modified native sources and headers, T031/T038, strict native presets, header, clangd, export and architecture checks, `scripts/build.sh` or platform equivalent, then `/speckit-converge`. Record unresolved items in `specs/141-fusion-morph-effect/tasks.md`. *(Verified: `CHANGELOG.md` updated, `FEATURES.md` already accurate with no UI/parameter changes, `clang-format -i`, `test_headers_compile`, zero Fusion exports, 77/77 native tests, full `Nota.SmokeTest`, `--engine-boundary`, and `Nota.ArchitectureTests --check` all green; sibling `../nota-docs` repo outside workspace and human checks T037/T039/T040/T041/T074 remain open.)*

### Dependencies and delivery

- T050 → T051 → T052–T055 → T056–T059 → T060–T062 is the first deliverable.
  T057 and T058 can proceed independently after T056. Rejoin before T059.
- Start T063 after T062. Keep edits to `FusionBraidTime.cpp` and
  `FusionVoiceConvolve.cpp` sequential within each file. T064–T065 can run
  alongside T066–T068 once the shared header and test fixtures are stable.
- T069 follows T068. T070 and T071 can proceed together, then recheck both
  because they share envelope analysis at runtime. T072 needs T058 and T065.
  Run T073–T075 after both increments, preserving earlier outstanding work.
