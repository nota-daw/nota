# Contract: SoundFont instrument state blob and params

The blob returned by `getState()` / accepted by `setState()` for instrument kind 21. It is what
project files, presets, undo and track duplication store, through the existing generic calls
(`GetPluginState` / `SetPluginState` / `nota_track_instrument_set_state_undoable`). The native
`SoundFontInstrument` and the managed `SoundFontState` encode and decode it identically.

## Layout (little-endian)

| Offset | Size | Field |
|---|---|---|
| 0 | 4 | magic `"NSF1"` |
| 4 | 4 | `uint32` layout version = 2 (1 is read as having flags = 1) |
| 8 | 4 | `uint32` N = number of params that follow |
| 12 | 4·N | params, `float32`, normalized 0..1, in **param order** below |
| … | 4 | `uint32` path length L (bytes) |
| … | L | path, UTF-8, absolute, no terminator (L = 0 → no file) |
| … | 4 | `int32` bank (−1 = "first preset") |
| … | 4 | `int32` program (−1 = "first preset") |
| … | 4 | `uint32` flags (version 2): bit 0 = set Attack, Decay, Sustain and Release from the file once its preset resolves, then clear |

`setState` tolerance: shorter N → missing params keep their defaults; longer N → extra values
ignored; a blob without the magic or truncated before the path → params applied as far as
present, source unchanged. A blob never makes the instrument allocate or block on the audio
thread (the load starts on a loader thread).

## Params (APPEND-ONLY — order is the persisted layout)

| # | Id | Name | Default | Value map |
|---|---|---|---|---|
| 0 | `volume` | Volume | 0.7071 | gain² curve, −inf … +6 dB; 0.7071 ≈ 0 dB |
| 1 | `pan` | Pan | 0.5 | (v − 0.5) × 2 → −1..+1, equal-power |
| 2 | `transpose` | Transpose | 0.5 | round((v − 0.5) × 48) semitones, −24..+24 |
| 3 | `fine` | Fine | 0.5 | (v − 0.5) × 200 cents, −100..+100 |
| 4 | `attack` | Attack | 0.2238 (5 ms) | (3001^v − 1) / 1000 s: 0 … 3 s, log; sets the representative zone's attack, every zone scaled in proportion |
| 5 | `decay` | Decay | 0.7128 (300 ms) | same map: the time to fall from full level to the sustain level, whatever that level is (SF2 states decay as a 100 dB fall; the file's own time to sustain is that share of it) |
| 6 | `sustain` | Sustain | 1.0 | the representative zone's sustain level (amplitude); every zone scaled in proportion |
| 7 | `release` | Release | 0.7128 (300 ms) | same map as Attack, on release |

A new instrument (`flags` bit 0) takes Attack, Decay, Sustain and Release from the preset's
representative zone once the file loads, so untouched it sounds exactly as the file defines
(FR-018); the knobs start there and double-click returns to the file's value. A missing or broken
file keeps the flag, so a fixed file still sets them. The defaults above stand only until then.

Fixed, not params (spec Assumptions): 64 voices, pitch bend ±2 semitones, sustain pedal on CC64.

## Automation and controllers

All params are plugin params (`pluginParamCount/Id/Name/Get/Set/IndexOfId`), so automation
lanes, controller mapping, clone and persistence work through the existing built-in paths.
Controller page (`DevicePages.json`, `builtin:inst:soundfont`), page 1:
`Attack, Decay, Sustain, Release, Volume, Pan, Transpose, Fine`.
