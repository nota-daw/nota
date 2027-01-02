# Data model

## Modulator

Kinds: 0–6 as before, **7 Random**, **8 Steps**.

| Field | No. | Values | Can be modulated |
|---|---|---|---|
| Rate | 2 Hz / 3 beats | 0.01–20 Hz, 1/64T–48 beats | yes, as field 2 |
| Amount (Depth) | 4 | 0–1 (Math gain 0–2) | yes |
| Phase | 5 | 0–1 turn | yes |
| Attack, Release, Decay, Sustain | 6–9 | as before | yes |
| Math offset | 12 | −1–1 | yes |
| Rate unit | 19 | note, Hz, ms, s, pitch | no |
| Phase unit, beats, ms | 20–22 | °, note, ms, s | no |
| Retrigger | 23 | Off, Note, Note random phase, Song | no |
| Min, Max | 24, 25 | −1–1 | yes |
| Slide after, unit | 26, 27 | %, note, ms, s | value only |
| Slide before, unit | 28, 29 | same | value only |
| Steps in use | 30 | 1–32 | no |
| Step mode | 31 | Hold, Gate, Trigger | no |
| Gate length | 32 | 0–1 | yes |
| Wavetable position | 33 | 0–1 | yes |
| Seed | 34 | whole number | no |
| Warp amounts | 40–55 | −1–1 (Bend, Skew), 0–1 | yes |

Shape wave (field 0) adds 5 Draw and 6 Wavetable. Immutable data: up to 64 points (x, y in 0–1), up to 16 warps, 32 step values (0–1), a wavetable or a bank number.

Min ≤ Max is kept on every edit.

## Cable

Adds: number (per track), curve (Linear, Exp, Log, S, drawn with 2–32 points, first at x 0, last at x 1).
Target kinds: 0 effect, 1 instrument, 2 MIDI effect, **3 modulator** (device = its id, parameter = field), **4 cable** (device = its number, parameter 0).

Rules: a cable never targets itself; one cable per source and target; deleting a modulator or cable removes the cables into it, and so on, in the same step.

## Running state

Made with the modulator or cable, shared by its snapshots, never saved: clock, step counter, last note seen, values now, output.
