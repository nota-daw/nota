---
name: gospel
description: How to write gospel in Nota with built-in devices - choir-led songs from worship ballads to up-tempo shout music, Hammond-style organ, piano passing chords, call and response, key changes.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [gospel, choir, soul, worship, church]
targets:
  genre: gospel
---

# Gospel

Christian music from the Black church tradition: a choir and a lead singer in call and
response, Hammond-style organ and piano full of passing chords, a band that follows the
singer, slow worship ballads, and fast "shout" songs. Contemporary gospel adds R&B and
hip-hop production.

## Tempo and feel

- **Tempo:** ballads 60–80; mid-tempo 90–110; shout music 130–160+ (often in 12/8 or swung).
- **Swing:** heavy triplet feel in shout music; 12/8 ballads.
- **Feel:** uplifting, passionate, communal.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Organ or piano |
| Verse | 16 | Lead vocal |
| Chorus | 8 | Choir |
| Vamp | 16–64 | A repeated phrase, the lead improvises, the choir answers |
| Key changes | | Up a half or whole step, repeated |
| Ending | 4–8 | A big held chord, organ swell |

## Drums

```
Kick   x . . . . . x . x . . . . . . .
Snare  . . . . x . . . . . . . x . . .     fat snare, chops and fills
Hat    x . x . x . x . x . x . x . x .
Shout  x x x x x x x x x x x x x x x x     shout music: driving 1/16 or triplets with heavy fills
```

- Busy, fill-heavy "gospel chops" drumming.
- In Nota, use **Nota Drum Rack** with the *Atelier* kit.

## Bass and harmony

- **Keys:** A♭, D♭, E♭, B♭ major.
- **Chords:** I – IV with passing diminished chords, ii – V – I, the "gospel turnaround"
  (I – I7 – IV – ♯iv°7 – I/V – vi – ii – V), slash chords, minor 9 and dominant 13.
- **Bass:** busy and melodic, with walk-ups and fills.
- **Melody:** powerful lead with melisma; choir in 3–4 parts (soprano, alto, tenor).

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* | |
| Organ | Nota Volt (organ patch) with `nota-orbit` and `nota-valve` | `nota-orbit.Rate` fast for the rotary; `nota-valve.Model` Blues (2), low gain |
| Piano | `nota-mosaic` with a piano | |
| Choir | `nota-mosaic` with a choir multisample, or recorded | |
| Chord voicings | `nota-chord` | gospel extensions |
| Bass | `nota-sampler` with an electric bass | |
| Space | `nota-reverb` | church-like hall, `nota-reverb.Decay` 2–3 s |

## Plug-in alternatives

Nota's built-ins cover the effects; choirs are recorded or sampled. No plug-in skill is required.

## Arrangement

- **Call and response:** lead and choir.
- **Vamps with key changes** build the climax.

## Mix and loudness targets

- **Choir wide,** lead on top, organ warm.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Plain triads:** gospel harmony is rich with passing chords.
- **No vamp:** the climax lives in the repeated vamp.
