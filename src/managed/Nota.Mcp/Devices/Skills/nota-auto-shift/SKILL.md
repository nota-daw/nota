---
name: nota-auto-shift
description: How to set up Nota Auto Shift for natural or hard-tuned vocal pitch correction, by key, learned scale or MIDI.
kind: device
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [pitch, vocal, tuning, correction]
targets:
  device: { family: audio, kind: 10, version: 1 }
---

# Nota Auto Shift

## What it is for

Real-time pitch correction for a monophonic voice or instrument: gentle tightening, the hard
"robot" effect, or following notes played on a MIDI track. Also pitch and formant shifting.

## Signal flow

Input → pitch detector (`Det Low` / `Det High` range, `Det Sens`, `Skip Sibilants`) → target note
from the key and scale (`Key Source` Auto / Manual / MIDI; `Key`, `Scale`, `Custom Scale` with
`Note C` … `Note B`, `Follow Scale`) or from MIDI (`MIDI Mode`, `MIDI Latch`, `MIDI Oct Lock`,
`MIDI Glide`, `MIDI Bend`) → correction (`Amount`, `Speed`, `Range`, `Human`) → pitch shift
(`Shift`, `Fine`) with `Formant` preservation and `Formant Shift` → `Mix`.

## Parameters that matter

All raw parameters are 0..1, set with `set_device_params` raw edits; text id 2 says what each
value means (keys, scales, speeds in ms).

## Recipes

- **Natural tightening**: the song's key and scale, Amount 0.6–0.8, Speed slower (20–50 ms), Human
  up a little so held notes keep their vibrato, Formant on.
- **Hard tune**: Speed fastest, Amount 1, Human 0.
- **Unknown key**: run action id 1 with intArg 1 (Learn), let the singer go through a chorus, then
  id 1 with intArg 0 sets Key and Scale to the best match.
- **Melody from MIDI**: Key Source MIDI, route a MIDI track as the source, MIDI Latch on.

## Common mistakes

- The wrong key: corrections land on wrong notes and sound worse than none. Check `best` and `inScale`.
- Correcting breaths and consonants: turn on `Skip Sibilants`.
- Detection range too wide for a bass voice: octave errors; narrow `Det Low` / `Det High`.

## What to check

- `get_device_state`: `keySource`, `voiced` / `sibilant`, `detectedNote` with `detectedCents` and
  `clarity`, `targetNote`, `correctionCents`, `ratio`, `scale` and `scaleNotes`, `inScale` (share
  of what was sung that lies in the scale), `sungPitchClasses`, `best` and `runnerUp` (key
  guesses), `learning`, MIDI source fields, `latencySamples` and `history`.
- Text ids: 0 = a one-line summary, 1 = the live reading, 2 = a guide to what each 0..1 value means.
- `run_device_action` id 0 resets the analysis (histogram and pitch history); id 1 is Learn —
  intArg 1 starts, 0 stops and sets Key + Scale (Major / Minor) with Key Source Manual, 2 cancels.
