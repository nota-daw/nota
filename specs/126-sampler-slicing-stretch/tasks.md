# Tasks — Nota Sampler slicing, stretch and modulation

## Phase 1: Core Slicing & Stretch (Completed)

- [x] T001 Confirm approval and create the spec, plan, program and validation contracts in `specs/126-sampler-slicing-stretch/`.
- [x] T002 Implement the versioned program and undo-safe device state in `src/native/nota.engine/modules/devices/src/instruments/sampler/` and `src/managed/Nota.Application/Instruments/SamplerSliceProgram.cs`.
- [x] T003 [US1] Add per-voice slice bounds, stereo interpolation boundaries and Gate/Trigger behavior in `src/native/nota.engine/modules/devices/src/instruments/sampler/Sampler.cpp`.
- [x] T004 [US1] Add bounded sample analysis, generation and editing in `src/managed/Nota.Infrastructure/Analysis/AudioOnsets.cs` and `src/managed/Nota.App/DeviceCards/Sampler/`.
- [x] T005 [US1] Wire waveform editing, direct audition and undo in `src/managed/Nota.App/DeviceCards/Instruments/SamplerInstrumentCard.cs` and `src/managed/Nota.App/DeviceCards/Sampler/ISamplerAccess.cs`.
- [x] T006 [US2] Implement preallocated spectral stereo voices and render integration in `src/native/nota.engine/modules/devices/src/instruments/sampler/` and `src/native/nota.engine/modules/devices/CMakeLists.txt`.
- [x] T007 [US2] Connect playback mode and BPM controls in `src/managed/Nota.App/DeviceCards/Sampler/` and verify stopped transport and active tempo changes from the engine.
- [x] T008 [US3] Create the clip as one undoable edit from the Arrangement edit cursor in `src/managed/Nota.App/DeviceCards/`.
- [x] T009 [US3] Restore slice state and its sample through project, preset and rack code in `src/managed/Nota.Infrastructure/Persistence/` and `src/native/nota.engine/modules/devices/src/racks/RackState.cpp`.
- [x] T010 Extend `tests/Nota.SmokeTest/` for program, stereo boundaries, Gate/Trigger, pitch, tempo and round-trip behavior and measure simultaneous voices.
- [x] T011 Localize and verify UI gestures, update `CHANGELOG.md` and `FEATURES.md`, and sync EN/RU manual pages in `../nota-docs-sampler-slicing`.
- [x] T012 Run clang-format, strict builds and smoke verification, plus redesign Sample/Slice UI with native `DeviceCardKit` controls and classic waveform scroll-zoom (`SamplerViews.cs`).

---

## Phase 2: Foundation (Binary `SLC2`, Modular Parameter Split & Models)

- [x] T013 Extract parameter metadata/constructors into `src/native/nota.engine/modules/devices/src/instruments/sampler/SamplerParams.cpp` and add `CMakeLists.txt` entry so all sampler `.cpp` files stay `< 400` lines.
- [x] T014 Upgrade `SamplerProgram` (`SamplerProgram.h` / `SamplerProgram.cpp`) and `SamplerSliceProgram.cs` with `SLC2` serialization (preserving `SLC1` and `30`-float parameter compatibility) for `SamplerSlicePolicy` (`Trigger`/`Gate`/`Thru`), `voiceLimit` (`1–16`), `fadeInSec` (`0–0.5`), `fadeOutSec` (`0–0.5`), `sliceLoop` (`Off`/`Fwd`/`Ping`), `warpMode` (`Complex`/`ComplexPro`/`Beats`/`Tones`/`Texture`), `formantShift` (`-12..+12`), and up to `64` `(frame, beat)` warp markers.
- [x] T015 Append `Sampler::Param` slots `30..43` (`lforate` .. `panrandom`) in `Sampler.h` / `SamplerParams.cpp` and mirror value maps in `src/managed/Nota.Application/Instruments/SamplerModel.cs` and `src/managed/Nota.Application/Controllers/DevicePages.json`.

## Phase 3: US4 — Thru, Slice Fades, Slice Loop & Voice Limit

- [x] T016 [US4] Implement `Thru` policy (playing through subsequent boundaries to active `End`), per-voice `Fade In`/`Fade Out` ramps, bounded `Slice Loop` (`Off`/`Fwd`/`Ping`) for `Repitch` and `Stretch`/`Sync`, and `VoiceLimit` cap in `SamplerVoices.cpp` and `Sampler.cpp`.
- [x] T017 [US4] Add `Thru` segment, `Fade In` / `Fade Out` knobs, `Slice Loop` selector, and `Voices` limit control to `SamplerSlicePanel.cs` and `SamplerInstrumentCard.cs`.

## Phase 4: US5 — Warp Algorithms, Formants & Warp Markers

- [x] T018 [US5] Extend `SamplerStretchBank` (`SamplerStretch.h` / `SamplerStretch.cpp` / `SamplerState.cpp`) to configure `SignalsmithStretch` off the audio thread per `SamplerWarpMode`, use scalar `setTransposeFactor` + `setFormantFactor` (supporting `ComplexPro` formants and live pitch modulation), and map `WarpMarkers` piecewise-linearly against `samplesPerBeat_`.
- [x] T019 [US5] Expose Warp algorithm + `Formant` controls in `SamplerSlicePanel.cs`, add interactive Warp Marker editing (insert/move/delete/snap) in `SamplerViews.cs` (`SamplerWaveView`), and import clip warp markers + BPM when dropping an audio clip onto Sampler.

