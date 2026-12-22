---
name: downtempo
description: How to write downtempo and chillout in Nota with built-in devices - 80-110 BPM laid-back breakbeats, warm basses, jazzy and cinematic chords, vocal samples and lush, spacious production.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [downtempo, chillout, trip-hop, electronic, chill]
targets:
  genre: downtempo
---

# Downtempo / Chillout

Slow, relaxed electronic music with a groove: laid-back breakbeats, warm basses, jazzy or
cinematic chords, vocals and samples, all in a lush, spacious mix. It includes chillout
(beach and lounge), trip-hop (darker, dusty, cinematic), and organic downtempo (world
percussion and acoustic instruments over electronic grooves).

## Tempo and feel

- **Tempo:** 80–110 BPM; trip-hop 80–95, chillout and organic downtempo 95–110 (some at
  110–120 with a slow feel).
- **Swing:** 54–60 % on hats and percussion.
- **Humanise:** velocity and timing variation on percussion (±10, 3–8 ms).
- **Feel:** relaxed, warm, unhurried; heads nod rather than feet move.

## Form

Song-like, 4–6 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Atmosphere, chords or a sample |
| Groove A | 16 | Drums and bass, a melody or vocal |
| Groove B | 16 | Added layer; the hook |
| Break | 8–16 | Drums out, chords and texture |
| Groove A' | 16–32 | Return with variations |
| Outro | 8–16 | Layers fade |

## Drums

```
Kick   x . . . . . . x . . x . . . . .     loose breakbeat kick
Snare  . . . . x . . . . . . . x . . .     snare or rim on 2 and 4, softly
Ghost  . . . . . . . . . g . . . . . g
CH     x . x . x . x x x . x . x . x .     swung, dull hats
Perc   . . . x . . . . . . x . . . . .     shakers, congas, hand drums
```

- **Drums:** soft and warm, often from a dusty break or a sampled kit; trip-hop uses heavy,
  slow, compressed breaks.
- **Percussion:** organic downtempo adds hand drums (congas, djembe, tabla-like hits).
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Cellar*, *Velvet* or *Terra*
  (hand percussion) kit.

## Bass and harmony

- **Keys:** minor and Dorian; jazzy major 7ths in chillout.
- **Chords:** minor 7, minor 9, major 7 and sus chords; 4-chord loops, one per bar or two:
  - Am9 – Fmaj7 – Dm9 – E7sus4;
  - Cm9 – A♭maj7 – E♭maj7 – B♭6.
- **Bass:** a round, warm bass — a sine-ish synth or an upright/electric bass sound — with
  simple, melodic lines and space between notes.
- **Melody:** vocals (often female, breathy), flute, guitar or Rhodes lines; samples of
  strings or film dialogue in trip-hop.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Cellar*, *Velvet* or *Terra* | Swing 56 %, Humanize medium |
| Rhodes | `nota-keys` | `nota-keys.model` Tine or Suitcase, `nota-keys.tremolo` slow |
| Pads | Nota Aurora or Nota Pentad | slow attack, low-pass 2–4 kHz |
| Bass | Nota Volt (sine or triangle) or `nota-sampler` with a bass sample | `nota-sampler.filter` LP |
| Plucks and leads | `nota-physical` or Nota Volt | soft attack |
| Dusty colour | `nota-vintage` | `nota-vintage.Wow` low, `nota-vintage.Crackle` low (trip-hop) |
| Space | `nota-reverb` on a return | hall or plate, `nota-reverb.Decay` 2–4 s |
| Echoes | `nota-delay` on a return | 1/4 dotted, `nota-delay.Tape Mode` on, `nota-delay.Feedback` 40 % |
| Width | `nota-chorus` on pads | `nota-chorus.mode` Ensemble |
| Glue | `nota-compressor` on the drum bus | `nota-compressor.Ratio` 3:1, slow attack |

## Plug-in alternatives

Nota's built-ins cover the palette. Sampled acoustic instruments (strings, flutes, guitars)
are common plug-in additions. No plug-in skill is required.

## Arrangement

- **Density:** 4–7 elements.
- **Energy curve:** gentle rises and falls; no big drops.
- **Variation:** swap a percussion layer or a counter-melody every 8–16 bars.

## Mix and loudness targets

- **Tone:** warm, with soft highs; roll off harsh 3–5 kHz content.
- **Low end:** a full but not booming bass; mono below 120 Hz (`nota-utility.Mono Below`).
- **Space:** generous reverb and delay on returns, high-passed.
- **Master:** light bus compression; `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −10 LUFS integrated, true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Too busy:** downtempo needs space between parts.
- **Too fast or too four-on-the-floor:** it turns into deep house.
- **Over-bright:** harsh hats and synths break the mood.
- **Over-compressed:** a loud master loses the relaxed feel.
