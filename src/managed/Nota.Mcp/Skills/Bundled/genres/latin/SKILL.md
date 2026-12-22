---
name: latin
description: How to write Latin pop and tropical music in Nota with built-in devices - clave-based rhythms, salsa, cumbia and bachata grooves, tumbao bass, montuno piano, brass and hand percussion.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [latin, salsa, cumbia, bachata, tropical, latin-pop]
targets:
  genre: latin
---

# Latin

An umbrella for Latin American and Caribbean popular music built on clave-based rhythm and
hand percussion: salsa (clave, tumbao bass, piano montuno, brass), cumbia (a rolling 2/4 with
güiro), bachata (guitar arpeggios and bongos), and Latin pop that puts these grooves under a
pop song. For reggaeton see the `reggaeton` skill.

## Tempo and feel

- **Tempo:** salsa 160–220 (felt in 2); cumbia 85–100; bachata 120–140; Latin pop 90–110.
- **Swing:** straight, but heavily syncopated; the clave sets the phrase.
- **Feel:** danceable, lively, percussion-led.

## Form

Song form with an instrumental mambo or a call-and-response montuno section.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Brass or piano figure, percussion |
| Verse | 16 | Lead vocal over the groove |
| Chorus | 8 | Sung hook |
| Montuno / coro-pregón | 16–32 | Repeated chorus line answered by the lead singer's improvisations |
| Mambo | 8–16 | Brass section riffs |
| Final chorus / outro | 8–16 | |

## Drums

The **son clave (3-2)** over two bars of eight 1/8 steps:

```
Clave   x . . x . . x . | . . x . x . . .
Conga   . . . . x . x x | . . . . x . x x     tumbao: slaps and open tones on 4 and 4-and
Bongo   x x x x x x x x | x x x x x x x x     martillo pattern
Cowbell x . x . x . x . | x . x . x . x .     the bell on the beats (campana)
Güiro   x . x x x . x x | x . x x x . x x     cumbia: long-short-short scrape
```

- Every part must agree with the clave direction (3-2 or 2-3); don't flip it mid-song.
- In Nota, use **Nota Drum Rack** with the *Terra* (hand percussion) kit; Latin pop adds a
  pop kit (*Neon* or *Atelier*).

## Bass and harmony

- **Keys:** minor and major; salsa often minor (A, D, G minor).
- **Chords:** i – iv – V7, ii – V – I, I – IV – V; a 2-chord vamp under the montuno.
- **Bass (tumbao):** anticipates the chord — notes on the "and" of 2 and on 4, almost never on
  the downbeat.
- **Piano montuno:** a syncopated, repeated arpeggio pattern in octaves that follows the clave.
- **Melody:** vocal lines with call and response; brass riffs as hooks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Percussion | Nota Drum Rack, kit *Terra* | humanised with `nota-random` (`nota-random.timingMaxMs` 4) |
| Piano montuno | `nota-mosaic` with a piano multisample | bright, short notes |
| Brass | `nota-mosaic` or `nota-sampler` with brass multisamples | stabs and riffs |
| Bass | `nota-sampler` with an acoustic or electric bass | short release |
| Guitar (bachata) | recorded guitar or `nota-mosaic` | clean, with `nota-chorus` |
| Marimba and vibes | `nota-physical` | bar-like resonators |
| Vocal | `nota-compressor`, `nota-dynamic-eq` | |
| Space | `nota-reverb` | plate on vocals and brass; percussion fairly dry |

## Plug-in alternatives

Nota's built-ins cover the effects; Latin productions rely on recorded or sampled percussion,
piano and brass. No plug-in skill is required.

## Arrangement

- **Density:** percussion (3–6 parts), bass, piano, brass, vocals.
- **Energy curve:** builds into the montuno and the mambo sections.
- **Percussion layering:** each part has a fixed rhythmic role; they interlock.

## Mix and loudness targets

- **Percussion:** wide, bright and clear; panned like a band on stage.
- **Bass:** warm, mono below 120 Hz.
- **Brass:** bright and punchy, 1–4 kHz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Parts against the clave:** every pattern must respect its direction.
- **Bass on the downbeat:** the tumbao anticipates.
- **Straight, programmed percussion:** humanise and accent it.
