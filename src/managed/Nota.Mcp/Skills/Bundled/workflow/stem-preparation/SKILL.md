---
name: stem-preparation
description: How to prepare and render stems from Nota for mixing, mastering, remixes, sync or live use - grouping, naming, levels, effects and checks that the stems sum to the mix.
kind: workflow
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [stems, export, delivery, mixing, mastering]
---

# Stem Preparation

Stems are groups of the mix rendered to separate audio files that start at the same time
and add up to the full mix. They go to a mix or mastering engineer, a remixer, a film or game
editor, or a live set.

## What it is for

- Sending a song out for mixing or stem mastering.
- Delivering music for sync, games or live playback.

## Steps

1. **Agree the list.** A common set: drums, percussion, bass, music (keys, guitars, synths),
   lead vocal, backing vocals, effects. Film and games often ask for fewer
   (music, rhythm, melody) or for dialogue-friendly versions.
2. **Group the tracks** into one group track per stem. Every track belongs to exactly one
   stem.
3. **Decide what goes with the stem:**
   - Effects: the stem includes its own reverb and delay returns, or the returns are a
     separate effects stem. Say which.
   - Master processing: remove the master limiter and any master compression, unless the
     receiver asks for "printed" stems.
   - Sidechains: keep the key sources playing so ducking is printed into the stems.
4. **Check levels:** the summed stems must peak below 0 dBFS. Leave the mix bus at
   −6 to −3 dBFS peak.
5. **Render** each group from bar 1 (or a marked start) to the end of the longest tail, all
   with the same length, at the session sample rate, 24-bit or 32-bit float WAV, no dither,
   no normalising.
6. **Name the files** `<song>_<bpm>bpm_<key>_<stem>.wav`, for example
   `nightdrive_122bpm_Fmin_bass.wav`.
7. **Null test:** import all stems into a new project, add the full mix with its polarity
   inverted (`nota-utility.Invert L` and `nota-utility.Invert R`), and play. The result
   should be near silence (below −60 dBFS). Anything louder means a stem is missing
   something.
8. **Add notes:** tempo (and tempo changes), key, sample rate, bit depth, what each stem
   contains, and where the effects are.

## Common mistakes

- **Stems of different lengths** or starting at different times.
- **A master limiter left on:** the stems no longer sum to the mix.
- **Reverb returns missing** from all stems.
- **Normalised stems:** the relative levels are lost.

## What to check

- The null test result with `nota-utility` meters: `outPeakDb` far below 0.
- Each file's length, sample rate and bit depth are the same.
