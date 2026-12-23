---
name: bossa-nova
description: How to write bossa nova in Nota with built-in devices - 120-140 BPM gentle samba-derived groove, nylon-guitar batida, jazz harmony, soft brushes and intimate, whispered vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [bossa-nova, brazilian, jazz, nylon-guitar, lounge]
targets:
  genre: bossa-nova
---

# Bossa Nova

Late-1950s Brazilian music that slowed samba and mixed it with cool jazz: a nylon-string
guitar playing the syncopated batida, rich jazz harmony with chromatic voice leading, soft
brushes and rim clicks, a gentle bass and intimate, almost whispered vocals.

## Tempo and feel

- **Tempo:** 120–140 BPM (felt in 2, gently).
- **Swing:** straight 1/16 (no jazz swing).
- **Feel:** cool, intimate, sunny melancholy (saudade).

## Form

AABA or ABAC song forms, 2:30–4 minutes, often with an instrumental chorus.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Guitar alone |
| A | 8–16 | Vocal |
| B | 8–16 | Modulation |
| Instrumental | 16–32 | Piano, flute or sax over the form |
| Head | 16–32 | |
| Ending | 4 | A tag |

## Drums

Two bars, 1/16 steps:

```
Guitar  x . . x . . x . . . x . . x . . | x . . x . . x . . . x . . x . .   the batida's chord accents (varies)
Rim     x . . x . . x . . . x . . x . . | . . x . . x . . x . . . x . . .   rim click pattern (bossa clave)
Kick    x . . x x . . x x . . x x . . x | (same)                           the surdo-like kick: 1 and the "a" of 2
Brush   x x x x x x x x x x x x x x x x | (same)                           brushed 1/16
```

- In Nota, use **Nota Drum Rack** with the *Velvet* (jazz brushes) kit; soft velocities.

## Bass and harmony

- **Keys:** major and minor with jazz colour.
- **Chords:** maj7, m7, 7♭9, m7♭5, 6/9 and diminished passing chords; ii – V – I and
  chromatic descents: Cmaj7 – C♯°7 – Dm7 – G7 – Cmaj7; Fmaj7 – B♭7♯11 – Em7 – A7♭9.
- **Bass:** root on 1, fifth on the "a" of 2 (the surdo pattern).
- **Melody:** long-phrased, stepwise melodies with chromatic notes; soft vocals.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Velvet* | soft |
| Nylon guitar | recorded, or `nota-mosaic` with a nylon multisample | |
| Piano | `nota-mosaic` with a piano | sparse |
| Flute and sax | `nota-mosaic` with multisamples | |
| Bass | `nota-mosaic` or `nota-sampler` with an upright bass | |
| Strings | `nota-mosaic` or Nota Consort | soft pads |
| Chord shapes | `nota-chord` | maj7, min7, m7b5 types |
| Space | `nota-reverb` | small room, soft plate |

## Plug-in alternatives

Nota's built-ins cover the effects; guitar and acoustic instruments are recorded or sampled.
No plug-in skill is required.

## Arrangement

- **Minimal:** guitar and voice at the core.
- **Soft dynamics** throughout.

## Mix and loudness targets

- **Intimate:** close vocal, soft drums, warm guitar.
- **Master:** a gentle limiter, `nota-ceiling` at −1 dBTP.
- **Loudness:** −16 to −12 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Jazz swing:** bossa is straight.
- **Loud, bright mix:** keep it soft.
