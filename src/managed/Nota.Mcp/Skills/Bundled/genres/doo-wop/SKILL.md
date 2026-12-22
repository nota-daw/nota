---
name: doo-wop
description: How to write doo-wop in Nota with built-in devices - 1950s vocal-group songs over the I-vi-IV-V progression, 12/8 triplet feel, nonsense-syllable backing harmonies, a bass voice, light band and echo.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [doo-wop, 50s, vocal-group, rhythm-and-blues, harmony]
targets:
  genre: doo-wop
---

# Doo-Wop

1950s vocal-group rhythm and blues from city street corners: a lead singer over tight
backing harmonies singing nonsense syllables ("doo-wop", "sh-boom"), a bass voice, the
I – vi – IV – V progression and a light band with a triplet piano.

## Tempo and feel

- **Tempo:** 60–80 BPM (ballads, 12/8) or 120–150 (up-tempo).
- **Swing:** 12/8 triplet feel for ballads.
- **Feel:** sweet, romantic, nostalgic.

## Form

Short: 2–3 minutes, AABA or verse–chorus.

| Section | Bars | What happens |
|---|---|---|
| Intro | 2–4 | Backing vocals alone |
| A | 8 | Lead with backing "oohs" |
| A | 8 | |
| B (bridge) | 8 | A new chord movement |
| A | 8 | |
| Tag | 2–4 | A falsetto ending |

## Drums

A 12/8 ballad (four groups of three 1/8 notes):

```
Kick   x . . . . . x . . . . .
Snare  . . . x . . . . . x . .     on 2 and 4 with brushes
Piano  x x x x x x x x x x x x     triplet piano chords
```

- In Nota, use **Nota Drum Rack** with the *Velvet* kit.

## Bass and harmony

- **Keys:** C, F, G, B♭ major.
- **Chords:** I – vi – IV – V (C – Am – F – G), the "50s progression", one bar each.
- **Bass:** a bass singer and an upright bass, root notes.
- **Melody:** a romantic lead, falsetto, backing harmonies in close 3-part voicings on syllables.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Velvet* | brushes |
| Triplet piano | `nota-mosaic` with a piano | |
| Upright bass | `nota-mosaic` or `nota-sampler` | |
| Vocal harmonies | recorded; or copies of one take, each retuned by `nota-auto-shift` in MIDI mode (`nota-auto-shift.MIDI Mode`) | |
| Sax | `nota-mosaic` with a sax | |
| Mono period sound | `nota-utility` | `nota-utility.Width` 0 on the band |
| Echo | `nota-delay` | slapback 100–150 ms; `nota-reverb` chamber |

## Plug-in alternatives

Nota's built-ins cover the effects; vocals are the instrument. No plug-in skill is required.

## Arrangement

- **Voices first:** the band is light support.

## Mix and loudness targets

- **Period sound:** narrow, mid-focused, with chamber echo.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −14 to −11 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Modern production:** keep it simple and narrow.
- **Weak harmonies:** they define the genre.
