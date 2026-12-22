# Data Model: Nota Fusion (`AudioEffectKind::Fusion = 29`)

**Feature**: `141-fusion-morph-effect` | **Date**: 2026-12-18

## Active AUX model · 20 December 2026

The [quality revision](spec.md#dsp-quality-revision) uses the existing
[`FusionParams.h`](../../src/native/nota.engine/modules/devices/src/effects/fusion/FusionParams.h)
catalogue and the [15-mode matrix](algorithms-dsp.md#4-latency--control-matrix).
All 39 normalized slots remain in place. The sidechain route is separate.

| Slots | Current meaning |
|---|---|
| 0–3 | Gain A, Gain AUX, Morph, Direction (X-fade) |
| 4–5 | Algorithm (0–14 mapped to 0–1) and Resolution (Fast, Balanced, Fine), both configuration |
| 6–11 | Detail, Gamma, Crest, Bleed, Bleed release, Ring. Voice Pitch reuses Detail at 0.65 by default. |
| 12–19 | Transient on, mode, length, sensitivity, amount, Formant on, shift, Shift transients |
| 20–34 | Morph, Input A and AUX in groups of five (gain, mute, solo, low cut, high cut) |
| 35–38 | Limiter, output gain, dry/wet, editor-only View |

### Proposed runtime state

- Two preallocated paths, one sample clock, one latest pending configuration.
  Steady → warm destination → align and fade → settle delay → steady. Only the
  inactive path may be reinitialized. During a fade coalesce requests and start
  the latest one after handover. On reset invalidate both histories and on fresh
  playback initialize directly to the selected configuration.
- Mosaic entries carry an absolute recording sample and validity generation with
  their four descriptors. Inertia refers to the recording identity. Reject expired
  generations at search and read time. Keep positions bounded across ring wrap.
- Fracture shares one per-hop transport boundary event. Directional seeds, phase
  histories, resonator levels and grain heads stay local to their processing paths.
- No transient buffer, counter or transition state is serialized or cloned as
  project data. No preset migration, new telemetry or ABI state is proposed.

## Historical file-source prototype · 18 December 2026

The tables below record the former 79-slot proposal. Use the active model above
for all new changes, test indices and latency expectations.

## 1. Parameter Catalog (Append-Only, Normalized `0.0 .. 1.0`)

Every parameter is stored as `std::atomic<float> p_[kParamCount]` (`kParamCount = 79`) on `Fusion` (`: public nota::dsp::Device`), clamped to `[0.0f, 1.0f]`. Order is append-only.

### Inputs & Routing (`0 .. 2`)

| Index | Enum | Engine Name | Default (norm) | Unit Mapping | Flags |
|---:|---|---|---:|---|---|
| 0 | `SourceB` | `"Source B"` | `0.0` | `0 = None`, `1 = Sidechain`, `2 = File source` (`round(v * 2)`) | `kParamSound` |
| 1 | `GainA` | `"A gain"` | `0.5` | `-24 .. +24 dB` (`(v - 0.5) * 48`, `0 dB` at `0.5`) | `kParamSound` |
| 2 | `GainB` | `"B gain"` | `0.5` | `-24 .. +24 dB` (`(v - 0.5) * 48`, `0 dB` at `0.5`) | `kParamSound` |

### Morph Pad & Algorithms (`3 .. 12`)

| Index | Enum | Engine Name | Default (norm) | Unit Mapping | Flags |
|---:|---|---|---:|---|---|
| 3 | `Morph` | `"Morph"` | `0.5` | `0 .. 100 %` (Y axis: bottom `0 %`, top `100 %`) | `kParamSound` |
| 4 | `Direction` | `"Direction"` | `0.0` | `0 .. 100 %` (X axis: `0 % = A → B`, `100 % = B → A`) | `kParamSound` |
| 5 | `Algorithm` | `"Algorithm"` | `0.0` | `0..10`: `Spectral`, `Weave`, `Braid`, `Pulse`, `Shape Smooth`, `Shape Crisp`, `Harmonic`, `Resonate`, `Clear`, `Lattice`, `Fracture` | `kParamConfig` (latency config) |
| 6 | `Resolution` | `"Resolution"` | `0.5` | `0 = Fast`, `1 = Balanced`, `2 = Fine` (`round(v * 2)`) | `kParamConfig` (latency config) |
| 7 | `Detail` | `"Detail"` | `0.65` | `0 .. 100 %` | `kParamSound` |
| 8 | `Gamma` | `"Gamma"` | `0.5` | `0 .. 100 %` (exponent `0.25 .. 1.0`) | `kParamSound` |
| 9 | `Crest` | `"Crest"` | `0.5` | `0 .. 100 %` | `kParamSound` |
| 10 | `Bleed` | `"Bleed"` | `0.35` | `0 .. 100 %` | `kParamSound` |
| 11 | `BleedRelease` | `"Bleed release"` | `0.45` | `10 .. 1000 ms` (`10 * 100^v`) | `kParamSound` |
| 12 | `Ring` | `"Ring"` | `0.6` | `0 .. 100 %` | `kParamSound` |

### Transient Keep & Formant Shift (`13 .. 20`)

| Index | Enum | Engine Name | Default (norm) | Unit Mapping | Flags |
|---:|---|---|---:|---|---|
| 13 | `TransientOn` | `"Transient keep"` | `0.0` | `0 = Off`, `1 = On` | `kParamSound` |
| 14 | `TransientMode` | `"Transient mode"` | `0.0` | `0 = Punch`, `1 = Fine` | `kParamSound` |
| 15 | `TransientLength` | `"Transient length"` | `0.45` | `2 .. 80 ms` (`2 * 40^v`) | `kParamSound` |
| 16 | `TransientSens` | `"Transient sensitivity"` | `0.55` | `0 .. 100 %` | `kParamSound` |
| 17 | `TransientAmount` | `"Transient amount"` | `0.5` | `0 .. 200 %` (`v * 200 %`) | `kParamSound` |
| 18 | `FormantOn` | `"Formant on"` | `0.0` | `0 = Off`, `1 = On` | `kParamSound` |
| 19 | `FormantShift` | `"Formant shift"` | `0.5` | `-24 .. +24 st` (`(v - 0.5) * 48`) | `kParamSound` |
| 20 | `FormantTransients` | `"Shift transients"` | `0.0` | `0 = Off`, `1 = On` | `kParamSound` |

### File Source & Zones (`21 .. 51`)

| Index | Enum | Engine Name | Default (norm) | Unit Mapping | Flags |
|---:|---|---|---:|---|---|
| 21 | `FileBank` | `"File bank"` | `0.0` | `0 = User file`, `1 = Glass shards`, `2 = Metal impacts`, `3 = Breath whisper`, `4 = Bowed strings`, `5 = Rain texture`, `6 = Synth pulses`, `7 = Creature growl`, `8 = Drum hits` | `kParamSound` |
| 22 | `FileMode` | `"File mode"` | `0.25` | `0 = Loop`, `1 = Level`, `2 = Peak`, `3 = Brightness`, `4 = Zones` | `kParamSound` |
| 23 | `SliceSize` | `"Slice size"` | `0.4` | `0 = Min` (25 ms), `1 = Short` (60 ms), `2 = Medium` (140 ms), `3 = Long` (320 ms), `4 = Max` (800 ms), `5 = 1/16` | `kParamSound` |
| 24 | `MinSlice` | `"Min slice"` | `0.0` | `0 .. 100 %` | `kParamSound` |
| 25 | `MaxSlice` | `"Max slice"` | `1.0` | `0 .. 100 %` | `kParamSound` |
| 26 | `FileInertia` | `"Inertia"` | `0.3` | `0 .. 100 %` | `kParamSound` |
| 27 | `SliceFade` | `"Slice fade"` | `0.25` | `0 .. 100 %` (`2 .. 50 %` of slice length) | `kParamSound` |
| 28 | `SkipSilence` | `"Skip silence"` | `1.0` | `0 = Off`, `1 = On` | `kParamSound` |
| 29 | `TriggerThresh` | `"Trigger threshold"` | `0.2` | `-72 .. -6 dB` (`-72 + v * 66`) | `kParamSound` |
| 30 | `SpectralRange` | `"Spectral range"` | `0.0` | `0 = Wide` (60 Hz–12 kHz), `1 = Speech` (100 Hz–8 kHz), `2 = Full` (0 Hz–20 kHz) | `kParamSound` |
| 31 | `FileTempo` | `"File tempo"` | `0.0` | `v < 0.005 ? Auto : round(40 + v * 200) BPM` | `kParamSound` |
| 32 | `ZoneInFeature` | `"Zone input"` | `0.0` | `0 = Level`, `1 = Peak`, `2 = Brightness` | `kParamSound` |
| 33 | `ZoneSortFeature` | `"Zone sort"` | `0.0` | `0 = Level`, `1 = Peak`, `2 = Brightness`, `3 = Time` | `kParamSound` |
| 34..39 | `Zone1On..Last` | `"Zone 1 on"`, `"Zone 1 mute"`, `"Zone 1 position"`, `"Zone 1 width"`, `"Zone 1 first"`, `"Zone 1 last"` | `1, 0, 0.0, 0.34, 0.0, 0.33` | `0/1` and `0 .. 100 %` | `kParamSound` |
| 40..45 | `Zone2On..Last` | `"Zone 2 on"`, `"Zone 2 mute"`, `"Zone 2 position"`, `"Zone 2 width"`, `"Zone 2 first"`, `"Zone 2 last"` | `1, 0, 0.33, 0.34, 0.33, 0.67` | `0/1` and `0 .. 100 %` | `kParamSound` |
| 46..51 | `Zone3On..Last` | `"Zone 3 on"`, `"Zone 3 mute"`, `"Zone 3 position"`, `"Zone 3 width"`, `"Zone 3 first"`, `"Zone 3 last"` | `1, 0, 0.66, 0.34, 0.67, 1.0` | `0/1` and `0 .. 100 %` | `kParamSound` |

### Four-Channel Mixer (`52 .. 71`)

Channel level law: `v <= 0.001f ? -∞ : -60.0 + v * 72.0 dB` (`0 dB` at `v = 60 / 72 = 0.8333333f`).
Low cut law: `20 * 100^v Hz` (`20 Hz .. 2000 Hz`, bypassed when `v <= 0.005`).
High cut law: `200 * 100^v Hz` (`200 Hz .. 20000 Hz`, bypassed when `v >= 0.995`).

| Index | Enum | Engine Name | Default (norm) |
|---:|---|---|---:|
| 52..56 | `MixMorphGain`, `MixMorphMute`, `MixMorphSolo`, `MixMorphLowCut`, `MixMorphHighCut` | `"Morph level"`, `"Morph mute"`, `"Morph solo"`, `"Morph low cut"`, `"Morph high cut"` | `0.8333333`, `0`, `0`, `0`, `1` |
| 57..61 | `MixAGain`, `MixAMute`, `MixASolo`, `MixALowCut`, `MixAHighCut` | `"Input A level"`, `"Input A mute"`, `"Input A solo"`, `"Input A low cut"`, `"Input A high cut"` | `0`, `0`, `0`, `0`, `1` |
| 62..66 | `MixBGain`, `MixBMute`, `MixBSolo`, `MixBLowCut`, `MixBHighCut` | `"Input B level"`, `"Input B mute"`, `"Input B solo"`, `"Input B low cut"`, `"Input B high cut"` | `0`, `0`, `0`, `0`, `1` |
| 67..71 | `MixFileGain`, `MixFileMute`, `MixFileSolo`, `MixFileLowCut`, `MixFileHighCut` | `"File level"`, `"File mute"`, `"File solo"`, `"File low cut"`, `"File high cut"` | `0`, `0`, `0`, `0`, `1` |

### Reverb, Limiter, Output & View (`72 .. 78`)

| Index | Enum | Engine Name | Default (norm) | Unit Mapping | Flags |
|---:|---|---|---:|---|---|
| 72 | `ReverbMix` | `"Reverb mix"` | `0.0` | `0 .. 100 %` | `kParamSound` |
| 73 | `ReverbSize` | `"Reverb size"` | `0.5` | `0 .. 100 %` | `kParamSound` |
| 74 | `ReverbDamp` | `"Reverb damping"` | `0.45` | `0 .. 100 %` | `kParamSound` |
| 75 | `LimiterOn` | `"Limiter"` | `1.0` | `0 = Off`, `1 = On` | `kParamSound` |
| 76 | `OutputGain` | `"Output"` | `0.5` | `-24 .. +24 dB` (`(v - 0.5) * 48`) | `kParamSound` |
| 77 | `DryWet` | `"Dry/wet"` | `1.0` | `0 .. 100 %` | `kParamSound` |
| 78 | `View` | `"View"` | `0.0` | `0 = L` (700), `1 = S` (260) | `kParamEditorView` |

---

## 2. Algorithm Latency Table (`latencySamples()`)

Let `srScale = clamp(int(round(sr / 44100.0)), 1, 4)` (`1` at 44.1/48 kHz, `2` at 88.2/96 kHz, `4` at 176.4/192 kHz).

| Algorithm | Fast (`0`) | Balanced (`1`) | Fine (`2`) | Fine-Tuning Controls (`Control 1`, `Control 2`) |
|---|---:|---:|---:|---|
| `0` Spectral | `512 * srScale` | `2048 * srScale` | `4096 * srScale` | `Detail`, `Gamma` |
| `1` Weave | `512 * srScale` | `2048 * srScale` | `4096 * srScale` | `Detail`, `Gamma` |
| `2` Braid | `512 * srScale` | `2048 * srScale` | `4096 * srScale` | `Detail`, `Gamma` |
| `3` Pulse | `256 * srScale` | `512 * srScale` | `1024 * srScale` | `Detail`, `Gamma` |
| `4` Shape Smooth | `0` | `0` | `0` | `Gamma`, `Crest` |
| `5` Shape Crisp | `0` | `0` | `0` | `Gamma`, `Crest` |
| `6` Harmonic | `2048 * srScale` | `2048 * srScale` | `2048 * srScale` | `Bleed`, `Bleed release` |
| `7` Resonate | `1024 * srScale` | `1024 * srScale` | `1024 * srScale` | `Ring`, `Gamma` |
| `8` Clear | `1024 * srScale` | `2048 * srScale` | `4096 * srScale` | `Detail`, `Gamma` |
| `9` Lattice | `512 * srScale` | `1024 * srScale` | `2048 * srScale` | `Detail`, `Gamma` |
| `10` Fracture | `512 * srScale` | `2048 * srScale` | `4096 * srScale` | `Detail`, `Gamma` |

Maximum STFT window across all sample rates up to 192 kHz: `4096 * 4 = 16384` samples (`kMaxWindow = 16384`).

---

## 3. Telemetry (`scopeRead`), Waveform (`layerWave`), Text (`deviceText`) & Actions (`deviceAction`)

### `scopeRead(float* out, int32_t maxSamples)` (`kTeleCount = 16`)

| Slot | Constant | Meaning |
|---:|---|---|
| 0, 1 | `S_PeakAL`, `S_PeakAR` | Decaying stereo peak of Input A (after `A gain`) |
| 2, 3 | `S_PeakBL`, `S_PeakBR` | Decaying stereo peak of active Input B (after `B gain`) |
| 4, 5 | `S_PeakOutL`, `S_PeakOutR` | Decaying stereo peak of final output |
| 6 | `S_HasB` | `1.0f` when a valid Source B signal is connected & loaded, `0.0f` when passing A through (`0 = No B`) |
| 7 | `S_NoBReason` | `0 = Ok`, `1 = Source B is None`, `2 = No sidechain picked`, `3 = File empty`, `4 = File missing`, `5 = File > 10 min` |
| 8 | `S_LimitingGrDb` | Current limiter gain reduction in dB (`> 0.1f` lights the `"limiting"` indicator) |
| 9 | `S_TransientActivity` | Recent extracted transient envelope (`0..1`) for the Transient contour graph |
| 10 | `S_ActiveSliceNorm` | Currently playing File-source slice normalized position (`0..1`, or `-1` when inactive) |
| 11 | `S_SliceCount` | Number of slices in active File-source model |
| 12 | `S_FileStatus` | `0 = Empty`, `1 = Built-in ready`, `2 = User file ready`, `3 = Missing`, `4 = Refused (> 10 min)` |
| 13 | `S_FileSeconds` | Duration of active file/model in seconds |
| 14 | `S_EffectiveBpm` | Effective File-source BPM (`40..240`) |
| 15 | `S_LatencyMs` | Current reported latency in milliseconds (`1000.0 * latencySamples() / sr`) |

### `layerWave(int32_t layer, float* out, int32_t maxSamples)`

- `layer == 0`: Returns up to `256` peak-normalized waveform envelope values (`0..1`) of the active File-source model (built-in or user file).
- `layer == 1`: Returns up to `64` recent transient / spectral contour values (`0..1`) for the Transients & formant visualization.

### `deviceText(int32_t id)`

- `id == 0`: Active File-source display name (stem of loaded user file, missing file name, or built-in bank name).
- `id == 1`: Loaded user file original path (or empty).

### `deviceAction(int32_t id, int32_t iarg, float farg)`

- `id == 0` (`kActionClearUserFile`): Clears loaded user file and missing-file status.
- `id == 1` (`kActionMarkMissing`): Sets missing-file test/recovery state when `iarg == 1`.

---

## 4. State Blob Format (`getState` / `setState`)

- When no user file is loaded and `missingFile_ == false`: `getState()` returns `{}` (empty, zero overhead).
- Otherwise, little-endian binary blob:
  - `uint32_t magic = 0x4E535546` (`"FUSN"`)
  - `uint32_t version = 1`
  - `uint32_t flags` (`bit 0 = hasPcm`, `bit 1 = isMissing`)
  - `uint32_t nameLen` + UTF-8 `name`
  - `uint32_t pathLen` + UTF-8 `originPath`
  - `float detectedBpm`
  - If `flags & 1` (`hasPcm`):
    - `float sampleRate`
    - `uint32_t channels` (`1` or `2`)
    - `uint32_t frames` (`<= 600 * sampleRate`)
    - `float pcm[frames * channels]`
  - If `!(flags & 1)` and `originPath` is non-empty on `setState`: attempts `loadFile(originPath)`; if the file is absent on disk, sets `missingFile_ = true` with `name` so missing-file UI and recovery work deterministically.
