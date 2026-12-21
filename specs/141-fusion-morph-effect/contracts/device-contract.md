# Interface & Integration Contracts: Nota Fusion

**Feature**: `141-fusion-morph-effect` | **Date**: 2026-12-18

## Active quality revision · 20 December 2026

- Kind 29 remains a stereo track effect with one pre/post AUX route. The
  [current slot map](../data-model.md#active-aux-model--20-december-2026)
  and the [latency table](../algorithms-dsp.md#4-latency--control-matrix) apply.
  Algorithm (4) and Resolution (5) stay configuration parameters. View (38)
  stays editor-only. No new import, preset field or controller mapping.
- A live configuration write requests a transition. The existing message-thread
  PDC path reads the requested latency immediately. Processing must preserve the
  sounding signal through warm-up, handover and any delay change. After settling,
  the measured device delay equals the reported delay. Shape remains zero-latency.
- Transport comes from `Fusion::setTransport`. Clock and phase state must not depend
  on callback size. Configuration edits at the same sample offset must agree
  across renders. Stage-specific diagnostics belong in native tests.
- See [SC-010 through SC-021](../spec.md#measurable-outcomes) and the
  [validation guide](../quickstart.md#dsp-quality-checks) for planned acceptance.

## Historical file-source prototype · 18 December 2026

The following API and UI inventory describes the earlier design. It does not
define the configuration slots or require file operations for this revision.

## 1. Native Engine `Device` Contract

- **Header**: `src/native/nota.engine/modules/devices/src/effects/fusion/Fusion.h` (`PRIVATE` to `nota_devices`)
- **Kind**: `nota::devices::AudioEffectKind::Fusion = 29` (`slug = "fusion"`, `displayName() = "Nota Fusion"`)
- **Overrides**:
  - `setSampleRate(double sr, int32_t maxBlock)` — pre-allocates all STFT, filter-bank, transient delay, mixer alignment, FDN reverb, and slice cross-fade buffers; zero heap allocation in `process()`.
  - `process(float* buf, int32_t frames)` — stereo in-place processing reading `scBuf_` (when `Source B == Sidechain`) or internal `FusionFileSource` (when `Source B == File source`), passing `buf` unchanged at unity gain when no valid Input B exists (FR-004).
  - `latencySamples() const` — pure atomic read of `(Algorithm, Resolution, srScale_)`, returning `0` for `Shape Smooth` / `Shape Crisp` and exact STFT window samples otherwise.
  - `isLatencyConfigurationParam(int32_t index) const` — returns `true` for `Algorithm` (`5`) and `Resolution` (`6`).
  - `paramFlags(int32_t index) const` — returns `kParamEditorView` for `View` (`78`), `kParamConfig` for `Algorithm` (`5`) and `Resolution` (`6`), `kParamSound` for all other parameters.
  - `acceptsSidechain() const` — returns `true`; constructor sets `setSidechainTapPre(1)` (Pre-fader default so muting the sidechain track keeps feeding Input B, matching Nota Vocoder).
  - `setTransportInfo(const dsp::TransportInfo& ti)` — captures `bpm`, `ppqPosition`, `isPlaying` for `1/16` tempo-synced File-source triggering.
  - `loadFile(const std::string& path)` — off-thread decode (`<= 600 s`), resample, frame feature extraction, and lock-free snapshot publication.
  - `getState()` / `setState(const uint8_t*, int32_t)` — `"FUSN"` v1 state blob (user file PCM + metadata + missing-file state).
  - `clone() const` — copies all 79 atomic params, sidechain config, sample rate, and user file snapshot via `FusionFileSource::copyUserStateFrom`.
  - `hasTail() const` (`true`), `isIdle() const`, `wake()` — sample-exact STFT wake and tail draining.

## 2. C ABI Contract (`nota_engine.h`)

Top-level track devices already expose `nota_device_load_file`, `nota_device_layer_wave`, `nota_device_text`, `nota_device_action`, and `nota_device_get_state` / `nota_device_set_state`.
For nested effects, `Nota.Engine.ChainAudioEffect` exposes `LoadFile` and `TrySetState`.
`EffectCardEditing.TryLoadFile` routes to the captured effect. The C ABI uses the
rack device address for rack chains and a voice index for Rhythm.

```c
NOTA_API NotaResult nota_rackdev_chain_device_load_file(
    NotaEngine* engine, int32_t track_id, int32_t device_index, int32_t chain, int32_t dev, const char* path);
NOTA_API NotaResult nota_rackdev_chain_device_set_state(NotaEngine* engine, int32_t track_id, int32_t device_index,
    int32_t chain, int32_t dev, const uint8_t* data, int32_t size);
NOTA_API NotaResult nota_rhythm_voice_device_load_file(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, const char* path);
NOTA_API NotaResult nota_rhythm_voice_device_set_state(
    NotaEngine* engine, int32_t track_id, int32_t voice, int32_t dev, const uint8_t* data, int32_t size);
```

## 3. Managed Desktop & Card Contract

- **Browser & Palette** (`BuiltinDeviceCatalog.cs`, `DeviceCategories.cs`):
  - Name: `"Nota Fusion"`, Kind: `29`, Category: `"Modulation"` (alongside `Nota Vocoder` and `Nota Color`).
  - Aliases include `"morph"`, `"hybrid"`, `"cross-synthesis"`, `"fusion"`, `"formant"`, `"vocoder"`.
- **Controller Pages** (`DevicePageCatalog.cs`, `DevicePages.json`, `DeviceDisplays.Effects.cs`):
  - Slug: `"fusion"`, key `"builtin:fx:fusion"`.
  - The Main page exposes Detail and Gamma. Algorithm and Resolution change latency and remain configuration parameters.
  - Page 1 (`Main`) controls `Morph`, `Direction`, `Detail`, `Gamma`, `Formant shift`, `Transient amount`, `Output`, `Dry/wet`.
  - Page 2 (`Shape`) controls `Crest`, `Bleed`, `Bleed release`, `Ring`, `Transient length`, `Transient sensitivity`, `A gain`, `B gain`.
  - Page 3 (`File`) controls `File bank`, `File mode`, `Slice size`, `Inertia`, `Slice fade`, `Trigger threshold`, `Min slice`, `Max slice`.
  - Page 4 (`Mix`) controls `Morph level`, `Input A level`, `Input B level`, `File level`, `Reverb mix`, `Reverb size`, `Reverb damping`, `Limiter`.
- **Card (`FusionDeviceBody : IDeviceBody`)**:
  - `L` (`700 × 260`): `CardLayout.Large` with 4 tabs (`"Morph"`, `"Transients & formant"`, `"File source"`, `"Mixer"`), shared right-panel `Output` strip (`Reverb mix` 34 · `Dry/wet` 44 · `Output` 34 + `Limiter` switch & limiting light), and live `A · B · latency` header readout.
  - `S` (`260 × 260`): `CardLayout.Mini` with `FusionPadControl`, `Algorithm` picker, and `Morph` · `Direction` · `Dry/wet` knobs.
  - Every parameter index `0 .. 77` has one home; `78` (`View`) drives the header `S / L` toggle.
