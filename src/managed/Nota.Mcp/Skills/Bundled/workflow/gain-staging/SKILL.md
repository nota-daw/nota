---
name: gain-staging
description: How to set levels through a Nota project so every device sees a sensible input, tracks leave headroom on the master, and loudness is added only at the end.
kind: workflow
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [gain-staging, levels, headroom, mixing]
---

# Gain Staging

Set levels before mixing, so that compressors, saturators and amp models react the way their
settings suggest. Leave headroom on the master and add loudness only at mastering.

## What it is for

- Starting a mix, or importing stems or samples recorded at very different levels.
- A compressor or saturator that seems to do "nothing" or "far too much".
- A master that clips before any limiter.

## Targets

| Point | Target |
|---|---|
| Recorded audio | peaks −12 to −6 dBFS, average around −18 dBFS RMS |
| Each track's input to its first device | around −18 dBFS RMS (−20 to −14 LUFS short-term for loud parts) |
| Mix bus before mastering | peaks −6 to −3 dBFS, no limiter |
| Master after mastering | the delivery target (see `mastering-for-streaming`) |

−18 dBFS RMS is where analogue-modelled devices (`nota-valve`, `nota-vintage`, `nota-forge`)
are calibrated to sit at "0 VU".

## Steps

1. **Pull the faders to 0 dB** and the master to 0 dB. Gain staging happens before the fader.
2. **Trim at the start of each chain.** Put `nota-utility` first on the track and set
   `nota-utility.Gain`, or use the clip gain. Read `inRmsDb` and `inPeakDb` with
   `get_device_state`.
3. **Match in and out of every device.** A device should not change the level by much
   unless that is its job. Check its input and output peaks in its state (`inputPeakDb` and
   `outputPeakDb` on most Nota effects). Use the device's output or makeup control (for
   example `nota-compressor.Makeup`, `nota-valve.Output`) to bring it back.
4. **Use auto matching for quick A/B checks.** Put `nota-utility` after a chain and turn on
   `nota-utility.Auto Match` to hear the processing at equal loudness.
5. **Balance with faders** only after the inputs are staged.
6. **Check the mix bus.** Peaks should stay at −6 to −3 dBFS. If the bus is too hot, lower
   all tracks together (select them, or trim at a group), not the master fader.

## Common mistakes

- **Fixing levels with the master fader:** the devices on the master still get the hot signal.
- **Comparing processing at different levels:** louder always sounds "better".
- **Gain at the end of a chain:** the compressor and saturator before it already saw the
  wrong level.
- **A limiter on the master while mixing:** it hides overs and changes the balance.

## What to check

- `nota-utility` state: `inRmsDb`, `inPeakDb`, `outPeakDb`, `deltaDb`, `truePeakDb`.
- No device's output peak above 0 dBFS anywhere in a chain.
- The mix bus peak below −3 dBFS while the loudest section plays.
