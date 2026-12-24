---
name: mastering-for-streaming
description: How to master a song for streaming in Nota - a short chain with EQ, compression, a true-peak limiter and loudness metering - and the loudness each platform plays at.
kind: workflow
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [mastering, loudness, lufs, true-peak, streaming]
---

# Mastering for Streaming

A short mastering chain on the master track or on a rendered mix, aimed at how streaming
services play music back.

## What it is for

- Finishing a single or an album for streaming platforms.
- Checking that a master is not louder than it needs to be.

## Targets

Platforms turn loud masters down to their playback level, so extra loudness only costs
dynamics.

| Platform | Plays at | Note |
|---|---|---|
| Spotify | −14 LUFS integrated | "Loud" setting −11 |
| Apple Music | −16 LUFS | Sound Check |
| YouTube | −14 LUFS | turns down only |
| Amazon Music | −14 LUFS | |
| Tidal | −14 LUFS | |

- **True peak:** −1 dBTP (−2 dBTP for masters louder than −10 LUFS, which suffer more from
  lossy encoding).
- **Genre practice:** EDM, hip-hop and modern pop are usually mastered louder (−9 to −6
  LUFS) and turned down; acoustic, jazz and classical −16 to −12. The genre skills give a
  range for each genre.

## Steps

1. **Start from a good mix** with peaks −6 to −3 dBFS and no master limiter.
2. **Reference:** a released track in the same genre, loudness-matched (`nota-level`).
3. **Corrective EQ:** `nota-eq-8` with gentle moves (±1–2 dB). Use `nota-eq-8.phaseMode`
   linear for steep or large moves on the full mix.
4. **Compression (optional):** `nota-compressor` at 1.5:1–2:1, slow attack, 1–2 dB of
   reduction, for density.
5. **Width and low end:** `nota-utility.Mono Below` with `nota-utility.Mono Freq` 100–150 Hz.
6. **Limiting:** `nota-ceiling` last, `nota-ceiling.Ceiling` −1 dB with
   `nota-ceiling.True Peak` on. Raise `nota-ceiling.Gain` until the target loudness, with
   2–4 dB of gain reduction at most on the loudest parts. Use `nota-ceiling.Delta` to hear
   what the limiter removes.
7. **Measure the whole song** from start to end: `integratedLufs`, `truePeakHoldDb`, `lraLu`
   and `plrDb` from `nota-ceiling`.
8. **Render** at the session sample rate, 24-bit (or 32-bit float), no dither before a
   further mastering step, dither only for a final 16-bit file.

## Common mistakes

- **Mastering to −8 LUFS for a −14 platform** without a genre reason: it only loses punch.
- **True peak above 0 dBTP:** distortion after encoding.
- **Judging the master louder than the reference:** match levels before comparing.
- **Fixing mix problems in mastering:** go back to the mix.

## What to check

- `nota-ceiling` state: `integratedLufs`, `truePeakHoldDb` (≤ −1), `maxReductionHoldDb`,
  `lraLu`, `plrDb`, `clips` (0).
- The master against the reference at matched loudness.