## Phase 5: US6 — Slice to Drum Rack

- [x] T020 [US6] Implement `SliceToDrumRack` in `ISamplerAccess.cs` / `SamplerSlicePanel.cs` / `DeviceCardContext.cs` sharing the original source asset across `DrumRack` Sampler pads (`start`/`end`/fade/reverse) and creating an ordered MIDI clip at the edit cursor as one undoable sequence.

## Phase 6: US7 — Modulation Tab & Filter Drive

- [x] T021 [US7] Implement per-voice/global LFO (`Rate`, `Sync`, `Shape`, `Retrig`, `Pitch`/`Cutoff`/`Vol`/`Pan` amounts), Pitch Envelope (`Attack`, `Decay`, `Amount`), pre-SVF `Filter Drive`, `Stereo Spread`, and `Pan Random` in `Sampler.cpp` and `SamplerVoices.cpp` (with zero audio-thread allocation).
- [x] T022 [US7] Add the `Mod` tab (`SamplerModView` / `SamplerInstrumentCard.cs`) and `Drive` control on the `Filter` tab using `DeviceCardKit` (`Knob`, `Segments`, `Switch`, `NotaGraph`) within the `700 × 260` card.

## Phase 7: Verification, Documentation & Gates

- [x] T023 Extend `tests/Nota.SmokeTest/SamplerSliceTests.cs` for `Thru`, `Fade In`/`Fade Out`, `Slice Loop`, `VoiceLimit`, `ComplexPro` formants, `WarpMarkers`, `SliceToDrumRack`, LFO / Pitch Env / Drive / Spread / Pan Random, and `SLC1` / `30`-param backward compatibility.
- [x] T024 Update `en.json`, `ShortcutLayout.cs`, `CHANGELOG.md`, `FEATURES.md`, and sync manual pages + screenshots in `../nota-docs-sampler-slicing`.
- [x] T025 Run `clang-format -i` on all modified C/C++ files, verify `clangd`, strict `dev`/`dev-cpp`/`dev-asan`/`release` builds + `test_headers_compile`, run `scripts/build.sh` + `--sampler-slicing` / `--sampler-perf` / `--shortcuts` / `--palette` / `--localization` / `--controllers`, and finalize `specs/126-sampler-slicing-stretch/verification.md`.

---

## Phase 8: Milestone 3a — Pitch Bend & Mod Wheel (US8)

- [x] T026 [US8] Append `Bend`, `BendRange`, `ModWheel`, `WheelLfo`, `WheelCutoff` (`44..48`) to `Sampler::Param` (`Sampler.h`, `SamplerParams.cpp`), add `dsp::GlobalExpr` / `dsp::VoiceExpr` smoothing, implement `controller()` & `noteExpression()`, and apply Pitch Bend + Mod Wheel scaling/cutoff in `Sampler.cpp` & `SamplerVoices.cpp` (preserving `44`-param parity).
- [x] T027 [US8] Mirror Pitch Bend & Mod Wheel value maps in `SamplerModel.cs` and wire left `WHEELS` rail (`PerformWheel`, `CardWidth = 760`), `Bend Range`, `Wheel → LFO`, and `Wheel → Cutoff` in `SamplerInstrumentCard.cs`, `en.json`, `DevicePages.json`, and `DeviceDisplays.Instruments.cs`.
- [x] T028 [US8] Add Pitch Bend (Repitch + Stretch) and Mod Wheel (`Wheel → LFO` + `Wheel → Cutoff` + legacy 44-param parity) assertions in `tests/Nota.SmokeTest/SamplerSliceTests.cs` (and update `Program.cs` expected param count).

## Phase 9: Milestone 3b — Sustain Pedal (CC64), Aftertouch & MPE (US9)

- [x] T029 [US9] Append `Pedal`, `MpePressure`, `PressureLevel`, `MpeSlide` (`49..52`), enable `handlesSustain()` & `supportsMpe()`, handle `cc64_` sustain hold/release and per-note MPE expression in `Sampler` (`Sampler.h`, `SamplerParams.cpp`, `SamplerVoices.cpp`, `Sampler.cpp`).
- [x] T030 [US9] Wire `Pedal` toggle and MPE/Aftertouch depth controls in `SamplerInstrumentCard.cs` / `SamplerModel.cs` / `en.json`, plus CC64 & MPE per-note isolation tests in `SamplerSliceTests.cs`.

## Phase 10: Milestone 3c — Dedicated Filter Env, 24 dB/oct + Notch & Vel → Cutoff (US10)

- [x] T031 [US10] Append Filter ADSR (`fattack`, `fdecay`, `fsustain`, `frelease`), `filterslope`, `filternotch`, `velfilter` (`53..59`), decouple Filter Env from Amp ADSR, implement 24 dB/oct cascade & Notch output, and wire UI + smoke tests.

## Phase 11: Milestone 3d — Vel → Start & Random Start + Final Gates (US11)

- [x] T032 [US11] Append `velstart` (`60`) and `randstart` (`61`), apply bounded sample start offset per voice in `SamplerVoices.cpp`, wire controls in `SamplerInstrumentCard.cs`, update docs/CHANGELOG/FEATURES, and run final full build, `clang-format`, and smoke verification.
