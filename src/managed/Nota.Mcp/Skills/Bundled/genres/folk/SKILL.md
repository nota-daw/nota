---
name: folk
description: How to write folk music in Nota with built-in devices - traditional and contemporary acoustic songs, fingerpicked or strummed guitar, modal melodies and sparse, strophic arrangements.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [folk, acoustic, traditional, singer, fingerpicking]
targets:
  genre: folk
---

# Folk

Traditional and contemporary acoustic song: fingerpicked or strummed guitar, sometimes fiddle,
banjo, mandolin, harmonica or whistle, simple modal or diatonic melodies, strophic forms that
carry a story and an intimate, sparse arrangement.

## Tempo and feel

- **Tempo:** 60–130 BPM; jigs 6/8 and reels in 2/2 for dance tunes.
- **Swing:** straight; a lilt in jigs.
- **Feel:** intimate, storytelling, timeless.

## Form

Strophic: many verses with the same melody, sometimes a refrain.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Guitar pattern |
| Verse | 16 | |
| Refrain (optional) | 8 | |
| Verses | | Repeat |
| Instrumental | 8–16 | A tune on fiddle or whistle |
| Last verse | 16 | |

## Drums

Usually none. When used:

```
Stomp  x . . . x . . . x . . . x . . .     foot stomp or bodhrán
Shaker . . x . . . x . . . x . . . x .
```

- In Nota, the *Terra* kit on **Nota Drum Rack** gives frame drums and shakers.

## Bass and harmony

- **Keys and modes:** major, Dorian, Mixolydian, Aeolian; open tunings (DADGAD).
- **Chords:** I – IV – V, I – ♭VII – IV, drones on open strings.
- **Bass:** the guitar's thumb (Travis picking) or none.
- **Melody:** simple, singable, modal; often pentatonic.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Acoustic guitar | recorded or `nota-mosaic` | |
| Fiddle, whistle, mandolin | `nota-mosaic` with multisamples | |
| Fingerpicking patterns | `nota-arp` | `nota-arp.order` as-played, step lanes for Travis patterns |
| Melody key | `nota-scale` | `nota-scale.scale` dorian or mixolydian |
| Space | `nota-reverb` | small room |

## Plug-in alternatives

Nota's built-ins cover the effects; folk relies on recorded or sampled acoustic instruments.
No plug-in skill is required.

## Arrangement

- **Voice and guitar** at the core; add instruments sparingly.

## Mix and loudness targets

- **Natural, intimate,** no heavy processing.
- **Master:** gentle limiting, `nota-ceiling` at −1 dBTP.
- **Loudness:** −16 to −12 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Over-arranging:** folk is sparse.
- **Compressing the life out of it.**
