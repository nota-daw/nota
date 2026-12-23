---
name: opera
description: How to compose opera and art song in Nota with built-in devices - recitative and aria, an orchestra that follows the singer, vocal ranges, text setting and a natural hall sound.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [opera, aria, classical, vocal, art-song]
targets:
  genre: opera
---

# Opera

Drama told in music: singers with an orchestra, alternating **recitative** (speech-like,
moving the plot) and **aria** (a set piece for emotion), with ensembles and choruses. Art song
(Lied, mélodie) is its intimate cousin for voice and piano. The `classical` skill covers
orchestration and mock-up.

## Tempo and feel

- **Tempo:** set by text and drama; heavy rubato; recitative is free.
- **Meter:** any; arias in 4/4, 3/4, 6/8, 12/8.
- **Feel:** dramatic, lyrical, expressive.

## Form

| Number | Shape | Notes |
|---|---|---|
| Overture | Instrumental | Themes of the opera |
| Recitative | Free | Secco (continuo only) or accompagnato (orchestra) |
| Aria | ABA (da capo), cavatina–cabaletta (slow–fast) or through-composed | The singer's showpiece |
| Duet / ensemble | Voices combine | Different texts at once |
| Chorus | Choir | Crowd scenes |
| Finale | Ensemble | Builds to the act's climax |

## Drums

Orchestral percussion only, used for drama:

```
Timpani  x . . . . . . . x . . . . . . .     cadences and climaxes
Cymbals  x . . . . . . . . . . . . . . .     arrival points
```

- In Nota, use **Nota Drum Rack** with the *Pit* (orchestral percussion) kit.

## Bass and harmony

- **Keys:** keys carry meaning — modulations mark dramatic turns.
- **Harmony:** functional tonality, chromatic and Romantic harmony; diminished 7ths for
  shock, Neapolitans and augmented sixths before cadences.
- **Bass:** cellos and basses; continuo (harpsichord or piano and cello) in recitative.
- **Vocal writing:** respect ranges and tessitura (soprano C4–C6, mezzo A3–A5, tenor C3–C5,
  baritone A2–A4, bass E2–E4); place high notes on open vowels and stressed syllables;
  give breaths.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Voices | recorded singers; for sketches, `nota-mosaic` with a choir or vocal multisample | |
| Orchestra | `nota-mosaic` with orchestral multisamples | one track per section |
| Continuo | `nota-mosaic` with harpsichord or piano | |
| Percussion | Nota Drum Rack, kit *Pit* | |
| Rubato | the tempo track | follow the singer |
| Hall | `nota-chamber` or `nota-reverb` | opera-house hall, `nota-reverb.Decay` 1.8–2.5 s |

## Plug-in alternatives

Orchestral and vocal sample libraries (often plug-ins) improve mock-ups. No plug-in skill is
required.

## Arrangement

- **Accompany, don't cover:** thin the orchestra under the voice; double the voice only for
  climaxes.
- **Orchestral colours** illustrate text and character.

## Mix and loudness targets

- **Singers in front** of the orchestra, as in a house: voice slightly drier and centred.
- **Dynamics fully preserved.**
- **Master:** transparent peak limiting, `nota-ceiling` at −1 dBTP.
- **Loudness:** −23 to −18 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Writing outside the voice's range** or keeping it high for too long.
- **Orchestra covering the singer.**
- **Ignoring the text's stresses.**
