# Data model — Nota Sampler

## `SamplerProgram` (`SLC1` / `SLC2`)
- `enabled` (`bool`): Slice mode active.
- `policy` (`SamplerSlicePolicy`: `Trigger = 0`, `Gate = 1`, `Thru = 2`): slice trigger behavior (`SLC1` `gate` bool maps cleanly to `Trigger` / `Gate`).
- `firstNote` (`0–127`, default `36`): lowest MIDI trigger note, clamped so final slice `<= 127`.
- `playback` (`SamplerPlayback`: `Repitch = 0`, `Stretch = 1`, `Sync = 2`).
- `sourceBpm` (`0` or `20–400`): constant source tempo in BPM (`0` = unknown).
- `voiceLimit` (`1–16`, default `16`; `Stretch`/`Sync` runtime cap `<= 4`).
- `fadeInSec` (`0.0–0.5`, default `0.001`), `fadeOutSec` (`0.0–0.5`, default `0.001`): linear/raised edge fades applied to sliced and non-looping bounded playback.
- `sliceLoop` (`SamplerSliceLoop`: `Off = 0`, `Forward = 1`, `PingPong = 2`): optional looping inside a slice when `Gate` is active.
- `warpMode` (`SamplerWarpMode`: `Complex = 0`, `ComplexPro = 1`, `Beats = 2`, `Tones = 3`, `Texture = 4`).
- `formantShift` (`-12.0..+12.0` semitones, default `0.0`, used in `ComplexPro` with formant preservation).
- `cuts` (up to `63` sorted, unique internal source-frame cuts with `manual` flag).
- `warpMarkers` (up to `64` sorted `(int64_t frame, double beat)` pairs used when `!enabled && playback != Repitch`).

## Appended `Sampler::Param` slots (`kNumParams`, strictly append-only after index 29 `EnvExp`)
30. `LfoRate` (0.05 Hz .. 30 Hz exp, or synced divisions `2/1 .. 1/64`)
31. `LfoSync` (`0`/`1` switch: Free Hz vs Beat Sync)
32. `LfoShape` (`0..4` discrete: Sine, Tri, Saw, Sqr, S&H)
33. `LfoRetrig` (`0`/`1` switch)
34. `LfoPitch` (bipolar `±24 st`, default `0.5` = `0`)
35. `LfoCutoff` (bipolar `±6 oct`, default `0.5` = `0`)
36. `LfoVol` (`0..100 %`, default `0`)
37. `LfoPan` (`0..100 %`, default `0`)
38. `PitchEnvAtt` (`0.5 ms .. 4 s`, default `0`)
39. `PitchEnvDec` (`2 ms .. 6 s`, default `0.25`)
40. `PitchEnvAmt` (bipolar `±48 st`, default `0.5` = `0`)
41. `FilterDrive` (`0..24 dB`, default `0`)
42. `Spread` (`0..100 %` stereo width / detune spread, default `0`)
43. `PanRandom` (`0..100 %` per-voice random pan offset at note-on, default `0`)
