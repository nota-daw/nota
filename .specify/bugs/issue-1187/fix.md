# Bug Fix: free-running and S&H LFOs sound different in the export than in playback

- **Slug**: issue-1187
- **Fixed**: 2026-12-05
- **Assessment**: ./assessment.md
- **Status**: applied

## Summary

A free-rate LFO now follows the song while the transport plays: on a play start or a jump (a seek,
a loop wrap, a stretch the engine skipped a quiet chain) it takes the phase it would have at that
point had it run from the song start, and integrates from there. S&H values come from the cycle
index. Applied to Auto Filter, Orbit (Auto Pan), Chorus, Phaser, Flanger, Forge, Vintage, Shutter
and the global LFOs of Volt and Aurora.

## Changes

| File | Change | Notes |
|------|--------|-------|
| `modules/devices/src/common/SongLfoClock.h` | added | start/jump detector, song position, `anchor()`, `shValue()` hash |
| `effects/auto_filter/AutoFilter.{h,cpp}` | modified | free LFO re-anchors; Retrig fires on any start/jump (was: stopped→playing edge only); S&H from the cycle index (+ a retrig epoch) instead of `whiteNoise()`; `advanceFree()` |
| `effects/auto_pan/AutoPan.{h,cpp}` | modified | `cycle_`/`frac_` re-anchor (S&H already hashed `cycle_`) |
| `effects/chorus`, `effects/phaser`, `effects/flanger` | modified | the same as Orbit |
| `effects/forge/Forge.{h,cpp}` | modified | free `lfoPhase_` re-anchors |
| `effects/vintage/Vintage.{h,cpp}` | modified | free wow and flutter re-anchor; hiss, crackle and flutter wander get one random stream each, reseeded from the song position on a start/jump |
| `effects/shutter/Shutter.{h,cpp}` | modified | the free (or retrig-synced) pattern re-anchors at the output's song sample (look-ahead included) |
| `instruments/volt/VoltSynth.{h,cpp}` | modified | free LFO 1/2 and the vibrato re-anchor; S&H from the cycle index (synced and free) |
| `instruments/wavetable/WavetableSynth.{h,cpp}`, `WavetableParams.cpp` | modified | free LFO 1/2 and the FX chorus re-anchor; S&H from the cycle index |
| `tests/Nota.SmokeTest/EffectLfoExportTests.cs` | added test | `--lfo-export`, also in the full run |
| `tests/Nota.SmokeTest/Program.cs` | modified | registers the test |
| `CHANGELOG.md` | modified | [Unreleased] Fixed |

## Diff Highlights

```cpp
// every effect, right after `locked` is known:
if (clock_.restart() && !locked) SongLfoClock::anchor(clock_.cyclesAt(inc), cycle_, frac_);
clock_.advance(frames);
```

## Tests Added or Updated

- `EffectLfoExportTests` — 13 effect cases on a fixed noise clip: the output after a Stop → Play
  with no block between, after playing elsewhere, from beat 5, and an export in 8192-frame blocks
  (from bar 1 and from beat 5) equals a fresh play from bar 1 to < 1 % RMS (measured ≤ 1.2e-4).
  Retrig: the restart at beat 5 is compared play against export. Vintage noise: from bar 1 only.
  4 synth cases (Volt, Aurora; sine and S&H on Level): the level over the beat and beat by beat
  matches to 0.05 (measured ≤ 0.006).
- Run against the device code before the fix: all 17 checks fail (mismatch 0.13–2.4).

## Local Verification

- `cmake --build src/native/nota.engine/build` (MSVC 14.44) → no new warnings in changed files.
- `Nota.SmokeTest --lfo-export` → LFO EXPORT PASSED (17/17).
- `Nota.SmokeTest --synth-lfo-sync` → SYNTH LFO SYNC PASSED (#676 stays fixed).
- `clang-format -i` (19.1.5, root `.clang-format`) on every changed C++ file.
- `scripts/build-win.ps1` — builds; full smoke see test.md.

## Deviations from Assessment

- Vintage: the export also differed because hiss, crackle and flutter wander drew from one random
  stream in different loops of a block, so their values depended on the block size (512 live,
  8192 export). Split into three streams, each drawn sample by sample.
- Volt also re-anchors its vibrato, Aurora its built-in chorus (both free-running the same way).

## Follow-ups

- Other free modulators not covered: Monolith's free Osc 3, Flux and the older Bass synth's LFO,
  Twin/Consort/Pentad (they already reseed on a play start or jump), per-voice LFOs that restart
  on each note (already deterministic).
- Under a tempo map the anchor uses the block's own tempo (`beat · spb`).

## Review follow-up (PR #1193)

- **Twin's built-in Chorus, Flanger and Phaser** don't follow the song (`followSong(false)`, via
  `SongLfoClock::follow`). Twin runs them in its own control chunks, which don't line up with the
  song's blocks, so the clock read every block as a jump and re-anchored at block-size-dependent
  points; a frozen Twin no longer matched its live render (Linux CI). Twin already restarts their
  LFOs on every silent start or jump (`resetAll`).
- **Volt / Aurora synced S&H**: cycle 0 now holds its own step (`shValue(0, salt)`) from the start,
  instead of 0 on a fresh synth and its hash after other plays.
- **Vintage**: a restart also clears the flutter wander and its target, crackle clicks and the hiss
  filter, as an export's prepare does.
- **Tests** (`--lfo-export`): effects are compared from 20 ms after the start (the opening counts);
  synced S&H cases for Volt and Aurora compared from the first beat (tolerance 0.02); a quiet gap on
  an audio track compared with a play from the gap's end; an instrument track whose chain the engine
  skips, with the Phaser's LFO phase after it wakes compared live, in the export and from beat 7;
  a rate change while playing doesn't restart the LFO. Checked against the faults: the stale flutter
  state fails the Vintage noise case (0.04), cycle-zero S&H fails Aurora's synced case, and ignoring
  forward jumps fails the skipped-chain case (phase 0.5245 against 1.7285).
