---
name: nota-lens
description: How to read a track with Nota Lens — spectrum, third-octave bands, oscilloscope, peaks and cursors — to make mix decisions with numbers.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [analyzer, spectrum, metering, oscilloscope]
targets:
  device: { family: audio, kind: 22, version: 1 }
---

# Nota Lens

## What it is for

An analyzer that passes audio unchanged: spectrum, a third-octave band table, oscilloscope,
spectral peaks and A/B cursors. Put it on a track or bus to see what the agent cannot hear:
where the energy sits, masking between tracks, the fundamental of a bass note.

## Signal flow

Input → output unchanged. The analysis reads the `Source` (L, R, mid or side with `Mid/Side`)
into the spectrum (`Spectrum FFT`, `Spectrum Window`, `Spectrum Average`, `Spectrum Smooth`,
`Spectrum Tilt`), the scope (`Scope Time/Div`, `Scope Trigger`, `Scope Level`) and the cursors
(`Cursor On`, `Cursor A`, `Cursor B`). `Freeze` holds the display.

## Parameters that matter

Raw parameters only (0..1), mostly display settings; the defaults are fine for measuring. Read
the numbers instead of tuning the display.

## Recipes

- **Find the bass fundamental**: read `peaks` while a bass note holds; the lowest strong peak is it.
- **Masking check**: put Lens on two tracks (for example kick and bass), compare their `bands`
  tables, and carve the overlap with an EQ on one of them.
- **Brightness of a mix**: compare the 2–8 kHz bands with a reference track's Lens.

## Common mistakes

- Reading while stopped: the analysis needs audio running.
- Comparing a frozen display with a live one.

## What to check

- `get_device_state` returns everything parsed: `summary` (loudest spectral peak, RMS, crest
  factor, momentary LUFS, L/R correlation), `scope`, `cursors`, `bands` (third-octave table) and
  `peaks` (strongest spectral peaks).
- Text ids: 0 = the analysis summary, 1 = the third-octave band table, 2 = the scope measurements,
  3 = the strongest spectral peaks, 4 = the A/B cursor measurements. No numbered commands.
