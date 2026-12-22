---
name: idm
description: How to write IDM in Nota with built-in devices - variable tempo, complex programmed and glitched drums, odd meters and polyrhythms, melancholic melodies, detailed sound design and micro-edits.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [idm, electronic, glitch, experimental, braindance]
targets:
  genre: idm
---

# IDM

"Intelligent dance music": electronic music for listening more than dancing, built on
intricate drum programming, glitches and micro-edits, odd meters and polyrhythms, melancholic
melodies and detailed sound design. It ranges from gentle, melodic pieces with nostalgic
synths to frantic, broken drill-style beats.

## Tempo and feel

- **Tempo:** anything from 80 to 180 BPM; tempo changes within a track are common.
- **Meter:** 4/4 plus 5/4, 7/8 and 9/8 sections; polyrhythms (3 against 4, 5 against 4).
- **Swing:** varies per part; humanisation and deliberate micro-timing.
- **Feel:** cerebral and detailed; melancholy and playful.

## Form

Through-composed, 3–8 minutes; sections change by drum programming and texture.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | A melody, a texture or a broken rhythm |
| Section A | 16–32 | Main beat and melody |
| Section B | 16–32 | Re-programmed drums, a new meter or tempo |
| Breakdown | 8–16 | Melody alone or textures |
| Section A' | 16–32 | Return with heavier edits |
| Outro | 8–16 | Dissolving glitches or a quiet melody |

## Drums

```
Kick   x . . x . . . . . x . . . . x .     unpredictable kick placements
Snare  . . . . x . . . . . . x . . . .     snare displaced; ratchets and rolls
Hat    x x . x x x . x . x x . x x . x     irregular 1/16 and 1/32 hats
Glitch . . . . . . r . . . . . . . r r     r = ratcheted or stuttered hits (1/32-1/64)
```

- **Programming:** every bar different; ratchets, pitch-shifted snares, reversed hits,
  granular stutters.
- **Polyrhythm:** run percussion loops of 3, 5 or 7 steps over a 16-step bar.
- In Nota, use **Nota Rhythm** with the *Pixel* (minimal), *Micron* or *Byte* kit, plus
  `nota-sampler` slices for breaks.

## Bass and harmony

- **Keys:** minor, Dorian, Lydian; detuned and microtonal touches.
- **Harmony:** melancholic chords (minor 7, major 7, add9) and simple, music-box-like
  progressions under complex rhythms.
- **Bass:** warm analog basses or sub-only lines; sometimes broken and glitched.
- **Melody:** nostalgic, childlike melodies; bells, music boxes, detuned synths.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Pixel*, *Micron* or *Byte* | per-step velocity, ratchets |
| Ratchets and step tricks | `nota-arp` step lanes | `nota-arp.step[3].ratchet` 2–4, `nota-arp.step[7].chance` 50 |
| Stutters | `nota-beat-repeat` | `nota-beat-repeat.Grid` 1/32, `nota-beat-repeat.Chance` 30 %, `nota-beat-repeat.Pitch` negative |
| Randomness | `nota-random` | `nota-random.timingMaxMs` 10, `nota-random.skipPercent` 15, `nota-random.locked` for repeatable takes |
| Bit textures | `nota-crush` | `nota-crush.Bits` 4–8, `nota-crush.Jitter` on |
| Bells and music box | `nota-physical` | bright resonators, short mallets |
| Detuned melodies | Nota Volt or Nota Aurora | slight detune, `nota-vintage.Wow` for pitch drift |
| Generative lines | `nota-pendulum` | `nota-pendulum.quantize` on, `nota-pendulum.scale` "A minor penta", `nota-pendulum.wave` Bell |
| Granular | Nota Grain | scans through a melody or texture |
| Space | `nota-reverb` and `nota-delay` | automated sends, `nota-delay.Freeze` for frozen loops |

## Plug-in alternatives

Nota's built-ins cover the palette. Glitch and granular plug-ins are common additions. No
plug-in skill is required.

## Arrangement

- **Density:** varies widely; often a sparse melody over a dense beat.
- **Energy curve:** contrast between calm melodic sections and frantic drum passages.
- **Detail:** automate parameters per bar; no two bars identical.

## Mix and loudness targets

- **Transients:** keep drums crisp; IDM rewards detail.
- **Low end:** mono below 120 Hz; clean subs.
- **Width:** detailed panning of glitches and percussion.
- **Master:** light limiting; `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −9 LUFS integrated; true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Chaos without structure:** complexity still needs a melody or a motif to follow.
- **Random for its own sake:** lock random seeds you like and build on them.
- **Muddy glitches:** too many dense layers blur the detail.
- **Over-loud master:** squashing destroys micro-dynamics.
