---
name: mixing-order
description: A practical order for mixing a song in Nota - from cleanup and static balance through EQ, dynamics, space and automation - and what to check at each step.
kind: workflow
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [mixing, workflow, balance, eq, compression]
---

# Mixing Order

A dependable order for a mix. Each step builds on the one before. Go back when a later step
shows a problem, but do not start with details.

## What it is for

- Planning a mix, or an agent mixing a project step by step.
- Getting unstuck when a mix "isn't working".

## Steps

1. **Prepare.** Name and colour the tracks, delete silence and unused takes, group related
   tracks (drums, bass, music, vocals, effects). Set levels as in `gain-staging`.
2. **Reference.** Import a reference track on its own track, routed so it bypasses the
   master chain. Match its loudness to the mix with `nota-level` (`nota-level.targetLufs`,
   or `nota-level.referenceTrackId` to follow it), so comparisons are fair.
3. **Static balance.** With faders and panning only, get the best balance you can in
   15 minutes. Start from the most important element (usually the vocal or the kick and
   bass) and add the rest around it. Most of the mix is decided here.
4. **Cleanup EQ.** On each track, `nota-eq-8` with a high-pass below its useful range
   (`nota-eq-8.band[1].type` low cut, `nota-eq-8.band[1].freqHz`). Cut resonances and mud
   (200–500 Hz) narrowly. Use `nota-eq-8.collision` to see where two tracks overlap.
5. **Dynamics.** Compress where a part needs control or shape: `nota-compressor` on vocals,
   bass and drums. Aim for 3–6 dB of reduction on most sources. Read `gainReductionDb`.
6. **Tone and colour.** Saturation (`nota-valve`, `nota-vintage`, `nota-forge`) and
   broader tonal EQ.
7. **Space.** Two or three shared return tracks (a short room, a longer plate or hall, a
   tempo delay) instead of a reverb on every track. Use `nota-reverb` and `nota-delay`, with
   `nota-reverb.Wet Only` on returns.
8. **Buses.** Glue and shape groups as in `bus-processing`.
9. **Automation.** Ride the vocal, lift sections, automate effects throws.
10. **Check.** Mono, small speakers, low volume, the reference; then a break and fresh ears.
11. **Print.** Render the mix with peaks around −6 to −3 dBFS and no master limiter, or
    master it (see `mastering-for-streaming`).

## Common mistakes

- **EQ and compression before the balance:** you end up fixing levels with processing.
- **Soloing too much:** a track is judged in the mix, not alone.
- **A reverb on every track:** a muddy, unfocused space.
- **Comparing with an unmatched reference:** the louder one wins.

## What to check

- `nota-lens` on the master: the spectrum against the reference.
- `nota-utility` on the master: `correlation` (above 0 for a mono-safe mix) and the low end in
  mono (`nota-utility.Mono Below` with `nota-utility.Mono Freq` around 120 Hz).
