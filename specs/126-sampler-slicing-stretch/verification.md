# Verification — Nota Sampler slicing, stretch and modulation

## Sampler, slicing, stretch, modulation and expression

The dedicated C ABI smoke test (`--sampler-slicing`) passed all 33 assertions on macOS ARM64:
- Phase 1 core: undo/redo across the C ABI, stereo region isolation, `Trigger` vs `Gate`, `Stretch` octave pitch & duration (47,997 / 47,997 frames, 220.0 Hz / 442.6 Hz), reverse `Stretch`, `Sync` tempo step (34,153 / 34,154 frames, 220.0 Hz) and tempo ramp (19,462 / 19,462 frames), ordered MIDI export, standalone + rack project round-trip, Drum Rack pad auditioning (L 0.0 / R 141.8), user preset round-trip, and antiphase transient/tempo analysis (5 cuts, 120 BPM).
- Phase 2 (US4–US7): `Thru` slice continuation to sample End; `Fade In` / `Fade Out` slice-edge shaping; bounded `Slice Loop` (`Forward` and `PingPong` in both `Repitch` and `Stretch`); `VoiceLimit` cap (Repitch limit 2 -> 2, Stretch max 4 -> 4); `ComplexPro` duration & `FormantShift` round-trip (47,996 frames); non-uniform piecewise-linear `WarpMarkers` beat mapping (47,999 frames, early R suppressed) and clip warp conversion; `Slice to Drum Rack` (`SamplerDrumRackExport.Create`, pad bounds, ordered MIDI clip, single-step undo); `Filter Drive` saturation; `Pitch Env` pitch sweep (424 Hz -> 220 Hz); `LFO` (`Vol` / `Pan`), `Spread`, and `Pan Random` modulation; `SLC1` / `30`-float preset backward compatibility; and narrowed `[Start, End]` auto-reslicing.
- Phase 3 (US8–US11): `Pitch Bend` across `Repitch` / `Stretch` (440.0 / 442.6 Hz) and `Mod Wheel` (`Wheel -> LFO` scaling and `Wheel -> Cutoff`); `CC64 Sustain Pedal` hold/release (`0.24 -> 0.000`) & MPE per-note `Bend`, `Pressure` (`164 -> 1472`), and `Slide` (`0 -> 1386`); dedicated `Filter ADSR` (`33 -> 1`), `24 dB/oct` cascade (`6.7 -> 0.1`), `Notch` rejection (`0.0 vs 496.6`), and `Vel -> Cutoff` (`47 -> 270`); `Vel -> Start` stereo entry shift (`L=44 vs R=44`) and `Random Start` variation (`diff=0.60`).

The callback benchmark (`--sampler-perf`) started audible output within 2–3 frames:
- 64 frames / 48 kHz: 1 voice onset 3 frames, cold 285 µs, peak 285 µs; 4 voices onset 2 frames, cold 1204 µs, peak 1204 µs.
- 128 frames / 48 kHz: 1 voice onset 3 frames, cold 255 µs, peak 255 µs; 4 voices onset 2 frames, cold 1129 µs, peak 1129 µs.

Stretch and Sync are limited to four voices per instrument and ±48 semitones of total pitch shift relative to the source.

## Builds, tests and documentation

- All Sampler native C++ implementation files stay under 400 lines (`Sampler.cpp` 387, `Sampler.h` 261, `SamplerProgram.cpp` 245, `SamplerVoices.cpp` 231, `SamplerState.cpp` 152, `SamplerStretch.cpp` 125, `SamplerParams.cpp` 104).
- `clang-format --dry-run --Werror` passed across all files in `src/native/nota.engine/modules/devices/src/instruments/sampler/`.
- `ctest --test-dir src/native/nota.engine/build --output-on-failure` passed 12/12 tests (`nota_core`, `nota_math`, `nota_meter_map`, `nota_media`, `nota_dsp`, `nota_devices`, `nota_pluginscanner`, `nota_pluginhost`, `nota_io`, `headers_compile`, `nota_engine_cpp`, `nota_c_abi`).
- Focused smoke suites passed cleanly after all source changes: `--sampler-slicing` (33/33), `--sampler-perf` (4/4), `--controllers`, `--shortcuts`, `--palette`, `--localization` (design/token/label/icon/localization/browser/remote gates), and `--displays` (98/98 controller LED pages).
- Updated Studio Dark & Studio Light documentation screenshots (`devices/instruments/sampler/{card,slice,pitch,env,filter,mod}`), synced EN/RU/FR `sampler.mdx`, updated `CHANGELOG.md` and `FEATURES.md`, and verified `../nota-docs-sampler-slicing` (`npm run check` 0 errors, `npm run build` 352 pages).
