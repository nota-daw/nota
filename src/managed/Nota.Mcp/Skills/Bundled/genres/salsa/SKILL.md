---
name: salsa
description: How to write salsa in Nota with built-in devices - 160-220 BPM clave-based grooves, conga tumbao, timbales and cowbell, anticipated tumbao bass, piano montuno, brass mambos and coro-pregón vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [salsa, latin, clave, afro-cuban, dance]
targets:
  genre: salsa
---

# Salsa

Afro-Cuban-rooted dance music from New York and Puerto Rico: everything locks to the clave;
congas, bongos and timbales interlock; the bass anticipates the chords (tumbao); the piano
plays a syncopated montuno; brass plays riffs and mambos; the singer improvises over the choir.

## Tempo and feel

- **Tempo:** 160–220 BPM (felt in 2, 80–110 per half-bar).
- **Swing:** straight; syncopation from the clave.
- **Feel:** energetic, joyful, made for partner dancing.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Brass or piano |
| Verse (canto) | 16–32 | The song |
| Montuno | 32–64 | Coro (choir) and pregón (lead improvisation) alternate |
| Mambo | 16 | Brass riffs, the peak |
| Montuno / coda | 16–32 | |

## Drums

Two bars, 3-2 son clave, 1/8 steps:

```
Clave   x . . x . . x . | . . x . x . . .
Conga   . . . . x . x x | . . . . x . x x     tumbao
Bongo   x x x x x x x x | x x x x x x x x     martillo (verses)
Bell    x . x x x . x x | x . x x x . x x     bongo bell in the montuno
Timbale x . . x x . x . | . x . x x . x x     cáscara on the shell
```

- In Nota, use **Nota Drum Rack** with the *Terra* kit (congas, bongos, cowbell, clave).

## Bass and harmony

- **Keys:** minor and major.
- **Chords:** ii – V – I vamps, i – iv – V7; two-chord vamps in the montuno.
- **Bass (tumbao):** notes on the "and" of 2 and on 4 — anticipating the next chord.
- **Piano montuno:** octave-doubled syncopated arpeggios aligned with the clave.
- **Melody:** lead and choir call and response; brass riffs.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Percussion | Nota Drum Rack, kit *Terra* | humanised |
| Piano | `nota-mosaic` with a bright piano | |
| Brass | `nota-mosaic` with trumpets and trombones | |
| Bass | `nota-mosaic` or `nota-sampler` with an upright or baby bass | |
| Montuno patterns | `nota-arp` | `nota-arp.order` as-played, step lanes to write the montuno |
| Space | `nota-reverb` | plate on brass and vocals |

## Plug-in alternatives

Nota's built-ins cover the effects; salsa depends on recorded or sampled piano, brass and
percussion. No plug-in skill is required.

## Arrangement

- **Interlocking parts,** each with a fixed rhythmic role.
- **Mambo section** as the peak.

## Mix and loudness targets

- **Percussion bright and wide;** brass punchy; bass warm.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Ignoring the clave:** every part must fit its direction.
- **Bass on the downbeat:** anticipate.
