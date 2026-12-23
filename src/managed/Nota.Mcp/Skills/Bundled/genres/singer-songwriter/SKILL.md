---
name: singer-songwriter
description: How to record acoustic and singer-songwriter music in Nota with built-in devices - one voice and guitar or piano, lyric-first songs, natural tone, sparse added parts and a warm, dynamic mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [singer-songwriter, acoustic, folk-pop, intimate, lyrics]
targets:
  genre: singer-songwriter
---

# Acoustic / Singer-Songwriter

A songwriter and an instrument: one voice with acoustic guitar or piano, songs carried by the
lyric and the melody, a natural, close recording and only a few added parts (a cello, a second
guitar, light percussion, harmonies).

## Tempo and feel

- **Tempo:** 60–120 BPM, often played freely (no click) with natural rubato.
- **Swing:** straight; human feel.
- **Feel:** intimate, honest, personal.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 2–8 | Guitar or piano pattern |
| Verse | 8–16 | |
| Chorus | 8 | Slightly fuller |
| Verse / chorus | 16–24 | |
| Bridge | 8 | A new perspective |
| Final chorus | 8–16 | Sometimes softer, not bigger |
| Outro | 2–8 | |

## Drums

Usually none, or light:

```
Kick   x . . . . . . . x . . . . . . .     a soft kick or a foot stomp
Shaker x . x . x . x . x . x . x . x .
```

- In Nota, use **Nota Drum Rack** with the *Terra* or *Velvet* kit; very soft.

## Bass and harmony

- **Keys:** chosen for the voice's range; capo keys on guitar.
- **Chords:** I – V – vi – IV, I – iii – IV, add9 and sus chords, open voicings.
- **Bass:** the guitar's or piano's left hand; an upright or a cello if added.
- **Melody:** close to speech in verses; the chorus lifts.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Acoustic guitar | recorded (or `nota-mosaic` with a multisample) | |
| Piano | `nota-mosaic` with a piano | `nota-mosaic.pedal` on |
| Cello and strings | `nota-mosaic` | sparse |
| Fingerpicking | `nota-arp` | when programming patterns |
| Vocal | `nota-compressor`, `nota-dynamic-eq`, `nota-eq-8` | gentle, de-essed |
| Space | `nota-reverb` | small room or soft plate |

## Plug-in alternatives

Nota's built-ins cover the effects; voice and instrument are recorded. No plug-in skill is
required.

## Arrangement

- **Less is more:** add a part only if it supports the lyric.

## Mix and loudness targets

- **Voice and instrument natural;** close and warm.
- **Dynamics preserved.**
- **Master:** gentle limiting, `nota-ceiling` at −1 dBTP.
- **Loudness:** −16 to −12 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Over-production:** the song must stand on voice and instrument.
- **Over-tuning and over-compression:** keep it human.
